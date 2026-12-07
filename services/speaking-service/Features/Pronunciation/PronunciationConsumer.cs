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

        // When the EF Core Bus Outbox is active (relational DB + EntityFrameworkScopedBusContext in a
        // fresh DI scope without an ambient ConsumeContext), commit the final status, diagnostic summary,
        // and OutboxMessage atomically in one short transaction. Concurrent cancel/delete fails the
        // optimistic concurrency check (Version == processingVersion) and rolls back both summary and OutboxMessage.
        if (learningEvent is not null && scopeFactory is not null)
        {
            await using var commitScope = scopeFactory.CreateAsyncScope();
            var commitDb = commitScope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
            var busContextProvider = commitScope.ServiceProvider.GetService<IScopedBusContextProvider<IBus>>();
            if (commitDb.Database.IsRelational() &&
                busContextProvider?.Context is EntityFrameworkScopedBusContext<IBus, SpeakingDbContext> outboxContext)
            {
                var commitRow = await commitDb.PronunciationAnalyses.SingleOrDefaultAsync(a => a.Id == row.Id, ct);
                if (commitRow is null || commitRow.Status != "processing" || commitRow.Version != processingVersion || commitRow.ExpiresAt <= now)
                    return;

                commitRow.Status = status;
                commitRow.ResultJson = resultJson;
                commitRow.Error = error;
                commitRow.Version = Guid.NewGuid();

                var existingSummary = await commitDb.PronunciationDiagnosticSummaries
                    .SingleOrDefaultAsync(s => s.AnalysisId == commitRow.Id, ct);
                if (existingSummary is null)
                {
                    commitDb.PronunciationDiagnosticSummaries.Add(summary!);
                    await outboxContext.PublishEndpoint.Publish(learningEvent, ct);
                }

                try { await commitDb.SaveChangesAsync(ct); }
                catch (DbUpdateConcurrencyException) { /* Cancellation/expiry won the race; Outbox rolls back too. */ }
                return;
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
