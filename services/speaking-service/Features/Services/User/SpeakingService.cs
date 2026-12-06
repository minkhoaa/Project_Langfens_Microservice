using System.Text.Json;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Speaking;
using Shared.PublicContracts.Contracts.Taxonomy;
using Shared.PublicContracts.Events;
using speaking_service.Contracts;
using speaking_service.Domains.Entities;
using speaking_service.Features.Pronunciation;
using speaking_service.Features.Services.Helper;
using speaking_service.Infrastructure.Persistence;

namespace speaking_service.Features.Services.User;


public interface ISpeakingService
{
    Task<IResult> SpeakingSubmit(SpeakingSubmitForm submitForm, CancellationToken token);
    Task<SpeakingFinalResult> FinalizeAsync(IFormFile audio, Guid? examId, string mode, string reference,
        int? timeSpentSeconds, bool grade, CancellationToken token);
    Task<IResult> StartSpeakingExam(Guid examId, CancellationToken token);
    Task<IResult> GetExam(Guid examId, CancellationToken token);
    Task<IResult> GetExams(CancellationToken token);
    Task<IResult> GetHistory(CancellationToken token);
    Task<IResult> GetHistoryInDetail(Guid submissionId, Guid? evaluationId, CancellationToken token);
}

public class SpeakingService(SpeakingDbContext context, IUserContext user,
    ISpeakingGrader grader, SpeakingAudioPipeline pipeline, TimeProvider clock,
    IPublishEndpoint? bus = null) : ISpeakingService
{
    public async Task<IResult> SpeakingSubmit(SpeakingSubmitForm submitForm, CancellationToken token)
    {
        if (user.UserId == Guid.Empty) return Results.Unauthorized();
        try
        {
            var result = await FinalizeAsync(submitForm.Speech, submitForm.ExamId, "free_speech", "",
                submitForm.TimeSpentSeconds, grade: true, submitForm.Accent ?? "us", token);
            return Results.Ok(new ApiResultDto(true, "Submitted", new
            {
                id = result.SubmissionId,
                res = result.Grade,
                result.PronunciationAnalysisId,
                result.PronunciationStatus,
            }));
        }
        catch (SpeakingPipelineException ex) when (ex.StatusCode == 404)
        {
            return Results.NotFound(new ApiResultDto(false, ex.Message, new { examId = submitForm.ExamId }));
        }
        catch (SpeakingPipelineException ex)
        {
            var extensions = new Dictionary<string, object?> { ["code"] = ex.Code };
            if (ex.PronunciationAnalysisId is { } analysisId)
                extensions["pronunciationAnalysisId"] = analysisId;
            return Results.Problem(ex.Message, statusCode: ex.StatusCode, extensions: extensions);
        }
    }

    public Task<SpeakingFinalResult> FinalizeAsync(IFormFile audio, Guid? examId, string mode, string reference,
        int? timeSpentSeconds, bool grade, CancellationToken token) =>
        FinalizeAsync(audio, examId, mode, reference, timeSpentSeconds, grade, "us", token);

    public async Task<SpeakingFinalResult> FinalizeAsync(IFormFile audio, Guid? examId, string mode, string reference,
        int? timeSpentSeconds, bool grade, string accent, CancellationToken token)
    {
        SpeakingExam? exam = null;
        if (examId.HasValue)
        {
            exam = await context.SpeakingExams.AsNoTracking().SingleOrDefaultAsync(e => e.Id == examId, token)
                ?? throw new SpeakingPipelineException(404, "exam_not_found", "Exam not found");
        }

        var task = exam?.TaskText;
        if (task is null && grade)
            task = mode == "read_aloud" ? "Read the supplied reference aloud." : "Speak in English about a topic of your choice.";

        var result = await pipeline.RunAsync(audio, user.UserId, mode, reference, task, accent, token);
        Guid? submissionId = null;
        if (exam is not null)
        {
            var submission = new SpeakingSubmission
            {
                UserId = user.UserId,
                ExamId = exam.Id,
                TaskTextSnapshot = exam.TaskText,
                TranscriptRaw = result.Transcript,
                TranscriptNormalized = result.Transcript,
                ExamType = exam.ExamType,
                WordCount = result.Grade!.Response.WordCount,
                Level = exam.Level,
                TimeSpentSeconds = timeSpentSeconds,
                SubmittedAt = clock.GetUtcNow().UtcDateTime,
                PronunciationAnalysisId = result.PronunciationAnalysisId,
            };
            context.SpeakingSubmissions.Add(submission);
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
            context.SpeakingEvaluations.Add(evaluation);

            var summary = await context.PronunciationDiagnosticSummaries
                .SingleOrDefaultAsync(s => s.AnalysisId == result.PronunciationAnalysisId, token);
            if (summary is not null)
                summary.SubmissionId = submission.Id;

            if (bus is not null)
            {
                await bus.Publish(new LearningActivityCompletedEvent(
                    Guid.NewGuid(),
                    user.UserId,
                    "SPEAKING",
                    "SPEAKING_EXAM_SUBMISSION",
                    submission.Id,
                    score.OverallBand,
                    9.0,
                    EvidenceSource.LlmRubric,
                    LangfensTaxonomy.RubricPrefix + "speaking",
                    null,
                    clock.GetUtcNow().UtcDateTime), token);
            }

            await context.SaveChangesAsync(token);
            submissionId = submission.Id;
        }

        if (result.Grade?.Response is not null)
            result.Grade.Response.RawLlmJson = null;

        return new(submissionId, result.PronunciationAnalysisId, result.PronunciationStatus,
            result.Transcript, result.Grade?.Response, result.Pronunciation);
    }

    public async Task<IResult> StartSpeakingExam(Guid examId, CancellationToken token)
    {
        var userId = user.UserId;
        var response = await context.SpeakingExams.AsNoTracking()
                           .Where(x => x.Id == examId)
                           .Select(x =>
                               new StartSpeakingExamResponse(x.Id, x.Title, x.TaskText, x.Tags, x.ImageUrl, x.CreatedAt,
                                   x.CreatedBy, userId))
                           .FirstOrDefaultAsync(token);
        if (response is null)
            return Results.NotFound(new ApiResultDto(false, "Exam not found", new { examId }));
        return Results.Ok(new ApiResultDto(true, "Start successfully", response));
    }

    public async Task<IResult> GetExam(Guid examId, CancellationToken token)
    {
        var row = await context.SpeakingExams.AsNoTracking()
            .Where(x => x.Id == examId)
            .Select(x => new
            {
                x.Id, x.Title, x.TaskText, x.ExamType, x.Level, x.Tags, x.ImageUrl,
                x.CreatedAt, x.CreatedBy,
                AttemptCount = x.SpeakingSubmissions.Count()
            })
            .FirstOrDefaultAsync(token);

        if (row is null)
            return Results.NotFound(new ApiResultDto(false, "Exam not found", new { examId }));

        var exam = SpeakingCatalogMapper.ToResponse(
            row.Id, row.Title, row.TaskText, row.ExamType, row.Level, row.Tags,
            row.ImageUrl, row.CreatedAt, row.CreatedBy, row.AttemptCount);
        return Results.Ok(new ApiResultDto(true, "Fetched exam successfully", exam));
    }

    public async Task<IResult> GetExams(CancellationToken token)
    {
        var rows = await context.SpeakingExams.AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new
            {
                x.Id, x.Title, x.TaskText, x.ExamType, x.Level, x.Tags, x.ImageUrl,
                x.CreatedAt, x.CreatedBy,
                AttemptCount = x.SpeakingSubmissions.Count()
            })
            .ToListAsync(token);

        var exams = rows.Select(x => SpeakingCatalogMapper.ToResponse(
            x.Id, x.Title, x.TaskText, x.ExamType, x.Level, x.Tags,
            x.ImageUrl, x.CreatedAt, x.CreatedBy, x.AttemptCount)).ToList();

        return Results.Ok(new ApiResultDto(true, "Fetched exams successfully", exams));
    }

    public async Task<IResult> GetHistory(CancellationToken token)
    {
        var userId = user.UserId;
        var history = await context.SpeakingSubmissions.AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.SubmittedAt)
            .Select(x => new SpeakingHistoryItem(
                x.Id,
                x.ExamId,
                x.SpeakingExam != null ? x.SpeakingExam.Title : x.TaskTextSnapshot,
                x.TaskTextSnapshot,
                x.ExamType,
                x.Level,
                x.SpeakingExam != null ? x.SpeakingExam.Tags : null,
                x.TimeSpentSeconds,
                x.SubmittedAt,
                context.SpeakingEvaluations
                    .Where(e => e.SubmissionId == x.Id)
                    .OrderByDescending(e => e.CreatedAt)
                    .Select(e => e.OverallBand)
                    .FirstOrDefault()
            ))
            .ToListAsync(token);

        return Results.Ok(new ApiResultDto(true, "Fetched speaking history successfully", history));
    }







    public async Task<IResult> GetHistoryInDetail(Guid submissionId, Guid? evaluationId, CancellationToken token)
    {
        var userId = user.UserId;
        var query = context.SpeakingEvaluations.AsNoTracking()
            .Include(k => k.SpeakingSubmission)
            .Where(k => k.SubmissionId == submissionId && k.SpeakingSubmission.UserId == userId);
        if (evaluationId is not null)
            query = query.Where(p => p.Id == evaluationId);
        else
            query = query.OrderByDescending(p => p.CreatedAt);

        var evaluation = await query.FirstOrDefaultAsync(token);
        if (evaluation is null)
            return Results.NotFound(new ApiResultDto(false, "Evaluation not found", new { submissionId, evaluationId }));

        var suggestions = new List<string>();
        if (!string.IsNullOrWhiteSpace(evaluation.SuggestionsJson))
        {
            try
            {
                suggestions = JsonSerializer.Deserialize<List<string>>(evaluation.SuggestionsJson) ?? new List<string>();
            }
            catch (JsonException)
            {
                // Keep suggestions empty if parsing fails.
            }
        }

        var analysisId = evaluation.SpeakingSubmission.PronunciationAnalysisId;
        string? pronunciationStatus = null;
        if (analysisId.HasValue)
        {
            var now = clock.GetUtcNow();
            pronunciationStatus = await context.PronunciationAnalyses.AsNoTracking()
                .Where(a => a.Id == analysisId && a.UserId == userId && a.ExpiresAt > now)
                .Select(a => a.Status).SingleOrDefaultAsync(token);
        }

        var result = new SpeakingGradeResponse
        {
            SubmissionId = evaluation.SubmissionId,
            PronunciationAnalysisId = analysisId,
            PronunciationStatus = pronunciationStatus,
            TaskText = evaluation.SpeakingSubmission.TaskTextSnapshot,
            TranscriptRaw = evaluation.SpeakingSubmission.TranscriptRaw,
            TranscriptNormalized = evaluation.SpeakingSubmission.TranscriptNormalized,
            WordCount = evaluation.SpeakingSubmission.WordCount,
            OverallBand = evaluation.OverallBand,
            FluencyAndCoherence = new CriterionScore
            {
                Band = evaluation.FluencyAndCoherenceBand,
                Comment = evaluation.FluencyAndCoherenceComment
            },
            LexicalResource = new CriterionScore
            {
                Band = evaluation.LexicalResourceBand,
                Comment = evaluation.LexicalResourceComment
            },
            GrammaticalRangeAndAccuracy = new CriterionScore
            {
                Band = evaluation.GrammaticalRangeAndAccuracyBand,
                Comment = evaluation.GrammaticalRangeAndAccuracyComment
            },
            Pronunciation = new CriterionScore
            {
                Band = evaluation.PronunciationBand,
                Comment = evaluation.PronunciationComment
            },
            Suggestions = suggestions,
            ImprovedAnswer = evaluation.ImprovedAnswer,
            Model = evaluation.Model,
            ModelProvider = evaluation.Provider,
            GradedAt = evaluation.CreatedAt,
            RawLlmJson = null
        };

        return Results.Ok(new ApiResultDto(true, "Fetched speaking detail successfully", result));
    }

}
