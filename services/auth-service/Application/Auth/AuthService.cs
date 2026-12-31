using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using auth_service.Application.Common;
using auth_service.Data;
using auth_service.Infrastructure.Persistence;
using auth_service.Infrastructure.Redis;
using Google.Apis.Auth;
using MassTransit;
using MassTransit.Initializers;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Auth_Email;
using Shared.PublicContracts.Events;
using Shared.Security.Claims;
using Shared.Security.Roles;
using Shared.Security.Scopes;

namespace auth_service.Application.Auth;

public interface IAuthService
{
    Task<AuthOperationResult> RegisterAsync(RegisterDto dto, CancellationToken ct);
    Task<AuthOperationResult> PasswordLoginAsync(LoginDto dto, RequestContext context, CancellationToken ct);

    Task<AuthOperationResult>
        GoogleLoginAsync(GoogleLoginRequest request, RequestContext context, CancellationToken ct);

    Task<AuthOperationResult> RefreshAsync(RequestContext context, CancellationToken ct);
    Task<AuthOperationResult> LogoutAsync(RequestContext context, CancellationToken ct);
    Task<AuthOperationResult> GetCurrentUserAsync(ClaimsPrincipal principal);
    Task<AuthOperationResult> UpdateCurrentUserAsync(ClaimsPrincipal principal, UpdateProfileDto dto, CancellationToken ct);
    Task<IResult> ConfirmEmail(string email, string otp, CancellationToken ct);
    Task<IResult> ResendEmail(string toEmail, CancellationToken token);
    Task<IResult> ForgotPasswordRequestAsync(string email, CancellationToken ct);
    Task<IResult> ResendForgotPasswordAsync(string email, CancellationToken ct);
    Task<IResult> ConfirmResetPasswordAsync(string email, string otp, string newPassword, CancellationToken ct);
    Task<IResult> GetAllUsersAsync(CancellationToken ct);
    Task<AuthOperationResult> DeleteCurrentUserAsync(ClaimsPrincipal principal, RequestContext context, CancellationToken ct);
    Task<IResult> GetUserRolesAsync(string userId, CancellationToken ct);
    Task<IResult> UpdateUserRolesAsync(string userId, UpdateUserRolesDto dto, ClaimsPrincipal actor, RequestContext context, CancellationToken ct);
    Task<IResult> GetAuditLogsAsync(int page, int pageSize, string? action, string? userId, CancellationToken ct);
    Task<bool> GetAiMemoryConsentAsync(string userId, CancellationToken ct);


}

public class AuthService(
    UserManager<User> userManager,
    RoleManager<Role> roleManager,
    SignInManager<User> signInManager,
    IJwtTokenFactory jwtTokenFactory,
    IEmailValidator emailValidator,
    ISessionRepository sessionRepository,
    ISessionStore sessionStore,
    IGoogleTokenVerifier googleTokenVerifier,
    IOtpStore redisOtpStore,
    IPublishEndpoint publish,
    ILogger<string> logger,
    IOtpGenerator otpGenerator,
    AuthDbContext dbContext)
    : IAuthService
{
    private const int MaxSessionsPerUser = 5;
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(30);
    private static readonly TimeSpan RotationThreshold = TimeSpan.FromDays(3);
    private static readonly TimeSpan ReplayMarkerTtl = TimeSpan.FromDays(7);
    private static readonly TimeSpan BlockSeconds = TimeSpan.FromSeconds(300);
    private static readonly TimeSpan TouchCooldowns = TimeSpan.FromSeconds(30);
    private static readonly int MaxAttempts = 5;
    private static readonly TimeSpan OtpTtl = TimeSpan.FromSeconds(180);
    private static readonly TimeSpan ResendCooldown = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan PwResetTtl = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan PwResetCooldown = TimeSpan.FromSeconds(30);

    private static string PwResetKey(string email) => $"pwreset::{email}";


    public async Task<AuthOperationResult> RegisterAsync(RegisterDto dto, CancellationToken ct)
    {
        var emailRaw = dto.Email?.Trim();
        var password = dto.Password?.Trim();
        if (string.IsNullOrWhiteSpace(emailRaw) || string.IsNullOrWhiteSpace(password))
        {
            return AuthOperationResult.Failure(new ApiResultDto(false, "Email or password is missed", null!),
                StatusCodes.Status400BadRequest);
        }
        if (!emailValidator.IsValid(emailRaw))
        {
            return AuthOperationResult.Failure(new ApiResultDto(false, "Email format is not valid", null!),
                StatusCodes.Status400BadRequest);
        }

        var email = emailRaw.ToLowerInvariant();
        var existed = await userManager.FindByEmailAsync(email);
        if (existed is not null)
        {
            return AuthOperationResult.Failure(new ApiResultDto(false, "Email is already used", null!),
                StatusCodes.Status400BadRequest);
        }

        var user = new User
        {
            Email = email,
            UserName = email,
            EmailConfirmed = false
        };

        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            var message = result.Errors.Select(x => x.Description).FirstOrDefault() ?? "Unable to create user";
            return AuthOperationResult.Failure(new ApiResultDto(false, message, null!),
                StatusCodes.Status400BadRequest);
        }

        if (!await roleManager.RoleExistsAsync(Roles.User))
        {
            await roleManager.CreateAsync(new Role { Name = Roles.User });
        }

        if (!await userManager.IsInRoleAsync(user, Roles.User))
        {
            await userManager.AddToRoleAsync(user, Roles.User);
        }

        try
        {
            var otp = otpGenerator.Generate();
            await redisOtpStore.PutOtp(email, otp, OtpTtl);
            await redisOtpStore.TouchResendCooldown(email, TouchCooldowns);
            await publish.Publish(new UserRegisteredSendOtp(email, otp, (long)OtpTtl.TotalSeconds), ct);
            await dbContext.SaveChangesAsync(ct);
            var payload = new { id = user.Id, email = user.Email };
            return AuthOperationResult.Success(new ApiResultDto(true,
                "User is created successfully, check your email for verification", payload));
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to send OTP for {Email}", email);
            return AuthOperationResult.Failure(
                new ApiResultDto(false, "Failed to send verification email. Please try again later.", null!),
                StatusCodes.Status502BadGateway);
        }
    }
    public async Task<IResult> ResendEmail(string toEmail, CancellationToken token)
    {
        var email = toEmail?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(email))
            return Results.BadRequest(new ApiResultDto(false, "Email is missing", null!));
        var user = await userManager.FindByEmailAsync(email);
        if (user == null)
            return Results.Ok(new ApiResultDto(true, "Verification code was sent", null!));

        if (user.EmailConfirmed)
            return Results.Conflict(new ApiResultDto(false, "Email is verified", null!));
        if (!await redisOtpStore.CanResend(email, ResendCooldown))
        {
            var remaining = await redisOtpStore.GetResendCooldownRemaining(email);
            var secs = Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds));
            return Results.BadRequest(new ApiResultDto(false, $"Please wait {secs}s before retrying",
                new { retryAfter = secs }));
        }

        var newOtp = otpGenerator.Generate();
        await redisOtpStore.PutOtp(email, newOtp, OtpTtl);
        await redisOtpStore.TouchResendCooldown(email, TouchCooldowns);
        await publish.Publish(new UserRegisteredSendOtp(email, newOtp, (long)OtpTtl.TotalSeconds), token);
        await dbContext.SaveChangesAsync(token);
        return Results.Ok(new ApiResultDto(true, "Resend otp successfully", null!));

    }

    public async Task<IResult> ForgotPasswordRequestAsync(string email, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(email))
            return Results.BadRequest(new ApiResultDto(false, "Email is required", null!));
        email = email.Trim().ToLowerInvariant();

        var user = await userManager.FindByEmailAsync(email);
        if (user == null || !user.EmailConfirmed)
            return Results.Ok(new ApiResultDto(true, "If the email exists, we've sent reset instructions", null!));

        var key = PwResetKey(email);
        if (!await redisOtpStore.CanResend(key, PwResetCooldown))
            return Results.BadRequest(
                new ApiResultDto(false, "Too many requests", new { retryAfter = (int)PwResetCooldown.TotalSeconds }));

        var otp = otpGenerator.Generate();
        await redisOtpStore.PutOtp(key, otp, PwResetTtl);
        await redisOtpStore.TouchResendCooldown(key, PwResetCooldown);
        await publish.Publish(new UserRegisteredSendOtp(email, otp, (long)PwResetTtl.TotalSeconds), ct);
        await dbContext.SaveChangesAsync(ct);

        return Results.Ok(new ApiResultDto(true, "If the email exists, we've sent reset instructions", null!));
    }

    public async Task<IResult> ResendForgotPasswordAsync(string email, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(email))
            return Results.BadRequest(new ApiResultDto(false, "Email is required", null!));
        email = email.Trim().ToLowerInvariant();

        var user = await userManager.FindByEmailAsync(email);
        if (user == null || !user.EmailConfirmed)
            return Results.Ok(new ApiResultDto(true, "If the email exists, we've re-sent the reset email", null!));

        var key = PwResetKey(email);

        if (!await redisOtpStore.CanResend(key, PwResetCooldown))
            return Results.BadRequest(
                new ApiResultDto(false, "Too many requests", new { retryAfter = (int)PwResetCooldown.TotalSeconds }));

        var otp = otpGenerator.Generate();
        await redisOtpStore.PutOtp(key, otp, PwResetTtl);
        await redisOtpStore.TouchResendCooldown(key, PwResetCooldown);

        await publish.Publish(new UserRegisteredSendOtp(email, otp, (long)PwResetTtl.TotalSeconds), ct);
        await dbContext.SaveChangesAsync(ct);
        return Results.Ok(new ApiResultDto(true, "If the email exists, we've re-sent the reset email", null!));
    }

    public async Task<IResult> ConfirmResetPasswordAsync(string email, string otp, string newPassword, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(otp) || string.IsNullOrWhiteSpace(newPassword))
            return Results.BadRequest(new ApiResultDto(false, "Parameters are missing", null!));
        email = email.Trim().ToLowerInvariant();

        var user = await userManager.FindByEmailAsync(email);
        if (user == null)
            return Results.BadRequest(new ApiResultDto(false, "OTP is invalid or expired", null!));

        var key = PwResetKey(email);
        var ok = await redisOtpStore.Verify(key, otp, MaxAttempts, BlockSeconds);
        if (!ok)
            return Results.BadRequest(new ApiResultDto(false, "OTP is invalid or expired", null!));

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var res = await userManager.ResetPasswordAsync(user, token, newPassword);

        await redisOtpStore.Clear(key);

        if (!res.Succeeded)
        {
            var msg = string.Join("; ", res.Errors.Select(e => e.Description));
            return Results.BadRequest(new ApiResultDto(false, msg, null!));
        }
        return Results.Ok(new ApiResultDto(true, "Reset password successfully", null!));
    }



    public async Task<IResult> ConfirmEmail(string email, string otp, CancellationToken ct)
    {
        var existedUser = await userManager.FindByEmailAsync(email);
        logger.LogInformation($"Verifying {email}");

        if (existedUser == null)
        {
            return Results.NotFound(new ApiResultDto(false, "Not found user", null!));
        }

        var result = await redisOtpStore.Verify(email, otp, MaxAttempts, BlockSeconds);
        if (!result)
            return Results.BadRequest(new ApiResultDto(false, "Otp is incorrect or expired", null!));
        existedUser.EmailConfirmed = true;
        var update = await userManager.UpdateAsync(existedUser);
        if (!update.Succeeded)
        {
            var errorMsg = string.Join("; ", update.Errors.Select(x => x.Description));
            return Results.BadRequest(new ApiResultDto(false, errorMsg, null!));
        }
        
        // Publish UserCreatedEvent to trigger welcome notification
        await publish.Publish(new UserCreatedEvent(Guid.Parse(existedUser.Id), email, DateTime.UtcNow), ct);
        await dbContext.SaveChangesAsync(ct);
        
        return Results.Ok(new ApiResultDto(true, $"Verified user {email} successfully", null!));
    }



    public async Task<AuthOperationResult> PasswordLoginAsync(LoginDto dto, RequestContext context,
        CancellationToken ct)
    {
        var email = dto.Email?.Trim();
        var password = dto.Password?.Trim();
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return AuthOperationResult.Failure(new ApiResultDto(false, "Email or password is missing", null!),
                StatusCodes.Status400BadRequest);
        }

        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            return AuthOperationResult.Failure(new ApiResultDto(false, "Invalid email or password", null!),
                StatusCodes.Status400BadRequest);
        }

        var check = await signInManager.CheckPasswordSignInAsync(user, password, true);
        if (!check.Succeeded)
        {
            if (check.IsLockedOut)
            {
                await RecordAuditAsync(user.Id, user.Id, "LOGIN_LOCKED_OUT", $"Locked out login attempt for {email}",
                    context.IpAddress, context.UserAgent, ct);
                await dbContext.SaveChangesAsync(ct);
                return AuthOperationResult.Failure(new ApiResultDto(false, "Account is temporarily locked out. Please try again later", null!),
                    StatusCodes.Status400BadRequest);
            }

            if (check.IsNotAllowed)
            {
                return AuthOperationResult.Failure(new ApiResultDto(false, "Account is not allowed to sign in. Please verify your email", null!),
                    StatusCodes.Status400BadRequest);
            }

            await RecordAuditAsync(user.Id, user.Id, "LOGIN_FAILED", $"Invalid password for {email}",
                context.IpAddress, context.UserAgent, ct);
            await dbContext.SaveChangesAsync(ct);
            return AuthOperationResult.Failure(new ApiResultDto(false, "Invalid email or password", null!),
                StatusCodes.Status400BadRequest);
        }

        var roles = await userManager.GetRolesAsync(user);
        var userScopes = new List<string>();
        foreach (var role in roles)
        {
            if (RoleBasedScopeProvider.CustomRoleOptions.TryGetValue(role, out var scopes))
            {
                userScopes.AddRange(scopes);
            }
        }
        var sessionTicket = await CreateOrUpdateSessionAsync(user, context, ct);
        await RecordAuditAsync(user.Id, user.Id, "LOGIN_SUCCESS", $"Password login for {email}",
            context.IpAddress, context.UserAgent, ct);
        await dbContext.SaveChangesAsync(ct);
        var accessToken = await jwtTokenFactory.CreateTokenAsync(user, roles, userScopes, sessionTicket.SessionId, ct);
        return AuthOperationResult.Success(new ApiResultDto(true, "Login successfully", accessToken), sessionTicket);
    }

    public async Task<AuthOperationResult> GoogleLoginAsync(GoogleLoginRequest request, RequestContext context,
        CancellationToken ct)
    {
        if (request.IdToken is null || string.IsNullOrWhiteSpace(request.IdToken))
        {
            return AuthOperationResult.Failure(new ApiResultDto(false, "Missing Token", null!),
                StatusCodes.Status400BadRequest);
        }

        GoogleJsonWebSignature.Payload payload;
        try
        {
            payload = await googleTokenVerifier.VerifyAsync(request.IdToken, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to verify Google idToken");
            return AuthOperationResult.Failure(new ApiResultDto(false, "Google sign-in failed. Please try again.", null!),
                StatusCodes.Status400BadRequest);
        }

        if (!payload.EmailVerified)
        {
            return AuthOperationResult.Failure(new ApiResultDto(false, "Email is not verified by Google", null!),
                StatusCodes.Status400BadRequest);
        }

        const string loginProvider = "Google";
        var providerKey = payload.Subject;

        var user = await userManager.FindByLoginAsync(loginProvider, providerKey);
        var isNewUser = false;
        if (user is null)
        {
            user = await userManager.FindByEmailAsync(payload.Email);
            if (user is null)
            {
                isNewUser = true;
                user = new User
                {
                    Email = payload.Email,
                    UserName = payload.Email,
                    EmailConfirmed = true
                };

                var createUser = await userManager.CreateAsync(user);
                if (!createUser.Succeeded)
                {
                    var message = createUser.Errors.FirstOrDefault()?.Description ?? "Unable to create user";
                    return AuthOperationResult.Failure(new ApiResultDto(false, message, null!),
                        StatusCodes.Status400BadRequest);
                }
                if (!await roleManager.RoleExistsAsync(Roles.User))
                {
                    await roleManager.CreateAsync(new Role { Name = Roles.User });
                }

                if (!await userManager.IsInRoleAsync(user, Roles.User))
                {
                    await userManager.AddToRoleAsync(user, Roles.User);
                }
            }

            var info = new UserLoginInfo(loginProvider, providerKey, "Google");
            var addLogin = await userManager.AddLoginAsync(user, info);
            if (!addLogin.Succeeded)
            {
                var alreadyAssociated = addLogin.Errors.Any(e =>
                    e.Code.Contains("LoginAlreadyAssociated", StringComparison.OrdinalIgnoreCase));
                if (!alreadyAssociated)
                {
                    var message = string.Join("; ", addLogin.Errors.Select(e => e.Description));
                    return AuthOperationResult.Failure(new ApiResultDto(false, message, null!),
                        StatusCodes.Status400BadRequest);
                }
            }
        }

        if (isNewUser && Guid.TryParse(user.Id, out var newUserId))
        {
            await publish.Publish(new UserCreatedEvent(newUserId, user.Email ?? payload.Email, DateTime.UtcNow), ct);
        }

        var roles = await userManager.GetRolesAsync(user);
        var userScopes = new List<string>();
        foreach (var role in roles)
        {
            if (RoleBasedScopeProvider.CustomRoleOptions.TryGetValue(role, out var scopes))
            {
                userScopes.AddRange(scopes);
            }
        }
        var sessionTicket = await CreateOrUpdateSessionAsync(user, context, ct);
        await RecordAuditAsync(user.Id, user.Id, "GOOGLE_LOGIN_SUCCESS",
            isNewUser ? $"New Google account created for {user.Email}" : $"Google login for {user.Email}",
            context.IpAddress, context.UserAgent, ct);
        await dbContext.SaveChangesAsync(ct);
        var accessToken = await jwtTokenFactory.CreateTokenAsync(user, roles, userScopes.Distinct(), sessionTicket.SessionId, ct);
        return AuthOperationResult.Success(new ApiResultDto(true, "Login successfully", accessToken), sessionTicket);
    }

    public async Task<AuthOperationResult> RefreshAsync(RequestContext context, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(context.SessionId))
        {
            return AuthOperationResult.Unauthorized();
        }

        var session = await sessionStore.GetSessionAsync(context.SessionId, ct);
        if (session is null)
        {
            var replayed = await sessionStore.GetReplayedSessionAsync(context.SessionId, ct);
            if (replayed is not null)
            {
                await sessionRepository.RevokeAllForUserAsync(replayed.UserId, ct);
                await sessionStore.RemoveAllUserSessionsAsync(replayed.UserId, ct);
                await RecordAuditAsync(replayed.UserId, replayed.UserId, "REFRESH_TOKEN_REPLAY_DETECTED",
                    $"Rotated refresh sid {context.SessionId} replayed on device {replayed.DeviceId}; revoked entire session family",
                    context.IpAddress, context.UserAgent, ct);
                await sessionRepository.SaveChangesAsync(ct);
            }
            return AuthOperationResult.Unauthorized().WithClearCookie();
        }

        if (session.Exp <= DateTime.UtcNow)
        {
            return AuthOperationResult.Unauthorized().WithClearCookie();
        }

        var user = await userManager.FindByIdAsync(session.UserId);
        if (user is null)
        {
            return AuthOperationResult.Unauthorized().WithClearCookie();
        }

        var deviceId = !string.IsNullOrWhiteSpace(session.DeviceId)
            ? session.DeviceId
            : !string.IsNullOrWhiteSpace(context.DeviceId)
                ? context.DeviceId
                : null;

        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return AuthOperationResult.Unauthorized().WithClearCookie();
        }

        var dbSession = await sessionRepository.FindAsync(user.Id, deviceId, ct);
        if (dbSession is null)
        {
            return AuthOperationResult.Unauthorized().WithClearCookie();
        }

        // Detect PrevJti / stale-Jti replay and revoke the entire session family for this user
        var isReplay = string.Equals(dbSession.PrevJti, session.Jti, StringComparison.Ordinal)
            || !string.Equals(dbSession.Jti, session.Jti, StringComparison.Ordinal);
        if (isReplay)
        {
            await sessionRepository.RevokeAllForUserAsync(user.Id, ct);
            await sessionStore.RemoveAllUserSessionsAsync(user.Id, ct);
            await RecordAuditAsync(user.Id, user.Id, "REFRESH_TOKEN_REPLAY_DETECTED",
                $"Refresh token replay detected on device {deviceId}; revoked entire session family",
                context.IpAddress, context.UserAgent, ct);
            await sessionRepository.SaveChangesAsync(ct);
            return AuthOperationResult.Unauthorized().WithClearCookie();
        }

        if (dbSession.RevokedAt is not null || dbSession.Exp <= DateTime.UtcNow)
        {
            return AuthOperationResult.Unauthorized().WithClearCookie();
        }

        var now = DateTime.UtcNow;
        var extendExp = dbSession.Exp - now < RotationThreshold;
        var newSid = GenerateIdentifier();
        var newJti = GenerateIdentifier();
        var newExp = extendExp ? now.Add(SessionLifetime) : dbSession.Exp;
        var remainingTtl = newExp > now ? newExp - now : SessionLifetime;

        dbSession.PrevJti = dbSession.Jti;
        dbSession.Jti = newJti;
        dbSession.Exp = newExp;
        dbSession.LastSeen = now;
        dbSession.RevokedAt = null;
        dbSession.Ua = context.UserAgent ?? dbSession.Ua;
        dbSession.Ip = context.IpAddress ?? dbSession.Ip;

        var updatedSession = session with
        {
            Sid = newSid,
            Jti = newJti,
            Exp = newExp,
            Ua = context.UserAgent ?? session.Ua,
            Ip = context.IpAddress ?? session.Ip
        };

        await sessionStore.MarkSessionRotatedOutAsync(session, ReplayMarkerTtl, ct);
        await sessionStore.StoreSessionAsync(updatedSession, remainingTtl, ct);
        await sessionStore.SetDeviceSessionAsync(updatedSession, remainingTtl, ct);
        await sessionStore.EnsureSessionLimitAsync(user.Id, MaxSessionsPerUser, ct);

        var roles = await userManager.GetRolesAsync(user);
        var userScopes = new List<string>();
        foreach (var role in roles)
        {
            if (RoleBasedScopeProvider.CustomRoleOptions.TryGetValue(role, out var scopes))
            {
                userScopes.AddRange(scopes);
            }
        }
        var newAccessToken = await jwtTokenFactory.CreateTokenAsync(user, roles, userScopes.Distinct(), newSid, ct);

        await sessionRepository.SaveChangesAsync(ct);
        return AuthOperationResult.Success(
            new ApiResultDto(true, "Success", newAccessToken),
            new SessionTicket(newSid, new DateTimeOffset(newExp, TimeSpan.Zero)));
    }

    public async Task<AuthOperationResult> LogoutAsync(RequestContext context, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(context.SessionId))
        {
            var payload = new ApiResultDto(true, "Logout successfully", null!);
            return AuthOperationResult.Success(payload).WithClearCookie();
        }

        var session = await sessionStore.GetSessionAsync(context.SessionId, ct);
        if (session is not null)
        {
            if (!string.IsNullOrWhiteSpace(session.DeviceId))
            {
                var dbSession = await sessionRepository.FindAsync(session.UserId, session.DeviceId!, ct);
                if (dbSession is not null)
                {
                    dbSession.RevokedAt = DateTime.UtcNow;
                }
            }

            await sessionStore.RemoveSessionAsync(session, ct);
            await sessionRepository.SaveChangesAsync(ct);
        }

        var result = new ApiResultDto(true, "Logout successfully", null!);
        return AuthOperationResult.Success(result).WithClearCookie();
    }

    public async Task<AuthOperationResult> GetCurrentUserAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity is null || !principal.Identity.IsAuthenticated)
        {
            return AuthOperationResult.Unauthorized();
        }

        var sub = principal.FindFirst(CustomClaims.Sub)?.Value;
        if (sub is null)
        {
            return AuthOperationResult.Unauthorized();
        }

        var user = await userManager.FindByIdAsync(sub);
        if (user is null)
        {
            return AuthOperationResult.Failure(new ApiResultDto(false, "User not found", null), StatusCodes.Status404NotFound);
        }

        var profile = await dbContext.UserProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserId == user.Id);
        var roles = await userManager.GetRolesAsync(user);
        var payload = new ApiResultDto(true, "Get information successfully", new
        {
            id = sub,
            user.Email,
            emailConfirmed = user.EmailConfirmed,
            displayName = profile?.DisplayName ?? user.DisplayName,
            userName = user.UserName,
            targetBand = profile?.TargetBand,
            currentLevel = profile?.CurrentLevel,
            studyFocus = profile?.StudyFocus,
            dailyMinutes = profile?.DailyMinutes,
            onboardingCompleted = profile?.OnboardingCompleted ?? false,
            consentAiMemory = profile?.ConsentAiMemory ?? false,
            updatedAtUtc = profile?.UpdatedAtUtc,
            roles
        });
        return AuthOperationResult.Success(payload);
    }

    public async Task<AuthOperationResult> UpdateCurrentUserAsync(
        ClaimsPrincipal principal,
        UpdateProfileDto dto,
        CancellationToken ct)
    {
        if (principal.Identity is null || !principal.Identity.IsAuthenticated)
            return AuthOperationResult.Unauthorized();

        var sub = principal.FindFirst(CustomClaims.Sub)?.Value
            ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(sub))
            return AuthOperationResult.Unauthorized();

        var user = await userManager.FindByIdAsync(sub);
        if (user is null)
            return AuthOperationResult.Failure(new ApiResultDto(false, "User not found", null!), StatusCodes.Status404NotFound);

        if (dto.TargetBand is < 0 or > 9)
            return AuthOperationResult.Failure(new ApiResultDto(false, "Target band must be between 0 and 9", null!), StatusCodes.Status400BadRequest);

        if (dto.DailyMinutes is < 1 or > 1440)
            return AuthOperationResult.Failure(new ApiResultDto(false, "Daily minutes must be between 1 and 1440", null!), StatusCodes.Status400BadRequest);

        if (dto.DisplayName is not null)
        {
            var trimmed = dto.DisplayName.Trim();
            if (trimmed.Length > 120)
                return AuthOperationResult.Failure(new ApiResultDto(false, "Display name must be 120 characters or fewer", null!), StatusCodes.Status400BadRequest);
            user.DisplayName = string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
        }

        if (!string.IsNullOrWhiteSpace(dto.Username))
        {
            var nextUserName = dto.Username.Trim();
            if (!string.Equals(user.UserName, nextUserName, StringComparison.Ordinal))
            {
                var setName = await userManager.SetUserNameAsync(user, nextUserName);
                if (!setName.Succeeded)
                {
                    var msg = string.Join("; ", setName.Errors.Select(e => e.Description));
                    return AuthOperationResult.Failure(new ApiResultDto(false, msg, null!), StatusCodes.Status400BadRequest);
                }
            }
        }

        var profile = await dbContext.UserProfiles.FirstOrDefaultAsync(x => x.UserId == user.Id, ct);
        if (profile is null)
        {
            profile = new UserProfile
            {
                UserId = user.Id,
                DisplayName = user.DisplayName,
                ConsentAiMemory = false
            };
            dbContext.UserProfiles.Add(profile);
        }

        if (dto.DisplayName is not null)
            profile.DisplayName = user.DisplayName;
        if (dto.TargetBand.HasValue)
            profile.TargetBand = dto.TargetBand.Value;
        if (dto.CurrentLevel is not null)
            profile.CurrentLevel = string.IsNullOrWhiteSpace(dto.CurrentLevel) ? null : dto.CurrentLevel.Trim();
        if (dto.StudyFocus is not null)
            profile.StudyFocus = string.IsNullOrWhiteSpace(dto.StudyFocus) ? null : dto.StudyFocus.Trim();
        if (dto.DailyMinutes.HasValue)
            profile.DailyMinutes = dto.DailyMinutes.Value;
        if (dto.OnboardingCompleted.HasValue)
            profile.OnboardingCompleted = dto.OnboardingCompleted.Value;
        if (dto.ConsentAiMemory.HasValue)
            profile.ConsentAiMemory = dto.ConsentAiMemory.Value;
        profile.UpdatedAtUtc = DateTime.UtcNow;

        var update = await userManager.UpdateAsync(user);
        if (!update.Succeeded)
        {
            var msg = string.Join("; ", update.Errors.Select(e => e.Description));
            return AuthOperationResult.Failure(new ApiResultDto(false, msg, null!), StatusCodes.Status400BadRequest);
        }

        await dbContext.SaveChangesAsync(ct);

        var roles = await userManager.GetRolesAsync(user);
        var payload = new ApiResultDto(true, "Profile updated successfully", new
        {
            id = user.Id,
            user.Email,
            emailConfirmed = user.EmailConfirmed,
            displayName = profile.DisplayName,
            userName = user.UserName,
            targetBand = profile.TargetBand,
            currentLevel = profile.CurrentLevel,
            studyFocus = profile.StudyFocus,
            dailyMinutes = profile.DailyMinutes,
            onboardingCompleted = profile.OnboardingCompleted,
            consentAiMemory = profile.ConsentAiMemory,
            updatedAtUtc = profile.UpdatedAtUtc,
            roles
        });
        return AuthOperationResult.Success(payload);
    }

    public async Task<bool> GetAiMemoryConsentAsync(string userId, CancellationToken ct)
    {
        var profile = await dbContext.UserProfiles.AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserId == userId, ct);
        return profile?.ConsentAiMemory ?? false;
    }

    public async Task<IResult> GetAllUsersAsync(CancellationToken ct)
    {
        var users = await dbContext.Users
            .AsNoTracking()
            .Select(u => new { u.Id, u.Email, u.EmailConfirmed })
            .ToListAsync(ct);

        var rolePairs = await dbContext.UserRoles
            .AsNoTracking()
            .Join(dbContext.Roles.AsNoTracking(), ur => ur.RoleId, r => r.Id,
                (ur, r) => new { ur.UserId, RoleName = r.Name })
            .ToListAsync(ct);

        var rolesLookup = rolePairs
            .GroupBy(x => x.UserId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => x.RoleName ?? string.Empty)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray());

        var payload = users
            .Select(u =>
            {
                rolesLookup.TryGetValue(u.Id, out var roleNames);
                return new UserSummaryDto(u.Id, u.Email ?? string.Empty, u.EmailConfirmed, roleNames ?? Array.Empty<string>());
            })
            .ToList();

        return Results.Ok(new ApiResultDto(true, "Get users successfully", payload));
    }

    public async Task<AuthOperationResult> DeleteCurrentUserAsync(
        ClaimsPrincipal principal,
        RequestContext context,
        CancellationToken ct)
    {
        if (principal.Identity is null || !principal.Identity.IsAuthenticated)
            return AuthOperationResult.Unauthorized();

        var sub = principal.FindFirst(CustomClaims.Sub)?.Value
            ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(sub))
            return AuthOperationResult.Unauthorized();

        var user = await userManager.FindByIdAsync(sub);
        if (user is null)
            return AuthOperationResult.Failure(new ApiResultDto(false, "User not found", null!), StatusCodes.Status404NotFound);

        await sessionRepository.RevokeAllForUserAsync(user.Id, ct);
        await sessionStore.RemoveAllUserSessionsAsync(user.Id, ct);

        await RecordAuditAsync(user.Id, user.Id, "USER_ERASURE_REQUESTED",
            "User requested full account erasure (GDPR)",
            context.IpAddress, context.UserAgent, ct);

        if (Guid.TryParse(user.Id, out var userGuid))
        {
            await publish.Publish(new UserErasureRequestedEvent(Guid.NewGuid(), userGuid, DateTime.UtcNow), ct);
        }

        var profile = await dbContext.UserProfiles.FirstOrDefaultAsync(x => x.UserId == user.Id, ct);
        if (profile is not null)
        {
            dbContext.UserProfiles.Remove(profile);
        }

        var deleteResult = await userManager.DeleteAsync(user);
        if (!deleteResult.Succeeded)
        {
            var msg = string.Join("; ", deleteResult.Errors.Select(e => e.Description));
            return AuthOperationResult.Failure(new ApiResultDto(false, msg, null!), StatusCodes.Status400BadRequest);
        }

        await dbContext.SaveChangesAsync(ct);
        return AuthOperationResult.Success(new ApiResultDto(true, "Account erased successfully", null!)).WithClearCookie();
    }

    public async Task<IResult> GetUserRolesAsync(string userId, CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
            return Results.NotFound(new ApiResultDto(false, "User not found", null!));

        var roles = await userManager.GetRolesAsync(user);
        return Results.Ok(new ApiResultDto(true, "Get user roles successfully", new
        {
            userId = user.Id,
            email = user.Email,
            roles
        }));
    }

    public async Task<IResult> UpdateUserRolesAsync(
        string userId,
        UpdateUserRolesDto dto,
        ClaimsPrincipal actor,
        RequestContext context,
        CancellationToken ct)
    {
        if (dto?.Roles is null || dto.Roles.Count == 0)
            return Results.BadRequest(new ApiResultDto(false, "At least one role is required", null!));

        var allowed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [Roles.User] = Roles.User,
            [Roles.ContentReviewer] = Roles.ContentReviewer,
            [Roles.Admin] = Roles.Admin
        };

        var normalized = new List<string>();
        foreach (var rawRole in dto.Roles)
        {
            if (string.IsNullOrWhiteSpace(rawRole) || !allowed.TryGetValue(rawRole.Trim(), out var canonical))
            {
                return Results.BadRequest(new ApiResultDto(false, $"Unsupported role '{rawRole}'. Allowed: USER, CONTENT_REVIEWER, ADMIN", null!));
            }
            if (!normalized.Contains(canonical, StringComparer.Ordinal))
                normalized.Add(canonical);
        }

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
            return Results.NotFound(new ApiResultDto(false, "User not found", null!));

        foreach (var roleName in normalized)
        {
            if (!await roleManager.RoleExistsAsync(roleName))
                await roleManager.CreateAsync(new Role { Name = roleName });
        }

        var currentRoles = await userManager.GetRolesAsync(user);
        var toRemove = currentRoles.Except(normalized, StringComparer.OrdinalIgnoreCase).ToArray();
        var toAdd = normalized.Except(currentRoles, StringComparer.OrdinalIgnoreCase).ToArray();

        if (toRemove.Length > 0)
        {
            var remRes = await userManager.RemoveFromRolesAsync(user, toRemove);
            if (!remRes.Succeeded)
                return Results.BadRequest(new ApiResultDto(false, string.Join("; ", remRes.Errors.Select(e => e.Description)), null!));
        }

        if (toAdd.Length > 0)
        {
            var addRes = await userManager.AddToRolesAsync(user, toAdd);
            if (!addRes.Succeeded)
                return Results.BadRequest(new ApiResultDto(false, string.Join("; ", addRes.Errors.Select(e => e.Description)), null!));
        }

        var actorId = actor.FindFirst(CustomClaims.Sub)?.Value ?? actor.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        await RecordAuditAsync(actorId, user.Id, "USER_ROLES_UPDATED",
            $"Roles updated from [{string.Join(", ", currentRoles)}] to [{string.Join(", ", normalized)}]",
            context.IpAddress, context.UserAgent, ct);
        await dbContext.SaveChangesAsync(ct);

        var updatedRoles = await userManager.GetRolesAsync(user);
        return Results.Ok(new ApiResultDto(true, "User roles updated successfully", new
        {
            userId = user.Id,
            email = user.Email,
            roles = updatedRoles
        }));
    }

    public async Task<IResult> GetAuditLogsAsync(
        int page,
        int pageSize,
        string? action,
        string? userId,
        CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = dbContext.SecurityAuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(action))
        {
            var normalizedAction = action.Trim();
            query = query.Where(x => x.Action == normalizedAction);
        }
        if (!string.IsNullOrWhiteSpace(userId))
        {
            var uid = userId.Trim();
            query = query.Where(x => x.ActorUserId == uid || x.TargetUserId == uid);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new SecurityAuditLogDto(
                x.Id,
                x.ActorUserId,
                x.TargetUserId,
                x.Action,
                x.Detail,
                x.IpAddress,
                x.UserAgent,
                x.CreatedAtUtc))
            .ToListAsync(ct);

        return Results.Ok(new ApiResultDto(true, "Get security audit logs successfully", new
        {
            items,
            total,
            page,
            pageSize
        }));
    }

    private Task RecordAuditAsync(
        string? actorUserId,
        string? targetUserId,
        string action,
        string? detail,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct)
    {
        dbContext.SecurityAuditLogs.Add(new SecurityAuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actorUserId,
            TargetUserId = targetUserId,
            Action = action,
            Detail = detail,
            IpAddress = ipAddress,
            UserAgent = userAgent,
            CreatedAtUtc = DateTime.UtcNow
        });
        return Task.CompletedTask;
    }


    private async Task<SessionTicket> CreateOrUpdateSessionAsync(User user, RequestContext context,
        CancellationToken ct)
    {
        var deviceId = NormalizeDeviceId(context.DeviceId);
        var now = DateTime.UtcNow;
        var expiration = now.Add(SessionLifetime);
        var jti = GenerateIdentifier();
        var sid = GenerateIdentifier();

        var sessionEntity = new SessionEntity
        {
            UserId = user.Id,
            DeviceId = deviceId,
            Jti = jti,
            Exp = expiration,
            LastSeen = now,
            Ua = context.UserAgent,
            Ip = context.IpAddress,
            PrevJti = null,
            RevokedAt = null
        };

        await sessionRepository.UpsertAsync(sessionEntity, ct);
        await sessionRepository.SaveChangesAsync(ct);

        var sessionRecord =
            new SessionRecord(sid, user.Id, jti, expiration, deviceId, context.UserAgent, context.IpAddress);
        await sessionStore.StoreSessionAsync(sessionRecord, SessionLifetime, ct);
        await sessionStore.SetDeviceSessionAsync(sessionRecord, SessionLifetime, ct);
        await sessionStore.EnsureSessionLimitAsync(user.Id, MaxSessionsPerUser, ct);

        return new SessionTicket(sessionRecord.Sid, new DateTimeOffset(expiration, TimeSpan.Zero));
    }

    private static string NormalizeDeviceId(string? deviceId)
    {
        return string.IsNullOrWhiteSpace(deviceId) ? Guid.NewGuid().ToString("N") : deviceId!;
    }

    private static string GenerateIdentifier() => Guid.NewGuid().ToString("N");
}
