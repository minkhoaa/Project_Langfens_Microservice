using System.Text.Json;
using MassTransit;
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
    ILogger<SpeakingGradingJobConsumer> logger) : IConsumer<SpeakingGradingJobRequested>
{
    public async Task Consume(ConsumeContext<SpeakingGradingJobRequested> context)
    {
        var ct = context.CancellationToken;
        var job = await db.SpeakingGradingJobs.SingleOrDefaultAsync(j => j.Id == context.Message.JobId, ct);
        if (job is null || job.Status != "queued") return;

        job.Status = "processing";
        job.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);

        try
        {
            if (string.IsNullOrWhiteSpace(job.AudioObjectKey))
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

            await using var rawStream = await storage.OpenAsync(job.AudioObjectKey, ct);
            using var ms = new MemoryStream();
            await rawStream.CopyToAsync(ms, ct);
            ms.Position = 0;

            var formFile = new FormFile(ms, 0, ms.Length, "speech", Path.GetFileName(job.AudioObjectKey))
            {
                Headers = new HeaderDictionary(),
                ContentType = "audio/webm",
            };

            var result = await pipeline.RunAsync(formFile, job.UserId, job.Mode, job.Reference ?? "", task, job.Accent, ct);
            job.PronunciationAnalysisId = result.PronunciationAnalysisId;

            Guid? submissionId = null;
            if (exam is not null && result.Grade is not null)
            {
                var submission = new SpeakingSubmission
                {
                    UserId = job.UserId,
                    ExamId = exam.Id,
                    TaskTextSnapshot = exam.TaskText,
                    TranscriptRaw = result.Transcript,
                    TranscriptNormalized = result.Transcript,
                    ExamType = exam.ExamType,
                    WordCount = result.Grade.Response.WordCount,
                    Level = exam.Level,
                    TimeSpentSeconds = job.TimeSpentSeconds,
                    SubmittedAt = clock.GetUtcNow().UtcDateTime,
                    PronunciationAnalysisId = result.PronunciationAnalysisId,
                };
                db.SpeakingSubmissions.Add(submission);

                var score = result.Grade.Response;
                var evaluation = grader.MapToEvaluation(new SpeakingGradeResponse
                {
                    SubmissionId = submission.Id,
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
                db.SpeakingEvaluations.Add(evaluation);

                var summary = await db.PronunciationDiagnosticSummaries
                    .SingleOrDefaultAsync(s => s.AnalysisId == result.PronunciationAnalysisId, ct);
                if (summary is not null)
                    summary.SubmissionId = submission.Id;

                submissionId = submission.Id;
                await bus.Publish(new LearningActivityCompletedEvent(
                    Guid.NewGuid(),
                    job.UserId,
                    "SPEAKING",
                    "SPEAKING_EXAM_SUBMISSION",
                    submission.Id,
                    score.OverallBand,
                    9.0,
                    EvidenceSource.LlmRubric,
                    LangfensTaxonomy.RubricPrefix + "speaking",
                    null,
                    clock.GetUtcNow().UtcDateTime), ct);
            }

            if (result.Grade?.Response is not null)
                result.Grade.Response.RawLlmJson = null;

            job.SubmissionId = submissionId;
            job.Status = "completed";
            job.CompletedAt = clock.GetUtcNow();
            job.UpdatedAt = clock.GetUtcNow();
            job.ResultJson = JsonSerializer.Serialize(new
            {
                id = submissionId,
                res = result.Grade,
                result.PronunciationAnalysisId,
                result.PronunciationStatus,
                transcript = result.Transcript,
                pronunciation = result.Pronunciation,
            });
            await db.SaveChangesAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Async speaking grading job {JobId} failed", job.Id);
            job.Status = "failed";
            job.Error = ex is SpeakingPipelineException spEx
                ? spEx.Message
                : "Speaking grading failed or timed out. No result was fabricated; please retry.";
            job.UpdatedAt = clock.GetUtcNow();
            job.CompletedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(job.AudioObjectKey))
            {
                try { await storage.DeleteAsync(job.AudioObjectKey, CancellationToken.None); }
                catch (Exception ex) { logger.LogDebug(ex, "Failed to cleanup temporary job audio {Key}", job.AudioObjectKey); }
            }
        }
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
