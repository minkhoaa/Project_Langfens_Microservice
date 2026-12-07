using System.Text.Json;
using attempt_service.Domain.Enums;
using attempt_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;

namespace attempt_service.Features.Analytics;

public interface IAdminTelemetryService
{
    Task<IResult> GetAdminTelemetry(Guid adminUserId, int limit, CancellationToken token);
}

public sealed class AdminTelemetryService(
    AttemptDbContext db,
    HttpClient httpClient,
    ILogger<AdminTelemetryService> logger,
    IConfiguration? configuration = null) : IAdminTelemetryService
{
    public async Task<IResult> GetAdminTelemetry(Guid adminUserId, int limit, CancellationToken token)
    {
        limit = Math.Clamp(limit, 1, 200);
        var since24h = DateTime.UtcNow.AddHours(-24);

        var attemptsByStatus = await db.Attempts
            .AsNoTracking()
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count, token);

        var attemptsLast24h = await db.Attempts
            .AsNoTracking()
            .CountAsync(a => a.CreatedAt >= since24h, token);

        var pendingPlacementCount = await db.Attempts
            .AsNoTracking()
            .CountAsync(a => a.Status == AttemptStatus.Submitted && a.PlacementResults.Any(), token);

        var activitiesLast24h = await db.LearnerActivities
            .AsNoTracking()
            .CountAsync(a => a.OccurredAtUtc >= since24h, token);

        var activitiesBySkill = await db.LearnerActivities
            .AsNoTracking()
            .GroupBy(a => a.Skill)
            .Select(g => new { Skill = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Skill, x => x.Count, token);

        var activeWeakDiagnosticCount = await db.LearnerDiagnosticProfiles
            .AsNoTracking()
            .CountAsync(p => p.IsWeak, token);

        JsonElement? aiUsage = null;
        string aiTelemetryStatus = "ok";
        string? aiTelemetryError = null;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/telemetry/usage?limit={limit}");
            var secret = FirstNonEmpty(
                configuration?["GATEWAY_INTERNAL_AUTH_SECRET"],
                configuration?["Gateway:InternalAuthSecret"],
                Environment.GetEnvironmentVariable("GATEWAY_INTERNAL_AUTH_SECRET"));
            if (!string.IsNullOrWhiteSpace(secret))
                request.Headers.TryAddWithoutValidation("X-Gateway-Internal-Secret", secret);

            var internalKey = FirstNonEmpty(
                configuration?["AI_INTERNAL_KEY"],
                configuration?["KB_ADMIN_KEY"],
                configuration?["PRONUNCIATION_INTERNAL_KEY"],
                Environment.GetEnvironmentVariable("AI_INTERNAL_KEY"),
                Environment.GetEnvironmentVariable("KB_ADMIN_KEY"),
                Environment.GetEnvironmentVariable("PRONUNCIATION_INTERNAL_KEY"));
            if (!string.IsNullOrWhiteSpace(internalKey))
                request.Headers.TryAddWithoutValidation("X-Internal-Key", internalKey);

            request.Headers.TryAddWithoutValidation("X-Authenticated-User-Id", adminUserId.ToString());
            request.Headers.TryAddWithoutValidation("X-Authenticated-User-Role", "ADMIN");

            using var resp = await httpClient.SendAsync(request, token);
            if (resp.IsSuccessStatusCode)
            {
                var raw = await resp.Content.ReadAsStringAsync(token);
                using var doc = JsonDocument.Parse(raw);
                aiUsage = doc.RootElement.Clone();
            }
            else
            {
                aiTelemetryStatus = "unavailable";
                aiTelemetryError = $"ai-service returned HTTP {(int)resp.StatusCode}";
                logger.LogWarning("ai-service /api/v1/telemetry/usage returned {StatusCode}", (int)resp.StatusCode);
            }
        }
        catch (Exception ex)
        {
            aiTelemetryStatus = "unavailable";
            aiTelemetryError = ex.Message;
            logger.LogWarning(ex, "Failed to fetch ai-service usage telemetry");
        }

        var payload = new
        {
            generatedAtUtc = DateTime.UtcNow,
            attemptStats = new
            {
                attemptsByStatus,
                attemptsLast24h,
                pendingPlacementCount,
                activitiesLast24h,
                activitiesBySkill,
                activeWeakDiagnosticCount
            },
            aiTelemetryStatus,
            aiTelemetryError,
            aiUsage
        };

        return Results.Ok(new ApiResultDto(true, "Admin telemetry fetched", payload));
    }

    private static string? FirstNonEmpty(params string?[] candidates) =>
        candidates.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();
}
