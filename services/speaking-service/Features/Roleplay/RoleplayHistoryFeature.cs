using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shared.Security.Claims;
using Shared.Security.Roles;
using speaking_service.Domains.Entities;
using speaking_service.Infrastructure.Persistence;

namespace speaking_service.Features.Roleplay;

public static class RoleplayHistoryFeature
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const string ScoreNote = "Roleplay coaching metrics only, not calibrated IELTS exam bands or acoustic phoneme scores.";

    public static void MapRoleplayHistory(this IEndpointRouteBuilder app)
    {
        var sessions = app.MapGroup("/api/speaking/roleplay/sessions")
            .RequireAuthorization(policy => policy.RequireAuthenticatedUser().RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin)
                .RequireAssertion(ctx => UserId(ctx.User) != Guid.Empty));
        sessions.MapPost("", Sync).AddEndpointFilter(RetryConflictingWrite);
        sessions.MapGet("", List);
        sessions.MapGet("/{id:guid}", Detail);
        sessions.MapPost("/{id:guid}/complete", Complete).AddEndpointFilter(RetryConflictingWrite);
        sessions.MapDelete("/{id:guid}", Delete).AddEndpointFilter(RetryConflictingWrite);
    }

    private static readonly string[] ValidModes = ["roleplay", "socratic", "ielts_mock"];

    private static Guid UserId(ClaimsPrincipal user) => Guid.TryParse(
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue(CustomClaims.Sub), out var id) ? id : Guid.Empty;

    private static async ValueTask<object?> RetryConflictingWrite(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return await next(context); }
            catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException ||
                ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                if (attempt == 3) return Results.Conflict("Session changed during the request. Try again.");
                context.HttpContext.RequestServices.GetRequiredService<SpeakingDbContext>().ChangeTracker.Clear();
            }
        }
    }

    private static IQueryable<RoleplaySession> Owned(SpeakingDbContext db, ClaimsPrincipal user)
    {
        var userId = UserId(user);
        return db.RoleplaySessions.Where(s => s.UserId == userId);
    }

    private static async Task<IResult> Sync(SyncInput input, ClaimsPrincipal user, SpeakingDbContext db,
        TimeProvider clock, IConfiguration cfg, CancellationToken ct)
    {
        var normalizedMode = string.IsNullOrWhiteSpace(input.Mode) ? "roleplay" : input.Mode.Trim().ToLowerInvariant();
        if (!ValidText(input.ExternalSessionId, 128) || !ValidText(input.ScenarioSlug, 128) ||
            !ValidText(input.ScenarioTitle, 256) || !ValidModes.Contains(normalizedMode) ||
            (input.Summary is not null && (input.Summary.Length > 4_000 || input.Summary.Contains('\0'))) ||
            input.Turns is null || input.Turns.Length > 1000 ||
            input.Turns.Any(t => t is null || !t.IsValid()) ||
            input.Turns.Select(t => t.TurnIndex).Distinct().Count() != input.Turns.Length)
            return Results.BadRequest("Invalid roleplay session or turns.");

        var userId = UserId(user);
        // Keep a pending browser sync from being saved under a different account after sign-in changes.
        if (input.ExpectedUserId is { } expected && expected != userId) return Results.Forbid();

        var now = clock.GetUtcNow();
        var row = await Owned(db, user).Include(s => s.Turns)
            .SingleOrDefaultAsync(s => s.ExternalSessionId == input.ExternalSessionId, ct);
        if (row is null)
        {
            row = new RoleplaySession { UserId = userId, ExternalSessionId = input.ExternalSessionId,
                StartedAt = input.Turns.MinBy(t => t.TurnIndex)?.CreatedAt?.ToUniversalTime() ?? now };
            db.RoleplaySessions.Add(row);
        }
        row.ScenarioSlug = input.ScenarioSlug;
        row.ScenarioTitle = input.ScenarioTitle;
        row.Mode = normalizedMode;
        if (input.Summary is not null)
            row.Summary = input.Summary;
        row.UpdatedAt = now;
        if (db.Entry(row).State != EntityState.Added)
            db.Entry(row).Property(s => s.UpdatedAt).IsModified = true;

        var indexed = row.Turns.ToDictionary(t => t.TurnIndex);
        var provenanceSecret = cfg["Roleplay:ProvenanceSecret"]
            ?? cfg["ROLEPLAY_PROVENANCE_SECRET"]
            ?? Environment.GetEnvironmentVariable("ROLEPLAY_PROVENANCE_SECRET");
        var verifiedScoredTurns = 0;
        var totalScoredTurns = 0;
        foreach (var item in input.Turns)
        {
            if (!indexed.TryGetValue(item.TurnIndex, out var turn))
            {
                turn = new RoleplayTurn { TurnIndex = item.TurnIndex, CreatedAt = now };
                row.Turns.Add(turn);
            }
            turn.Speaker = item.Speaker;
            turn.Text = item.Text;
            turn.CreatedAt = item.CreatedAt?.ToUniversalTime() ?? turn.CreatedAt;
            var isUser = item.Speaker == "user";
            turn.FeedbackJson = isUser && item.Feedback is not null ? JsonSerializer.Serialize(item.Feedback, Json) : null;
            turn.ContentScore = isUser ? item.ContentScore : null;
            turn.GrammarScore = isUser ? item.GrammarScore : null;
            turn.LexicalScore = isUser ? item.LexicalScore : null;
            turn.FluencyScore = isUser ? item.FluencyScore : null;
            turn.OffTopic = isUser ? item.OffTopic : null;

            if (isUser && (item.ContentScore.HasValue || item.GrammarScore.HasValue || item.LexicalScore.HasValue || item.FluencyScore.HasValue))
            {
                totalScoredTurns++;
                if (VerifyTurnProvenance(provenanceSecret, userId, input.ExternalSessionId, item))
                    verifiedScoredTurns++;
            }
        }

        var provenanceStatus = totalScoredTurns == 0
            ? "no_scored_turns"
            : (!string.IsNullOrWhiteSpace(provenanceSecret) && verifiedScoredTurns == totalScoredTurns
                ? "ai_attested"
                : "client_submitted_unverified");

        var userTurns = row.Turns.Where(t => t.Speaker == "user").ToArray();
        row.TurnCount = userTurns.Length;
        row.AvgContentScore = userTurns.Average(t => t.ContentScore);
        row.AvgGrammarScore = userTurns.Average(t => t.GrammarScore);
        row.AvgLexicalScore = userTurns.Average(t => t.LexicalScore);
        row.AvgFluencyScore = userTurns.Average(t => t.FluencyScore);
        row.SummaryJson = JsonSerializer.Serialize(Report(row, provenanceStatus, verifiedScoredTurns, totalScoredTurns), Json);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { row.Id, ProvenanceStatus = provenanceStatus, MetricKind = "coaching_metrics_only" });
    }

    private static async Task<IResult> List(int? limit, ClaimsPrincipal user, SpeakingDbContext db, CancellationToken ct) =>
        Results.Ok(await Owned(db, user).OrderByDescending(s => s.UpdatedAt).ThenBy(s => s.Id)
            .Take(Math.Clamp(limit ?? 20, 1, 50))
            .Select(s => new { s.Id, s.ExternalSessionId, s.ScenarioSlug, s.ScenarioTitle, s.Mode, s.StartedAt, s.UpdatedAt,
                s.CompletedAt, s.TurnCount, s.AvgContentScore, s.AvgGrammarScore, s.AvgLexicalScore, s.AvgFluencyScore, s.Summary })
            .ToListAsync(ct));

    private static async Task<IResult> Detail(Guid id, ClaimsPrincipal user, SpeakingDbContext db, CancellationToken ct)
    {
        var row = await Owned(db, user).AsNoTracking().Include(s => s.Turns).SingleOrDefaultAsync(s => s.Id == id, ct);
        return row is null ? Results.NotFound() : Details(row);
    }

    private static async Task<IResult> Complete(Guid id, ClaimsPrincipal user, SpeakingDbContext db, TimeProvider clock,
        CancellationToken ct)
    {
        var row = await Owned(db, user).Include(s => s.Turns).SingleOrDefaultAsync(s => s.Id == id, ct);
        if (row is null) return Results.NotFound();
        if (row.CompletedAt is null)
        {
            row.UpdatedAt = clock.GetUtcNow();
            row.CompletedAt = row.UpdatedAt;
            row.SummaryJson = JsonSerializer.Serialize(Report(row), Json);
            await db.SaveChangesAsync(ct);
        }
        return Details(row);
    }

    private static async Task<IResult> Delete(Guid id, ClaimsPrincipal user, [FromServices] SpeakingDbContext db,
        [FromServices] IAiMemoryClient aiMemory, CancellationToken ct)
    {
        var row = await Owned(db, user).Include(s => s.Turns).SingleOrDefaultAsync(s => s.Id == id, ct);
        if (row is null) return Results.NotFound();

        var userId = UserId(user);
        // Cascade-delete Qdrant speaking_memory vectors BEFORE committing PostgreSQL delete
        // so we never leave orphaned vectors if ai-service fails.
        var memoryDeleted = await aiMemory.DeleteSessionMemoryAsync(userId, row.ExternalSessionId, ct);
        if (!memoryDeleted)
            return Results.Problem(
                "Speaking memory cleanup failed; session was not deleted.",
                statusCode: StatusCodes.Status503ServiceUnavailable);

        db.RoleplaySessions.Remove(row);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static IResult Details(RoleplaySession s) => Results.Ok(new
    {
        s.Id, s.ExternalSessionId, s.ScenarioSlug, s.ScenarioTitle, s.Mode, s.Summary, s.StartedAt, s.UpdatedAt, s.CompletedAt, s.TurnCount,
        s.AvgContentScore, s.AvgGrammarScore, s.AvgLexicalScore, s.AvgFluencyScore,
        Turns = s.Turns.OrderBy(t => t.TurnIndex).Select(t => new
        {
            t.TurnIndex, t.Speaker, t.Text, t.CreatedAt, Feedback = ReadFeedback(t),
            t.ContentScore, t.GrammarScore, t.LexicalScore, t.FluencyScore, t.OffTopic
        }),
        Report = Report(s)
    });

    private static object Report(
        RoleplaySession s,
        string? provenanceStatus = null,
        int? verifiedScoredTurns = null,
        int? totalScoredTurns = null)
    {
        var resolvedProvenance = provenanceStatus ?? ReadStoredProvenance(s.SummaryJson);
        return new
        {
            Status = s.CompletedAt is null ? "active" : "completed",
            s.AvgContentScore, s.AvgGrammarScore, s.AvgLexicalScore, s.AvgFluencyScore,
            UserTurnCount = s.TurnCount,
            AgentTurnCount = s.Turns.Count(t => t.Speaker == "agent"),
            OffTopicCount = s.Turns.Count(t => t.Speaker == "user" && t.OffTopic == true),
            FocusAreas = s.Turns.Where(t => t.Speaker == "user").Select(ReadFeedback).OfType<Feedback>().SelectMany(f => f.Notes())
                .Where(n => !string.IsNullOrWhiteSpace(n.Note)).GroupBy(n => (n.Criterion, Note: n.Note!.Trim()))
                .Select(g => new { g.Key.Criterion, g.Key.Note, Count = g.Count() })
                .OrderByDescending(g => g.Count).ThenBy(g => g.Criterion).ThenBy(g => g.Note).Take(5).ToArray(),
            MetricKind = "coaching_metrics_only",
            CountsTowardOfficialIeltsBand = false,
            AwardsXp = false,
            ProvenanceStatus = resolvedProvenance,
            VerifiedScoredTurns = verifiedScoredTurns,
            TotalScoredTurns = totalScoredTurns,
            ScoreNote
        };
    }

    private static string ReadStoredProvenance(string? summaryJson)
    {
        if (string.IsNullOrWhiteSpace(summaryJson)) return "client_submitted_unverified";
        try
        {
            using var doc = JsonDocument.Parse(summaryJson);
            if (doc.RootElement.TryGetProperty("provenanceStatus", out var prop) && prop.ValueKind == JsonValueKind.String)
                return prop.GetString() ?? "client_submitted_unverified";
        }
        catch (JsonException) { }
        return "client_submitted_unverified";
    }

    public static bool VerifyTurnProvenance(string? secret, Guid userId, string externalSessionId, TurnInput item)
    {
        if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(item.ScoreProvenanceSig))
            return false;
        static string Fmt(double? v) => v.HasValue ? v.Value.ToString("F4", CultureInfo.InvariantCulture) : "";
        var canonical = $"{userId}|{externalSessionId}|{item.TurnIndex}|{Fmt(item.ContentScore)}|{Fmt(item.GrammarScore)}|{Fmt(item.LexicalScore)}|{Fmt(item.FluencyScore)}|{(item.OffTopic.HasValue ? (item.OffTopic.Value ? "1" : "0") : "")}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret.Trim()));
        var expectedHex = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
        var actualBytes = Encoding.UTF8.GetBytes(item.ScoreProvenanceSig.Trim().ToLowerInvariant());
        var expectedBytes = Encoding.UTF8.GetBytes(expectedHex);
        return actualBytes.Length == expectedBytes.Length && CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }

    private static Feedback? ReadFeedback(RoleplayTurn t) => t.FeedbackJson is { } json
        ? JsonSerializer.Deserialize<Feedback>(json, Json) : null;

    private static bool ValidText(string? value, int max) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= max && !value.Contains('\0');
    private static bool ValidScore(double? value) => value is null or (>= 0 and <= 1);

    private sealed record SyncInput(string ExternalSessionId, string ScenarioSlug, string ScenarioTitle,
        TurnInput[] Turns, Guid? ExpectedUserId, string? Mode = null, string? Summary = null);
    public sealed record TurnInput(int TurnIndex, string Speaker, string Text, DateTimeOffset? CreatedAt,
        Feedback? Feedback, double? ContentScore, double? GrammarScore, double? LexicalScore, double? FluencyScore, bool? OffTopic,
        string? ScoreProvenanceSig = null)
    {
        public bool IsValid() => TurnIndex is >= 1 and <= 1000 && Speaker is "user" or "agent" && ValidText(Text, 32_000) &&
            ValidScore(ContentScore) && ValidScore(GrammarScore) && ValidScore(LexicalScore) && ValidScore(FluencyScore) &&
            (Feedback is null || Feedback.Notes().All(n => n.Note is null || (n.Note.Length <= 4_000 && !n.Note.Contains('\0'))));
    }

    public sealed record Feedback(string? Content, string? Grammar, string? Lexical, string? Fluency)
    {
        public (string Criterion, string? Note)[] Notes() =>
            [("Content", Content), ("Grammar", Grammar), ("Lexical", Lexical), ("Fluency", Fluency)];
    }
}
