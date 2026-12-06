using System.Text.Json;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Exam.Enums;
using Shared.ExamDto.Contracts.Writing;
using RagFeedbackEnvelope = Shared.PublicContracts.Contracts.Ai.RagFeedbackEnvelope;
using Shared.PublicContracts.Contracts.Taxonomy;
using Shared.PublicContracts.Events;
using Shared.Security.Roles;
using writing_service.Contracts;
using writing_service.Domains.Entities;
using writing_service.Features.Helper;
using writing_service.Infrastructure.Persistence;

namespace writing_service.Features.Service.User;

public sealed record ExecutedWritingGrade(
    bool Success,
    WritingGradeResponseDto? ResponseDto,
    WritingGradeResponse? Response,
    string? Error,
    int HttpStatus = 200
);

public interface IWritingService
{
    Task<IResult> WritingSubmit(WritingSubmissionRequest request, CancellationToken token);
    Task<IResult> EnqueueAsyncGrade(WritingSubmissionRequest request, CancellationToken token);
    Task<IResult> GetGradingJob(Guid jobId, CancellationToken token);
    Task<IResult> GetRevisions(Guid submissionId, CancellationToken token);
    Task<ExecutedWritingGrade> ExecuteGradingForUserAsync(Guid userId, WritingSubmissionRequest request, CancellationToken token);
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
    private readonly WritingGradingJobQueue _jobQueue;
    private readonly ILogger<WritingService> _logger;

    public WritingService(
        IUserContext user,
        WritingDbContext context,
        IWritingGrader grader,
        IPublishEndpoint bus,
        WritingGradingJobQueue jobQueue,
        ILogger<WritingService> logger)
    {
        _user = user;
        _context = context;
        _grader = grader;
        _bus = bus;
        _jobQueue = jobQueue;
        _logger = logger;
    }

    private static string ResolveTaskType(WritingCategory examType, string? requestedTaskType)
    {
        if (examType == WritingCategory.WRITING_TASK1) return "TASK_1";
        if (examType == WritingCategory.WRITING_TASK2) return "TASK_2";
        if (!string.IsNullOrWhiteSpace(requestedTaskType))
        {
            var normalized = requestedTaskType.Trim().ToUpperInvariant();
            if (normalized is "TASK_1" or "TASK_2") return normalized;
        }
        return "TASK_2";
    }

    public async Task<IResult> WritingSubmit(WritingSubmissionRequest request, CancellationToken token)
    {
        var executed = await ExecuteGradingForUserAsync(_user.UserId, request, token);
        if (!executed.Success || executed.ResponseDto is null)
        {
            return executed.HttpStatus switch
            {
                404 => Results.NotFound(new ApiResultDto(false, executed.Error ?? "Not found", new { examId = request.ExamId })),
                403 => Results.Forbid(),
                _ => Results.BadRequest(new ApiResultDto(false, executed.Error ?? "Invalid submission", null!)),
            };
        }
        return Results.Ok(new ApiResultDto(true, "Submitted", executed.ResponseDto));
    }

    public async Task<IResult> EnqueueAsyncGrade(WritingSubmissionRequest request, CancellationToken token)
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

        if (request.ParentSubmissionId.HasValue)
        {
            var parent = await _context.WritingSubmissions.AsNoTracking()
                .Where(x => x.Id == request.ParentSubmissionId.Value)
                .Select(x => new { x.Id, x.UserId })
                .FirstOrDefaultAsync(token);
            if (parent is null)
                return Results.NotFound(new ApiResultDto(false, "Parent submission not found", new { request.ParentSubmissionId }));
            if (parent.UserId != userId && !_user.User.IsInRole(Roles.Admin))
                return Results.Forbid();
        }

        var taskType = ResolveTaskType(exam.ExamType, request.TaskType);
        var job = new WritingGradingJob
        {
            UserId = userId,
            ExamId = exam.Id,
            ParentSubmissionId = request.ParentSubmissionId,
            TaskType = taskType,
            Status = "PENDING",
            RequestJson = JsonSerializer.Serialize(request),
            CreatedAt = DateTime.UtcNow,
        };
        await _context.WritingGradingJobs.AddAsync(job, token);
        await _context.SaveChangesAsync(token);
        await _jobQueue.EnqueueAsync(job.Id, token);

        var pollUrl = $"/api/writing/jobs/{job.Id}";
        return Results.Accepted(pollUrl, new ApiResultDto(true, "Accepted",
            new WritingGradingJobAcceptedDto(job.Id, job.Status, pollUrl, job.CreatedAt)));
    }

    public async Task<IResult> GetGradingJob(Guid jobId, CancellationToken token)
    {
        var job = await _context.WritingGradingJobs.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == jobId, token);
        if (job is null)
            return Results.NotFound(new ApiResultDto(false, "Grading job not found", new { jobId }));

        if (job.UserId != _user.UserId && !_user.User.IsInRole(Roles.Admin))
            return Results.Forbid();

        WritingGradeResponse? result = null;
        if (!string.IsNullOrWhiteSpace(job.ResultJson))
        {
            try
            {
                result = JsonSerializer.Deserialize<WritingGradeResponse>(job.ResultJson);
            }
            catch (JsonException) { /* keep null */ }
        }

        var dto = new WritingGradingJobStatusDto(
            JobId: job.Id,
            Status: job.Status,
            ExamId: job.ExamId,
            ParentSubmissionId: job.ParentSubmissionId,
            SubmissionId: job.SubmissionId,
            TaskType: job.TaskType,
            Error: job.ErrorMessage,
            CreatedAt: job.CreatedAt,
            StartedAt: job.StartedAt,
            CompletedAt: job.CompletedAt,
            Result: result
        );
        return Results.Ok(new ApiResultDto(true, "Fetched grading job", dto));
    }

    public async Task<IResult> GetRevisions(Guid submissionId, CancellationToken token)
    {
        var seed = await _context.WritingSubmissions.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == submissionId, token);
        if (seed is null)
            return Results.NotFound(new ApiResultDto(false, "Submission not found", new { submissionId }));
        if (seed.UserId != _user.UserId && !_user.User.IsInRole(Roles.Admin))
            return Results.Forbid();

        // Walk back to v1 root
        var rootId = seed.Id;
        var current = seed;
        var guard = 0;
        while (current.ParentSubmissionId.HasValue && guard++ < 50)
        {
            var parent = await _context.WritingSubmissions.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == current.ParentSubmissionId.Value, token);
            if (parent is null) break;
            rootId = parent.Id;
            current = parent;
        }

        // Load user's submissions for the same exam (or chain) and walk forward
        var userSubmissions = await _context.WritingSubmissions.AsNoTracking()
            .Where(x => x.UserId == seed.UserId && x.ExamId == seed.ExamId)
            .OrderBy(x => x.RevisionNumber)
            .ThenBy(x => x.SubmittedAt)
            .ToListAsync(token);

        var byId = userSubmissions.ToDictionary(s => s.Id);
        var childrenByParent = userSubmissions
            .Where(s => s.ParentSubmissionId.HasValue)
            .GroupBy(s => s.ParentSubmissionId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => x.SubmittedAt).ToList());

        var ordered = new List<WritingSubmission>();
        var queue = new Queue<Guid>();
        if (byId.ContainsKey(rootId)) queue.Enqueue(rootId);
        var visited = new HashSet<Guid>();
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            if (!visited.Add(id) || !byId.TryGetValue(id, out var sub)) continue;
            ordered.Add(sub);
            if (childrenByParent.TryGetValue(id, out var children))
            {
                foreach (var child in children) queue.Enqueue(child.Id);
            }
        }

        var subIds = ordered.Select(x => x.Id).ToList();
        var latestBands = await _context.WritingEvaluations.AsNoTracking()
            .Where(e => subIds.Contains(e.SubmissionId))
            .OrderByDescending(e => e.CreatedAt)
            .ToListAsync(token);
        var evalBySub = latestBands
            .GroupBy(e => e.SubmissionId)
            .ToDictionary(g => g.Key, g => g.First());

        var chain = ordered.Select(s =>
        {
            WritingRevisionDiffDto? diff = null;
            if (!string.IsNullOrWhiteSpace(s.RevisionDiffJson))
            {
                try { diff = JsonSerializer.Deserialize<WritingRevisionDiffDto>(s.RevisionDiffJson); }
                catch (JsonException) { /* ignore */ }
            }
            evalBySub.TryGetValue(s.Id, out var ev);
            return new WritingRevisionChainItemDto(
                s.Id,
                s.ParentSubmissionId,
                s.RevisionNumber,
                s.WordCount,
                ev?.OverallBand,
                s.SubmittedAt,
                diff
            );
        }).ToList();

        return Results.Ok(new ApiResultDto(true, "Fetched revision chain", chain));
    }

    public async Task<ExecutedWritingGrade> ExecuteGradingForUserAsync(
        Guid userId, WritingSubmissionRequest request, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(request.Answer))
            return new ExecutedWritingGrade(false, null, null, "Answer is required", 400);

        if (request.Answer.Length > 5000)
            return new ExecutedWritingGrade(false, null, null, "Answer exceeds maximum length of 5000 characters", 400);

        var exam = await _context.WritingExams.AsNoTracking()
            .Where(x => x.Id == request.ExamId)
            .FirstOrDefaultAsync(token);
        if (exam is null)
            return new ExecutedWritingGrade(false, null, null, "Exam not found", 404);

        WritingSubmission? parentSubmission = null;
        WritingEvaluation? parentEvaluation = null;
        if (request.ParentSubmissionId.HasValue)
        {
            parentSubmission = await _context.WritingSubmissions.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == request.ParentSubmissionId.Value, token);
            if (parentSubmission is null)
                return new ExecutedWritingGrade(false, null, null, "Parent submission not found", 404);
            if (parentSubmission.UserId != userId)
                return new ExecutedWritingGrade(false, null, null, "Forbidden", 403);

            parentEvaluation = await _context.WritingEvaluations.AsNoTracking()
                .Where(e => e.SubmissionId == parentSubmission.Id)
                .OrderByDescending(e => e.CreatedAt)
                .FirstOrDefaultAsync(token);
        }

        var taskType = ResolveTaskType(exam.ExamType, request.TaskType);
        var chartDescription = !string.IsNullOrWhiteSpace(exam.ChartDescription)
            ? exam.ChartDescription
            : Task1ArithmeticChecker.BuildFallbackDescription(exam.ChartDataSpecJson);

        var gradeResult = await _grader.GradeAsync(new ContentSubmission
        {
            Answer = request.Answer,
            Task = exam.TaskText,
            ChartDescription = chartDescription,
            TaskType = taskType
        }, token);
        var res = gradeResult.Response;
        var raw = gradeResult.Compact;

        var arithmeticCheck = taskType == "TASK_1"
            ? Task1ArithmeticChecker.Check(request.Answer, exam.ChartDataSpecJson)
            : null;

        var wordCount = request.Answer.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        var submission = new WritingSubmission
        {
            UserId = userId,
            ExamId = request.ExamId,
            TaskTextSnapshot = exam.TaskText,
            EssayRaw = request.Answer,
            EssayNormalized = request.Answer,
            ExamType = exam.ExamType,
            WordCount = wordCount,
            Level = exam.Level,
            TimeSpentSeconds = request.TimeSpentSeconds,
            ParentSubmissionId = parentSubmission?.Id,
            RevisionNumber = parentSubmission is not null ? parentSubmission.RevisionNumber + 1 : 1,
            SubmittedAt = DateTime.UtcNow,
        };
        await _context.WritingSubmissions.AddAsync(submission, token);

        res.SubmissionId = submission.Id;
        res.ParentSubmissionId = submission.ParentSubmissionId;
        res.RevisionNumber = submission.RevisionNumber;
        res.EssayRaw = submission.EssayRaw;
        res.EssayNormalized = submission.EssayNormalized;
        res.WordCount = submission.WordCount;
        res.TaskText = submission.TaskTextSnapshot;
        res.Task1ArithmeticCheck = arithmeticCheck;

        var provenanceJson = JsonSerializer.Serialize(new
        {
            evidenceSource = EvidenceSource.LlmRubric,
            taskType,
            revisionNumber = submission.RevisionNumber,
            task1ArithmeticCheck = arithmeticCheck,
        });

        var evaluation = WritingEvaluationMapper.MapToEvaluation(res, raw, provenanceJson);

        WritingRevisionDiffDto? revisionDiff = null;
        if (parentSubmission is not null)
        {
            revisionDiff = RevisionDiffHelper.ComputeDiff(parentSubmission, parentEvaluation, submission, evaluation);
            submission.RevisionDiffJson = JsonSerializer.Serialize(revisionDiff);
            res.RevisionDiff = revisionDiff;
        }

        _context.WritingEvaluations.Add(evaluation);

        // Publish async comparison + learning activity telemetry via EF Core Outbox
        try
        {
            var compareRequest = new WritingGradeRequestMessage(
                AttemptId: Guid.Empty,
                UserId: userId,
                QuestionId: request.ExamId,
                Type: QuestionSkill.Writing,
                TaskText: exam.TaskText,
                AnswerText: request.Answer,
                TaskType: taskType,
                SubmissionId: submission.Id
            );
            await _bus.Publish(compareRequest, token);

            await _bus.Publish(new LearningActivityCompletedEvent(
                EventId: Guid.NewGuid(),
                UserId: userId,
                Skill: QuestionSkill.Writing,
                ActivityType: taskType,
                SourceId: submission.Id,
                Score: evaluation.OverallBand,
                MaxScore: 9.0,
                EvidenceSource: EvidenceSource.LlmRubric,
                KcTag: null,
                ProvenanceJson: provenanceJson,
                OccurredAtUtc: DateTime.UtcNow
            ), token);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Failed to publish MassTransit events for submission {Id}",
                submission.Id);
        }

        await _context.SaveChangesAsync(token);

        res.RawLlmJson = null;
        var gradeResponse = BuildGradeResponse(submission, exam, evaluation, revisionDiff, arithmeticCheck);
        return new ExecutedWritingGrade(true, res, gradeResponse, null, 200);
    }

    private static WritingGradeResponse BuildGradeResponse(
        WritingSubmission submission,
        WritingExam? exam,
        WritingEvaluation evaluation,
        WritingRevisionDiffDto? revisionDiff = null,
        Task1ArithmeticCheckDto? arithmeticCheck = null)
    {
        var suggestions = new List<string>();
        if (!string.IsNullOrWhiteSpace(evaluation.SuggestionsJson))
        {
            try { suggestions = JsonSerializer.Deserialize<List<string>>(evaluation.SuggestionsJson) ?? new(); }
            catch (JsonException) { }
        }

        var grammarRules = new List<GrammarRuleDto>();
        if (!string.IsNullOrWhiteSpace(evaluation.GrammarRulesJson))
        {
            try { grammarRules = JsonSerializer.Deserialize<List<GrammarRuleDto>>(evaluation.GrammarRulesJson) ?? new(); }
            catch (JsonException) { }
        }

        var grammarErrors = new List<GrammarErrorDto>();
        if (!string.IsNullOrWhiteSpace(evaluation.GrammarErrorsJson))
        {
            try { grammarErrors = JsonSerializer.Deserialize<List<GrammarErrorDto>>(evaluation.GrammarErrorsJson) ?? new(); }
            catch (JsonException) { }
        }

        RagFeedbackEnvelope? envelope = null;
        if (!string.IsNullOrWhiteSpace(evaluation.RagFeedbackJson))
        {
            try { envelope = JsonSerializer.Deserialize<RagFeedbackEnvelope>(evaluation.RagFeedbackJson); }
            catch (JsonException) { }
        }

        if (revisionDiff is null && !string.IsNullOrWhiteSpace(submission.RevisionDiffJson))
        {
            try { revisionDiff = JsonSerializer.Deserialize<WritingRevisionDiffDto>(submission.RevisionDiffJson); }
            catch (JsonException) { }
        }

        if (arithmeticCheck is null && submission.ExamType == WritingCategory.WRITING_TASK1 && exam?.ChartDataSpecJson is not null)
        {
            arithmeticCheck = Task1ArithmeticChecker.Check(submission.EssayRaw, exam.ChartDataSpecJson);
        }

        return new WritingGradeResponse
        {
            SubmissionId = evaluation.SubmissionId,
            ParentSubmissionId = submission.ParentSubmissionId,
            RevisionNumber = submission.RevisionNumber,
            TaskText = submission.TaskTextSnapshot,
            ImageUrl = exam?.ImageUrl,
            ExamType = submission.ExamType,
            EssayRaw = submission.EssayRaw,
            EssayNormalized = submission.EssayNormalized,
            WordCount = submission.WordCount,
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
            GrammarErrors = grammarErrors,
            Envelope = envelope,
            RevisionDiff = revisionDiff,
            Task1ArithmeticCheck = arithmeticCheck,
        };
    }

    public async Task<IResult> StartWritingExam(Guid examId, CancellationToken token)
    {
        var userId = _user.UserId;
        var row = await _context.WritingExams.AsNoTracking()
            .Where(x => x.Id == examId)
            .Select(x => new
            {
                x.Id, x.Title, x.Slug, x.TaskText, x.ExamType, x.Tags, x.ImageUrl, x.CreatedAt, x.CreatedBy
            })
            .FirstOrDefaultAsync(token);

        if (row is null)
            return Results.NotFound(new ApiResultDto(false, "Exam not found", new { examId }));

        var response = WritingCatalogMapper.ToStartResponse(
            row.Id, row.Title, row.Slug, row.TaskText, row.ExamType, row.Tags,
            row.ImageUrl, row.CreatedAt, row.CreatedBy, userId);
        return Results.Ok(new ApiResultDto(true, "Start successfully", response));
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

        var result = BuildGradeResponse(evaluation.WritingSubmission, evaluation.WritingSubmission.WritingExam, evaluation);

        return Results.Ok(new ApiResultDto(true, "Fetched writing detail successfully", result));
    }
}
