using System.Text.Json;
using attempt_service.Contracts.Attempt;
using attempt_service.Domain.Entities;
using attempt_service.Domain.Enums;
using attempt_service.Features.Helpers;
using attempt_service.Features.Helpers.RagExplainer;
using attempt_service.Infrastructure.Persistence;
using Google.Protobuf;
using Google.Protobuf.Collections;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Exam.Enums;
using Shared.ExamDto.Contracts.Exam.InternalExamDto;
using Shared.ExamDto.Contracts.Writing;
using Shared.Grpc.ExamInternal;
using Shared.PublicContracts.Contracts.Taxonomy;
using Shared.PublicContracts.Events;
using attempt_service.Features.Analytics;

namespace attempt_service.Features.Attempt.AttemptEndpoint;

public interface IAttemptService
{
    Task<IResult> StartAttempt(AttemptStartRequest request, CancellationToken token);
    Task<IResult> GetAttemptById(Guid attemptId, CancellationToken token);
    Task<IResult> GetPreviousTurn(Guid examId, CancellationToken token);
    Task<IResult> Autosave(Guid attemptId, AutosaveRequest req, CancellationToken token);
    Task<IResult> Submit(Guid attemptId, CancellationToken token);
    Task<IResult> Submit(Guid attemptId, SubmitRequest? request, CancellationToken token);
    Task<IResult> GetResult(Guid attemptId, CancellationToken token);
    Task<IResult> GetAttemptList(int page, int pageSize, string? status, Guid? examId, CancellationToken token);
    Task<IResult> GetAllAttempts(int page, int pageSize, string? status, Guid? examId, CancellationToken token);
    Task<IResult> GetActiveAttemptStatus(CancellationToken token);
    Task<IResult> GetLatestPlacement(CancellationToken token);
    Task<IResult> GetPlacementCompletionStatus(CancellationToken token);
    Task<IResult> GetPublicExamStats(CancellationToken token);
    Task<IResult> ReviewAnswer(Guid attemptId, Guid questionId, ManualReviewDecisionRequest request, CancellationToken token);
}

public sealed record ManualReviewDecisionRequest(bool Approved, string? Note = null);

public class AttemptService(
    AttemptDbContext context,
    IExamGateway gateway,
    IUserContext user,
    IAnswerKeyBuilder answerKeyBuilder,
    IIndexBuilder indexBuilder,
    IAnswerValidator answerValidator,
    IPlacementWorkflow placementWorkflow,
    IPublishEndpoint publishEndpoint,
    IQuestionGraderFactory questionGraderFactory,
    ISkillRagExplainer ragExplainer,
    ISectionContextLookup sectionContext,
    ILogger<AttemptService>? logger = null,
    IDiagnosticProfileService? diagnosticProfileService = null
) : IAttemptService
{
    public async Task<IResult> StartAttempt(
        AttemptStartRequest request,
        CancellationToken token
    )
    {
        var userId = user.UserId;
        // using GRPC for internal communication
        var existedStartedAttempt = await context.Attempts.AsNoTracking().Where(attempt =>
            attempt.ExamId == request.ExamId
            && attempt.Status == AttemptStatus.Started
            && attempt.UserId == userId).FirstOrDefaultAsync(token);
        if (existedStartedAttempt != null)
        {
            if (existedStartedAttempt.PaperJson is null)
            {
                // Stale STARTED row with no paper snapshot (e.g. cleared during a
                // duplicate-section bugfix). Drop it and fall through to start a
                // fresh attempt below — better than failing the user with 400.
                context.Attempts.Remove(existedStartedAttempt);
                await context.SaveChangesAsync(token);
            }
            else
            {
                try
                {
                    var parsed = AttemptSnapshotReader.Read(existedStartedAttempt.PaperJson.RootElement);
                    using var parsedDoc = parsed.Proto is not null
                        ? JsonDocument.Parse(JsonFormatter.Default!.Format(GrpcSnapshotSanitizer.Sanitize(parsed.Proto))!)
                        : JsonSerializer.SerializeToDocument(InternalExamDto.SnapshotSanitizer.Sanitize(parsed.Dto!));
                    var safeEl = PaperWideNormalizer.NormalizeJsonElement(parsedDoc.RootElement);
                    var deadline = existedStartedAttempt.StartedAt.AddSeconds(existedStartedAttempt.DurationSec);
                    var timeLeft = (int)Math.Max(0, (deadline - DateTime.UtcNow).TotalSeconds);
                    return Results.Ok(new ApiResultDto(true, "Continue your previous attempt",
                        new AttemptStartResponse(
                            existedStartedAttempt.Id,
                            safeEl,
                            existedStartedAttempt.StartedAt,
                            existedStartedAttempt.DurationSec,
                            timeLeft
                            )
                    ));
                }
                catch
                {
                    return Results.Problem("Snapshot is bad", statusCode: StatusCodes.Status500InternalServerError);
                }
            }
        }

        InternalDeliveryExam snapShot;
        try
        {
            snapShot = await gateway.GetExamSnapshotAsync(request.ExamId, token, userId);
        }
        catch (Grpc.Core.RpcException ex) when (ex.StatusCode == Grpc.Core.StatusCode.PermissionDenied)
        {
            return Results.Json(
                new ApiResultDto(false, "You do not have access to this exam.", null!),
                statusCode: StatusCodes.Status403Forbidden);
        }
        var json = JsonFormatter.Default!.Format(GrpcSnapshotSanitizer.Sanitize(snapShot));
        using var doc = JsonDocument.Parse(json!);
        var safeElement = PaperWideNormalizer.NormalizeJsonElement(doc.RootElement);
        var attempt = new Domain.Entities.Attempt
        {
            UserId = userId,
            ExamId = request.ExamId,
            Status = AttemptStatus.Started,
            StartedAt = DateTime.UtcNow,
            DurationSec = snapShot.DurationMin * 60,
            PaperJson = JsonDocument.Parse(JsonFormatter.Default.Format(snapShot)!)
        };
        context.Attempts.Add(attempt);
        await context.SaveChangesAsync(token);
        return Results.Ok(new ApiResultDto(
            true, "Success",
            new AttemptStartResponse(attempt.Id, safeElement,
                attempt.StartedAt,
                attempt.DurationSec,
                (int)Math.Max(0, (attempt.StartedAt.AddSeconds(attempt.DurationSec) - DateTime.UtcNow).TotalSeconds)
            )));
    }
    public async Task<IResult> GetPreviousTurn(Guid examId, CancellationToken token)
    {
        var userId = user.UserId;
        var previousTurn = await context.Attempts.AsNoTracking()
                            .Where(k => k.UserId == userId && k.ExamId == examId
                            && (k.Status == AttemptStatus.Started || k.Status == AttemptStatus.InProgress)
                            ).Select(k => new { attemptId = k.Id, k.CreatedAt, k.Status }).FirstOrDefaultAsync(token);
        if (previousTurn == null)
            return Results.NotFound();
        return Results.Ok(new ApiResultDto(true, "Continue your previous", previousTurn));
    }
    public async Task<IResult> GetAttemptById(
        Guid attemptId,
        CancellationToken token)
    {
        var userId = user.UserId;

        var attempts = await context.Attempts.AsNoTracking()
            .Where(x => x.Id == attemptId && x.UserId == userId)
            .FirstOrDefaultAsync(token);
        // validate attempt
        if (attempts == null)
            return Results.NotFound(new ApiResultDto(false, "Not found", null!));
        if (attempts.PaperJson is null)
            return Results.NotFound(new ApiResultDto(false, "Not found snapshot", null!));
        try
        {
            // Parse stored snapshot, sanitize, and re-serialize
            var parsed = AttemptSnapshotReader.Read(attempts.PaperJson.RootElement);
            using var doc = parsed.Proto is not null
                ? JsonDocument.Parse(JsonFormatter.Default!.Format(GrpcSnapshotSanitizer.Sanitize(parsed.Proto))!)
                : JsonSerializer.SerializeToDocument(InternalExamDto.SnapshotSanitizer.Sanitize(parsed.Dto!));
            var safeEl = PaperWideNormalizer.NormalizeJsonElement(doc.RootElement);

            var answer = await context.AttemptAnswers.AsNoTracking()
                .Where(x => x.AttemptId == attempts.Id)
                .Select(x => new AnswerItem(x.QuestionId, x.SectionId, x.SelectedOptionIds, x.TextAnswer))
                .ToListAsync(token);
            var deadline = attempts.StartedAt.AddSeconds(attempts.DurationSec);
            var timeLeftSec = (int)Math.Max(0, (deadline - DateTime.UtcNow).TotalSeconds);
            return Results.Ok(new ApiResultDto(true, "Success", new AttemptGetResponse(
                attempts.Id,
                attempts.Status,
                safeEl,
                answer,
                attempts.StartedAt,
                timeLeftSec
            )));
        }
        catch
        {
            return Results.Problem("Snapshot is bad", statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    public async Task<IResult> Autosave(
        Guid attemptId,
        AutosaveRequest req,
        CancellationToken token)
    {
        var userId = user.UserId;
        var attempt = await context.Attempts.FirstOrDefaultAsync(x => x.Id == attemptId && x.UserId == userId,
            cancellationToken: token);
        if (attempt == null)
            return Results.NotFound(new ApiResultDto(false, "Not found existed attempt", null!));
        var deadline = attempt.StartedAt.AddSeconds(attempt.DurationSec);
        var timeLeftSec = (int)Math.Max(0, (deadline - DateTime.UtcNow).TotalSeconds);
        if (timeLeftSec <= 0)
        {
            if (attempt.Status is AttemptStatus.Started or AttemptStatus.InProgress)
            {
                attempt.Status = AttemptStatus.Expired;
                await context.SaveChangesAsync(token);
            }

            return Results.Conflict(new ApiResultDto(false, "Expired", null!));
        }

        if (attempt.Status is AttemptStatus.Submitted or AttemptStatus.Graded)
            return Results.Conflict(new ApiResultDto(false, "Attempt is already submitted", null!));
        if (attempt.PaperJson is null)
            return Results.Problem("Snapshot missing", statusCode: StatusCodes.Status500InternalServerError);

        // Parse snapshot to build question index for autosave
        Dictionary<Guid, QMeta> index;
        try
        {
            var snapshot = AttemptSnapshotReader.Read(attempt.PaperJson.RootElement);
            index = snapshot.Proto is not null
                ? indexBuilder.BuildIndexFromProto(snapshot.Proto)
                : indexBuilder.BuildIndexFromDto(snapshot.Dto!);
        }
        catch
        {
            return Results.Problem("Bad snapshot scheme", statusCode: StatusCodes.Status500InternalServerError);
        }

        var incoming = req.Answers ?? new List<AnswerItem>();
        if (incoming.Count == 0)
            return Results.Ok(new ApiResultDto(true, "No changes", null!));
        var rejected = new List<string>();
        if (index.Count == 0)
            return Results.Problem("Snapshot index is empty", statusCode: StatusCodes.Status500InternalServerError);
        foreach (var ans in incoming)
        {
            var err = answerValidator.Validate(ans, index);
            if (err != null) rejected.Add(err);
        }

        if (rejected.Count > 0)
            return Results.UnprocessableEntity(new ApiResultDto(false, "Invalid payload", rejected));

        var incomingQuestionIds = incoming.Select(x => x.QuestionId).Distinct().ToHashSet();
        var existedAnswer = await context.AttemptAnswers
            .Where(x => x.AttemptId == attemptId && incomingQuestionIds.Contains(x.QuestionId))
            .ToDictionaryAsync(x => x.QuestionId, token);
        var saved = 0;
        var skipped = 0;
        foreach (var eachIncomingAnswer in incoming)
        {
            var meta = index[eachIncomingAnswer.QuestionId];
            if (!existedAnswer.TryGetValue(eachIncomingAnswer.QuestionId,
                    out var eachExistedAnswer))
            {
                eachExistedAnswer = new AttemptAnswer
                {
                    AttemptId = attemptId,
                    SectionId = meta.SectionId,
                    QuestionId = eachIncomingAnswer.QuestionId
                };
                context.AttemptAnswers.Add(eachExistedAnswer);
                existedAnswer[eachIncomingAnswer.QuestionId] = eachExistedAnswer;
            }

            if (UpsertAnswer(eachExistedAnswer, eachIncomingAnswer, meta.SectionId))
            {
                saved++;
            }
            else
            {
                skipped++;
            }
        }

        if (attempt.Status is AttemptStatus.Started)
            attempt.Status = AttemptStatus.InProgress;
        attempt.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync(token);
        timeLeftSec = (int)Math.Max(0, (deadline - DateTime.UtcNow).TotalSeconds);
        return Results.Ok(new ApiResultDto(true, "Autosaved", new
        {
            savedItem = saved,
            skippedItem = skipped,
            rejected,
            timeLeftSec,
            updateAt = attempt.UpdatedAt
        }));

    }

    private static bool UpsertAnswer(AttemptAnswer saved, AnswerItem incoming, Guid sectionId)
    {
        var changed = false;
        if (incoming.SelectedOptionIds is not null)
        {
            var selected = incoming.SelectedOptionIds.Distinct().OrderBy(id => id).ToList();
            var previous = (saved.SelectedOptionIds ?? new List<Guid>()).OrderBy(id => id).ToList();
            if (!previous.SequenceEqual(selected))
            {
                saved.SelectedOptionIds = selected;
                changed = true;
            }
        }
        if (incoming.IsTextAnswerSpecified
            && !string.Equals(saved.TextAnswer, incoming.TextAnswer, StringComparison.Ordinal))
        {
            saved.TextAnswer = incoming.TextAnswer;
            changed = true;
        }
        if (changed)
        {
            saved.SectionId = sectionId;
            saved.IsCorrect = null!;
            saved.AwardedPoints = null!;
        }
        return changed;
    }

    private static string MapUserAnswerToText(AttemptAnswer ans, QMeta meta)
    {
        // For MCQ-style items, the FE typically stores the option UUID in
        // SelectedOptionIds. We resolve each UUID back to its option text
        // using the meta.OptionIds index.
        if (ans.SelectedOptionIds is { Count: > 0 })
        {
            var texts = ans.SelectedOptionIds
                .Select(id => meta.OptionIds.FirstOrDefault(o => o.id == id).content)
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .ToList();
            if (texts.Count > 0) return string.Join(", ", texts);
        }
        // Resolve legacy GUID TextAnswer back to its option text so raw option UUIDs are never leaked.
        if (!string.IsNullOrWhiteSpace(ans.TextAnswer)
            && Guid.TryParse(ans.TextAnswer.Trim(), out var textGuid))
        {
            var matched = meta.OptionIds.FirstOrDefault(o => o.id == textGuid).content;
            if (!string.IsNullOrWhiteSpace(matched)) return matched;
        }
        // For text-based items (completion, short answer), TextAnswer holds
        // the raw user text (or JSON for multi-blank).
        return ans.TextAnswer ?? string.Empty;
    }

    private static bool IsNotBlank(string? s) => !string.IsNullOrWhiteSpace(s);

    private static bool IsSubjectivePlacementSkill(string? skill) =>
        string.Equals(skill, QuestionSkill.Writing, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(skill, QuestionSkill.Speaking, StringComparison.OrdinalIgnoreCase);

    private static string? ResolveOptionLabel(string key, QMeta? meta)
    {
        if (meta is null || meta.OptionIds.Count == 0 || string.IsNullOrWhiteSpace(key)) return null;
        var k = key.Trim();
        return meta.OptionIds
            .Select(o => o.content)
            .FirstOrDefault(content =>
                !string.IsNullOrWhiteSpace(content) &&
                (content.StartsWith(k + ".", StringComparison.OrdinalIgnoreCase) ||
                 content.StartsWith(k + ")", StringComparison.OrdinalIgnoreCase) ||
                 content.StartsWith(k + " ", StringComparison.OrdinalIgnoreCase) ||
                 content.StartsWith(k + " —", StringComparison.OrdinalIgnoreCase) ||
                 content.StartsWith(k + " –", StringComparison.OrdinalIgnoreCase) ||
                 content.Equals(k, StringComparison.OrdinalIgnoreCase)));
    }

    private static string? BuildCorrectText(QuestionKey key, QMeta? meta = null)
    {
        if (key.CorrectOptionIds is { Count: > 0 })
        {
            var texts = key.CorrectOptionIds.Select(t => t.content)
                .Where(IsNotBlank)
                .ToList();
            if (texts.Count > 0) return string.Join(", ", texts);
        }

        if (key.BlankAcceptTexts is { Count: > 0 } || key.BlankAcceptRegex is { Count: > 0 })
        {
            var sortedBlankIds = GraderScoring.SortedUnionKeys(
                key.BlankAcceptTexts ?? new Dictionary<string, string[]?>(),
                key.BlankAcceptRegex ?? new Dictionary<string, string[]?>()).ToList();

            // ponytail: SHORT_ANSWER falling back to BlankAcceptTexts renders "a / b" without "1: " prefix
            if (string.Equals(key.QuestionType, QuestionType.ShortAnswer, StringComparison.OrdinalIgnoreCase)
                && sortedBlankIds.Count == 1)
            {
                var parts = new List<string>();
                if (key.BlankAcceptTexts?.TryGetValue(sortedBlankIds[0], out var st) == true && st is { Length: > 0 })
                    parts.AddRange(st.Where(IsNotBlank));
                if (key.BlankAcceptRegex?.TryGetValue(sortedBlankIds[0], out var sr) == true && sr is { Length: > 0 })
                    parts.AddRange(sr.Where(IsNotBlank).Select(r => $"/{r}/"));
                if (parts.Count > 0) return string.Join(" / ", parts);
            }

            var blanks = new List<string>();
            foreach (var blankId in sortedBlankIds)
            {
                string[]? acceptTexts = null;
                string[]? acceptRegex = null;
                if (key.BlankAcceptTexts != null)
                    key.BlankAcceptTexts.TryGetValue(blankId, out acceptTexts);
                if (key.BlankAcceptRegex != null)
                    key.BlankAcceptRegex.TryGetValue(blankId, out acceptRegex);
                var parts = new List<string>();
                if (acceptTexts is { Length: > 0 }) parts.AddRange(acceptTexts.Where(IsNotBlank));
                if (acceptRegex is { Length: > 0 })
                    parts.AddRange(acceptRegex.Where(IsNotBlank).Select(r => $"/{r}/"));
                if (parts.Count > 0) blanks.Add($"{blankId}: {string.Join(" | ", parts)}");
            }

            if (blanks.Count > 0) return string.Join("; ", blanks);
        }

        // Matching: MatchPairs[k][0] is the authoritative answer key (value[1] may be a prompt stem on
        // MATCHING_INFORMATION/FEATURES/ENDINGS). Resolve value[0] against Options when available.
        if (key.MatchPairs is { Count: > 0 })
        {
            var sortedPairKeys = GraderScoring.SortedUnionKeys(key.MatchPairs, new Dictionary<string, string[]?>());
            var pairs = new List<string>();
            foreach (var pairKey in sortedPairKeys)
            {
                if (!key.MatchPairs.TryGetValue(pairKey, out var vals) || vals is not { Length: > 0 }) continue;
                var answerKey = vals[0]?.Trim();
                if (string.IsNullOrWhiteSpace(answerKey)) continue;
                var display = ResolveOptionLabel(answerKey, meta) ?? answerKey;
                pairs.Add($"{pairKey}: {display}");
            }
            if (pairs.Count > 0) return string.Join("; ", pairs);
        }

        if (key.OrderCorrects is { Count: > 0 })
        {
            var seq = key.OrderCorrects.Where(IsNotBlank).ToList();
            if (seq.Count > 0) return string.Join(" -> ", seq);
        }

        if (key.ShortAnswerAcceptTexts is { Count: > 0 })
        {
            var texts = key.ShortAnswerAcceptTexts.Where(IsNotBlank).ToList();
            if (texts.Count > 0) return string.Join(" / ", texts);
        }

        if (key.ShortAnswerAcceptRegex is { Count: > 0 })
        {
            var texts = key.ShortAnswerAcceptRegex.Where(IsNotBlank).Select(r => $"/{r}/").ToList();
            if (texts.Count > 0) return string.Join(" / ", texts);
        }

        return null;
    }

    public Task<IResult> Submit(Guid attemptId, CancellationToken token)
        => Submit(attemptId, null, token);

    public async Task<IResult> Submit(Guid attemptId, SubmitRequest? request, CancellationToken token)
    {
        var userId = user.UserId;
        var existedAttempt =
            await context.Attempts.Include(a => a.Answers).FirstOrDefaultAsync(x => x.Id == attemptId && x.UserId == userId, token);
        if (existedAttempt == null)
            return Results.NotFound(new ApiResultDto(false, "Not found existed attempt", null!));
        if (existedAttempt.PaperJson is null)
            return Results.Problem("Snapshot is missing", statusCode: StatusCodes.Status500InternalServerError);
        var deadline = existedAttempt.StartedAt.AddSeconds(existedAttempt.DurationSec);
        var timeLeftSec = (int)Math.Max(0, (deadline - DateTime.UtcNow).TotalSeconds);
        var isExpired = timeLeftSec <= 0;
        

        if (existedAttempt.Status is AttemptStatus.Submitted or AttemptStatus.Graded)
        {
            return Results.Ok(new ApiResultDto(true, "Already submitted", new
            {
                attemptId = existedAttempt.Id,
                status = existedAttempt.Status,
                finishedAt = existedAttempt.SubmittedAt
            }));
        }
        var incoming = request?.Answers ?? new List<AnswerItem>();
        if (isExpired && incoming.Count > 0)
            return Results.Conflict(new ApiResultDto(false, "Expired inline answers are not accepted", null!));

        AttemptSnapshot parsedSnapshot;
        try
        {
            parsedSnapshot = AttemptSnapshotReader.Read(existedAttempt.PaperJson.RootElement);
        }
        catch
        {
            return Results.Problem("Bad snapshot", statusCode: StatusCodes.Status500InternalServerError);
        }
        var proto = parsedSnapshot.Proto;
        var dto = parsedSnapshot.Dto;
        var index = proto is not null ? indexBuilder.BuildIndexFromProto(proto) : indexBuilder.BuildIndexFromDto(dto!);
        var compiled = proto is not null ? answerKeyBuilder.FromProto(proto) : answerKeyBuilder.FromDto(dto!);

        if (index.Count == 0 || compiled.Keys.Count == 0)
            return Results.Problem("Snapshot index/keys empty",
                statusCode: StatusCodes.Status500InternalServerError);
        if (incoming.Any(answer => answer is null))
            return Results.UnprocessableEntity(new ApiResultDto(false, "Invalid payload", null!));
        if (incoming.Count > 0)
        {
            if (incoming.GroupBy(answer => answer.QuestionId).Any(group => group.Count() > 1))
                return Results.UnprocessableEntity(new ApiResultDto(false, "Duplicate final answers", null!));
            var rejected = incoming.Select(answer => answerValidator.Validate(answer, index))
                .Where(error => error is not null).ToList();
            if (rejected.Count > 0)
                return Results.UnprocessableEntity(new ApiResultDto(false, "Invalid payload", rejected));
        }
        var ragCandidates = new List<(AttemptAnswer Answer, string Skill, Guid SectionId, Guid QuestionId, string QuestionType, string ContextText, List<string> Options, string UserAnswerText, string CorrectAnswerText, int SectionNum, string? PromptMd)>();
        var strategy = context.Database.CreateExecutionStrategy();
        var submitOutcome = await strategy.ExecuteAsync(async () =>
        {
            ragCandidates.Clear();
            await using var transaction = await context.Database.BeginTransactionAsync(token);
            try
            {
                var answers = await context.AttemptAnswers
                    .Where(x => x.AttemptId == attemptId)
                    .ToListAsync(token);
                decimal awardedTotal = 0m;
                int correctCount = 0;
                int manualCount = 0;
                // Per-section context cache: PassageMd / TranscriptMd are
                // section-scoped, so we look them up once per section to
                // avoid 30+ JSON parses on a typical reading test.
                var sectionContextCache = new Dictionary<Guid, string>();
                string GetSectionContext(Guid sectionId, string skill)
                {
                    if (sectionContextCache.TryGetValue(sectionId, out var cached)) return cached;
                    var skillUpper = (skill ?? "").ToUpperInvariant();
                    string value = skillUpper == "LISTENING"
                        ? sectionContext.GetTranscriptMd(existedAttempt.PaperJson!, sectionId)
                        : sectionContext.GetPassageMd(existedAttempt.PaperJson!, sectionId);
                    sectionContextCache[sectionId] = value;
                    return value;
                }

                // Pre-build per-question maps from the snapshot for skill, prompt, and section lookup.
                var questionSkillByQid = new Dictionary<Guid, string>();
                var questionPromptByQid = new Dictionary<Guid, string>();
                var sectionByQid = new Dictionary<Guid, Guid>();
                var sectionIdxByQid = new Dictionary<Guid, int>();
                foreach (var sec in (proto?.Sections ?? new Google.Protobuf.Collections.RepeatedField<Shared.Grpc.ExamInternal.InternalDeliverySection>()))
                {
                    foreach (var grp in sec.QuestionGroups)
                    foreach (var q in grp.Questions)
                    {
                        var qid = Guid.Parse(q.Id);
                        questionSkillByQid[qid] = q.Skill ?? "";
                        questionPromptByQid[qid] = q.PromptMd ?? "";
                        sectionByQid[qid] = Guid.Parse(sec.Id);
                        sectionIdxByQid[qid] = sec.Idx;
                    }
                }
                foreach (var sec in (dto?.Sections ?? Enumerable.Empty<InternalExamDto.InternalDeliverySection>()))
                {
                    foreach (var grp in sec.QuestionGroups)
                    foreach (var q in grp.Questions)
                    {
                        questionSkillByQid[q.Id] = q.Skill ?? "";
                        questionPromptByQid[q.Id] = q.PromptMd ?? "";
                        sectionByQid[q.Id] = sec.Id;
                        sectionIdxByQid[q.Id] = sec.Idx;
                    }
                }

                // Merge the final payload into the tracked answer set before grading.
                // All entries were validated against this snapshot before the transaction began.
                var answerByQid = answers.ToDictionary(x => x.QuestionId);
                foreach (var finalAnswer in incoming)
                {
                    var meta = index[finalAnswer.QuestionId];
                    if (!answerByQid.TryGetValue(finalAnswer.QuestionId, out var saved))
                    {
                        saved = new AttemptAnswer
                        {
                            AttemptId = attemptId,
                            QuestionId = finalAnswer.QuestionId,
                            SectionId = meta.SectionId
                        };
                        context.AttemptAnswers.Add(saved);
                        answers.Add(saved);
                        answerByQid.Add(finalAnswer.QuestionId, saved);
                    }
                    UpsertAnswer(saved, finalAnswer, meta.SectionId);
                }

                var examCategory = proto?.Category ?? dto?.Category ?? "";
                var isPlacement = string.Equals(examCategory, ExamCategory.PLACEMENT, StringComparison.OrdinalIgnoreCase);
                decimal objectiveTotalPoints = 0m;
                int grammarReviewFlaggedCount = 0;

                foreach (var (qid, key) in compiled.Keys)
                {
                    if (!index.TryGetValue(qid, out var meta)) continue;
                    // Ensure an AttemptAnswer exists for every question so RAG + grading
                    // run for both autosaved AND submit-only users (the latter have no
                    // pre-existing rows when Submit fires).
                    if (!answerByQid.TryGetValue(qid, out var ans))
                    {
                        ans = new AttemptAnswer
                        {
                            AttemptId = attemptId,
                            QuestionId = qid,
                            SectionId = meta.SectionId,
                        };
                        context.AttemptAnswers.Add(ans);
                        answerByQid[qid] = ans;
                    }

                    questionSkillByQid.TryGetValue(qid, out var ansSkill);
                    // ponytail: Placement Writing/Speaking are graded asynchronously by AI pipelines, not objective ShortAnswerGrader
                    if (isPlacement && IsSubjectivePlacementSkill(ansSkill))
                    {
                        ans.AwardedPoints = 0m;
                        ans.IsCorrect = null;
                        continue;
                    }

                    objectiveTotalPoints += key.QuestionPoints;
                    var grader = questionGraderFactory.Resolve(meta.Type);
                    var result = grader.Grade(ans, key);
                    ans.AwardedPoints = result.AwardedPoints;
                    ans.IsCorrect = result.IsCorrect;
                    if (result.NeedsManualReview)
                    {
                        var isGrammarItem = string.Equals(key.Skill ?? ansSkill, QuestionSkill.Grammar, StringComparison.OrdinalIgnoreCase);
                        if (isGrammarItem)
                        {
                            // D04: Keep provisional conservative score (0m, false) and finalize the attempt as Graded
                            // so learner attempts are NEVER left stuck in Submitted. Flag in RagFeedbackJson for
                            // optional reviewer override via POST /api/admin/attempt/{attemptId}/answers/{questionId}/review.
                            grammarReviewFlaggedCount++;
                            ans.RagFeedbackJson = JsonDocument.Parse(JsonSerializer.Serialize(new
                            {
                                manualReview = new
                                {
                                    status = "pending_review",
                                    skill = QuestionSkill.Grammar,
                                    reason = result.Feedback ?? "Flagged for manual grammar review.",
                                    flaggedAtUtc = DateTime.UtcNow,
                                }
                            }));
                        }
                        else
                        {
                            manualCount++;
                        }
                    }
                    awardedTotal += result.AwardedPoints;
                    if (result.IsCorrect ?? false) correctCount++;

                    // Queue RAG feedback ONLY for wrong/blank Reading & Listening items.
                    // Actual HTTP calls run bounded-parallel post-commit outside the DB transaction.
                    if ((string.Equals(ansSkill, "READING", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(ansSkill, "LISTENING", StringComparison.OrdinalIgnoreCase))
                        && result.IsCorrect != true)
                    {
                        var userAnswerText = MapUserAnswerToText(ans, meta);
                        if (string.IsNullOrWhiteSpace(userAnswerText))
                            userAnswerText = "(blank)";

                        sectionByQid.TryGetValue(qid, out var secId);
                        if (secId == Guid.Empty) secId = meta.SectionId;
                        var contextText = GetSectionContext(secId, ansSkill!);

                        var optionTexts = meta.OptionIds.Select(o => o.content).ToList();
                        var correctAnswerText = BuildCorrectText(key, meta) ?? string.Empty;
                        var sectionNum = sectionIdxByQid.TryGetValue(qid, out var rawSectionIdx)
                            ? Math.Clamp(rawSectionIdx, 1, 4)
                            : 1;
                        questionPromptByQid.TryGetValue(qid, out var promptMd);

                        ragCandidates.Add((
                            ans,
                            ansSkill!,
                            secId,
                            qid,
                            meta.Type,
                            contextText,
                            optionTexts,
                            userAnswerText,
                            correctAnswerText,
                            sectionNum,
                            promptMd));
                    }
                }

                // (Unanswered AttemptAnswer rows are now created inside the grading+RAG loop above.)
                existedAttempt.Status = (manualCount == 0) ? AttemptStatus.Graded : AttemptStatus.Submitted;
                existedAttempt.SubmittedAt = DateTime.UtcNow;
                existedAttempt.GradedAt = (manualCount == 0) ? DateTime.UtcNow : existedAttempt.GradedAt;
                existedAttempt.RawScore = awardedTotal;
                existedAttempt.ScaledScore = objectiveTotalPoints <= 0
                    ? 0m
                    : Math.Round((awardedTotal / objectiveTotalPoints) * 100m, 2);

                var skillByQuestion = new Dictionary<Guid, string>();
                Guid? writingQid = null;
                string? writingTask = null;
                Guid? speakingQid = null;
                string? speakingTask = null;
                if (proto != null)
                {
                    foreach (var section in proto.Sections ?? new RepeatedField<InternalDeliverySection>())
                        foreach (var question in section.QuestionGroups.SelectMany(g => g.Questions))
                        {
                            var qid = Guid.Parse(question.Id);
                            skillByQuestion[qid] = question.Skill ?? "";
                            if (writingQid == null && string.Equals(question.Skill,
                            QuestionSkill.Writing, StringComparison.OrdinalIgnoreCase))
                            {
                                writingQid = qid;
                                writingTask = !string.IsNullOrWhiteSpace(question.PromptMd) ? question.PromptMd
                                    : question.ExplanationMd ?? section.InstructionsMd ?? string.Empty;
                            }
                            if (speakingQid == null && string.Equals(question.Skill, QuestionSkill.Speaking,
                                StringComparison.OrdinalIgnoreCase))
                            {
                                speakingQid = qid;
                                speakingTask = !string.IsNullOrWhiteSpace(question.PromptMd) ? question.PromptMd
                                        : question.ExplanationMd ?? section.InstructionsMd ?? string.Empty;
                            }
                        }

                }
                else if (dto != null)
                {
                    foreach (var section in dto.Sections ?? Array.Empty<InternalExamDto.InternalDeliverySection>())
                        foreach (var question in section.QuestionGroups.SelectMany(g => g.Questions))
                        {
                            var qid = question.Id;
                            skillByQuestion[question.Id] = question.Skill ?? "";
                            if (writingQid == null && string.Equals(question.Skill,
                            QuestionSkill.Writing, StringComparison.OrdinalIgnoreCase))
                            {
                                writingQid = qid;
                                writingTask = !string.IsNullOrWhiteSpace(question.PromptMd) ? question.PromptMd
                                    : question.ExplanationMd ?? section.InstructionsMd ?? string.Empty;
                            }
                            if (speakingQid == null && string.Equals(question.Skill, QuestionSkill.Speaking,
                              StringComparison.OrdinalIgnoreCase))
                            {
                                speakingQid = qid;
                                speakingTask = !string.IsNullOrWhiteSpace(question.PromptMd) ? question.PromptMd
                                        : question.ExplanationMd ?? section.InstructionsMd ?? string.Empty;
                            }
                        }

                }
                int CountCorrect(string skill) => existedAttempt.Answers.Count(a => a.IsCorrect == true
                    && skillByQuestion.TryGetValue(a.QuestionId, out var sk)
                    && string.Equals(skill, sk, StringComparison.OrdinalIgnoreCase)
                );
                string? writingAnswer = null;
                if (writingQid.HasValue)
                {
                    writingAnswer = existedAttempt.Answers
                        .Where(a => a.QuestionId == writingQid.Value)
                        .Select(a => a.TextAnswer)
                        .FirstOrDefault();
                }

                string? speakingAnswerJson = null;
                if (speakingQid.HasValue)
                {
                    speakingAnswerJson = existedAttempt.Answers
                        .Where(a => a.QuestionId == speakingQid.Value)
                        .Select(a => a.TextAnswer)
                        .FirstOrDefault();
                }

                var readingCorrect = CountCorrect(QuestionSkill.Reading);
                var listeningCorrect = CountCorrect(QuestionSkill.Listening);
                var totalReading = skillByQuestion.Count(k => k.Value.Equals(QuestionSkill.Reading, StringComparison.OrdinalIgnoreCase));
                var totalListening = skillByQuestion.Count(k => k.Value.Equals(QuestionSkill.Listening, StringComparison.OrdinalIgnoreCase));

                if (isPlacement)
                {
                    await placementWorkflow.OnPlacementSubmittedAsync(
                        existedAttempt.Id,
                        writingQid, writingTask,
                        writingAnswer, speakingQid,
                        speakingTask, speakingAnswerJson, listeningCorrect,
                        totalListening, readingCorrect, totalReading, token);
                }

                var dominantSkill = isPlacement
                    ? ExamCategory.PLACEMENT
                    : skillByQuestion.Values
                        .Where(s => !string.IsNullOrWhiteSpace(s))
                        .GroupBy(s => s.Trim().ToUpperInvariant())
                        .OrderByDescending(g => g.Count())
                        .Select(g => g.Key)
                        .FirstOrDefault()
                        ?? (string.IsNullOrWhiteSpace(examCategory)
                            ? QuestionSkill.Reading
                            : examCategory.Trim().ToUpperInvariant());

                // Publish gamification event inside the same transaction so EF Outbox commits atomically.
                // For Placement attempts awaiting async Writing/Speaking grades (Status == Submitted),
                // defer AttemptCompletedEvent until PlacementWorkflow finalizes the attempt as Graded.
                if (!isPlacement || existedAttempt.Status == AttemptStatus.Graded)
                {
                    await publishEndpoint.Publish(new AttemptCompletedEvent(
                        userId,
                        existedAttempt.Id,
                        dominantSkill,
                        correctCount
                    ), token);
                }

                await context.SaveChangesAsync(token);
                await transaction.CommitAsync(token);

                if (diagnosticProfileService != null && existedAttempt.Status == AttemptStatus.Graded && compiled.TotalPoints > 0)
                {
                    try
                    {
                        var examSkill = isPlacement ? ExamCategory.PLACEMENT : dominantSkill;
                        await diagnosticProfileService.RecordActivityAsync(
                            eventId: existedAttempt.Id,
                            userId: userId,
                            skill: examSkill,
                            activityType: "EXAM_ATTEMPT",
                            sourceId: existedAttempt.Id,
                            score: (double)awardedTotal,
                            maxScore: (double)compiled.TotalPoints,
                            evidenceSource: EvidenceSource.ObjectiveGrader,
                            kcTag: $"exam.{examSkill.ToLowerInvariant()}",
                            provenanceJson: "{\"scorer\":\"attempt-service.objective-grader\"}",
                            occurredAtUtc: existedAttempt.SubmittedAt ?? DateTime.UtcNow,
                            token: token);
                    }
                    catch (Exception ex)
                    {
                        logger?.LogWarning(ex, "Failed to update diagnostic profile for attempt {AttemptId}", existedAttempt.Id);
                    }
                }

                deadline = existedAttempt.StartedAt.AddSeconds(existedAttempt.DurationSec);
                timeLeftSec = (int)Math.Max(0, (deadline - DateTime.UtcNow).TotalSeconds);
                var timeUsedSec = (int)(existedAttempt.SubmittedAt!.Value - existedAttempt.StartedAt).TotalSeconds;

                var message = isExpired ? "Auto-submitted (time expired)" : "Submitted";

                return (Result: Results.Ok(new ApiResultDto(true, message, new
                {
                    attemptId = existedAttempt.Id,
                    status = existedAttempt.Status,
                    finishedAt = existedAttempt.SubmittedAt,
                    timeUsedSec,
                    timeLeftSec,
                    awardedTotal,
                    correctCount,
                    totalPoints = compiled.TotalPoints,
                    needsManualReview = manualCount + grammarReviewFlaggedCount,
                    grammarReviewFlaggedCount,
                    isExpired
                })), Committed: true);

            }
            catch (Exception e)
            {
                logger?.LogError(e, "Error while grading attempt {AttemptId}", attemptId);
                await transaction.RollbackAsync(token);
                return (Result: Results.Problem("An error occurred while grading this attempt.", statusCode: 500), Committed: false);
            }
        });

        if (submitOutcome.Committed && ragCandidates.Count > 0)
        {
            using var gate = new SemaphoreSlim(4);
            var tasks = ragCandidates.Select(async item =>
            {
                await gate.WaitAsync(token);
                try
                {
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
                    cts.CancelAfter(TimeSpan.FromSeconds(3));
                    var envelope = await ragExplainer.ExplainAsync(
                        skill: item.Skill,
                        sectionId: item.SectionId,
                        questionId: item.QuestionId,
                        questionType: item.QuestionType,
                        passageOrTranscript: item.ContextText,
                        options: item.Options,
                        userAnswerText: item.UserAnswerText,
                        correctAnswerText: item.CorrectAnswerText,
                        section: item.SectionNum,
                        ct: cts.Token,
                        questionPrompt: item.PromptMd);
                    if (envelope is not null)
                    {
                        envelope.RawLlmJson = "";
                        return (item.Answer, Doc: (JsonDocument?)JsonSerializer.SerializeToDocument(envelope));
                    }
                }
                catch (OperationCanceledException) when (ctsIsCancelledSafe(token))
                {
                    // 3s timeout — envelope stays null, grading already committed
                }
                catch (Exception ex)
                {
                    logger?.LogWarning(ex, "Post-commit RAG explanation failed for question {QuestionId}", item.QuestionId);
                }
                finally
                {
                    gate.Release();
                }
                return (item.Answer, Doc: (JsonDocument?)null);
            });

            var results = await Task.WhenAll(tasks);
            var updatedAny = false;
            foreach (var (answer, feedbackDoc) in results)
            {
                if (feedbackDoc is null) continue;
                answer.RagFeedbackJson = feedbackDoc;
                updatedAny = true;
            }
            if (updatedAny)
            {
                await context.SaveChangesAsync(token);
            }
        }

        return submitOutcome.Result;

        static bool ctsIsCancelledSafe(CancellationToken outerToken) => !outerToken.IsCancellationRequested;
    }

    public async Task<IResult> GetResult(Guid attemptId, CancellationToken token)
    {
        var userId = user.UserId;

        var existedAttempt = await context.Attempts.AsNoTracking()
            .Include(attempt => attempt.Answers)
            .FirstOrDefaultAsync(attempt => attempt.Id == attemptId && attempt.UserId == userId, token);
        if (existedAttempt == null)
            return Results.NotFound(new ApiResultDto(false, "Not found", null!));
        if (existedAttempt.PaperJson is null)
            return Results.NotFound(new ApiResultDto(false, "Snapshot is missing", null!));
        if (existedAttempt.Status is not (AttemptStatus.Submitted or AttemptStatus.Graded))
            return Results.Conflict(new ApiResultDto(false, "Attempt not submitted", null!));

        AttemptSnapshot parsedSnapshot;
        JsonElement fullSnapshot;
        try
        {
            parsedSnapshot = AttemptSnapshotReader.Read(existedAttempt.PaperJson.RootElement);
            if (parsedSnapshot.Proto is not null)
            {
                var fullJson = JsonFormatter.Default!.Format(parsedSnapshot.Proto);
                using var fullDoc = JsonDocument.Parse(fullJson!);
                fullSnapshot = PaperWideNormalizer.NormalizeJsonElement(fullDoc.RootElement);
            }
            else
            {
                using var fullDoc = JsonSerializer.SerializeToDocument(parsedSnapshot.Dto);
                fullSnapshot = PaperWideNormalizer.NormalizeJsonElement(fullDoc.RootElement);
            }
        }
        catch
        {
            return Results.Problem("Snapshot is bad", statusCode: StatusCodes.Status500InternalServerError);
        }
        var proto = parsedSnapshot.Proto;
        var dto = parsedSnapshot.Dto;

        // Compile answer keys from snapshot
        var compiled = proto is not null
            ? answerKeyBuilder.FromProto(proto)
            : answerKeyBuilder.FromDto(dto!);

        // Build per-question index (with option content) for rendering selected answer texts
        var index = proto is not null
            ? indexBuilder.BuildIndexFromProto(proto)
            : indexBuilder.BuildIndexFromDto(dto!);

        // Build per-question skill map (READING/LISTENING/WRITING/SPEAKING)
        var skillByQuestion = new Dictionary<Guid, string>();
        // Build Idx map for ordering answers
        var questionIdxMap = new Dictionary<Guid, int>();

        if (proto is not null)
        {
            foreach (var section in proto.Sections ?? new RepeatedField<InternalDeliverySection>())
            {
                foreach (var question in section.QuestionGroups.SelectMany(g => g.Questions))
                {
                    var qid = Guid.Parse(question.Id);
                    skillByQuestion[qid] = question.Skill ?? "";
                    questionIdxMap[qid] = question.Idx;
                }
            }
        }
        else if (dto is not null)
        {
            foreach (var section in dto.Sections ?? Array.Empty<InternalExamDto.InternalDeliverySection>())
            {
                foreach (var question in section.QuestionGroups.SelectMany(g => g.Questions))
                {
                    skillByQuestion[question.Id] = question.Skill ?? "";
                    questionIdxMap[question.Id] = question.Idx;
                }
            }
        }

        // Re-align questionIdxMap with paper-wide idx from normalized fullSnapshot
        if (fullSnapshot.ValueKind == JsonValueKind.Object &&
            fullSnapshot.TryGetProperty("sections", out var fSecs) &&
            fSecs.ValueKind == JsonValueKind.Array)
        {
            foreach (var sec in fSecs.EnumerateArray())
            {
                if (sec.TryGetProperty("questionGroups", out var fGrps) &&
                    fGrps.ValueKind == JsonValueKind.Array)
                {
                    foreach (var grp in fGrps.EnumerateArray())
                    {
                        if (grp.TryGetProperty("questions", out var fQs) &&
                            fQs.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var q in fQs.EnumerateArray())
                            {
                                if (q.TryGetProperty("id", out var idProp) &&
                                    Guid.TryParse(idProp.GetString(), out var qid) &&
                                    q.TryGetProperty("idx", out var idxProp) &&
                                    idxProp.TryGetInt32(out var qidx))
                                {
                                    questionIdxMap[qid] = qidx;
                                }
                            }
                        }
                    }
                }
            }
        }


        string examCategory = proto?.Category ?? dto?.Category ?? "";
        bool isPlacement = string.Equals(examCategory, ExamCategory.PLACEMENT, StringComparison.OrdinalIgnoreCase);

        var awardedPoints = existedAttempt.Answers.Sum(x => x.AwardedPoints ?? 0);
        int correctCount = existedAttempt.Answers.Count(x => x.IsCorrect == true);
        var totalScore = isPlacement
            ? compiled.Keys
                .Where(kv => !(skillByQuestion.TryGetValue(kv.Key, out var sk) && IsSubjectivePlacementSkill(sk)))
                .Sum(kv => kv.Value.QuestionPoints)
            : compiled.TotalPoints;

        // Re-grade objective answers in-memory so the result page reflects current
        // grader logic, while strictly preserving any finalized manual review override.
        var regradeMap = new Dictionary<Guid, (bool? IsCorrect, decimal? AwardedPoints)>();
        foreach (var ans in existedAttempt.Answers)
        {
            if (HasFinalizedManualReview(ans.RagFeedbackJson))
            {
                regradeMap[ans.QuestionId] = (ans.IsCorrect, ans.AwardedPoints);
                continue;
            }
            if (isPlacement && skillByQuestion.TryGetValue(ans.QuestionId, out var ansSkill)
                && IsSubjectivePlacementSkill(ansSkill))
            {
                regradeMap[ans.QuestionId] = (null, 0m);
                continue;
            }
            if (index.TryGetValue(ans.QuestionId, out var rgMeta)
                && compiled.Keys.TryGetValue(ans.QuestionId, out var rgKey))
            {
                try
                {
                    var rgGrader = questionGraderFactory.Resolve(rgMeta.Type);
                    var rgResult = rgGrader.Grade(ans, rgKey);
                    regradeMap[ans.QuestionId] = (rgResult.IsCorrect, rgResult.AwardedPoints);
                }
                catch
                {
                    regradeMap[ans.QuestionId] = (ans.IsCorrect, ans.AwardedPoints);
                }
            }
            else
            {
                regradeMap[ans.QuestionId] = (ans.IsCorrect, ans.AwardedPoints);
            }
        }
        awardedPoints = regradeMap.Values.Sum(v => v.AwardedPoints ?? 0);
        correctCount = regradeMap.Values.Count(v => v.IsCorrect == true);
        int totalQuestion = compiled.Keys.Count;
        var totalTime = existedAttempt.SubmittedAt - existedAttempt.StartedAt;

        // Set below according to exam category (placement vs single-skill)
        decimal? ieltsBand = null;


        PlacementResult? placementResult = null;
        string? placementLevel = null;
        decimal? placementBand = null;
        int? listeningCorrect = null;
        int? readingCorrect = null;
        decimal? writingBand = null;
        decimal? speakingBand = null;
        WritingGradeDto? writingGrade = null;
        SpeakingGradeDto? speakingGrade = null;
        if (isPlacement)
        {
            if (existedAttempt.Status == AttemptStatus.Submitted
                && await placementWorkflow.TryApplyTimeoutFallbackAsync(attemptId, token))
            {
                existedAttempt = await context.Attempts.AsNoTracking()
                    .Include(attempt => attempt.Answers)
                    .FirstOrDefaultAsync(attempt => attempt.Id == attemptId && attempt.UserId == userId, token)
                    ?? existedAttempt;
            }

            placementResult = await context.PlacementResults.AsNoTracking()
                .Where(x => x.AttemptId == attemptId)
                .OrderByDescending(x => x.CreatedAt)
                .FirstOrDefaultAsync(token);

            if (placementResult == null)
                return Results.NotFound(new ApiResultDto(false, "Latest placement result not found", null!));
            placementLevel = placementResult.Level;
            placementBand = placementResult.Band;
            listeningCorrect = placementResult.ListeningCorrect;
            readingCorrect = placementResult.ReadingCorrect;
            writingBand = placementResult.WritingBand;
            speakingBand = placementResult.SpeakingBand;
            correctCount = placementResult.TotalCorrect;
            totalQuestion = placementResult.ReadingTotal + placementResult.ListeningTotal;

            ieltsBand = placementBand;
            
            // Deserialize grade JSONs to typed DTOs
            if (!string.IsNullOrEmpty(placementResult.WritingGradeJson))
            {
                try
                {
                    writingGrade = System.Text.Json.JsonSerializer.Deserialize<WritingGradeDto>(
                        placementResult.WritingGradeJson,
                        new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                }
                catch { /* ignore parse errors */ }
            }
            if (!string.IsNullOrEmpty(placementResult.SpeakingGradeJson))
            {
                try
                {
                    speakingGrade = System.Text.Json.JsonSerializer.Deserialize<SpeakingGradeDto>(
                        placementResult.SpeakingGradeJson,
                        new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                }
                catch { /* ignore parse errors */ }
            }
        }
        else
        {
            // Non-placement: compute band for Reading-only or Listening-only attempts using regraded answers
            bool IsRegradedCorrect(AttemptAnswer a) =>
                regradeMap.TryGetValue(a.QuestionId, out var rg)
                    ? rg.IsCorrect == true
                    : a.IsCorrect == true;

            int readingCorrectOnly = existedAttempt.Answers.Count(a =>
                IsRegradedCorrect(a) &&
                skillByQuestion.TryGetValue(a.QuestionId, out var sk) &&
                string.Equals(sk, QuestionSkill.Reading, StringComparison.OrdinalIgnoreCase));

            int totalReadingOnly = skillByQuestion.Count(k =>
                string.Equals(k.Value, QuestionSkill.Reading, StringComparison.OrdinalIgnoreCase));

            int listeningCorrectOnly = existedAttempt.Answers.Count(a =>
                IsRegradedCorrect(a) &&
                skillByQuestion.TryGetValue(a.QuestionId, out var sk) &&
                string.Equals(sk, QuestionSkill.Listening, StringComparison.OrdinalIgnoreCase));

            int totalListeningOnly = skillByQuestion.Count(k =>
                string.Equals(k.Value, QuestionSkill.Listening, StringComparison.OrdinalIgnoreCase));

            if (totalReadingOnly > 0)
            {
                ieltsBand = IeltsBandConverter.FromAcademicReadingScaled(readingCorrectOnly, totalReadingOnly);
            }
            else if (totalListeningOnly > 0)
            {
                ieltsBand = IeltsBandConverter.FromAcademicListeningScaled(listeningCorrectOnly, totalListeningOnly);
            }
            else
            {
                ieltsBand = 0m;
            }
        }

        // Derive raw/scaled score from regradeMap when answers exist so totals stay consistent with regraded items
        var hasRegraded = regradeMap.Count > 0;
        var scoreRaw = hasRegraded ? awardedPoints : (existedAttempt.RawScore ?? 0m);
        var scorePct = hasRegraded
            ? (totalScore <= 0 ? 0m : Math.Round((awardedPoints / totalScore) * 100m, 2))
            : (existedAttempt.ScaledScore ?? 0m);

        return Results.Ok(new ApiResultDto(true, "Success",
                new AttemptResultResponse(
                    attemptId,
                    existedAttempt.Status,
                    existedAttempt.SubmittedAt,
                    totalTime,
                    existedAttempt.GradedAt,
                    scoreRaw,
                    scorePct,
                    correctCount,
                    totalQuestion,
                    fullSnapshot,
                    existedAttempt.Answers.Select(x =>
                    {
                        string? selectedText;
                        var isSubjPlacement = isPlacement
                            && skillByQuestion.TryGetValue(x.QuestionId, out var qSk)
                            && IsSubjectivePlacementSkill(qSk);
                        index.TryGetValue(x.QuestionId, out var qMetaForCorrect);
                        var correctText = !isSubjPlacement && compiled.Keys.TryGetValue(x.QuestionId, out var ck)
                            ? BuildCorrectText(ck, qMetaForCorrect)
                            : null;

                        if (x.SelectedOptionIds is { Count: > 0 } && index.TryGetValue(x.QuestionId, out var meta))
                        {
                            var lookup = meta.OptionIds.ToDictionary(t => t.id, t => t.content);
                            var selectedTexts = x.SelectedOptionIds
                                .Where(id => lookup.ContainsKey(id))
                                .Select(id => lookup[id])
                                .Where(IsNotBlank)
                                .ToList();
                            selectedText = selectedTexts.Count > 0 ? string.Join(", ", selectedTexts) : null;
                        }
                        else if (IsNotBlank(x.TextAnswer) && index.TryGetValue(x.QuestionId, out var questionMeta))
                        {
                            var textAnswer = x.TextAnswer!.Trim();
                            if (Guid.TryParse(textAnswer, out var textGuid))
                            {
                                var matchedById = questionMeta.OptionIds.FirstOrDefault(opt => opt.id == textGuid).content;
                                selectedText = IsNotBlank(matchedById) ? matchedById : textAnswer;
                            }
                            else
                            {
                                // For MATCHING_HEADING: TextAnswer is a value like "i", "ii"
                                // Try to find matching option content (e.g., "i. The beginning...")
                                var matchedOption = questionMeta.OptionIds
                                    .Select(opt => opt.content)
                                    .FirstOrDefault(content =>
                                        !string.IsNullOrEmpty(content) &&
                                        (content.StartsWith(textAnswer + ".", StringComparison.OrdinalIgnoreCase) ||
                                         content.StartsWith(textAnswer + " ", StringComparison.OrdinalIgnoreCase) ||
                                         content.Equals(textAnswer, StringComparison.OrdinalIgnoreCase)));
                                selectedText = matchedOption ?? textAnswer;
                            }
                        }
                        else
                        {
                            selectedText = IsNotBlank(x.TextAnswer) ? x.TextAnswer : null;
                        }

                        return new ResultAnswerItem(
                            x.QuestionId,
                            x.SectionId,
                            questionIdxMap.TryGetValue(x.QuestionId, out var idx) ? idx : 0,
                            x.SelectedOptionIds,
                            x.TextAnswer,
                            regradeMap.TryGetValue(x.QuestionId, out var rg) ? rg.IsCorrect : x.IsCorrect,
                            selectedText,
                            correctText,
                            x.RagFeedbackJson?.RootElement.Clone()
                        );
                    })
                    .OrderBy(a => a.Idx)
                    .ToList(),
                    ieltsBand ?? 0m,
                    placementLevel,
                    placementBand,
                    readingCorrect,
                    listeningCorrect,
                    writingBand,
                    speakingBand,
                    writingGrade,
                    speakingGrade,
                    placementResult is null ? null : PlacementWorkflow.PendingSkills(existedAttempt, placementResult),
                    placementResult?.UpdatedAt
                    )
            )
        );
    }

    public async Task<IResult> GetAttemptList(int page, int pageSize, string? status, Guid? examId, CancellationToken token)
    {
        var userId = user.UserId;
        page = page <= 0 ? 1 : page;
        pageSize = pageSize <= 0 ? 10 : Math.Min(pageSize, 100);
        var listAttempt = context.Attempts.AsNoTracking()
            .Where(x => x.UserId == userId);
        listAttempt = ApplyFilters(listAttempt, status, examId, out var statusError);
        if (statusError != null)
            return statusError;

        return await BuildAttemptListResponse(listAttempt, page, pageSize, token, "Success");
    }

    public async Task<IResult> GetAllAttempts(int page, int pageSize, string? status, Guid? examId, CancellationToken token)
    {
        page = page <= 0 ? 1 : page;
        pageSize = pageSize <= 0 ? 10 : Math.Min(pageSize, 100);
        var listAttempt = context.Attempts.AsNoTracking();
        listAttempt = ApplyFilters(listAttempt, status, examId, out var statusError);
        if (statusError != null)
            return statusError;

        return await BuildAttemptListResponse(listAttempt, page, pageSize, token, "Fetched attempts");
    }

    private IQueryable<Domain.Entities.Attempt> ApplyFilters(
        IQueryable<Domain.Entities.Attempt> query,
        string? status,
        Guid? examId,
        out IResult? errorResult)
    {
        errorResult = null;
        if (!string.IsNullOrEmpty(status))
        {
            var s = status.Trim().ToUpperInvariant();
            var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                AttemptStatus.Started,
                AttemptStatus.InProgress,
                AttemptStatus.Submitted,
                AttemptStatus.Graded,
                AttemptStatus.Expired,
                AttemptStatus.Cancelled
            };
            if (!allowed.Contains(s))
            {
                errorResult = Results.BadRequest(new ApiResultDto(false, $"Invalid status '{status}'", null!));
                return query;
            }
            query = query.Where(x => x.Status == s);
        }

        if (examId.HasValue)
            query = query.Where(x => x.ExamId == examId.Value);

        return query;
    }

    private async Task<IResult> BuildAttemptListResponse(
        IQueryable<Domain.Entities.Attempt> query,
        int page,
        int pageSize,
        CancellationToken token,
        string successMessage)
    {
        var rows = await query.OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.ExamId,
                x.Status,
                x.StartedAt,
                x.SubmittedAt,
                x.GradedAt,
                x.DurationSec,
                x.RawScore,
                x.ScaledScore,
                x.PaperJson
            })
            .ToListAsync(token);

        var attemptIds = rows.Select(x => x.Id).ToList();
        var placementByAttempt = attemptIds.Count == 0
            ? new Dictionary<Guid, (decimal Band, string? Level)>()
            : (await context.PlacementResults.AsNoTracking()
                .Where(pr => attemptIds.Contains(pr.AttemptId))
                .OrderByDescending(pr => pr.UpdatedAt)
                .ThenByDescending(pr => pr.CreatedAt)
                .Select(pr => new { pr.AttemptId, pr.Band, pr.Level })
                .ToListAsync(token))
                .GroupBy(pr => pr.AttemptId)
                .ToDictionary(
                    g => g.Key,
                    g => (Band: g.First().Band, Level: string.IsNullOrWhiteSpace(g.First().Level) ? null : g.First().Level));

        var items = rows.Select(x =>
        {
            string? title = null;
            string? skill = null;
            try
            {
                if (x.PaperJson != null)
                {
                    var root = x.PaperJson.RootElement;
                    if (root.TryGetProperty("title", out var t) || root.TryGetProperty("Title", out t))
                        title = t.GetString();

                    string? category = null;
                    if ((root.TryGetProperty("category", out var c) || root.TryGetProperty("Category", out c))
                        && c.ValueKind == JsonValueKind.String)
                        category = c.GetString()?.Trim().ToUpperInvariant();

                    skill = category is "PLACEMENT" or "GRAMMAR"
                        ? category
                        : AnalyticsService.ExtractAttemptSkill(x.PaperJson);
                }
            }
            catch { }

            decimal? placementBand = null;
            string? placementLevel = null;
            if (placementByAttempt.TryGetValue(x.Id, out var placement))
            {
                skill = "PLACEMENT";
                placementBand = placement.Band;
                placementLevel = placement.Level;
            }

            return new AttemptListItem(
                x.Id,
                x.ExamId,
                x.Status,
                x.StartedAt,
                x.SubmittedAt,
                x.ScaledScore,
                title,
                skill,
                placementBand,
                placementLevel);
        }).ToList();

        return Results.Ok(new ApiResultDto(true, successMessage, items));
    }

    public async Task<IResult> GetActiveAttemptStatus(CancellationToken token)
    {
        var now = DateTime.UtcNow;
        var currentUserId = user.UserId;
        if (currentUserId == Guid.Empty)
            return Results.Unauthorized();
        // Preserve both STARTED and IN_PROGRESS states; expired test sessions are not active.
        var hasActiveAttempt = await context.Attempts.AsNoTracking().AnyAsync(a =>
            a.UserId == currentUserId &&
            (a.Status == AttemptStatus.Started || a.Status == AttemptStatus.InProgress) &&
            a.StartedAt.AddSeconds(a.DurationSec) > now, token);
        return Results.Ok(new ApiResultDto(true, "Active attempt status", new { hasActiveAttempt }));
    }

    public async Task<IResult> GetPlacementCompletionStatus(CancellationToken token)
    {
        var userId = user.UserId;
        var latestPlacement = await context.PlacementResults.AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(k => k.CreatedAt)
            .FirstOrDefaultAsync(token);

        if (latestPlacement != null)
        {
            if (await placementWorkflow.TryApplyTimeoutFallbackAsync(latestPlacement.AttemptId, token))
            {
                latestPlacement = await context.PlacementResults.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == latestPlacement.Id, token) ?? latestPlacement;
            }

            var attempt = await context.Attempts.AsNoTracking()
                .Include(a => a.Answers)
                .FirstOrDefaultAsync(a => a.Id == latestPlacement.AttemptId, token);

            var completed = attempt?.Status is AttemptStatus.Submitted or AttemptStatus.Graded || attempt == null;
            var response = new PlacementCompletionResponse(
                completed,
                latestPlacement.AttemptId,
                latestPlacement.ExamId,
                attempt?.Status,
                attempt?.StartedAt,
                attempt?.SubmittedAt,
                attempt?.GradedAt,
                latestPlacement.Level,
                latestPlacement.Band,
                latestPlacement.CreatedAt,
                latestPlacement.UpdatedAt,
                PlacementWorkflow.PendingSkills(attempt, latestPlacement));
            var message = completed ? "Placement test completed" : "Placement test not completed";
            return Results.Ok(new ApiResultDto(true, message, response));
        }

        var submittedAttempts = await context.Attempts.AsNoTracking()
            .Where(a => a.UserId == userId &&
                        (a.Status == AttemptStatus.Submitted || a.Status == AttemptStatus.Graded))
            .OrderByDescending(a => a.SubmittedAt ?? a.UpdatedAt)
            .Select(a => new
            {
                a.Id,
                a.ExamId,
                a.Status,
                a.StartedAt,
                a.SubmittedAt,
                a.GradedAt,
                a.PaperJson
            })
            .ToListAsync(token);

        foreach (var attempt in submittedAttempts)
        {
            var category = TryGetExamCategory(attempt.PaperJson);
            if (!string.Equals(category, ExamCategory.PLACEMENT, StringComparison.OrdinalIgnoreCase))
                continue;

            var response = new PlacementCompletionResponse(
                true,
                attempt.Id,
                attempt.ExamId,
                attempt.Status,
                attempt.StartedAt,
                attempt.SubmittedAt,
                attempt.GradedAt,
                null,
                null,
                attempt.SubmittedAt ?? attempt.StartedAt,
                attempt.GradedAt ?? attempt.SubmittedAt ?? attempt.StartedAt);
            return Results.Ok(new ApiResultDto(true, "Placement test completed", response));
        }

        return Results.Ok(new ApiResultDto(true, "Placement test not completed", null!));
    }

    public async Task<IResult> GetLatestPlacement(CancellationToken token)
    {
        var userId = user.UserId;
        var placementEntity = await context.PlacementResults.AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(k => k.CreatedAt)
            .FirstOrDefaultAsync(token);

        if (placementEntity != null && await placementWorkflow.TryApplyTimeoutFallbackAsync(placementEntity.AttemptId, token))
        {
            placementEntity = await context.PlacementResults.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == placementEntity.Id, token) ?? placementEntity;
        }

        if (placementEntity == null)
            return Results.NotFound(new ApiResultDto(false, "Not found any placement", null!));
        
        // Deserialize JSON grades to typed DTOs
        WritingGradeDto? writingGrade = null;
        SpeakingGradeDto? speakingGrade = null;
        
        if (!string.IsNullOrEmpty(placementEntity.WritingGradeJson))
        {
            try
            {
                writingGrade = System.Text.Json.JsonSerializer.Deserialize<WritingGradeDto>(
                    placementEntity.WritingGradeJson,
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch { /* ignore parse errors */ }
        }
        
        if (!string.IsNullOrEmpty(placementEntity.SpeakingGradeJson))
        {
            try
            {
                speakingGrade = System.Text.Json.JsonSerializer.Deserialize<SpeakingGradeDto>(
                    placementEntity.SpeakingGradeJson,
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch { /* ignore parse errors */ }
        }
        
        var attempt = await context.Attempts.AsNoTracking().Include(a => a.Answers)
            .FirstOrDefaultAsync(a => a.Id == placementEntity.AttemptId && a.UserId == userId, token);
        var placement = new PlacementResultResponse(
            placementEntity.Id,
            placementEntity.UserId,
            placementEntity.ExamId,
            placementEntity.AttemptId,
            placementEntity.ReadingCorrect,
            placementEntity.ReadingTotal,
            placementEntity.ListeningCorrect,
            placementEntity.ListeningTotal,
            placementEntity.WritingBand,
            placementEntity.SpeakingBand,
            placementEntity.TotalCorrect,
            placementEntity.Level,
            placementEntity.Band,
            placementEntity.CreatedAt,
            placementEntity.UpdatedAt,
            writingGrade,
            speakingGrade,
            PlacementWorkflow.PendingSkills(attempt, placementEntity)
        );
        
        return Results.Ok(new ApiResultDto(true, "Latest placement evaluation", placement));
    }

    public async Task<IResult> GetPublicExamStats(CancellationToken token)
    {
        var stats = await context.Attempts.AsNoTracking()
            .GroupBy(a => a.ExamId)
            .Select(g => new PublicExamAttemptStatsDto(
                g.Key,
                g.Count(),
                g.Count(a => a.Status == AttemptStatus.Graded
                    || a.Status == AttemptStatus.Submitted
                    || a.SubmittedAt != null)
            ))
            .ToListAsync(token);

        return Results.Ok(new ApiResultDto(true, "Success", stats));
    }


    public async Task<IResult> ReviewAnswer(
        Guid attemptId,
        Guid questionId,
        ManualReviewDecisionRequest request,
        CancellationToken token)
    {
        // A serializable transaction makes a single pending-review transition and its
        // score/projection updates atomic, even with concurrent editorial requests.
        try
        {
            return await context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                try
                {
                    await using var transaction = context.Database.IsRelational()
                        ? await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, token)
                        : null;
                    var attempt = await context.Attempts.Include(a => a.Answers)
                        .FirstOrDefaultAsync(a => a.Id == attemptId, token);
                    if (attempt is null)
                        return Results.NotFound(new ApiResultDto(false, "Attempt not found", new { attemptId }));

                    // D04 is strictly an optional Grammar near-miss correction. Never finish
                    // an async Placement or alter an unrelated objective skill here.
                    if (attempt.Status != AttemptStatus.Graded || attempt.PaperJson is null ||
                        !string.Equals(TryGetExamCategory(attempt.PaperJson), ExamCategory.GRAMMAR, StringComparison.OrdinalIgnoreCase))
                        return Results.Conflict(new ApiResultDto(false, "Only graded Grammar attempts can be manually reviewed.", null!));

                    var answer = attempt.Answers.FirstOrDefault(a => a.QuestionId == questionId);
                    if (answer is null)
                        return Results.NotFound(new ApiResultDto(false, "Answer not found for question", new { attemptId, questionId }));

                    if (answer.RagFeedbackJson is null ||
                        System.Text.Json.Nodes.JsonNode.Parse(answer.RagFeedbackJson.RootElement.GetRawText()) is not System.Text.Json.Nodes.JsonObject feedback ||
                        feedback["manualReview"] is not System.Text.Json.Nodes.JsonObject review ||
                        review["status"] is not System.Text.Json.Nodes.JsonValue statusValue ||
                        !statusValue.TryGetValue<string>(out var reviewStatus) || reviewStatus != "pending_review")
                        return Results.Conflict(new ApiResultDto(false, "Answer does not have a pending manual review.", null!));

                    var (proto, dto) = ParseSnapshot(attempt.PaperJson);
                    var compiled = proto is not null ? answerKeyBuilder.FromProto(proto)
                        : dto is not null ? answerKeyBuilder.FromDto(dto) : null;
                    if (compiled is null || compiled.TotalPoints <= 0 ||
                        !compiled.Keys.TryGetValue(questionId, out var qKey) ||
                        !string.Equals(qKey.Skill, QuestionSkill.Grammar, StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(qKey.QuestionType, QuestionType.ShortAnswer, StringComparison.OrdinalIgnoreCase))
                        return Results.Conflict(new ApiResultDto(false, "Reviewed question is not an eligible Grammar short answer.", null!));

                    var reviewerId = user.UserId;
                    if (reviewerId == Guid.Empty)
                        return Results.Unauthorized();

                    answer.IsCorrect = request.Approved;
                    answer.AwardedPoints = request.Approved ? qKey.QuestionPoints : 0m;
                    var reviewedAt = DateTime.UtcNow;
                    review["status"] = request.Approved ? "approved" : "rejected";
                    review["reviewerUserId"] = reviewerId.ToString();
                    review["note"] = request.Note;
                    review["reviewedAtUtc"] = reviewedAt.ToString("O");
                    answer.RagFeedbackJson = JsonDocument.Parse(feedback.ToJsonString());

                    attempt.RawScore = attempt.Answers.Where(a => compiled.Keys.ContainsKey(a.QuestionId)).Sum(a => a.AwardedPoints ?? 0m);
                    attempt.ScaledScore = Math.Round(attempt.RawScore.Value / compiled.TotalPoints * 100m, 2);
                    // Keep the existing completion status/timestamp and single completion/XP event.
                    attempt.UpdatedAt = reviewedAt;

                    if (diagnosticProfileService != null)
                        await diagnosticProfileService.CorrectReviewedGrammarAttemptAsync(attempt.Id, attempt.UserId,
                            (double)attempt.RawScore.Value, (double)compiled.TotalPoints,
                            attempt.SubmittedAt ?? attempt.StartedAt, reviewedAt, token);

                    await context.SaveChangesAsync(token);
                    if (transaction != null) await transaction.CommitAsync(token);

                    return Results.Ok(new ApiResultDto(true, "Manual review decision recorded", new
                    {
                        attemptId = attempt.Id,
                        questionId,
                        approved = request.Approved,
                        awardedPoints = answer.AwardedPoints,
                        rawScore = attempt.RawScore,
                        scaledScore = attempt.ScaledScore,
                        status = attempt.Status,
                    }));
                }
                catch
                {
                    context.ChangeTracker.Clear();
                    throw;
                }
            });
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex.GetBaseException() is Npgsql.PostgresException
              { SqlState: Npgsql.PostgresErrorCodes.SerializationFailure or Npgsql.PostgresErrorCodes.DeadlockDetected })
        {
            context.ChangeTracker.Clear();
            return Results.Conflict(new ApiResultDto(false, "The review changed concurrently. Reload before retrying.", null!));
        }
    }

    private static bool HasFinalizedManualReview(JsonDocument? ragFeedback)
    {
        if (ragFeedback is null || ragFeedback.RootElement.ValueKind != JsonValueKind.Object)
            return false;
        if (!ragFeedback.RootElement.TryGetProperty("manualReview", out var mr) || mr.ValueKind != JsonValueKind.Object)
            return false;
        if (!mr.TryGetProperty("status", out var st) || st.ValueKind != JsonValueKind.String)
            return false;
        var val = st.GetString();
        return string.Equals(val, "approved", StringComparison.OrdinalIgnoreCase)
            || string.Equals(val, "rejected", StringComparison.OrdinalIgnoreCase);
    }

    private static (InternalDeliveryExam? Proto, InternalExamDto.InternalDeliveryExam? Dto) ParseSnapshot(JsonDocument paperJson)
    {
        try
        {
            var parser = new JsonParser(JsonParser.Settings.Default!.WithIgnoreUnknownFields(true)!);
            return (parser.Parse<InternalDeliveryExam>(paperJson.RootElement.GetRawText()), null);
        }
        catch
        {
            try
            {
                var dto = paperJson.RootElement.Deserialize<InternalExamDto.InternalDeliveryExam>(
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                return (null, dto);
            }
            catch
            {
                return (null, null);
            }
        }
    }

    private static string? TryGetExamCategory(JsonDocument? paperJson)
    {
        if (paperJson == null) return null;
        try
        {
            var parser = new JsonParser(JsonParser.Settings.Default!.WithIgnoreUnknownFields(true)!);
            var proto = parser.Parse<InternalDeliveryExam>(paperJson.RootElement.GetRawText());
            return proto?.Category;
        }
        catch
        {
            try
            {
                var dto = paperJson.RootElement.Deserialize<InternalExamDto.InternalDeliveryExam>(
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }
                );
                return dto?.Category;
            }
            catch
            {
                return null;
            }
        }
    }

}
