using System.Net;
using System.Text.Json;
using speaking_service.Contracts;
using speaking_service.Domains.Entities;
using speaking_service.Features.Helper;
using speaking_service.Features.Services.Helper;
using speaking_service.Features.Storage;
using speaking_service.Infrastructure.Persistence;

namespace speaking_service.Features.Pronunciation;

public sealed class SpeakingPipelineException(int statusCode, string code, string message, Exception? inner = null,
    Guid? pronunciationAnalysisId = null)
    : Exception(message, inner)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;
    public Guid? PronunciationAnalysisId { get; } = pronunciationAnalysisId;

    public SpeakingPipelineException WithAnalysisId(Guid id) => new(StatusCode, Code, Message, InnerException, id);

    public static SpeakingPipelineException AudioTooLarge() =>
        new(422, "audio_too_large", "Recording exceeds 25 MiB.");

    public static SpeakingPipelineException InvalidAudio(string message, Exception? inner = null) =>
        new(422, "invalid_audio", message, inner);

    public static SpeakingPipelineException PronunciationUnavailable(Exception? inner = null) =>
        new(503, "pronunciation_unavailable", "Pronunciation analysis is unavailable. Please retry.", inner);

    public static SpeakingPipelineException InsufficientCoverage() =>
        new(422, "insufficient_pronunciation_coverage", "Insufficient analyzed speech or phoneme coverage for pronunciation grading.");
}

public sealed record SpeakingAudioResult(
    Guid PronunciationAnalysisId, string PronunciationStatus, string Transcript,
    JsonElement Pronunciation, SpeakingGradeResult? Grade);

public sealed class SpeakingAudioPipeline(SpeakingDbContext db, IPronunciationAudioStore store,
    IPronunciationTranscriber transcriber, IPronunciationWorkerClient worker, ISpeakingGrader grader,
    TimeProvider clock, ILogger<SpeakingAudioPipeline> logger,
    ISpeakingObjectStorage? objectStorage = null)
{
    public Task<SpeakingAudioResult> RunAsync(IFormFile audio, Guid userId, string mode, string reference,
        string? task, CancellationToken ct) =>
        RunAsync(audio, userId, mode, reference, task, "us", ct);

    public async Task<SpeakingAudioResult> RunAsync(IFormFile audio, Guid userId, string mode, string reference,
        string? task, string accent, CancellationToken ct)
    {
        if (userId == Guid.Empty) throw new SpeakingPipelineException(401, "invalid_user", "A user identity is required.");
        if (audio.Length > AudioNormalizer.MaxBytes) throw SpeakingPipelineException.AudioTooLarge();
        if (audio.Length == 0) throw SpeakingPipelineException.InvalidAudio("Provide an audio recording.");
        if (!worker.IsConfigured) throw SpeakingPipelineException.PronunciationUnavailable();

        var normAccent = string.IsNullOrWhiteSpace(accent) ? "us" : accent.Trim().ToLowerInvariant();
        var now = clock.GetUtcNow();
        var row = new PronunciationAnalysis
        {
            UserId = userId, RequestId = Guid.NewGuid(), Mode = mode, Accent = normAccent, Reference = reference,
            CreatedAt = now, Deadline = now.AddMinutes(10), ExpiresAt = now.AddHours(24),
        };
        try
        {
            var stored = await store.SaveAsync(row.Id, audio, ct);
            row.AudioSha256 = stored.AudioSha256;
            row.OriginalSha256 = stored.OriginalSha256;
            row.StorageObjectKey = stored.StorageObjectKey;
            if (stored.AudioQuality is not null)
                row.AudioQualityJson = JsonSerializer.Serialize(stored.AudioQuality);
        }
        catch (InvalidDataException ex)
        {
            logger.LogWarning(ex, "Invalid audio recording rejected during normalization");
            throw SpeakingPipelineException.InvalidAudio(ex.Message, ex);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        { throw SpeakingPipelineException.InvalidAudio("Audio decoding exceeded its time limit.", ex); }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        { throw new SpeakingPipelineException(503, "audio_processing_unavailable", "Audio processing is unavailable. Please retry.", ex); }

        var retained = false;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(row.Deadline - now);
            string transcript = "";
            JsonElement report = default;
            SpeakingPipelineException? failure = null;
            try
            {
                PronunciationTranscript timed;
                await using (var recording = await OpenAudioAsync(row, deadline.Token))
                {
                    try { timed = await transcriber.TranscribeAsync(recording, deadline.Token); }
                    catch (SpeakingPipelineException) { throw; }
                    catch (InvalidDataException ex)
                    {
                        logger.LogWarning(ex, "Invalid audio recording rejected during transcription");
                        throw SpeakingPipelineException.InvalidAudio("Speech could not be transcribed from the recording.", ex);
                    }
                }
                transcript = timed.Text;

                await using var normalized = await OpenAudioAsync(row, deadline.Token);
                report = await worker.AnalyzeAsync(normalized, mode, reference, row.AudioSha256, timed, normAccent, deadline.Token);
                row.ResultJson = report.GetRawText();
                row.Status = report.GetProperty("status").GetString()!;
                EnsureCoverage(report, row.Status);
            }
            catch (SpeakingPipelineException ex) { failure = ex; }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { failure = SpeakingPipelineException.PronunciationUnavailable(ex); }

            if (failure is not null)
            {
                // Keep the worker's incomplete report available to the owner for troubleshooting.
                if (row.ResultJson is null || failure.StatusCode == 503) row.Status = "failed";
                row.Error = failure.Message;
                logger.LogWarning("Speaking pronunciation {AnalysisId} stopped with {Code} ({ErrorType})",
                    row.Id, failure.Code, failure.InnerException?.GetType().Name);
            }
            db.PronunciationAnalyses.Add(row);
            if (failure is null && row.Status is "completed" or "partial")
            {
                db.PronunciationDiagnosticSummaries.Add(
                    PronunciationConsumer.BuildDiagnosticSummary(userId, row.Id, null, mode, normAccent, row.Status, report, clock.GetUtcNow()));
            }
            await db.SaveChangesAsync(ct);
            retained = true;
            if (failure is not null) throw failure.WithAnalysisId(row.Id);

            SpeakingGradeResult? grade = null;
            if (task is not null)
            {
                try
                {
                    grade = await grader.GradeAsync(new ContentSubmission
                    {
                        Task = task, Transcript = transcript, PronunciationAnalysis = report,
                    }, ct);
                }
                catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.UnprocessableEntity)
                { throw SpeakingPipelineException.InsufficientCoverage().WithAnalysisId(row.Id); }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                { throw new SpeakingPipelineException(503, "grading_unavailable", "Speaking grading is unavailable. Please retry.", ex, row.Id); }
            }
            return new(row.Id, row.Status, transcript, report, grade);
        }
        finally
        {
            if (!retained)
            {
                store.Delete(row.Id);
                if (!string.IsNullOrWhiteSpace(row.StorageObjectKey) && objectStorage is not null)
                {
                    try { await objectStorage.DeleteAsync(row.StorageObjectKey, CancellationToken.None); }
                    catch (Exception ex) { logger.LogDebug(ex, "Failed to cleanup unretained pipeline object {Key}", row.StorageObjectKey); }
                }
            }
        }
    }

    private Task<Stream> OpenAudioAsync(PronunciationAnalysis row, CancellationToken ct) =>
        !string.IsNullOrWhiteSpace(row.StorageObjectKey) && objectStorage is not null
            ? objectStorage.OpenAsync(row.StorageObjectKey, ct)
            : Task.FromResult(store.Open(row.Id));

    private static void EnsureCoverage(JsonElement report, string status)
    {
        if (status == "failed" && report.TryGetProperty("segments", out var segments) &&
            segments.EnumerateArray().Any(s => s.TryGetProperty("reason", out var reason)
                && reason.GetString() == "alignment_or_inference_failed"))
            throw SpeakingPipelineException.PronunciationUnavailable();
        if (status is not ("completed" or "partial"))
            throw SpeakingPipelineException.InsufficientCoverage();

        var coverage = report.GetProperty("coverage");
        var total = coverage.GetProperty("phones").GetInt32();
        var workerAnalyzed = coverage.GetProperty("phones_analyzed").GetInt32();
        var words = report.GetProperty("words");
        var phones = words.EnumerateArray().SelectMany(w => w.GetProperty("phones").EnumerateArray()).Count();
        var analyzed = words.EnumerateArray()
            .Where(w => w.GetProperty("status").GetString() == "analyzed")
            .SelectMany(w => w.GetProperty("phones").EnumerateArray())
            .Count(p => p.GetProperty("status").GetString() == "analyzed");
        // Keep the pre-grader coverage check aligned with ai-service's pronunciation_band.py.
        if (total <= 0 || total != phones || workerAnalyzed <= 0 || workerAnalyzed > total ||
            analyzed > workerAnalyzed || (double)analyzed / total < 0.25)
            throw SpeakingPipelineException.InsufficientCoverage();
    }
}
