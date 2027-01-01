using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using auth_service.Application.Auth;
using auth_service.Application.Common;
using Microsoft.AspNetCore.Mvc;
using Shared.Security.Roles;

namespace auth_service.Features.Auth;

public static class MeEndpoint
{
    public static RouteHandlerBuilder MapMeEndpoint(this RouteGroupBuilder group)
    {
        group.MapGet("/internal/users/{userId}/memory-consent", GetInternalMemoryConsentAsync)
            .AllowAnonymous()
            .ExcludeFromDescription();

        group.MapPut("/me", UpdateMeAsync)
            .RequireAuthorization(policy => policy.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin))
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapPatch("/me", UpdateMeAsync)
            .RequireAuthorization(policy => policy.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin))
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapPut("/profile", UpdateMeAsync)
            .RequireAuthorization(policy => policy.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin))
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapPatch("/profile", UpdateMeAsync)
            .RequireAuthorization(policy => policy.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin))
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapDelete("/me", DeleteMeAsync)
            .RequireAuthorization(policy => policy.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin))
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);

        return group.MapGet("/me", MeAsync)
            .RequireAuthorization(policy => policy.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin))
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);
    }

    private static async Task<IResult> MeAsync(ClaimsPrincipal principal,
        [FromServices] IAuthService authService)
    {
        var result = await authService.GetCurrentUserAsync(principal);
        return result.ToHttpResult();
    }

    private static async Task<IResult> UpdateMeAsync(
        ClaimsPrincipal principal,
        [FromBody] UpdateProfileDto dto,
        [FromServices] IAuthService authService,
        CancellationToken ct)
    {
        var result = await authService.UpdateCurrentUserAsync(principal, dto, ct);
        return result.ToHttpResult();
    }

    private static async Task<IResult> DeleteMeAsync(
        HttpContext httpContext,
        ClaimsPrincipal principal,
        [FromServices] IAuthService authService,
        [FromServices] ICookieService cookieService,
        CancellationToken ct)
    {
        var requestContext = RequestContext.FromHttpContext(httpContext);
        var result = await authService.DeleteCurrentUserAsync(principal, requestContext, ct);
        if (result.ShouldClearSessionCookie)
        {
            var options = cookieService.CreateRemovalCookie();
            httpContext.Response.Cookies.Append("sid", string.Empty, options);
        }

        return result.ToHttpResult();
    }

    private static async Task<IResult> GetInternalMemoryConsentAsync(
        string userId,
        HttpContext ctx,
        [FromServices] IConfiguration cfg,
        [FromServices] IAuthService authService,
        CancellationToken ct)
    {
        if (!IsInternalAuthorized(ctx, cfg))
            return Results.Unauthorized();

        var trimmed = (userId ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > 128)
            return Results.BadRequest(new { error = "Invalid userId." });

        var consent = await authService.GetAiMemoryConsentAsync(trimmed, ct);
        return Results.Ok(new { userId = trimmed, consentAiMemory = consent });
    }

    private static bool IsInternalAuthorized(HttpContext ctx, IConfiguration cfg)
    {
        var expectedKey = cfg["InternalAuth:ServiceBridgeKey"]
            ?? cfg["INTERNAL_SERVICE_BRIDGE_KEY"]
            ?? Environment.GetEnvironmentVariable("INTERNAL_SERVICE_BRIDGE_KEY");
        var suppliedKey = ctx.Request.Headers["X-Service-Bridge-Key"].FirstOrDefault();
        return !string.IsNullOrEmpty(expectedKey)
            && !string.IsNullOrEmpty(suppliedKey)
            && CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expectedKey),
                Encoding.UTF8.GetBytes(suppliedKey));
    }
}
