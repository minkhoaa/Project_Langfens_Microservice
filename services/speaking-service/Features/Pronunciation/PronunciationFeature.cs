using MassTransit;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shared.Security.Roles;
using speaking_service.Domains.Entities;
using speaking_service.Features.Services.Helper;
using speaking_service.Features.Storage;
using speaking_service.Infrastructure.Persistence;
using System.Text.Json;

namespace speaking_service.Features.Pronunciation;

public sealed record PronunciationRequested(Guid AnalysisId);

public sealed class PronunciationService(SpeakingDbContext db, IPronunciationAudioStore audioStore,
    IPronunciationWorkerClient worker, IPublishEndpoint bus, TimeProvider clock, ILogger<PronunciationService> logger,
    ISpeakingObjectStorage? objectStorage = null)
{
    private static readonly string[] ValidAccents = ["us", "uk", "au"];

    public Task<IResult> SubmitAsync(Guid userId, Guid requestId, IFormFile audio, string mode, string? reference, CancellationToken ct) =>
        SubmitAsync(userId, requestId, audio, mode, reference, "us", ct);

    public async Task<IResult> SubmitAsync(Guid userId, Guid requestId, IFormFile audio, string mode, string? reference,
        string? accent, CancellationToken ct)
    {
        if (userId == Guid.Empty) return Results.Unauthorized();
        reference = (reference ?? "").Trim();
        var normAccent = string.IsNullOrWhiteSpace(accent) ? "us" : accent.Trim().ToLowerInvariant();
        if (!ValidAccents.Contains(normAccent))
            return Results.Problem("Choose an accent from us, uk, or au.", statusCode: 422);
        if (requestId == Guid.Empty || mode is not ("read_aloud" or "free_speech") || reference.Length > 6000 ||
            reference.Any(c => char.IsLetter(c) && c > 127) ||
            (mode == "read_aloud" && string.IsNullOrWhiteSpace(reference)) || (mode == "free_speech" && reference.Length != 0))
            return Results.Problem("Choose a mode and supply the full English reading text only for read-aloud.", statusCode: 422);
        if (mode == "read_aloud" && System.Text.RegularExpressions.Regex.Matches(reference, @"[A-Za-z0-9]+(?:['’][A-Za-z0-9]+)*").Count > 600)
            return Results.Problem("Use reading text with at most 600 words.", statusCode: 422);
        if (!worker.IsConfigured) return Results.Problem("Pronunciation analysis is not configured.", statusCode: 503);
        var now = clock.GetUtcNow();
        if (await db.PronunciationAnalyses.CountAsync(a => a.UserId == userId && a.ExpiresAt > now && a.RequestId != requestId, ct) >= 20 ||
            await db.PronunciationAnalyses.CountAsync(a => a.UserId == userId && a.RequestId != requestId && a.Deadline > now &&
                (a.Status == "queued" || a.Status == "processing"), ct) >= 3)
            return Results.Problem("Wait for your pending analyses or delete an older recording before uploading more.", statusCode: 429);
        var row = new PronunciationAnalysis { UserId = userId, RequestId = requestId, Mode = mode, Accent = normAccent, Reference = reference,
            CreatedAt = clock.GetUtcNow(), Deadline = clock.GetUtcNow().AddMinutes(10), ExpiresAt = clock.GetUtcNow().AddHours(24) };
        StoredPronunciationAudio stored;
        try { stored = await audioStore.SaveAsync(row.Id, audio, ct); }
        catch (InvalidDataException exc)
        {
            logger.LogWarning(exc, "Invalid pronunciation audio upload for user {UserId}", userId);
            return Results.Problem(exc.Message, statusCode: 422);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { return Results.Problem("Audio decoding exceeded its time limit.", statusCode: 422); }
        row.OriginalSha256 = stored.OriginalSha256;
        row.AudioSha256 = stored.AudioSha256;
        row.StorageObjectKey = stored.StorageObjectKey;
        if (stored.AudioQuality is not null)
            row.AudioQualityJson = JsonSerializer.Serialize(stored.AudioQuality);
        var retained = false;
        try
        {
            var existing = await db.PronunciationAnalyses.AsNoTracking().SingleOrDefaultAsync(
                a => a.UserId == userId && a.RequestId == requestId, ct);
            if (existing is not null) return Duplicate(existing, row);
            // C01: On relational PostgreSQL (MassTransit EF Core Bus Outbox), stage PronunciationAnalysis
            // and PronunciationRequested in the same EF Core transaction so a committed "queued" row can
            // never exist without its OutboxMessage. On non-relational InMemory test doubles without
            // Bus Outbox, persist row before immediate in-memory dispatch so consumers see the row.
            db.PronunciationAnalyses.Add(row);
            if (db.Database.IsRelational())
            {
                try
                {
                    await bus.Publish(new PronunciationRequested(row.Id), ct);
                }
                catch (Exception exc) when (!ct.IsCancellationRequested)
                {
                    logger.LogWarning("Pronunciation dispatch failed ({ErrorType})", exc.GetType().Name);
                    row.Status = "failed";
                    row.Error = "The analysis could not be queued. Submit a new recording to retry.";
                    row.Version = Guid.NewGuid();
                }

                try
                {
                    await db.SaveChangesAsync(ct);
                }
                catch (DbUpdateException)
                {
                    db.ChangeTracker.Clear();
                    existing = await db.PronunciationAnalyses.AsNoTracking().SingleOrDefaultAsync(
                        a => a.UserId == userId && a.RequestId == requestId, ct);
                    if (existing is null) throw;
                    return Duplicate(existing, row);
                }
                retained = true;
            }
            else
            {
                try { await db.SaveChangesAsync(ct); }
                catch (DbUpdateException)
                {
                    db.Entry(row).State = EntityState.Detached;
                    existing = await db.PronunciationAnalyses.AsNoTracking().SingleOrDefaultAsync(
                        a => a.UserId == userId && a.RequestId == requestId, ct);
                    if (existing is null) throw;
                    return Duplicate(existing, row);
                }
                retained = true;
                try { await bus.Publish(new PronunciationRequested(row.Id), ct); await db.SaveChangesAsync(ct); }
                catch (Exception exc) when (!ct.IsCancellationRequested)
                {
                    logger.LogWarning("Pronunciation dispatch failed ({ErrorType})", exc.GetType().Name);
                    row.Status = "failed";
                    row.Error = "The analysis could not be queued. Submit a new recording to retry.";
                    row.Version = Guid.NewGuid();
                    await db.SaveChangesAsync(ct);
                }
            }
            return Results.Accepted($"/api/speaking/pronunciation/{row.Id}", new { data = View(row) });
        }
        finally
        {
            if (!retained)
            {
                audioStore.Delete(row.Id);
                if (!string.IsNullOrWhiteSpace(row.StorageObjectKey) && objectStorage is not null)
                {
                    try { await objectStorage.DeleteAsync(row.StorageObjectKey, CancellationToken.None); }
                    catch (Exception ex) { logger.LogDebug(ex, "Failed to cleanup unretained pronunciation object {Key}", row.StorageObjectKey); }
                }
            }
        }
    }

    private static IResult Duplicate(PronunciationAnalysis existing, PronunciationAnalysis incoming) =>
        existing.ExpiresAt <= incoming.CreatedAt ? Results.Problem("This analysis has expired. Start a new recording analysis.", statusCode: 410) :
        existing.Mode == incoming.Mode && existing.Reference == incoming.Reference && existing.AudioSha256 == incoming.AudioSha256
            && existing.Accent == incoming.Accent
            ? Results.Ok(new { data = View(existing) })
            : Results.Conflict(new { message = "This request ID already belongs to a different recording, reference revision, or accent." });

    public async Task<IResult> GetAsync(Guid userId, Guid id, CancellationToken ct)
    {
        if (userId == Guid.Empty) return Results.Unauthorized();
        await ExpireOverdueAsync(db, clock.GetUtcNow(), ct);
        var row = await db.PronunciationAnalyses.AsNoTracking().SingleOrDefaultAsync(
            a => a.Id == id && a.UserId == userId && a.ExpiresAt > clock.GetUtcNow(), ct);
        return row is null ? Results.NotFound() : Results.Ok(new { data = View(row) });
    }

    public async Task<IResult> ListAsync(Guid userId, CancellationToken ct)
    {
        if (userId == Guid.Empty) return Results.Unauthorized();
        await ExpireOverdueAsync(db, clock.GetUtcNow(), ct);
        var rows = await db.PronunciationAnalyses.AsNoTracking().Where(a => a.UserId == userId && a.ExpiresAt > clock.GetUtcNow())
            .OrderByDescending(a => a.CreatedAt).Take(20)
            .Select(a => new { a.Id, a.Status, a.Mode, a.Accent, a.CreatedAt, a.ExpiresAt, a.Error }).ToListAsync(ct);
        return Results.Ok(new { data = rows });
    }

    public async Task<IResult> ListSummariesAsync(Guid userId, CancellationToken ct)
    {
        if (userId == Guid.Empty) return Results.Unauthorized();
        var rows = await db.PronunciationDiagnosticSummaries.AsNoTracking()
            .Where(s => s.UserId == userId)
            .OrderByDescending(s => s.CreatedAt)
            .Take(50)
            .ToListAsync(ct);
        var data = rows.Select(s => new
        {
            s.Id,
            s.AnalysisId,
            s.SubmissionId,
            s.Mode,
            s.Accent,
            s.Status,
            s.PhonesTotal,
            s.PhonesAnalyzed,
            s.SubstitutionsCount,
            s.OmissionsCount,
            s.InsertionsCount,
            s.WeightedErrorRate,
            fluencyMetrics = s.FluencyMetricsJson is null ? (JsonElement?)null : JsonSerializer.Deserialize<JsonElement>(s.FluencyMetricsJson),
            topIssues = JsonSerializer.Deserialize<JsonElement>(s.TopIssuesJson),
            s.ReportSchemaVersion,
            versions = s.VersionsJson is null ? (JsonElement?)null : JsonSerializer.Deserialize<JsonElement>(s.VersionsJson),
            s.CreatedAt,
        });
        return Results.Ok(new { data });
    }

    public async Task<IResult> AudioAsync(Guid userId, Guid id, CancellationToken ct)
    {
        if (userId == Guid.Empty) return Results.Unauthorized();
        var row = await db.PronunciationAnalyses.AsNoTracking()
            .SingleOrDefaultAsync(a => a.Id == id && a.UserId == userId && a.ExpiresAt > clock.GetUtcNow(), ct);
        if (row is null)
            return Results.NotFound();
        try
        {
            var stream = !string.IsNullOrWhiteSpace(row.StorageObjectKey) && objectStorage is not null
                ? await objectStorage.OpenAsync(row.StorageObjectKey, ct)
                : audioStore.Open(id);
            return Results.Stream(stream, "audio/wav", enableRangeProcessing: true);
        }
        catch (FileNotFoundException) { return Results.NotFound(); }
    }

    public async Task<IResult> DeleteAsync(Guid userId, Guid id, CancellationToken ct)
    {
        if (userId == Guid.Empty) return Results.Unauthorized();
        var row = await db.PronunciationAnalyses.SingleOrDefaultAsync(a => a.Id == id && a.UserId == userId, ct);
        var summaries = await db.PronunciationDiagnosticSummaries
            .Where(s => s.UserId == userId && (s.AnalysisId == id || s.Id == id))
            .ToListAsync(ct);

        if (row is null && summaries.Count == 0)
            return Results.NotFound();

        if (row is not null)
        {
            audioStore.Delete(row.Id);
            if (!string.IsNullOrWhiteSpace(row.StorageObjectKey) && objectStorage is not null)
                await objectStorage.DeleteAsync(row.StorageObjectKey, ct);
        }

        if (db.Database.IsRelational())
        {
            if (row is not null)
                await db.PronunciationAnalyses.Where(a => a.Id == row.Id && a.UserId == userId).ExecuteDeleteAsync(ct);
            if (summaries.Count > 0)
                await db.PronunciationDiagnosticSummaries
                    .Where(s => s.UserId == userId && (s.AnalysisId == id || s.Id == id))
                    .ExecuteDeleteAsync(ct);
        }
        else
        {
            if (row is not null)
                db.Remove(row);
            if (summaries.Count > 0)
                db.PronunciationDiagnosticSummaries.RemoveRange(summaries);
            await db.SaveChangesAsync(ct);
        }
        return Results.NoContent();
    }

    public static object View(PronunciationAnalysis row)
    {
        JsonElement? result = row.ResultJson is null ? null : JsonSerializer.Deserialize<JsonElement>(row.ResultJson);
        JsonElement? fluencyMetrics = result.HasValue && result.Value.TryGetProperty("fluency_metrics", out var fm) ? fm : null;
        JsonElement? audioQuality = row.AudioQualityJson is null ? null : JsonSerializer.Deserialize<JsonElement>(row.AudioQualityJson);
        return new
        {
            row.Id, row.Mode, row.Accent, row.Reference, row.Status, row.CreatedAt, row.Deadline, row.ExpiresAt,
            row.AudioSha256, row.OriginalSha256, row.Error,
            audioQuality,
            fluencyMetrics,
            result,
        };
    }

    public static async Task ExpireOverdueAsync(SpeakingDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var overdue = await db.PronunciationAnalyses.Where(a => (a.Status == "queued" || a.Status == "processing") && a.Deadline <= now)
            .Take(100).ToListAsync(ct);
        foreach (var row in overdue)
        {
            row.Status = "failed";
            row.LeaseExpiresAt = null;
            row.Error = "Analysis timed out or was interrupted. No successful result was recorded; please submit again.";
            row.Version = Guid.NewGuid();
        }
        if (overdue.Count > 0)
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); }
    }
}

public static class PronunciationFeature
{
    public static void MapPronunciation(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/speaking/pronunciation")
            .RequireAuthorization(policy => policy.RequireAuthenticatedUser().RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin));
        group.AddEndpointFilter(async (context, next) =>
        { context.HttpContext.Response.Headers.CacheControl = "no-store"; return await next(context); });
        group.MapPost("", ([FromForm] IFormFile audio, [FromForm] string mode, [FromForm] string? reference,
                [FromForm] Guid requestId, [FromForm] string? accent, [FromServices] IUserContext user,
                [FromServices] PronunciationService service, CancellationToken ct) =>
            service.SubmitAsync(user.UserId, requestId, audio, mode, reference, accent, ct))
            .DisableAntiforgery().WithMetadata(new RequestSizeLimitAttribute(PronunciationAudioStore.MaxBytes + 65536),
                new RequestFormLimitsAttribute { MultipartBodyLengthLimit = PronunciationAudioStore.MaxBytes + 65536, ValueLengthLimit = 6000 });
        group.MapGet("", (IUserContext user, PronunciationService service, CancellationToken ct) => service.ListAsync(user.UserId, ct));
        group.MapGet("/summaries", (IUserContext user, PronunciationService service, CancellationToken ct) => service.ListSummariesAsync(user.UserId, ct));
        group.MapGet("/{id:guid}", (Guid id, IUserContext user, PronunciationService service, CancellationToken ct) => service.GetAsync(user.UserId, id, ct));
        group.MapGet("/{id:guid}/audio", async (Guid id, IUserContext user, PronunciationService service, HttpContext context, CancellationToken ct) =>
        { context.Response.Headers.CacheControl = "no-store"; return await service.AudioAsync(user.UserId, id, ct); });
        group.MapDelete("/{id:guid}", (Guid id, IUserContext user, PronunciationService service, CancellationToken ct) => service.DeleteAsync(user.UserId, id, ct));
    }
}
