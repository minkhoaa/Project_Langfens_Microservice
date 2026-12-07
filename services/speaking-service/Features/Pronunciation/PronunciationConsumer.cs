using System.Text.Json;
using MassTransit;
using MassTransit.DependencyInjection;
using MassTransit.EntityFrameworkCoreIntegration;
using Microsoft.EntityFrameworkCore;
using Shared.PublicContracts.Contracts.Taxonomy;
using Shared.PublicContracts.Events;
using speaking_service.Domains.Entities;
using speaking_service.Features.RabbitMq;
using speaking_service.Features.Storage;
using speaking_service.Infrastructure.Persistence;

namespace speaking_service.Features.Pronunciation;

public sealed class PronunciationConsumer(SpeakingDbContext db, IPronunciationAudioStore audioStore,
    IPronunciationTranscriber transcriber, IPronunciationWorkerClient worker, TimeProvider clock,
    IPublishEndpoint bus, ILogger<PronunciationConsumer> logger,
    IServiceScopeFactory? scopeFactory = null) : IConsumer<PronunciationRequested>
{
    public async Task Consume(ConsumeContext<PronunciationRequested> context)
    {
        var ct = context.CancellationToken;
        var row = await db.PronunciationAnalyses.SingleOrDefaultAsync(a => a.Id == context.Message.AnalysisId, ct);
        if (row is null || row.Status != "queued" || row.ExpiresAt <= clock.GetUtcNow()) return;
        if (row.Deadline <= clock.GetUtcNow())
        { await PronunciationService.ExpireOverdueAsync(db, clock.GetUtcNow(), ct); return; }

        var processingVersion = Guid.NewGuid();
        row.Status = "processing";
        row.Version = processingVersion;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return; }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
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
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception exc)
        {
            logger.LogWarning("Pronunciation analysis {AnalysisId} failed ({ErrorType})", row.Id, exc.GetType().Name);
            error = exc is InvalidDataException or SpeakingPipelineException { StatusCode: 422 }
                ? "The recording or speech alignment could not be analyzed reliably. Please check the audio and reading text."
                : "Pronunciation analysis is unavailable or timed out. No successful score was fabricated; please try later.";
        }

        await db.Entry(row).ReloadAsync(ct);
        var now = clock.GetUtcNow();
        // A cancelled/deleted/expired analysis must never be resurrected by a late worker reply.
        if (db.Entry(row).State == EntityState.Detached || row.Status != "processing" || row.Version != processingVersion || row.ExpiresAt <= now)
            return;
        if (row.Deadline <= now)
        { status = "failed"; resultJson = null; hasResult = false; error = "Analysis exceeded the time limit. Please submit again."; }

        PronunciationDiagnosticSummary? summary = null;
        LearningActivityCompletedEvent? learningEvent = null;
        if (hasResult && status is "completed" or "partial")
        {
            summary = BuildDiagnosticSummary(row.UserId, row.Id, null, row.Mode, row.Accent, status, result, now);
            learningEvent = new LearningActivityCompletedEvent(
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
                now.UtcDateTime);
        }

        // On relational PostgreSQL with DI scope access, commit the final row update, optional
        // PronunciationDiagnosticSummary, and optional Bus Outbox LearningActivityCompletedEvent inside
        // one short (<5ms) explicit transaction guarded atomically by:
        //   Id == row.Id && Status == "processing" && Version == processingVersion && ExpiresAt > now.
        // This prevents concurrent delete, cancel (even without Version bump), or expiry from ever being
        // overwritten, prevents ghost Outbox messages, and retries transient DB errors in-place so
        // completed AI work and LearningActivityCompletedEvent are never silently dropped.
        if (scopeFactory is not null && db.Database.IsRelational())
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await using var commitScope = scopeFactory.CreateAsyncScope();
                    var commitDb = commitScope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
                    var busContextProvider = commitScope.ServiceProvider.GetService<IScopedBusContextProvider<IBus>>();
                    var outboxContext = busContextProvider?.Context as EntityFrameworkScopedBusContext<IBus, SpeakingDbContext>;
                    if (learningEvent is not null && outboxContext is null)
                        break; // Bus Outbox not active; fall back to commit-before-publish below.

                    var finalVersion = Guid.NewGuid();
                    await using var tx = await commitDb.Database.BeginTransactionAsync(ct);

                    var updated = await commitDb.PronunciationAnalyses
                        .Where(a => a.Id == row.Id
                            && a.Status == "processing"
                            && a.Version == processingVersion
                            && a.ExpiresAt > now)
                        .ExecuteUpdateAsync(setters => setters
                            .SetProperty(a => a.Status, status)
                            .SetProperty(a => a.ResultJson, resultJson)
                            .SetProperty(a => a.Error, error)
                            .SetProperty(a => a.Version, finalVersion), ct);

                    if (updated == 0)
                    {
                        await tx.RollbackAsync(ct);
                        return;
                    }

                    if (summary is not null && learningEvent is not null)
                    {
                        var summaryExists = await commitDb.PronunciationDiagnosticSummaries
                            .AsNoTracking()
                            .AnyAsync(s => s.AnalysisId == row.Id, ct);
                        if (!summaryExists)
                        {
                            var summaryToSave = attempt == 1
                                ? summary
                                : BuildDiagnosticSummary(row.UserId, row.Id, null, row.Mode, row.Accent, status, result, now);
                            commitDb.PronunciationDiagnosticSummaries.Add(summaryToSave);
                            await outboxContext!.PublishEndpoint.Publish(learningEvent, ct);
                            await commitDb.SaveChangesAsync(ct);
                        }
                    }

                    await tx.CommitAsync(ct);
                    return;
                }
                catch (DbUpdateConcurrencyException)
                {
                    // Cancellation/expiry won the race; transaction and Outbox rolled back cleanly.
                    return;
                }
                catch (Exception ex) when (attempt < 3 && SpeakingMessagingConfiguration.IsTransientDbException(ex) && !ct.IsCancellationRequested)
                {
                    logger.LogWarning(ex,
                        "Transient DB error committing pronunciation analysis {AnalysisId} (attempt {Attempt}/3); retrying",
                        row.Id, attempt);
                    await Task.Delay(TimeSpan.FromMilliseconds(50 * attempt * attempt), ct);
                }
            }
        }

        row.Status = status;
        row.ResultJson = resultJson;
        row.Error = error;
        row.Version = Guid.NewGuid();

        var shouldPublish = false;
        if (summary is not null)
        {
            var existingSummary = await db.PronunciationDiagnosticSummaries
                .SingleOrDefaultAsync(s => s.AnalysisId == row.Id, ct);
            if (existingSummary is null)
            {
                db.PronunciationDiagnosticSummaries.Add(summary);
                shouldPublish = true;
            }
        }

        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { /* Cancellation/expiry won the race. */ return; }

        if (shouldPublish && learningEvent is not null)
            await bus.Publish(learningEvent, ct);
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

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<PronunciationConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        // Deliberately opt out of endpoint-wide UseEntityFrameworkOutbox<SpeakingDbContext>:
        // PronunciationConsumer writes "processing" before 1-9 minutes of Whisper/ENS3 inference
        // and calls ReloadAsync() afterward to detect concurrent user cancel/delete/expiry.
        SpeakingMessagingConfiguration.ConfigureRetry(endpointConfigurator);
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
