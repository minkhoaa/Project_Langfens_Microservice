using System.Text.Json;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.PublicContracts.Contracts.Taxonomy;
using Shared.PublicContracts.Events;
using speaking_service.Domains.Entities;
using speaking_service.Features.Storage;
using speaking_service.Infrastructure.Persistence;

namespace speaking_service.Features.Pronunciation;

public sealed class PronunciationConsumer(SpeakingDbContext db, IPronunciationAudioStore audioStore,
    IPronunciationTranscriber transcriber, IPronunciationWorkerClient worker, TimeProvider clock,
    IPublishEndpoint bus, ILogger<PronunciationConsumer> logger) : IConsumer<PronunciationRequested>
{
    public async Task Consume(ConsumeContext<PronunciationRequested> context)
    {
        var row = await db.PronunciationAnalyses.SingleOrDefaultAsync(a => a.Id == context.Message.AnalysisId, context.CancellationToken);
        if (row is null || row.Status != "queued" || row.ExpiresAt <= clock.GetUtcNow()) return;
        if (row.Deadline <= clock.GetUtcNow())
        { await PronunciationService.ExpireOverdueAsync(db, clock.GetUtcNow(), context.CancellationToken); return; }
        row.Status = "processing";
        row.Version = Guid.NewGuid();
        try { await db.SaveChangesAsync(context.CancellationToken); }
        catch (DbUpdateConcurrencyException) { return; }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
        var remaining = row.Deadline - clock.GetUtcNow();
        deadline.CancelAfter(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero);
        string? resultJson = null, error = null;
        var status = "failed";
        JsonElement result = default;
        var hasResult = false;
        try
        {
            PronunciationTranscript transcript;
            await using (var audio = audioStore.Open(row.Id))
                transcript = await transcriber.TranscribeAsync(audio, deadline.Token);
            await using var recording = audioStore.Open(row.Id);
            result = await worker.AnalyzeAsync(recording, row.Mode, row.Reference, row.AudioSha256, transcript, row.Accent, deadline.Token);
            status = result.GetProperty("status").GetString()!;
            resultJson = result.GetRawText();
            hasResult = true;
            if (status == "failed") error = "No segment could be analyzed reliably. See the coverage and reasons below.";
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exc)
        {
            logger.LogWarning("Pronunciation analysis {AnalysisId} failed ({ErrorType})", row.Id, exc.GetType().Name);
            error = exc is InvalidDataException or SpeakingPipelineException { StatusCode: 422 }
                ? "The recording or speech alignment could not be analyzed reliably. Please check the audio and reading text."
                : "Pronunciation analysis is unavailable or timed out. No successful score was fabricated; please try later.";
        }
        await db.Entry(row).ReloadAsync(context.CancellationToken);
        // A cancelled/deleted/expired analysis must never be resurrected by a late worker reply.
        if (db.Entry(row).State == EntityState.Detached || row.Status != "processing" || row.ExpiresAt <= clock.GetUtcNow()) return;
        if (row.Deadline <= clock.GetUtcNow())
        { status = "failed"; resultJson = null; hasResult = false; error = "Analysis exceeded the time limit. Please submit again."; }
        row.Status = status;
        row.ResultJson = resultJson;
        row.Error = error;
        row.Version = Guid.NewGuid();

        if (hasResult && status is "completed" or "partial")
        {
            var summary = BuildDiagnosticSummary(row.UserId, row.Id, null, row.Mode, row.Accent, status, result, clock.GetUtcNow());
            var existingSummary = await db.PronunciationDiagnosticSummaries
                .SingleOrDefaultAsync(s => s.AnalysisId == row.Id, context.CancellationToken);
            if (existingSummary is null)
                db.PronunciationDiagnosticSummaries.Add(summary);

            await bus.Publish(new LearningActivityCompletedEvent(
                Guid.NewGuid(),
                row.UserId,
                "PRONUNCIATION",
                row.Mode == "read_aloud" ? "READ_ALOUD" : "FREE_SPEECH_PRONUNCIATION",
                row.Id,
                summary.WeightedErrorRate.HasValue
                    ? Math.Round(Math.Clamp(1.0 - summary.WeightedErrorRate.Value, 0.0, 1.0), 4)
                    : null,
                1.0,
                EvidenceSource.Ens3Acoustic,
                LangfensTaxonomy.PhonologyPrefix + row.Mode,
                summary.FluencyMetricsJson,
                clock.GetUtcNow().UtcDateTime), context.CancellationToken);
        }

        try { await db.SaveChangesAsync(context.CancellationToken); }
        catch (DbUpdateConcurrencyException) { /* Cancellation/expiry won the race. */ }
    }

    public static PronunciationDiagnosticSummary BuildDiagnosticSummary(
        Guid userId,
        Guid analysisId,
        Guid? submissionId,
        string mode,
        string accent,
        string status,
        JsonElement report,
        DateTimeOffset now)
    {
        var coverage = report.TryGetProperty("coverage", out var cov) ? cov : default;
        var phonesTotal = coverage.ValueKind == JsonValueKind.Object && coverage.TryGetProperty("phones", out var pt) ? pt.GetInt32() : 0;
        var phonesAnalyzed = coverage.ValueKind == JsonValueKind.Object && coverage.TryGetProperty("phones_analyzed", out var pa) ? pa.GetInt32() : 0;

        int subs = 0, omis = 0, ins = 0;
        var topIssues = new List<object>();
        if (report.TryGetProperty("words", out var wordsEl) && wordsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var w in wordsEl.EnumerateArray())
            {
                if (!w.TryGetProperty("phones", out var phArr) || phArr.ValueKind != JsonValueKind.Array) continue;
                foreach (var p in phArr.EnumerateArray())
                {
                    if (p.TryGetProperty("status", out var ps) && ps.GetString() != "analyzed") continue;
                    var call = p.TryGetProperty("call", out var c) ? c.GetString() : null;
                    if (call == "S") subs++;
                    else if (call == "O") omis++;
                }
            }
        }
        if (report.TryGetProperty("gaps", out var gapsEl) && gapsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var g in gapsEl.EnumerateArray())
            {
                if (g.TryGetProperty("status", out var gs) && gs.GetString() == "analyzed"
                    && g.TryGetProperty("call", out var c) && c.GetString() == "I")
                    ins++;
            }
        }
        if (report.TryGetProperty("issues", out var issuesEl) && issuesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var iss in issuesEl.EnumerateArray().Take(12))
            {
                topIssues.Add(new
                {
                    kind = iss.TryGetProperty("kind", out var k) ? k.GetString() : null,
                    word = iss.TryGetProperty("word", out var w) ? w.GetString() : null,
                    expected_phone = iss.TryGetProperty("expected_phone", out var ep) ? ep.GetString() : null,
                });
            }
        }

        double? weightedErrorRate = phonesAnalyzed > 0
            ? Math.Round((subs * 1.0 + omis * 1.25 + ins * 0.75) / phonesAnalyzed, 4)
            : null;

        double? wpm = null, artRate = null, midPause = null, mlr = null, filledDensity = null;
        string? fluencyJson = null;
        if (report.TryGetProperty("fluency_metrics", out var fm) && fm.ValueKind == JsonValueKind.Object)
        {
            fluencyJson = fm.GetRawText();
            if (fm.TryGetProperty("wpm", out var v) && v.ValueKind == JsonValueKind.Number) wpm = v.GetDouble();
            if (fm.TryGetProperty("articulation_rate", out v) && v.ValueKind == JsonValueKind.Number) artRate = v.GetDouble();
            if (fm.TryGetProperty("mid_clause_pause_rate", out v) && v.ValueKind == JsonValueKind.Number) midPause = v.GetDouble();
            if (fm.TryGetProperty("mlr", out v) && v.ValueKind == JsonValueKind.Number) mlr = v.GetDouble();
            if (fm.TryGetProperty("filled_pause_density", out v) && v.ValueKind == JsonValueKind.Number) filledDensity = v.GetDouble();
        }

        return new PronunciationDiagnosticSummary
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            AnalysisId = analysisId,
            SubmissionId = submissionId,
            Mode = mode,
            Accent = accent,
            Status = status,
            PhonesTotal = phonesTotal,
            PhonesAnalyzed = phonesAnalyzed,
            SubstitutionsCount = subs,
            OmissionsCount = omis,
            InsertionsCount = ins,
            WeightedErrorRate = weightedErrorRate,
            Wpm = wpm,
            ArticulationRate = artRate,
            MidClausePauseRate = midPause,
            MeanLengthOfRun = mlr,
            FilledPauseDensity = filledDensity,
            FluencyMetricsJson = fluencyJson,
            TopIssuesJson = JsonSerializer.Serialize(topIssues),
            CreatedAt = now,
        };
    }
}

public sealed class PronunciationConsumerDefinition : ConsumerDefinition<PronunciationConsumer>
{
    public PronunciationConsumerDefinition()
    {
        EndpointName = "pronunciation-analysis";
        ConcurrentMessageLimit = 1;
    }
}

public sealed class PronunciationRetention(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<PronunciationRetention> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var store = scope.ServiceProvider.GetRequiredService<IPronunciationAudioStore>();
                var objStorage = scope.ServiceProvider.GetRequiredService<ISpeakingObjectStorage>();
                var now = clock.GetUtcNow();
                store.PruneExpiredFiles(now);
                await objStorage.PruneExpiredAsync(now, stoppingToken);

                var db = scope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
                await PronunciationService.ExpireOverdueAsync(db, now, stoppingToken);

                // Prune expired 24h WAV files & temporary analysis rows while preserving long-term PronunciationDiagnosticSummaries.
                var expired = await db.PronunciationAnalyses
                    .Where(a => a.ExpiresAt <= now)
                    .Take(100)
                    .ToListAsync(stoppingToken);
                foreach (var row in expired)
                {
                    store.Delete(row.Id);
                    if (!string.IsNullOrWhiteSpace(row.StorageObjectKey))
                        await objStorage.DeleteAsync(row.StorageObjectKey, stoppingToken);
                    db.Remove(row);
                }
                await db.SaveChangesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exc) { logger.LogWarning("Pronunciation retention cleanup failed ({ErrorType}); retrying next minute", exc.GetType().Name); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
