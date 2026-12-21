using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shared.Security.Claims;
using Shared.Security.Roles;
using speaking_service.Domains.Entities;
using speaking_service.Infrastructure.Persistence;

namespace speaking_service.Features.Roleplay;

public static class LearnerMemoryFeature
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] ValidStatuses = ["OBSERVED", "RECURRING", "RESOLVED_SKILL"];
    private static readonly string[] ValidFactTypes = ["weakness", "preference", "goal", "error_pattern"];

    public static void MapLearnerMemory(this IEndpointRouteBuilder app)
    {
        var userGroup = app.MapGroup("/api/speaking/memory/facts")
            .RequireAuthorization(policy => policy.RequireAuthenticatedUser().RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin)
                .RequireAssertion(ctx => UserId(ctx.User) != Guid.Empty));
        userGroup.MapGet("", (string? skill, string? status, ClaimsPrincipal user, [FromServices] SpeakingDbContext db, CancellationToken ct) =>
            ListForUser(UserId(user), skill, status, db, ct));
        userGroup.MapPost("", (FactUpsertInput input, ClaimsPrincipal user, [FromServices] SpeakingDbContext db, [FromServices] TimeProvider clock, CancellationToken ct) =>
            RecordObservation(UserId(user), input, db, clock, ct));
        userGroup.MapPatch("/{id:guid}", (Guid id, FactPatchInput input, ClaimsPrincipal user, [FromServices] SpeakingDbContext db, [FromServices] TimeProvider clock, CancellationToken ct) =>
            PatchForUser(UserId(user), id, input, db, clock, ct));
        userGroup.MapDelete("/{id:guid}", (Guid id, ClaimsPrincipal user, [FromServices] SpeakingDbContext db, CancellationToken ct) =>
            DeleteOneForUser(UserId(user), id, db, ct));
        userGroup.MapDelete("", (ClaimsPrincipal user, [FromServices] SpeakingDbContext db, [FromServices] IAiMemoryClient aiMemory, CancellationToken ct) =>
            DeleteAllForUser(UserId(user), db, aiMemory, skipQdrant: false, ct));

        // Internal service-to-service bridge for ai-service assistant L3 epistemic memory
        var internalGroup = app.MapGroup("/internal/speaking/memory/facts");
        internalGroup.MapGet("/{userId:guid}", async (Guid userId, string? skill, string? status, HttpContext ctx,
            [FromServices] IConfiguration cfg, [FromServices] SpeakingDbContext db, CancellationToken ct) =>
        {
            if (!IsInternalAuthorized(ctx, cfg)) return Results.Unauthorized();
            return await ListForUser(userId, skill, status, db, ct);
        });
        internalGroup.MapPost("/{userId:guid}", async (Guid userId, FactUpsertInput input, HttpContext ctx,
            [FromServices] IConfiguration cfg, [FromServices] SpeakingDbContext db, [FromServices] TimeProvider clock, CancellationToken ct) =>
        {
            if (!IsInternalAuthorized(ctx, cfg)) return Results.Unauthorized();
            return await RecordObservation(userId, input, db, clock, ct);
        });
        internalGroup.MapPatch("/{userId:guid}/{id:guid}", async (Guid userId, Guid id, FactPatchInput input, HttpContext ctx,
            [FromServices] IConfiguration cfg, [FromServices] SpeakingDbContext db, [FromServices] TimeProvider clock, CancellationToken ct) =>
        {
            if (!IsInternalAuthorized(ctx, cfg)) return Results.Unauthorized();
            return await PatchForUser(userId, id, input, db, clock, ct);
        });
        internalGroup.MapDelete("/{userId:guid}/{id:guid}", async (Guid userId, Guid id, HttpContext ctx,
            [FromServices] IConfiguration cfg, [FromServices] SpeakingDbContext db, CancellationToken ct) =>
        {
            if (!IsInternalAuthorized(ctx, cfg)) return Results.Unauthorized();
            return await DeleteOneForUser(userId, id, db, ct);
        });
        internalGroup.MapDelete("/{userId:guid}", async (Guid userId, [FromQuery(Name = "skip_qdrant")] bool? skipQdrant, HttpContext ctx,
            [FromServices] IConfiguration cfg, [FromServices] SpeakingDbContext db, [FromServices] IAiMemoryClient aiMemory, CancellationToken ct) =>
        {
            if (!IsInternalAuthorized(ctx, cfg)) return Results.Unauthorized();
            return await DeleteAllForUser(userId, db, aiMemory, skipQdrant: skipQdrant == true, ct);
        });
    }

    private static Guid UserId(ClaimsPrincipal user) => Guid.TryParse(
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue(CustomClaims.Sub), out var id) ? id : Guid.Empty;

    private static bool IsInternalAuthorized(HttpContext ctx, IConfiguration cfg)
    {
        var expectedSecret = cfg["Gateway:InternalAuthSecret"]
            ?? cfg["GATEWAY_INTERNAL_AUTH_SECRET"]
            ?? Environment.GetEnvironmentVariable("GATEWAY_INTERNAL_AUTH_SECRET");
        var suppliedSecret = ctx.Request.Headers["X-Gateway-Internal-Secret"].FirstOrDefault();
        if (!string.IsNullOrEmpty(expectedSecret) && !string.IsNullOrEmpty(suppliedSecret) &&
            CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expectedSecret), Encoding.UTF8.GetBytes(suppliedSecret)))
            return true;

        var expectedPronKey = cfg["Pronunciation:ApiKey"] ?? Environment.GetEnvironmentVariable("PRONUNCIATION_INTERNAL_KEY");
        var suppliedInternalKey = ctx.Request.Headers["X-Internal-Key"].FirstOrDefault()
            ?? ctx.Request.Headers["X-Pronunciation-Key"].FirstOrDefault();
        return !string.IsNullOrEmpty(expectedPronKey) && !string.IsNullOrEmpty(suppliedInternalKey) &&
            CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expectedPronKey), Encoding.UTF8.GetBytes(suppliedInternalKey));
    }

    private static async Task<IResult> ListForUser(Guid userId, string? skill, string? status, SpeakingDbContext db, CancellationToken ct)
    {
        var query = db.LearnerMemoryFacts.AsNoTracking().Where(f => f.UserId == userId);
        if (!string.IsNullOrWhiteSpace(skill))
        {
            var s = skill.Trim().ToLowerInvariant();
            query = query.Where(f => f.Skill == s);
        }
        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.Trim().ToUpperInvariant();
            query = query.Where(f => f.Status == st);
        }
        var facts = await query.OrderByDescending(f => f.LastSeenAt).Take(100).ToListAsync(ct);
        return Results.Ok(new { facts = facts.Select(ToDto), total = facts.Count });
    }

    private static async Task<IResult> RecordObservation(Guid userId, FactUpsertInput input, SpeakingDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var canonicalKey = (input.CanonicalKey ?? "").Trim().ToLowerInvariant();
        var topic = (input.Topic ?? "").Trim();
        var summary = (input.Summary ?? "").Trim();
        var skill = string.IsNullOrWhiteSpace(input.Skill) ? "speaking" : input.Skill.Trim().ToLowerInvariant();
        var factType = string.IsNullOrWhiteSpace(input.FactType) ? "weakness" : input.FactType.Trim().ToLowerInvariant();

        if (canonicalKey.Length is < 1 or > 160 || topic.Length is < 1 or > 128 ||
            summary.Length is < 1 or > 1000 || !ValidFactTypes.Contains(factType))
            return Results.BadRequest("Invalid learner memory fact payload.");

        var now = clock.GetUtcNow();
        var existing = await db.LearnerMemoryFacts
            .SingleOrDefaultAsync(f => f.UserId == userId && f.CanonicalKey == canonicalKey, ct);

        if (existing is null)
        {
            var sessions = string.IsNullOrWhiteSpace(input.SessionId) ? Array.Empty<string>() : [input.SessionId.Trim()];
            var initialStatus = input.PromoteImmediately == true ? "RECURRING" : "OBSERVED";
            var fact = new LearnerMemoryFact
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Skill = skill,
                Topic = topic,
                FactType = factType,
                CanonicalKey = canonicalKey,
                Summary = summary,
                Status = initialStatus,
                ObservationCount = 1,
                SourceSessionIdsJson = JsonSerializer.Serialize(sessions, Json),
                LastSeenAt = now,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.LearnerMemoryFacts.Add(fact);
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(fact));
        }

        var sessionIds = ParseSessionIds(existing.SourceSessionIdsJson);
        var incomingSession = input.SessionId?.Trim();
        var isNewObservation = string.IsNullOrWhiteSpace(incomingSession) || !sessionIds.Contains(incomingSession, StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(incomingSession) && isNewObservation)
            sessionIds.Add(incomingSession);

        if (isNewObservation)
            existing.ObservationCount += 1;

        existing.Summary = summary;
        existing.Topic = topic;
        existing.LastSeenAt = now;
        existing.UpdatedAt = now;
        existing.SourceSessionIdsJson = JsonSerializer.Serialize(sessionIds.TakeLast(20), Json);

        // Epistemic promotion rule: >= 2 independent observations promote OBSERVED -> RECURRING
        if (existing.Status == "OBSERVED" && existing.ObservationCount >= 2)
            existing.Status = "RECURRING";

        await db.SaveChangesAsync(ct);
        return Results.Ok(ToDto(existing));
    }

    private static async Task<IResult> PatchForUser(Guid userId, Guid id, FactPatchInput input, SpeakingDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var fact = await db.LearnerMemoryFacts.SingleOrDefaultAsync(f => f.Id == id && f.UserId == userId, ct);
        if (fact is null) return Results.NotFound();

        if (input.Status is not null)
        {
            var status = input.Status.Trim().ToUpperInvariant();
            if (!ValidStatuses.Contains(status))
                return Results.BadRequest("Status must be OBSERVED, RECURRING, or RESOLVED_SKILL.");
            fact.Status = status;
        }
        if (input.Summary is not null)
        {
            var summary = input.Summary.Trim();
            if (summary.Length is < 1 or > 1000)
                return Results.BadRequest("Summary must be 1..1000 characters.");
            fact.Summary = summary;
        }
        fact.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToDto(fact));
    }

    private static async Task<IResult> DeleteOneForUser(Guid userId, Guid id, SpeakingDbContext db, CancellationToken ct)
    {
        var fact = await db.LearnerMemoryFacts.SingleOrDefaultAsync(f => f.Id == id && f.UserId == userId, ct);
        if (fact is null) return Results.NotFound();
        db.LearnerMemoryFacts.Remove(fact);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> DeleteAllForUser(Guid userId, SpeakingDbContext db, IAiMemoryClient aiMemory, bool skipQdrant, CancellationToken ct)
    {
        if (!skipQdrant)
        {
            var ok = await aiMemory.DeleteAllUserMemoryAsync(userId, ct);
            if (!ok)
                return Results.Problem("Speaking memory wipe failed; facts were not deleted.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var facts = await db.LearnerMemoryFacts.Where(f => f.UserId == userId).ToListAsync(ct);
        if (facts.Count > 0)
        {
            db.LearnerMemoryFacts.RemoveRange(facts);
            await db.SaveChangesAsync(ct);
        }
        return Results.NoContent();
    }

    private static object ToDto(LearnerMemoryFact f) => new
    {
        id = f.Id,
        user_id = f.UserId,
        skill = f.Skill,
        topic = f.Topic,
        fact_type = f.FactType,
        canonical_key = f.CanonicalKey,
        summary = f.Summary,
        status = f.Status,
        observation_count = f.ObservationCount,
        source_session_ids = ParseSessionIds(f.SourceSessionIdsJson),
        last_seen_at = f.LastSeenAt,
        created_at = f.CreatedAt,
        updated_at = f.UpdatedAt,
    };

    private static List<string> ParseSessionIds(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<string>>(json, Json) ?? []; }
        catch { return []; }
    }

    public sealed record FactUpsertInput(
        string Skill,
        string Topic,
        string FactType,
        string CanonicalKey,
        string Summary,
        string? SessionId = null,
        bool? PromoteImmediately = null);

    public sealed record FactPatchInput(string? Status = null, string? Summary = null);
}
