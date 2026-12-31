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
    Task<IResult> CancelGradingJob(Guid jobId, CancellationToken token);
    Task<IResult> GetRevisions(Guid submissionId, CancellationToken token);
    Task<ExecutedWritingGrade> ExecuteGradingForUserAsync(
        Guid userId,
        WritingSubmissionRequest request,
        CancellationToken token,
        Guid? gradingJobId = null,
        Guid? expectedJobVersion = null);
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

        if (request.RequestId.HasValue && request.RequestId.Value != Guid.Empty)
        {
            var existingJob = await _context.WritingGradingJobs.AsNoTracking()
                .FirstOrDefaultAsync(x => x.UserId == userId && x.RequestId == request.RequestId.Value, token);
            if (existingJob is not null)
            {
                var existingPollUrl = $"/api/writing/jobs/{existingJob.Id}";
                return Results.Accepted(existingPollUrl, new ApiResultDto(true, "Accepted",
                    new WritingGradingJobAcceptedDto(existingJob.Id, existingJob.Status, existingPollUrl, existingJob.CreatedAt)));
            }
        }

        var taskType = ResolveTaskType(exam.ExamType, request.TaskType);
        var job = new WritingGradingJob
        {
            UserId = userId,
            RequestId = request.RequestId is { } rid && rid != Guid.Empty ? rid : null,
            ExamId = exam.Id,
            ParentSubmissionId = request.ParentSubmissionId,
            TaskType = taskType,
            Status = "PENDING",
            RequestJson = JsonSerializer.Serialize(request),
            AttemptCount = 0,
            MaxAttempts = 3,
            Version = Guid.NewGuid(),
            CreatedAt = DateTime.UtcNow,
        };
        await _context.WritingGradingJobs.AddAsync(job, token);
        try
        {
            await _context.SaveChangesAsync(token);
        }
        catch (DbUpdateException) when (job.RequestId.HasValue)
        {
            _context.ChangeTracker.Clear();
            var existingJob = await _context.WritingGradingJobs.AsNoTracking()
                .FirstOrDefaultAsync(x => x.UserId == userId && x.RequestId == job.RequestId.Value, token);
            if (existingJob is null) throw;
            var existingPollUrl = $"/api/writing/jobs/{existingJob.Id}";
            return Results.Accepted(existingPollUrl, new ApiResultDto(true, "Accepted",
                new WritingGradingJobAcceptedDto(existingJob.Id, existingJob.Status, existingPollUrl, existingJob.CreatedAt)));
        }
        _jobQueue.TrySignal(job.Id);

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

        return Results.Ok(new ApiResultDto(true, "Fetched grading job", MapJobStatusDto(job)));
    }

    public async Task<IResult> CancelGradingJob(Guid jobId, CancellationToken token)
    {
        var job = await _context.WritingGradingJobs
            .FirstOrDefaultAsync(x => x.Id == jobId, token);
        if (job is null)
            return Results.NotFound(new ApiResultDto(false, "Grading job not found", new { jobId }));

        if (job.UserId != _user.UserId && !_user.User.IsInRole(Roles.Admin))
            return Results.Forbid();

        if (job.Status == "CANCELLED")
            return Results.Ok(new ApiResultDto(true, "Grading job already cancelled", MapJobStatusDto(job)));

        if (job.Status != "PENDING")
        {
            return Results.Conflict(new ApiResultDto(
                false,
                $"Grading job is currently {job.Status} and can no longer be cancelled.",
                MapJobStatusDto(job)));
        }

        var now = DateTime.UtcNow;
        var nextVersion = Guid.NewGuid();
        if (_context.Database.IsRelational())
        {
            var updated = await _context.WritingGradingJobs
                .Where(x => x.Id == jobId && x.Status == "PENDING" && x.Version == job.Version)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Status, "CANCELLED")
                    .SetProperty(x => x.CompletedAt, now)
                    .SetProperty(x => x.LeaseUntilUtc, (DateTime?)null)
                    .SetProperty(x => x.NextRetryAtUtc, (DateTime?)null)
                    .SetProperty(x => x.ErrorMessage, "Cancelled by user.")
                    .SetProperty(x => x.Version, nextVersion), token);
            if (updated == 0)
            {
                var reloaded = await _context.WritingGradingJobs.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == jobId, token);
                return Results.Conflict(new ApiResultDto(
                    false,
                    $"Grading job is currently {reloaded?.Status ?? "PROCESSING"} and can no longer be cancelled.",
                    reloaded is not null ? MapJobStatusDto(reloaded) : null!));
            }
            job.Status = "CANCELLED";
            job.CompletedAt = now;
            job.LeaseUntilUtc = null;
            job.NextRetryAtUtc = null;
            job.ErrorMessage = "Cancelled by user.";
            job.Version = nextVersion;
        }
        else
        {
            job.Status = "CANCELLED";
            job.CompletedAt = now;
            job.LeaseUntilUtc = null;
            job.NextRetryAtUtc = null;
            job.ErrorMessage = "Cancelled by user.";
            job.Version = nextVersion;
            try
            {
                await _context.SaveChangesAsync(token);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Results.Conflict(new ApiResultDto(
                    false,
                    "Grading job state changed concurrently and could not be cancelled.",
                    MapJobStatusDto(job)));
            }
        }

        return Results.Ok(new ApiResultDto(true, "Grading job cancelled", MapJobStatusDto(job)));
    }

    private static WritingGradingJobStatusDto MapJobStatusDto(WritingGradingJob job)
    {
        WritingGradeResponse? result = null;
        if (!string.IsNullOrWhiteSpace(job.ResultJson))
        {
            try
            {
                result = JsonSerializer.Deserialize<WritingGradeResponse>(job.ResultJson);
            }
            catch (JsonException) { /* keep null */ }
        }

        return new WritingGradingJobStatusDto(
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
            Result: result,
            AttemptCount: job.AttemptCount,
            MaxAttempts: job.MaxAttempts
        );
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
        Guid userId,
        WritingSubmissionRequest request,
        CancellationToken token,
        Guid? gradingJobId = null,
        Guid? expectedJobVersion = null)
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

        // C04/C05 idempotency pre-check: if a submission linked to this durable job already exists,
        // never invoke the AI grader a second time — return the existing result and finalize the job.
        if (gradingJobId.HasValue)
        {
            var existingGrade = await TryLoadExistingJobGradeAsync(gradingJobId.Value, exam, token);
            if (existingGrade is not null)
                return existingGrade;
        }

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
            GradingJobId = gradingJobId,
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
        res.EnvelopeContract = res.Envelope?.ToContract();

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

        var gradeResponse = BuildGradeResponse(submission, exam, evaluation, revisionDiff, arithmeticCheck);

        // C04/C05 atomic persistence: for durable async jobs, commit WritingSubmission (unique GradingJobId),
        // WritingEvaluation, Outbox events, AND WritingGradingJob SUCCEEDED transition in ONE atomic transaction.
        // If the worker lost its lease/version or another worker already persisted a submission for this job,
        // the entire transaction rolls back so duplicate submissions/evaluations/events can never be committed.
        if (gradingJobId.HasValue && _context.Database.IsRelational())
        {
            await using var tx = await _context.Database.BeginTransactionAsync(token);
            try
            {
                var nowUtc = DateTime.UtcNow;
                var resultJson = JsonSerializer.Serialize(gradeResponse);
                var nextVersion = Guid.NewGuid();
                // Fence on Status=="PROCESSING" && Version FIRST so a superseded/cancelled worker rolls back
                // before inserting WritingSubmission/WritingEvaluation or staging any Outbox events.
                var updated = await _context.WritingGradingJobs
                    .Where(j => j.Id == gradingJobId.Value
                        && j.Status == "PROCESSING"
                        && (!expectedJobVersion.HasValue || j.Version == expectedJobVersion.Value))
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(j => j.Status, "SUCCEEDED")
                        .SetProperty(j => j.SubmissionId, submission.Id)
                        .SetProperty(j => j.ResultJson, resultJson)
                        .SetProperty(j => j.ErrorMessage, (string?)null)
                        .SetProperty(j => j.LeaseUntilUtc, (DateTime?)null)
                        .SetProperty(j => j.NextRetryAtUtc, (DateTime?)null)
                        .SetProperty(j => j.CompletedAt, nowUtc)
                        .SetProperty(j => j.Version, nextVersion), token);

                if (updated == 0)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    _context.ChangeTracker.Clear();
                    return new ExecutedWritingGrade(false, null, null, "Writing job claim was superseded or cancelled.", 409);
                }

                await PublishWritingEventsAsync(userId, request, exam, taskType, submission, evaluation, provenanceJson, token);
                await _context.SaveChangesAsync(token);
                await tx.CommitAsync(token);
            }
            catch (DbUpdateException ex) when (IsDuplicateGradingJobException(ex))
            {
                await tx.RollbackAsync(CancellationToken.None);
                _context.ChangeTracker.Clear();
                if (expectedJobVersion.HasValue)
                    return new ExecutedWritingGrade(false, null, null, "Writing job claim was superseded by an existing submission.", 409);
                var recovered = await TryLoadExistingJobGradeAsync(gradingJobId.Value, exam, token);
                if (recovered is not null)
                    return recovered;
                throw;
            }
        }
        else
        {
            if (gradingJobId.HasValue)
            {
                // Non-relational (InMemory test) single-SaveChanges atomic coupling.
                var existingSub = await _context.WritingSubmissions.AsNoTracking()
                    .FirstOrDefaultAsync(s => s.GradingJobId == gradingJobId.Value, token);
                if (existingSub is not null)
                {
                    _context.ChangeTracker.Clear();
                    var recovered = await TryLoadExistingJobGradeAsync(gradingJobId.Value, exam, token);
                    if (recovered is not null)
                        return recovered;
                }

                var job = await _context.WritingGradingJobs.FirstOrDefaultAsync(
                    j => j.Id == gradingJobId.Value
                        && j.Status == "PROCESSING"
                        && (!expectedJobVersion.HasValue || j.Version == expectedJobVersion.Value), token);
                if (job is null)
                {
                    _context.ChangeTracker.Clear();
                    return new ExecutedWritingGrade(false, null, null, "Writing job claim was superseded or cancelled.", 409);
                }

                job.Status = "SUCCEEDED";
                job.SubmissionId = submission.Id;
                job.ResultJson = JsonSerializer.Serialize(gradeResponse);
                job.ErrorMessage = null;
                job.LeaseUntilUtc = null;
                job.NextRetryAtUtc = null;
                job.CompletedAt = DateTime.UtcNow;
                job.Version = Guid.NewGuid();
            }

            await PublishWritingEventsAsync(userId, request, exam, taskType, submission, evaluation, provenanceJson, token);
            await _context.SaveChangesAsync(token);
        }

        res.RawLlmJson = null;
        return new ExecutedWritingGrade(true, res, gradeResponse, null, 200);
    }

    private async Task PublishWritingEventsAsync(
        Guid userId,
        WritingSubmissionRequest request,
        WritingExam exam,
        string taskType,
        WritingSubmission submission,
        WritingEvaluation evaluation,
        string provenanceJson,
        CancellationToken token)
    {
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
    }

    private static bool IsDuplicateGradingJobException(DbUpdateException ex)
    {
        var msg = (ex.InnerException?.Message ?? ex.Message);
        return msg.Contains("IX_writing_submissions_GradingJobId", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("23505", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<ExecutedWritingGrade?> TryLoadExistingJobGradeAsync(
        Guid gradingJobId,
        WritingExam exam,
        CancellationToken token)
    {
        var existingSub = await _context.WritingSubmissions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.GradingJobId == gradingJobId, token);
        if (existingSub is null)
            return null;

        var existingEval = await _context.WritingEvaluations.AsNoTracking()
            .Where(e => e.SubmissionId == existingSub.Id)
            .OrderByDescending(e => e.CreatedAt)
            .FirstOrDefaultAsync(token);
        if (existingEval is null)
            return null;

        var response = BuildGradeResponse(existingSub, exam, existingEval);
        return new ExecutedWritingGrade(true, null, response, null, 200);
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
