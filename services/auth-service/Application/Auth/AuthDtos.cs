using System.Text.Json.Serialization;

namespace auth_service.Application.Auth;

public record RegisterDto(
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("password")]
    string Password);

public record LoginDto(
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("password")]
    string Password);

public record GoogleLoginRequest(
    [property: JsonPropertyName("idToken")]
    string? IdToken);

public record VerifyOtpDto(string Email, string Otp);  

public record UserSummaryDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("emailConfirmed")] bool EmailConfirmed,
    [property: JsonPropertyName("roles")] IReadOnlyCollection<string> Roles);

public record UpdateUserRolesDto(
    [property: JsonPropertyName("roles")] IReadOnlyCollection<string> Roles);

public record UpdateProfileDto(
    [property: JsonPropertyName("displayName")] string? DisplayName = null,
    [property: JsonPropertyName("username")] string? Username = null,
    [property: JsonPropertyName("targetBand")] double? TargetBand = null,
    [property: JsonPropertyName("currentLevel")] string? CurrentLevel = null,
    [property: JsonPropertyName("studyFocus")] string? StudyFocus = null,
    [property: JsonPropertyName("dailyMinutes")] int? DailyMinutes = null,
    [property: JsonPropertyName("onboardingCompleted")] bool? OnboardingCompleted = null,
    [property: JsonPropertyName("consentAiMemory")] bool? ConsentAiMemory = null);

public record SecurityAuditLogDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("actorUserId")] string? ActorUserId,
    [property: JsonPropertyName("targetUserId")] string? TargetUserId,
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("detail")] string? Detail,
    [property: JsonPropertyName("ipAddress")] string? IpAddress,
    [property: JsonPropertyName("userAgent")] string? UserAgent,
    [property: JsonPropertyName("createdAtUtc")] DateTime CreatedAtUtc);
