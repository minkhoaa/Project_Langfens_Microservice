using System.Text.Json;
using attempt_service.Domain.Entities;
using attempt_service.Domain.Enums;
using attempt_service.Infrastructure.Persistence;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts.Exam.Enums;
using Shared.ExamDto.Contracts.Speaking;
using Shared.ExamDto.Contracts.Writing;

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
    }
    public class PlacementWorkflow : IPlacementWorkflow
    {
        private readonly AttemptDbContext _context;
        private readonly IPublishEndpoint _bus;
        private readonly ILogger<PlacementWorkflow> _logger;
        public PlacementWorkflow(AttemptDbContext context, IPublishEndpoint bus, ILogger<PlacementWorkflow> logger)
        {
            _context = context;
            _bus = bus;
            _logger = logger;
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
                var writingRequest = new WritingGradeRequestMessage
                (attemptId, attempt.UserId, writingQuestionId, QuestionSkill.Writing, writingTask, writingAnswer);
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
                    audioMeta = JsonSerializer.Deserialize<SpeakingAudioMeta>(speakingAnswerJson!);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex,
                        "Failed to deserialize speaking answer for attempt {AttemptId}", attemptId);
                }
                if (audioMeta != null && !string.IsNullOrWhiteSpace(audioMeta.AudioUrl))
                {
                    var speakingRequest = new SpeakingGradingRequestMessage(
                        AttemptId: attemptId,
                        UserId: attempt.UserId,
                        QuestionId: speakingQuestionId,
                        Skill: QuestionSkill.Speaking,
                        Prompt: speakingTask,
                        AudioUrl: audioMeta.AudioUrl,
                        Format: audioMeta.Format,
                        Duration: (int)(audioMeta.DurationSec ?? 0),
                        Bytes: audioMeta.Bytes,
                        PublicId: audioMeta.PublicId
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

        public async Task OnWritingGradedAsync(WritingGradeResponseMessage response, CancellationToken token)
        {
            var placement = await _context.PlacementResults
                .FirstOrDefaultAsync(k => k.AttemptId == response.AttemptId, token);

            if (placement == null)
            {
                _logger.LogWarning("PlacementResult not found for attempt {AttemptId}, will retry", response.AttemptId);
                throw new InvalidOperationException($"PlacementResult not found for attempt {response.AttemptId}");
            }

            placement.WritingBand = (decimal)response.OverallBand;
            placement.WritingGradeJson = JsonSerializer.Serialize(response);
            decimal? readingBand = null;
            if (placement.ReadingTotal > 0)
            {
                readingBand = IeltsBandConverter.FromAcademicReadingScaled(
                    placement.ReadingCorrect,
                    placement.ReadingTotal);
            }

            decimal? listeningBand = null;
            if (placement.ListeningTotal > 0)
            {
                listeningBand = IeltsBandConverter.FromAcademicListeningScaled(
                    placement.ListeningCorrect,
                    placement.ListeningTotal);
            }
            var mapped = PlacementLevelMapper.Map(
                new PlacementLevelMapper.PlacementScore(
                    readingBand,
                    listeningBand,
                    placement.WritingBand,
                    placement.SpeakingBand
                ));
            placement.Level = mapped.Level;
            placement.Band = mapped.Band;
            placement.UpdatedAt = DateTime.UtcNow;

            _context.PlacementResults.Update(placement);

            // Mark GRADED only once every submitted async skill has been graded.
            var attempt = await _context.Attempts
                .Include(a => a.Answers)
                .FirstOrDefaultAsync(a => a.Id == response.AttemptId, token);
            var speakingPending = !placement.SpeakingBand.HasValue
                && HasSubmittedSkill(attempt, QuestionSkill.Speaking);
            if (attempt != null && placement.WritingBand.HasValue && !speakingPending)
            {
                attempt.Status = AttemptStatus.Graded;
                attempt.GradedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync(token);
        }

        public async Task OnSpeakingGradedAsync(SpeakingGradingResponseMessage response, CancellationToken token)
        {
            var placement = await _context.PlacementResults
                .FirstOrDefaultAsync(k => k.AttemptId == response.AttemptId, token);

            if (placement == null)
            {
                _logger.LogWarning("PlacementResult not found for attempt {AttemptId}, will retry", response.AttemptId);
                throw new InvalidOperationException($"PlacementResult not found for attempt {response.AttemptId}");
            }

            placement.SpeakingBand = (decimal)response.OverallBand;
            placement.SpeakingGradeJson = JsonSerializer.Serialize(response);

            decimal? readingBand = null;
            if (placement.ReadingTotal > 0)
            {
                readingBand = IeltsBandConverter.FromAcademicReadingScaled(
                    placement.ReadingCorrect,
                    placement.ReadingTotal);
            }

            decimal? listeningBand = null;
            if (placement.ListeningTotal > 0)
            {
                listeningBand = IeltsBandConverter.FromAcademicListeningScaled(
                    placement.ListeningCorrect,
                    placement.ListeningTotal);
            }
            var mapped = PlacementLevelMapper.Map(
                new PlacementLevelMapper.PlacementScore(
                    readingBand,
                    listeningBand,
                    placement.WritingBand,
                    placement.SpeakingBand
                ));
            placement.Level = mapped.Level;
            placement.Band = mapped.Band;
            placement.UpdatedAt = DateTime.UtcNow;

            _context.PlacementResults.Update(placement);

            // Mark GRADED only once every submitted async skill has been graded.
            var attempt = await _context.Attempts
                .Include(a => a.Answers)
                .FirstOrDefaultAsync(a => a.Id == response.AttemptId, token);
            var writingPending = !placement.WritingBand.HasValue
                && HasSubmittedSkill(attempt, QuestionSkill.Writing);
            if (attempt != null && placement.SpeakingBand.HasValue && !writingPending)
            {
                attempt.Status = AttemptStatus.Graded;
                attempt.GradedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync(token);
        }

        private static bool HasSubmittedSkill(Domain.Entities.Attempt? attempt, string skill)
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
                        var meta = JsonSerializer.Deserialize<SpeakingAudioMeta>(answer.TextAnswer);
                        if (meta != null && !string.IsNullOrWhiteSpace(meta.AudioUrl))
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
}