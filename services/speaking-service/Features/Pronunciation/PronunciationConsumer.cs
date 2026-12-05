using MassTransit;
using Microsoft.EntityFrameworkCore;
using speaking_service.Infrastructure.Persistence;

namespace speaking_service.Features.Pronunciation;

public sealed class PronunciationConsumer(SpeakingDbContext db, IPronunciationAudioStore audioStore,
    IPronunciationTranscriber transcriber, IPronunciationWorkerClient worker, TimeProvider clock,
    ILogger<PronunciationConsumer> logger) : IConsumer<PronunciationRequested>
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
        try
        {
            PronunciationTranscript transcript;
            await using (var audio = audioStore.Open(row.Id))
                transcript = await transcriber.TranscribeAsync(audio, deadline.Token);
            await using var recording = audioStore.Open(row.Id);
            var result = await worker.AnalyzeAsync(recording, row.Mode, row.Reference, row.AudioSha256, transcript, deadline.Token);
            status = result.GetProperty("status").GetString()!;
            resultJson = result.GetRawText();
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
        { status = "failed"; resultJson = null; error = "Analysis exceeded the time limit. Please submit again."; }
        row.Status = status;
        row.ResultJson = resultJson;
        row.Error = error;
        row.Version = Guid.NewGuid();
        try { await db.SaveChangesAsync(context.CancellationToken); }
        catch (DbUpdateConcurrencyException) { /* Cancellation/expiry won the race. */ }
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
                store.PruneExpiredFiles(clock.GetUtcNow());
                var db = scope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
                await PronunciationService.ExpireOverdueAsync(db, clock.GetUtcNow(), stoppingToken);
                var expired = await db.PronunciationAnalyses.Where(a => a.ExpiresAt <= clock.GetUtcNow()).Take(100).ToListAsync(stoppingToken);
                foreach (var row in expired) { store.Delete(row.Id); db.Remove(row); }
                await db.SaveChangesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exc) { logger.LogWarning("Pronunciation retention cleanup failed ({ErrorType}); retrying next minute", exc.GetType().Name); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
