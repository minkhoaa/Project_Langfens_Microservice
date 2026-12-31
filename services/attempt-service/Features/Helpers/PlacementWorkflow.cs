using System.Text.Json;
using attempt_service.Domain.Entities;
using attempt_service.Domain.Enums;
using attempt_service.Infrastructure.Persistence;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shared.ExamDto.Contracts.Exam.Enums;
using Shared.ExamDto.Contracts.Speaking;
using Shared.ExamDto.Contracts.Writing;
using Shared.PublicContracts.Events;

namespace attempt_service.Features.Helpers
{
    public interface IPlacementWorkflow
    {

        Task OnPlacementSubmittedAsync(
               Guid attemptId,
               Guid? writingQuestionId,
               string? writingTask,
               string? writingAnswer,
               Guid? speakingQuestionId,
               string? speakingTask,
               string? speakingAnswerJson,
               int listeningCorrect, int listeningTotal,
               int readingCorrect, int readingTotal,
               CancellationToken token);
        Task OnWritingGradedAsync(WritingGradeResponseMessage msg, CancellationToken token);
        Task OnSpeakingGradedAsync(SpeakingGradingResponseMessage msg, CancellationToken token);
        Task<bool> TryApplyTimeoutFallbackAsync(Guid attemptId, CancellationToken token) => Task.FromResult(false);
        Task<int> ResolveTimedOutPlacementsAsync(CancellationToken token) => Task.FromResult(0);
    }
    public class PlacementWorkflow : IPlacementWorkflow
    {
        private const int MaxConcurrencyRetries = 5;
        private static readonly JsonSerializerOptions CaseInsensitiveJson = new() { PropertyNameCaseInsensitive = true };
        private readonly AttemptDbContext _context;
        private readonly IPublishEndpoint _bus;
        private readonly ILogger<PlacementWorkflow> _logger;
        public PlacementWorkflow(AttemptDbContext context, IPublishEndpoint bus, ILogger<PlacementWorkflow> logger)
        {
            _context = context;
            _bus = bus;
            _logger = logger;
        }

        private static TimeSpan GetPlacementTimeout()
        {
            var raw = Environment.GetEnvironmentVariable("PLACEMENT_GRADING_TIMEOUT_SECONDS");
            if (int.TryParse(raw, out var seconds) && seconds > 0)
                return TimeSpan.FromSeconds(seconds);
            return TimeSpan.FromSeconds(120);
        }
        public async Task OnPlacementSubmittedAsync(
           Guid attemptId,
           Guid? writingQuestionId,
           string? writingTask,
           string? writingAnswer,
           Guid? speakingQuestionId,
           string? speakingTask,
           string? speakingAnswerJson,
           int listeningCorrect, int listeningTotal,
           int readingCorrect, int readingTotal,
           CancellationToken token)
        {
            var attempt = await _context.Attempts.Include(k => k.PlacementResults)
            .FirstOrDefaultAsync(k => k.Id == attemptId, token)
                ?? throw new Exception("Attempt not found");
            var placement = await _context.PlacementResults.FirstOrDefaultAsync(k => k.AttemptId == attemptId, token)
                    ?? new PlacementResult
                    {
                        AttemptId = attemptId,
                        ExamId = attempt.ExamId,
                        UserId = attempt.UserId,
                        CreatedAt = DateTime.UtcNow
                    };
            decimal? readingBand = null;
            if (readingTotal > 0)
            {
                readingBand = IeltsBandConverter.FromAcademicReadingScaled(
                    readingCorrect, readingTotal);
            }

            decimal? listeningBand = null;
            if (listeningTotal > 0)
            {
                listeningBand = IeltsBandConverter.FromAcademicListeningScaled(
                    listeningCorrect, listeningTotal);
            }
            placement.ReadingCorrect = readingCorrect;
            placement.ReadingTotal = readingTotal;
            placement.ListeningCorrect = listeningCorrect;
            placement.ListeningTotal = listeningTotal;
            placement.TotalCorrect = listeningCorrect + readingCorrect;

            // Writing and Speaking grades arrive asynchronously after submission
            placement.WritingBand = null;
            placement.SpeakingBand = null;
            placement.UpdatedAt = DateTime.UtcNow;
            var mapped = PlacementLevelMapper.Map(
                new PlacementLevelMapper.PlacementScore(
                    readingBand,
                    listeningBand,
                    placement.WritingBand,
                    placement.SpeakingBand
                ));
            placement.Level = mapped.Level;
            placement.Band = mapped.Band;   // overall placementBand
            placement.UpdatedAt = DateTime.UtcNow;


            if (_context.Entry(placement).State == EntityState.Detached)
                _context.PlacementResults.Add(placement);
            else _context.PlacementResults.Update(placement);

            await _context.SaveChangesAsync(token);
            var hasWriting =
                    writingQuestionId.HasValue &&
                    !string.IsNullOrWhiteSpace(writingAnswer);
            if (hasWriting)
            {
                var writingRequest = new WritingGradeRequestMessage(
                    attemptId, attempt.UserId, writingQuestionId, QuestionSkill.Writing, writingTask, writingAnswer,
                    MinWordCount: 120); // Placement short essay: 120–150 words.
                _logger.LogInformation("Publishing writing grade request for attempt {AttemptId}", attemptId);

                await _bus.Publish(writingRequest, token);
            }
            var speakingPublished = false;
            var hasSpeaking =
                speakingQuestionId.HasValue &&
                !string.IsNullOrWhiteSpace(speakingAnswerJson);
            if (hasSpeaking)
            {
                SpeakingAudioMeta? audioMeta = null;
                try
                {
                    audioMeta = JsonSerializer.Deserialize<SpeakingAudioMeta>(speakingAnswerJson!, CaseInsensitiveJson);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex,
                        "Failed to deserialize speaking answer for attempt {AttemptId}", attemptId);
                }
                var resolvedPublicId = FirstNonEmpty(audioMeta?.PublicId, audioMeta?.StorageObjectKey);
                var resolvedAudioRef = FirstNonEmpty(audioMeta?.AudioUrl, resolvedPublicId);
                if (audioMeta != null && !string.IsNullOrWhiteSpace(resolvedAudioRef))
                {
                    var speakingRequest = new SpeakingGradingRequestMessage(
                        AttemptId: attemptId,
                        UserId: attempt.UserId,
                        QuestionId: speakingQuestionId,
                        Skill: QuestionSkill.Speaking,
                        Prompt: speakingTask,
                        AudioUrl: resolvedAudioRef,
                        Format: audioMeta.Format,
                        Duration: (int)(audioMeta.DurationSec ?? 0),
                        Bytes: audioMeta.Bytes,
                        PublicId: resolvedPublicId
                    );
                    _logger.LogInformation("Publishing speaking grade request for attempt {AttemptId}", attemptId);
                    await _bus.Publish(speakingRequest, token);
                    speakingPublished = true;
                }
            }
            if (hasWriting || speakingPublished)
            {
                if (attempt.Status is AttemptStatus.Started or AttemptStatus.InProgress or AttemptStatus.Graded)
                    attempt.Status = AttemptStatus.Submitted;

                await _context.SaveChangesAsync(token);
            }
        }

        public Task OnWritingGradedAsync(WritingGradeResponseMessage response, CancellationToken token)
            => ApplyAsyncSkillUpdateAsync(
                response.AttemptId,
                QuestionSkill.Writing,
                placement =>
                {
                    placement.WritingBand = (decimal)response.OverallBand;
                    placement.WritingGradeJson = JsonSerializer.Serialize(response);
                },
                token);

        public Task OnSpeakingGradedAsync(SpeakingGradingResponseMessage response, CancellationToken token)
            => ApplyAsyncSkillUpdateAsync(
                response.AttemptId,
                QuestionSkill.Speaking,
                placement =>
                {
                    placement.SpeakingBand = (decimal)response.OverallBand;
                    placement.SpeakingGradeJson = JsonSerializer.Serialize(response);
                },
                token);

        public async Task<bool> TryApplyTimeoutFallbackAsync(Guid attemptId, CancellationToken token)
        {
            var timeout = GetPlacementTimeout();
            var completionEventStaged = false;
            for (var retry = 0; retry < MaxConcurrencyRetries; retry++)
            {
                if (retry > 0)
                    DetachDomainEntities();

                var attempt = await _context.Attempts
                    .FirstOrDefaultAsync(a => a.Id == attemptId, token);
                if (attempt == null || attempt.Status != AttemptStatus.Submitted)
                {
                    if (completionEventStaged)
                        DiscardStagedCompletionOutboxMessages();
                    return false;
                }

                var placement = await _context.PlacementResults
                    .FirstOrDefaultAsync(p => p.AttemptId == attemptId, token);
                if (placement == null)
                {
                    if (completionEventStaged)
                        DiscardStagedCompletionOutboxMessages();
                    return false;
                }

                var submittedAt = attempt.SubmittedAt ?? placement.CreatedAt;
                if (DateTime.UtcNow - submittedAt < timeout)
                {
                    if (completionEventStaged)
                        DiscardStagedCompletionOutboxMessages();
                    return false;
                }

                RecomputePlacementOverall(placement);
                placement.UpdatedAt = DateTime.UtcNow;
                attempt.Status = AttemptStatus.Graded;
                attempt.GradedAt = DateTime.UtcNow;

                if (!completionEventStaged)
                {
                    await _bus.Publish(new AttemptCompletedEvent(
                        attempt.UserId,
                        attempt.Id,
                        ExamCategory.PLACEMENT,
                        placement.TotalCorrect), token);
                    completionEventStaged = true;
                }

                try
                {
                    await _context.SaveChangesAsync(token);
                    _logger.LogWarning(
                        "Placement attempt {AttemptId} timed out after {TimeoutSeconds}s waiting for async Writing/Speaking grades; finalized with available bands (W={WritingBand}, S={SpeakingBand}).",
                        attemptId, timeout.TotalSeconds, placement.WritingBand, placement.SpeakingBand);
                    return true;
                }
                catch (Exception ex) when (IsRetryableConcurrencyException(ex) && retry < MaxConcurrencyRetries - 1)
                {
                    if (_context.Database.CurrentTransaction != null && ex is DbUpdateException { InnerException: PostgresException { SqlState: "40001" } })
                        throw;
                    _logger.LogWarning(ex, "Concurrency conflict applying placement timeout fallback for attempt {AttemptId}, retrying ({Retry})", attemptId, retry + 1);
                    await Task.Delay(25 * (retry + 1), token);
                }
            }

            if (completionEventStaged)
                DiscardStagedCompletionOutboxMessages();
            return false;
        }

        public async Task<int> ResolveTimedOutPlacementsAsync(CancellationToken token)
        {
            var cutoff = DateTime.UtcNow - GetPlacementTimeout();
            var timedOutIds = await _context.Attempts
                .AsNoTracking()
                .Where(a => a.Status == AttemptStatus.Submitted
                    && a.SubmittedAt.HasValue
                    && a.SubmittedAt.Value <= cutoff
                    && a.PlacementResults.Any())
                .Select(a => a.Id)
                .Take(20)
                .ToListAsync(token);

            var resolved = 0;
            foreach (var id in timedOutIds)
            {
                if (await TryApplyTimeoutFallbackAsync(id, token))
                    resolved++;
            }
            return resolved;
        }

        private async Task ApplyAsyncSkillUpdateAsync(
            Guid attemptId,
            string updatedSkill,
            Action<PlacementResult> applyPartial,
            CancellationToken token)
        {
            var completionEventStaged = false;
            for (var retry = 0; retry < MaxConcurrencyRetries; retry++)
            {
                if (retry > 0)
                    DetachDomainEntities();

                var placement = await _context.PlacementResults
                    .FirstOrDefaultAsync(k => k.AttemptId == attemptId, token);

                if (placement == null)
                {
                    _logger.LogWarning("PlacementResult not found for attempt {AttemptId}, will retry", attemptId);
                    throw new InvalidOperationException($"PlacementResult not found for attempt {attemptId}");
                }

                // Apply atomic partial update for ONLY the arriving skill, preserving any sibling skill
                // band already committed on the latest DB row.
                var previousWriting = placement.WritingGradeJson;
                var previousSpeaking = placement.SpeakingGradeJson;
                var previousWritingBand = placement.WritingBand;
                var previousSpeakingBand = placement.SpeakingBand;
                applyPartial(placement);
                if (previousWriting != placement.WritingGradeJson || previousSpeaking != placement.SpeakingGradeJson
                    || previousWritingBand != placement.WritingBand || previousSpeakingBand != placement.SpeakingBand)
                {
                    RecomputePlacementOverall(placement);
                    placement.UpdatedAt = DateTime.UtcNow;
                }

                // Mark GRADED only once every submitted async skill has been graded.
                var attempt = await _context.Attempts
                    .Include(a => a.Answers)
                    .FirstOrDefaultAsync(a => a.Id == attemptId, token);

                var writingPending = !placement.WritingBand.HasValue
                    && HasSubmittedSkill(attempt, QuestionSkill.Writing);
                var speakingPending = !placement.SpeakingBand.HasValue
                    && HasSubmittedSkill(attempt, QuestionSkill.Speaking);

                if (attempt != null && !writingPending && !speakingPending)
                {
                    var transitioningToGraded = attempt.Status != AttemptStatus.Graded;
                    attempt.Status = AttemptStatus.Graded;
                    if (transitioningToGraded)
                        attempt.GradedAt = DateTime.UtcNow;
                    if (transitioningToGraded && !completionEventStaged)
                    {
                        await _bus.Publish(new AttemptCompletedEvent(
                            attempt.UserId,
                            attempt.Id,
                            ExamCategory.PLACEMENT,
                            placement.TotalCorrect), token);
                        completionEventStaged = true;
                    }
                    else if (!transitioningToGraded && completionEventStaged)
                    {
                        // A concurrent worker already transitioned this attempt to Graded and emitted
                        // AttemptCompletedEvent; drop our uncommitted staged copy before persisting the skill band.
                        DiscardStagedCompletionOutboxMessages();
                        completionEventStaged = false;
                    }
                }
                else if (completionEventStaged)
                {
                    DiscardStagedCompletionOutboxMessages();
                    completionEventStaged = false;
                }

                try
                {
                    await _context.SaveChangesAsync(token);
                    return;
                }
                catch (Exception ex) when (IsRetryableConcurrencyException(ex) && retry < MaxConcurrencyRetries - 1)
                {
                    // Inside MassTransit's REPEATABLE READ Outbox transaction, Postgres 40001 aborts the
                    // current transaction; let UseMessageRetry roll back and retry with a fresh snapshot.
                    if (_context.Database.CurrentTransaction != null && ex is DbUpdateException { InnerException: PostgresException { SqlState: "40001" } })
                        throw;

                    _logger.LogWarning(
                        ex,
                        "Optimistic concurrency conflict updating {Skill} placement grade for attempt {AttemptId} (retry {Retry}/{MaxRetries})",
                        updatedSkill, attemptId, retry + 1, MaxConcurrencyRetries);
                    await Task.Delay(25 * (retry + 1), token);
                }
            }
        }

        private void DetachDomainEntities()
        {
            // Never call ChangeTracker.Clear() here: MassTransit EF Core Outbox/Inbox tracks
            // OutboxState, InboxState, and OutboxMessage on this DbContext, and detaching
            // OutboxState while the scoped BusOutbox retains its OutboxId triggers FK 23503 on retry.
            foreach (var entry in _context.ChangeTracker.Entries().ToList())
            {
                if (entry.Entity is Domain.Entities.Attempt or PlacementResult or AttemptAnswer)
                    entry.State = EntityState.Detached;
            }
        }

        private void DiscardStagedCompletionOutboxMessages()
        {
            foreach (var entry in _context.ChangeTracker.Entries().ToList())
            {
                if (entry.State != EntityState.Added) continue;
                if (!string.Equals(entry.Entity.GetType().Name, "OutboxMessage", StringComparison.Ordinal)) continue;
                var msgType = entry.Property("MessageType").CurrentValue as string;
                if (!string.IsNullOrEmpty(msgType)
                    && msgType.Contains(nameof(AttemptCompletedEvent), StringComparison.Ordinal))
                {
                    entry.State = EntityState.Detached;
                }
            }
        }

        private static string? FirstNonEmpty(params string?[] candidates) =>
            candidates.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();

        private static bool IsRetryableConcurrencyException(Exception ex) =>
            ex is DbUpdateConcurrencyException
            || (ex is DbUpdateException dbEx && dbEx.InnerException is PostgresException { SqlState: "40001" });

        private static void RecomputePlacementOverall(PlacementResult placement)
        {
            decimal? readingBand = placement.ReadingTotal > 0
                ? IeltsBandConverter.FromAcademicReadingScaled(placement.ReadingCorrect, placement.ReadingTotal)
                : null;

            decimal? listeningBand = placement.ListeningTotal > 0
                ? IeltsBandConverter.FromAcademicListeningScaled(placement.ListeningCorrect, placement.ListeningTotal)
                : null;

            var mapped = PlacementLevelMapper.Map(
                new PlacementLevelMapper.PlacementScore(
                    readingBand,
                    listeningBand,
                    placement.WritingBand,
                    placement.SpeakingBand));
            placement.Level = mapped.Level;
            placement.Band = mapped.Band;
        }

        internal static string[] PendingSkills(Domain.Entities.Attempt? attempt, PlacementResult placement)
        {
            var pending = new List<string>();
            if (!placement.WritingBand.HasValue && HasSubmittedSkill(attempt, QuestionSkill.Writing))
                pending.Add(QuestionSkill.Writing);
            if (!placement.SpeakingBand.HasValue && HasSubmittedSkill(attempt, QuestionSkill.Speaking))
                pending.Add(QuestionSkill.Speaking);
            return pending.ToArray();
        }

        internal static bool HasSubmittedSkill(Domain.Entities.Attempt? attempt, string skill)
        {
            if (attempt?.PaperJson == null || attempt.Answers.Count == 0)
                return false;

            var skillQuestionIds = ExtractSkillQuestionIds(attempt.PaperJson, skill);
            if (skillQuestionIds.Count == 0)
                return false;

            foreach (var answer in attempt.Answers)
            {
                if (!skillQuestionIds.Contains(answer.QuestionId) || string.IsNullOrWhiteSpace(answer.TextAnswer))
                    continue;

                if (string.Equals(skill, QuestionSkill.Speaking, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        var meta = JsonSerializer.Deserialize<SpeakingAudioMeta>(answer.TextAnswer, CaseInsensitiveJson);
                        if (meta != null && !string.IsNullOrWhiteSpace(FirstNonEmpty(meta.AudioUrl, meta.PublicId, meta.StorageObjectKey)))
                            return true;
                    }
                    catch
                    {
                        // Ignore invalid speaking payload; no speaking grading request was published.
                    }
                }
                else
                {
                    return true;
                }
            }

            return false;
        }

        private static HashSet<Guid> ExtractSkillQuestionIds(JsonDocument paperJson, string skill)
        {
            var ids = new HashSet<Guid>();
            try
            {
                if (!paperJson.RootElement.TryGetProperty("sections", out var sections)
                    || sections.ValueKind != JsonValueKind.Array)
                {
                    return ids;
                }

                void ScanQuestions(JsonElement questionsEl)
                {
                    foreach (var q in questionsEl.EnumerateArray())
                    {
                        if (!q.TryGetProperty("id", out var idEl) || !Guid.TryParse(idEl.GetString(), out var qid))
                            continue;
                        if (q.TryGetProperty("skill", out var skillEl)
                            && string.Equals(skillEl.GetString(), skill, StringComparison.OrdinalIgnoreCase))
                        {
                            ids.Add(qid);
                        }
                    }
                }

                foreach (var section in sections.EnumerateArray())
                {
                    if (section.TryGetProperty("questionGroups", out var groupsEl)
                        && groupsEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var grp in groupsEl.EnumerateArray())
                        {
                            if (grp.TryGetProperty("questions", out var questionsEl)
                                && questionsEl.ValueKind == JsonValueKind.Array)
                            {
                                ScanQuestions(questionsEl);
                            }
                        }
                    }

                    if (section.TryGetProperty("questions", out var directQuestionsEl)
                        && directQuestionsEl.ValueKind == JsonValueKind.Array)
                    {
                        ScanQuestions(directQuestionsEl);
                    }
                }
            }
            catch
            {
                // Ignore malformed snapshot JSON.
            }

            return ids;
        }

    }

    public sealed class PlacementTimeoutHostedService(
        IServiceScopeFactory scopeFactory,
        ILogger<PlacementTimeoutHostedService> logger) : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
                    using var scope = scopeFactory.CreateScope();
                    var workflow = scope.ServiceProvider.GetRequiredService<IPlacementWorkflow>();
                    await workflow.ResolveTimedOutPlacementsAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "PlacementTimeoutHostedService sweep failed");
                }
            }
        }
    }
}