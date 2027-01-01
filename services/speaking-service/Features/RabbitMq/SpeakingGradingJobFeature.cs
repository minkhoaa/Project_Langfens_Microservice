using System.Text.Json;
using MassTransit;
using MassTransit.DependencyInjection;
using MassTransit.EntityFrameworkCoreIntegration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shared.PublicContracts.Contracts.Taxonomy;
using Shared.PublicContracts.Events;
using Shared.Security.Roles;
using speaking_service.Contracts;
using speaking_service.Domains.Entities;
using speaking_service.Features.Pronunciation;
using speaking_service.Features.Services.Helper;
using speaking_service.Features.Services.User;
using speaking_service.Features.Storage;
using speaking_service.Infrastructure.Persistence;

namespace speaking_service.Features.RabbitMq;

public sealed record SpeakingGradingJobRequested(Guid JobId);

public sealed class SpeakingGradingJobConsumer(
    SpeakingDbContext db,
    ISpeakingObjectStorage storage,
    SpeakingAudioPipeline pipeline,
    ISpeakingGrader grader,
    IPublishEndpoint bus,
    TimeProvider clock,
    ILogger<SpeakingGradingJobConsumer> logger,
    IServiceScopeFactory? scopeFactory = null) : IConsumer<SpeakingGradingJobRequested>
{
    public async Task Consume(ConsumeContext<SpeakingGradingJobRequested> context)
    {
        var ct = context.CancellationToken;
        var job = await db.SpeakingGradingJobs.SingleOrDefaultAsync(j => j.Id == context.Message.JobId, ct);
        if (job is null || job.Status != "queued") return;

        var jobId = job.Id;
        var jobUserId = job.UserId;
        var audioObjectKey = job.AudioObjectKey;
        var claimTime = clock.GetUtcNow();
        if (db.Database.IsRelational())
        {
            var claimed = await db.SpeakingGradingJobs
                .Where(j => j.Id == jobId && j.Status == "queued")
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(j => j.Status, "processing")
                    .SetProperty(j => j.UpdatedAt, claimTime), ct);
            if (claimed == 0) return;
            await db.Entry(job).ReloadAsync(ct);
            if (db.Entry(job).State == EntityState.Detached || job.Status != "processing") return;
        }
        else
        {
            job.Status = "processing";
            job.UpdatedAt = claimTime;
            await db.SaveChangesAsync(ct);
        }

        try
        {
            if (string.IsNullOrWhiteSpace(audioObjectKey))
                throw SpeakingPipelineException.InvalidAudio("Audio object key is missing.");

            SpeakingExam? exam = null;
            if (job.ExamId.HasValue)
            {
                exam = await db.SpeakingExams.AsNoTracking().SingleOrDefaultAsync(e => e.Id == job.ExamId.Value, ct)
                    ?? throw new SpeakingPipelineException(404, "exam_not_found", "Exam not found.");
            }

            var task = exam?.TaskText ?? (job.Mode == "read_aloud"
                ? "Read the supplied reference aloud."
                : "Speak in English about a topic of your choice.");

            await using var rawStream = await storage.OpenAsync(audioObjectKey, ct);
            using var ms = new MemoryStream();
            await rawStream.CopyToAsync(ms, ct);
            ms.Position = 0;

            var formFile = new FormFile(ms, 0, ms.Length, "speech", Path.GetFileName(audioObjectKey))
            {
                Headers = new HeaderDictionary(),
                ContentType = "audio/webm",
            };

            var result = await pipeline.RunAsync(formFile, jobUserId, job.Mode, job.Reference ?? "", task, job.Accent, ct);

            await db.Entry(job).ReloadAsync(ct);
            if (db.Entry(job).State == EntityState.Detached || job.Status != "processing")
            {
                if (db.Entry(job).State == EntityState.Detached)
                    await CleanupOrphanedPipelineAnalysisAsync(result.PronunciationAnalysisId, jobUserId, ct);
                return;
            }

            var completedAt = clock.GetUtcNow();
            var timeSpentSeconds = job.TimeSpentSeconds;
            Guid? submissionId = (exam is not null && result.Grade is not null) ? Guid.NewGuid() : null;
            LearningActivityCompletedEvent? learningEvent = null;

            (SpeakingSubmission Submission, SpeakingEvaluation Evaluation) BuildSubmissionAndEvaluation()
            {
                var sub = new SpeakingSubmission
                {
                    Id = submissionId!.Value,
                    UserId = jobUserId,
                    ExamId = exam!.Id,
                    TaskTextSnapshot = exam.TaskText,
                    TranscriptRaw = result.Transcript,
                    TranscriptNormalized = result.Transcript,
                    ExamType = exam.ExamType,
                    WordCount = result.Grade!.Response.WordCount,
                    Level = exam.Level,
                    TimeSpentSeconds = timeSpentSeconds,
                    SubmittedAt = completedAt.UtcDateTime,
                    PronunciationAnalysisId = result.PronunciationAnalysisId,
                };

                var score = result.Grade.Response;
                var eval = grader.MapToEvaluation(new SpeakingGradeResponse
                {
                    SubmissionId = sub.Id,
                    OverallBand = score.OverallBand,
                    FluencyAndCoherence = score.FluencyAndCoherence,
                    LexicalResource = score.LexicalResource,
                    GrammaticalRangeAndAccuracy = score.GrammaticalRangeAndAccuracy,
                    Pronunciation = score.Pronunciation,
                    Suggestions = score.Suggestions,
                    ImprovedAnswer = score.ImprovedAnswer,
                    Model = result.Grade.Model ?? string.Empty,
                    ModelProvider = result.Grade.ModelProvider,
                }, result.Grade.Compact);

                return (sub, eval);
            }

            if (submissionId.HasValue)
            {
                learningEvent = new LearningActivityCompletedEvent(
                    Guid.NewGuid(),
                    jobUserId,
                    "SPEAKING",
                    "SPEAKING_EXAM_SUBMISSION",
                    submissionId.Value,
                    result.Grade!.Response.OverallBand,
                    9.0,
                    EvidenceSource.LlmRubric,
                    LangfensTaxonomy.RubricPrefix + "speaking",
                    null,
                    completedAt.UtcDateTime);
            }

            if (result.Grade?.Response is not null)
                result.Grade.Response.RawLlmJson = null;

            var resultJson = JsonSerializer.Serialize(new
            {
                id = submissionId,
                res = result.Grade,
                result.PronunciationAnalysisId,
                result.PronunciationStatus,
                transcript = result.Transcript,
                pronunciation = result.Pronunciation,
            });

            // On relational PostgreSQL with DI scope access, atomically guard & lock speaking_grading_jobs
            // (WHERE Id == jobId && Status == "processing") inside one short explicit transaction before
            // persisting SpeakingSubmission, SpeakingEvaluation, summary link, and Bus Outbox message.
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

                        await using var tx = await commitDb.Database.BeginTransactionAsync(ct);

                        var updated = await commitDb.SpeakingGradingJobs
                            .Where(j => j.Id == jobId && j.Status == "processing")
                            .ExecuteUpdateAsync(setters => setters
                                .SetProperty(j => j.PronunciationAnalysisId, result.PronunciationAnalysisId)
                                .SetProperty(j => j.SubmissionId, submissionId)
                                .SetProperty(j => j.Status, "completed")
                                .SetProperty(j => j.CompletedAt, completedAt)
                                .SetProperty(j => j.UpdatedAt, completedAt)
                                .SetProperty(j => j.ResultJson, resultJson), ct);

                        if (updated == 0)
                        {
                            await tx.RollbackAsync(ct);
                            var stillExists = await commitDb.SpeakingGradingJobs.AsNoTracking()
                                .AnyAsync(j => j.Id == jobId, ct);
                            if (!stillExists)
                                await CleanupOrphanedPipelineAnalysisAsync(result.PronunciationAnalysisId, jobUserId, ct);
                            return;
                        }

                        if (submissionId.HasValue)
                        {
                            var (submission, evaluation) = BuildSubmissionAndEvaluation();
                            commitDb.SpeakingSubmissions.Add(submission);
                            commitDb.SpeakingEvaluations.Add(evaluation);

                            var summary = await commitDb.PronunciationDiagnosticSummaries
                                .SingleOrDefaultAsync(s => s.AnalysisId == result.PronunciationAnalysisId, ct);
                            if (summary is not null)
                                summary.SubmissionId = submission.Id;

                            if (learningEvent is not null)
                                await outboxContext!.PublishEndpoint.Publish(learningEvent, ct);

                            await commitDb.SaveChangesAsync(ct);
                        }

                        await tx.CommitAsync(ct);
                        return;
                    }
                    catch (DbUpdateConcurrencyException)
                    {
                        // Job was deleted concurrently; transaction and Outbox rolled back cleanly.
                        return;
                    }
                    catch (Exception ex) when (attempt < 3 && SpeakingMessagingConfiguration.IsTransientDbException(ex) && !ct.IsCancellationRequested)
                    {
                        logger.LogWarning(ex,
                            "Transient DB error committing speaking grading job {JobId} (attempt {Attempt}/3); retrying",
                            jobId, attempt);
                        await Task.Delay(TimeSpan.FromMilliseconds(50 * attempt * attempt), ct);
                    }
                }
            }

            if (submissionId.HasValue)
            {
                var (submission, evaluation) = BuildSubmissionAndEvaluation();
                db.SpeakingSubmissions.Add(submission);
                db.SpeakingEvaluations.Add(evaluation);

                var summary = await db.PronunciationDiagnosticSummaries
                    .SingleOrDefaultAsync(s => s.AnalysisId == result.PronunciationAnalysisId, ct);
                if (summary is not null)
                    summary.SubmissionId = submission.Id;
            }

            job.PronunciationAnalysisId = result.PronunciationAnalysisId;
            job.SubmissionId = submissionId;
            job.Status = "completed";
            job.CompletedAt = completedAt;
            job.UpdatedAt = completedAt;
            job.ResultJson = resultJson;

            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return; }

            if (learningEvent is not null)
                await bus.Publish(learningEvent, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Async speaking grading job {JobId} failed", jobId);
            try
            {
                var failedAt = clock.GetUtcNow();
                var errorMessage = ex is SpeakingPipelineException spEx
                    ? spEx.Message
                    : "Speaking grading failed or timed out. No result was fabricated; please retry.";

                // Clear any staged entities from the failed try block so SpeakingSubmission/SpeakingEvaluation
                // or failed pipeline changes can NEVER leak into the "failed" status update.
                db.ChangeTracker.Clear();

                if (db.Database.IsRelational())
                {
                    await db.SpeakingGradingJobs
                        .Where(j => j.Id == jobId && j.Status == "processing")
                        .ExecuteUpdateAsync(setters => setters
                            .SetProperty(j => j.Status, "failed")
                            .SetProperty(j => j.Error, errorMessage)
                            .SetProperty(j => j.UpdatedAt, failedAt)
                            .SetProperty(j => j.CompletedAt, failedAt), ct);
                }
                else
                {
                    var failedJob = await db.SpeakingGradingJobs.SingleOrDefaultAsync(j => j.Id == jobId, ct);
                    if (failedJob is null || failedJob.Status != "processing")
                        return;

                    failedJob.Status = "failed";
                    failedJob.Error = errorMessage;
                    failedJob.UpdatedAt = failedAt;
                    failedJob.CompletedAt = failedAt;
                    await db.SaveChangesAsync(ct);
                }
            }
            catch (DbUpdateConcurrencyException)
            {
                // Job was deleted concurrently (e.g., GDPR erasure).
            }
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(audioObjectKey))
            {
                try { await storage.DeleteAsync(audioObjectKey, CancellationToken.None); }
                catch (Exception ex) { logger.LogDebug(ex, "Failed to cleanup temporary job audio {Key}", audioObjectKey); }
            }
        }
    }

    private async Task CleanupOrphanedPipelineAnalysisAsync(Guid analysisId, Guid userId, CancellationToken ct)
    {
        try
        {
            if (scopeFactory is not null)
            {
                await using var cleanupScope = scopeFactory.CreateAsyncScope();
                var cleanupDb = cleanupScope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
                cleanupScope.ServiceProvider.GetService<IPronunciationAudioStore>()?.Delete(analysisId);
                var storageKey = await cleanupDb.PronunciationAnalyses
                    .AsNoTracking()
                    .Where(a => a.Id == analysisId && a.UserId == userId)
                    .Select(a => a.StorageObjectKey)
                    .SingleOrDefaultAsync(ct);
                if (!string.IsNullOrWhiteSpace(storageKey))
                    await storage.DeleteAsync(storageKey, CancellationToken.None);
                if (cleanupDb.Database.IsRelational())
                {
                    await cleanupDb.PronunciationDiagnosticSummaries
                        .Where(s => s.AnalysisId == analysisId && s.UserId == userId)
                        .ExecuteDeleteAsync(ct);
                    await cleanupDb.PronunciationAnalyses
                        .Where(a => a.Id == analysisId && a.UserId == userId)
                        .ExecuteDeleteAsync(ct);
                    return;
                }
            }

            db.ChangeTracker.Clear();
            var summaries = await db.PronunciationDiagnosticSummaries
                .Where(s => s.AnalysisId == analysisId && s.UserId == userId)
                .ToListAsync(ct);
            if (summaries.Count > 0) db.PronunciationDiagnosticSummaries.RemoveRange(summaries);
            var analysis = await db.PronunciationAnalyses
                .SingleOrDefaultAsync(a => a.Id == analysisId && a.UserId == userId, ct);
            if (analysis is not null) db.PronunciationAnalyses.Remove(analysis);
            if (summaries.Count > 0 || analysis is not null)
                await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Failed to cleanup orphaned pronunciation analysis {AnalysisId} after job deletion", analysisId);
        }
    }
}

public sealed class SpeakingGradingJobConsumerDefinition : ConsumerDefinition<SpeakingGradingJobConsumer>
{
    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<SpeakingGradingJobConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        // Deliberately opt out of endpoint-wide UseEntityFrameworkOutbox<SpeakingDbContext>:
        // SpeakingGradingJobConsumer writes "processing" before multi-minute Whisper/ENS3/LLM grading.
        SpeakingMessagingConfiguration.ConfigureRetry(endpointConfigurator);
    }
}

public static class SpeakingGradingJobFeature
{
    private static readonly string[] ValidAccents = ["us", "uk", "au"];

    public static void MapSpeakingJobs(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/speaking")
            .RequireAuthorization(policy => policy.RequireAuthenticatedUser().RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin));

        group.MapPost("/grade/async", SubmitAsyncHandler)
            .Accepts<SpeakingSubmitForm>("multipart/form-data")
            .DisableAntiforgery();

        group.MapGet("/jobs", ListJobsHandler);
        group.MapGet("/jobs/{jobId:guid}", GetJobHandler);
    }

    public static async Task<IResult> SubmitAsyncHandler(
        [FromForm] SpeakingSubmitForm submitForm,
        [FromServices] IUserContext user,
        [FromServices] SpeakingDbContext db,
        [FromServices] ISpeakingObjectStorage storage,
        [FromServices] IPublishEndpoint bus,
        [FromServices] TimeProvider clock,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (user.UserId == Guid.Empty) return Results.Unauthorized();
        if (submitForm.Speech is null || submitForm.Speech.Length == 0)
            return Results.Problem("Provide an audio recording.", statusCode: 422);

        var accentRaw = httpContext.Request.HasFormContentType
            ? httpContext.Request.Form["accent"].FirstOrDefault()
            : null;
        var accent = string.IsNullOrWhiteSpace(accentRaw) ? "us" : accentRaw.Trim().ToLowerInvariant();
        if (!ValidAccents.Contains(accent))
            return Results.Problem("Choose an accent from us, uk, or au.", statusCode: 422);

        if (submitForm.ExamId != Guid.Empty &&
            !await db.SpeakingExams.AsNoTracking().AnyAsync(e => e.Id == submitForm.ExamId, ct))
        {
            return Results.NotFound(new { message = "Exam not found", examId = submitForm.ExamId });
        }

        StoredObjectInfo stored;
        try
        {
            stored = await storage.UploadAsync(submitForm.Speech, user.UserId, ct);
        }
        catch (InvalidDataException ex)
        {
            return Results.Problem(ex.Message, statusCode: 422);
        }

        var now = clock.GetUtcNow();
        var job = new SpeakingGradingJob
        {
            Id = Guid.NewGuid(),
            UserId = user.UserId,
            ExamId = submitForm.ExamId == Guid.Empty ? null : submitForm.ExamId,
            Mode = "free_speech",
            Accent = accent,
            TimeSpentSeconds = submitForm.TimeSpentSeconds,
            AudioObjectKey = stored.StorageObjectKey,
            Status = "queued",
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.SpeakingGradingJobs.Add(job);
        await db.SaveChangesAsync(ct);

        await bus.Publish(new SpeakingGradingJobRequested(job.Id), ct);
        await db.SaveChangesAsync(ct);

        return Results.Accepted($"/api/speaking/jobs/{job.Id}", new
        {
            jobId = job.Id,
            status = job.Status,
            pollUrl = $"/api/speaking/jobs/{job.Id}",
            createdAt = job.CreatedAt,
        });
    }

    public static async Task<IResult> GetJobHandler(
        Guid jobId,
        IUserContext user,
        SpeakingDbContext db,
        CancellationToken ct)
    {
        if (user.UserId == Guid.Empty) return Results.Unauthorized();
        var job = await db.SpeakingGradingJobs.AsNoTracking()
            .SingleOrDefaultAsync(j => j.Id == jobId && j.UserId == user.UserId, ct);
        if (job is null) return Results.NotFound();

        return Results.Ok(new
        {
            job.Id,
            job.ExamId,
            job.SubmissionId,
            job.PronunciationAnalysisId,
            job.Mode,
            job.Accent,
            job.Status,
            job.Error,
            job.CreatedAt,
            job.UpdatedAt,
            job.CompletedAt,
            result = job.ResultJson is null ? (JsonElement?)null : JsonSerializer.Deserialize<JsonElement>(job.ResultJson),
        });
    }

    public static async Task<IResult> ListJobsHandler(
        IUserContext user,
        SpeakingDbContext db,
        CancellationToken ct)
    {
        if (user.UserId == Guid.Empty) return Results.Unauthorized();
        var jobs = await db.SpeakingGradingJobs.AsNoTracking()
            .Where(j => j.UserId == user.UserId)
            .OrderByDescending(j => j.CreatedAt)
            .Take(20)
            .Select(j => new
            {
                j.Id,
                j.ExamId,
                j.SubmissionId,
                j.PronunciationAnalysisId,
                j.Status,
                j.Error,
                j.CreatedAt,
                j.CompletedAt,
            })
            .ToListAsync(ct);
        return Results.Ok(new { data = jobs });
    }
}
