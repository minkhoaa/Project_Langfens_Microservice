using System.Text.Json;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Exam.Enums;
using Shared.ExamDto.Contracts.Writing;
using Shared.Security.Roles;
using writing_service.Contracts;
using writing_service.Domains.Entities;
using writing_service.Features.Helper;
using writing_service.Infrastructure.Persistence;

namespace writing_service.Features.Service.User;

public interface IWritingService
{
    Task<IResult> WritingSubmit(WritingSubmissionRequest request, CancellationToken token);
    Task<IResult> StartWritingExam(Guid examId, CancellationToken token);
    Task<IResult> GetExam(Guid examId, CancellationToken token);
    Task<IResult> GetExams(CancellationToken token);
    Task<IResult> GetHistory(CancellationToken token);
    Task<IResult> GetHistoryInDetail(Guid submissionId, Guid? evaluationId, CancellationToken token);

}

public class WritingService : IWritingService
{

    private readonly IUserContext _user;
    private readonly WritingDbContext _context;
    private readonly IWritingGrader _grader;
    private readonly IPublishEndpoint _bus;
    private readonly ILogger<WritingService> _logger;

    public WritingService(
        IUserContext user,
        WritingDbContext context,
        IWritingGrader grader,
        IPublishEndpoint bus,
        ILogger<WritingService> logger
        )
    {

        _user = user;
        _context = context;
        _grader = grader;
        _bus = bus;
        _logger = logger;
    }
    public async Task<IResult> WritingSubmit(WritingSubmissionRequest request,
        CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(request.Answer))
            return Results.BadRequest(new ApiResultDto(false, "Answer is required", null!));

        if (request.Answer.Length > 5000)
            return Results.BadRequest(new ApiResultDto(false, "Answer exceeds maximum length of 5000 characters", null!));

        var userId = _user.UserId;
        var exam = await _context.WritingExams.AsNoTracking()
                       .Where(x => x.Id == request.ExamId)
                       .FirstOrDefaultAsync(token);
        if (exam is null)
            return Results.NotFound(new ApiResultDto(false, "Exam not found", new { examId = request.ExamId }));

        var taskType = exam.ExamType switch
        {
            WritingCategory.WRITING_TASK1 => "TASK_1",
            WritingCategory.WRITING_TASK2 => "TASK_2",
            _ => exam.TaskText is not null && exam.TaskText.Length > 300 ? "TASK_2" : "TASK_1"
        };
        var gradeResult = await _grader.GradeAsync(new ContentSubmission
        {
            Answer = request.Answer,
            Task = exam.TaskText,
            ChartDescription = exam.ChartDescription,
            TaskType = taskType
        }, token);
        var res = gradeResult.Response;
        var raw = gradeResult.Compact;

        var submission = new WritingSubmission
        {
            UserId = userId,
            ExamId = request.ExamId,
            TaskTextSnapshot = exam.TaskText,
            EssayRaw = request.Answer,
            EssayNormalized = request.Answer,
            ExamType = exam.ExamType,
            WordCount = request.Answer.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length,
            Level = exam.Level,
            TimeSpentSeconds = request.TimeSpentSeconds,
            SubmittedAt = DateTime.UtcNow,
        };
        await _context.WritingSubmissions.AddAsync(submission, token);

        res.SubmissionId = submission.Id;
        res.EssayRaw = submission.EssayRaw;
        res.EssayNormalized = submission.EssayNormalized;
        res.WordCount = submission.WordCount;
        res.TaskText = submission.TaskTextSnapshot;
        var evaluation = WritingEvaluationMapper.MapToEvaluation(res, raw);
        _context.WritingEvaluations.Add(evaluation);
        await _context.SaveChangesAsync(token);

        // Publish for async comparison. Failure here does NOT fail the user-facing
        // grading response; the user already has band scores. Comparison is augmentation.
        try
        {
            var compareRequest = new WritingGradeRequestMessage(
                AttemptId: Guid.Empty,            // Flow A has no parent attempt
                UserId: userId,
                QuestionId: request.ExamId,       // Carry exam id for downstream logging only
                Type: QuestionSkill.Writing,
                TaskText: exam.TaskText,
                AnswerText: request.Answer,
                TaskType: taskType,
                SubmissionId: submission.Id        // KEY: tells consumer "row already exists, just add comparison"
            );
            await _bus.Publish(compareRequest, token);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Failed to publish WritingGradeRequestMessage for submission {Id}; comparison will be skipped",
                submission.Id);
        }

        res.RawLlmJson = null;
        return Results.Ok(new ApiResultDto(true, "Submitted", res));
    }

    public async Task<IResult> StartWritingExam(Guid examId, CancellationToken token)
    {
        var userId = _user.UserId;
        var response = await _context.WritingExams.AsNoTracking()
            .Where(x => x.Id == examId)
            .Select(x => new StartWritingExamResponse(
                x.Id, x.Title, x.Slug, x.TaskText, x.Tags, null, x.ImageUrl,
                x.CreatedAt, x.CreatedBy, userId))
            .FirstOrDefaultAsync(token);

        return response is null
            ? Results.NotFound(new ApiResultDto(false, "Exam not found", new { examId }))
            : Results.Ok(new ApiResultDto(true, "Start successfully", response));
    }

    public async Task<IResult> GetExam(Guid examId, CancellationToken token)
    {
        var row = await _context.WritingExams.AsNoTracking()
            .Where(x => x.Id == examId)
            .Select(x => new
            {
                x.Id, x.Title, x.Slug, x.TaskText, x.ExamType, x.Level, x.Tags,
                x.ImageUrl, x.CreatedAt, x.CreatedBy, x.SourceExamId, x.SourceSectionId,
                AttemptCount = x.WritingSubmissions.Count()
            })
            .FirstOrDefaultAsync(token);

        if (row is null)
            return Results.NotFound(new ApiResultDto(false, "Exam not found", new { examId }));

        var exam = WritingCatalogMapper.ToDetailResponse(
            row.Id, row.Title, row.Slug, row.TaskText, row.ExamType, row.Level, row.Tags,
            null, row.ImageUrl, row.CreatedAt, row.CreatedBy, row.SourceExamId, row.SourceSectionId,
            row.AttemptCount);
        return Results.Ok(new ApiResultDto(true, "Fetched exam successfully", exam));
    }

    public async Task<IResult> GetExams(CancellationToken token)
    {
        var rows = await _context.WritingExams.AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new
            {
                x.Id, x.Title, x.TaskText, x.Slug, x.ExamType, x.Level, x.Tags,
                x.ImageUrl, x.CreatedAt, x.CreatedBy, x.SourceExamId,
                AttemptCount = x.WritingSubmissions.Count()
            })
            .ToListAsync(token);

        var exams = rows.Select(x => WritingCatalogMapper.ToListResponse(
            x.Id, x.Title, x.TaskText, x.Slug, x.ExamType, x.Level, x.Tags,
            x.ImageUrl, x.CreatedAt, x.CreatedBy, x.SourceExamId, x.AttemptCount)).ToList();

        return Results.Ok(new ApiResultDto(true, "Fetched exams successfully", exams));
    }

    public async Task<IResult> GetHistory(CancellationToken token)
    {
        var userId = _user.UserId;
        var history = await _context.WritingSubmissions.AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.SubmittedAt)
            .Select(x => new WritingHistoryItem(
                x.Id,
                x.ExamId,
                x.WritingExam != null ? x.WritingExam.Title : x.TaskTextSnapshot,
                x.TaskTextSnapshot,
                x.ExamType,
                x.Level,
                x.WritingExam != null ? x.WritingExam.Tags : null,
                x.TimeSpentSeconds,
                x.SubmittedAt,
                _context.WritingEvaluations
                    .Where(e => e.SubmissionId == x.Id)
                    .OrderByDescending(e => e.CreatedAt)
                    .Select(e => e.OverallBand)
                    .FirstOrDefault()
            ))
            .ToListAsync(token);

        return Results.Ok(new ApiResultDto(true, "Fetched writing history successfully", history));
    }

    public async Task<IResult> GetHistoryInDetail(Guid submissionId, Guid? evaluationId, CancellationToken token)
    {
        var query = _context.WritingEvaluations.AsNoTracking()
            .Include(k => k.WritingSubmission)
                .ThenInclude(s => s.WritingExam)
            .Where(k => k.SubmissionId == submissionId);
        if (evaluationId is not null)
            query = query.Where(p => p.Id == evaluationId);
        else
            query = query.OrderByDescending(p => p.CreatedAt);

        var evaluation = await query.FirstOrDefaultAsync(token);
        if (evaluation is null)
            return Results.NotFound(new ApiResultDto(false, "Evaluation not found", new { submissionId, evaluationId }));

        if (evaluation.WritingSubmission.UserId != _user.UserId && !_user.User.IsInRole(Roles.Admin))
            return Results.Forbid();

        var suggestions = new List<string>();
        if (!string.IsNullOrWhiteSpace(evaluation.SuggestionsJson))
        {
            try
            {
                suggestions = JsonSerializer.Deserialize<List<string>>(evaluation.SuggestionsJson) ?? new List<string>();
            }
            catch (JsonException)
            {
                // If parsing fails, keep suggestions empty.
            }
        }

        var grammarRules = new List<GrammarRuleDto>();
        if (!string.IsNullOrWhiteSpace(evaluation.GrammarRulesJson))
        {
            try
            {
                grammarRules = JsonSerializer.Deserialize<List<GrammarRuleDto>>(evaluation.GrammarRulesJson) ?? new List<GrammarRuleDto>();
            }
            catch (JsonException)
            {
                // If parsing fails, keep grammar rules empty.
            }
        }

        var grammarErrors = new List<GrammarErrorDto>();
        if (!string.IsNullOrWhiteSpace(evaluation.GrammarErrorsJson))
        {
            try
            {
                grammarErrors = JsonSerializer.Deserialize<List<GrammarErrorDto>>(evaluation.GrammarErrorsJson) ?? new List<GrammarErrorDto>();
            }
            catch (JsonException)
            {
                // If parsing fails, keep grammar errors empty.
            }
        }

        var result = new WritingGradeResponse
        {
            SubmissionId = evaluation.SubmissionId,
            TaskText = evaluation.WritingSubmission.TaskTextSnapshot,
            ImageUrl = evaluation.WritingSubmission.WritingExam?.ImageUrl,
            ExamType = evaluation.WritingSubmission.ExamType,
            EssayRaw = evaluation.WritingSubmission.EssayRaw,
            EssayNormalized = evaluation.WritingSubmission.EssayNormalized,
            WordCount = evaluation.WritingSubmission.WordCount,
            OverallBand = evaluation.OverallBand,
            TaskResponse = new CriterionScore { Band = evaluation.TaskResponseBand, Comment = evaluation.TaskResponseComment },
            CoherenceAndCohesion = new CriterionScore { Band = evaluation.CoherenceAndCohesionBand, Comment = evaluation.CoherenceAndCohesionComment },
            LexicalResource = new CriterionScore { Band = evaluation.LexicalResourceBand, Comment = evaluation.LexicalResourceComment },
            GrammaticalRangeAndAccuracy = new CriterionScore { Band = evaluation.GrammaticalRangeAndAccuracyBand, Comment = evaluation.GrammaticalRangeAndAccuracyComment },
            Suggestions = suggestions,
            ImprovedParagraph = evaluation.ImprovedParagraph,
            Model = evaluation.Model,
            ModelProvider = evaluation.Provider,
            GradedAt = evaluation.CreatedAt,
            RawLlmJson = null,
            GrammarRules = grammarRules,
            GrammarErrors = grammarErrors
        };

        return Results.Ok(new ApiResultDto(true, "Fetched writing detail successfully", result));
    }
}
