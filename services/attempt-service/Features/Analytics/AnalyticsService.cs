using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using attempt_service.Domain.Enums;
using attempt_service.Features.Helpers;
using attempt_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;

namespace attempt_service.Features.Analytics;

public interface IAnalyticsService
{
    Task<IResult> GetSummary(Guid userId, CancellationToken token);
    Task<IResult> GetScoreTrend(Guid userId, int days, CancellationToken token, int? tzOffsetMin = null);
    Task<IResult> GetStrengthsWeaknesses(Guid userId, CancellationToken token);
    Task<IResult> GetRecentActivity(Guid userId, int limit, CancellationToken token);
    Task<IResult> GetWrongAnswers(Guid userId, string? skill, string? questionType, DateTime? fromDate, int page, int pageSize, CancellationToken token);
}

public class AnalyticsService(AttemptDbContext context) : IAnalyticsService
{
    public async Task<IResult> GetSummary(Guid userId, CancellationToken token)
    {
        var attempts = await context.Attempts
            .AsNoTracking()
            .Where(a => a.UserId == userId && a.Status == AttemptStatus.Graded)
            .ToListAsync(token);

        var activities = await context.LearnerActivities
            .AsNoTracking()
            .Where(a => a.UserId == userId && a.ActivityType != "EXAM_ATTEMPT")
            .ToListAsync(token);

        if (attempts.Count == 0 && activities.Count == 0)
        {
            return Results.Ok(new ApiResultDto(true, "No data", new AnalyticsSummaryDto(0, 0, 0, 0, new())));
        }

        var totalStudyTimeMin = attempts.Sum(a => a.DurationSec) / 60 + activities.Count * 10;
        var examActivities = activities
            .Where(a => IsIeltsExamSkill(a.Skill))
            .ToList();

        var scoredAttempts = attempts.Where(a => a.ScaledScore.HasValue).Select(a => a.ScaledScore!.Value).ToList();
        var scoredActivities = examActivities
            .Where(a => a.EvidenceWeight > 0 && a.NormalizedScore.HasValue)
            .Select(a => Math.Round((decimal)(a.NormalizedScore!.Value * 100.0), 2))
            .ToList();
        var allScores = scoredAttempts.Concat(scoredActivities).ToList();
        var avgScore = allScores.Count > 0 ? allScores.Average() : 0m;

        // Calculate streak across both graded attempts and all learning activities (including pronunciation practice)
        var activityDates = attempts
            .Where(a => a.SubmittedAt.HasValue)
            .Select(a => DateOnly.FromDateTime(a.SubmittedAt!.Value))
            .Concat(activities.Select(a => DateOnly.FromDateTime(a.OccurredAtUtc)))
            .ToList();
        var streak = CalculateStreakFromDates(activityDates);

        var placementBandsByAttempt = await context.PlacementResults
            .AsNoTracking()
            .Where(pr => pr.UserId == userId && pr.Band >= 0)
            .GroupBy(pr => pr.AttemptId)
            .Select(g => new { AttemptId = g.Key, Band = g.OrderByDescending(x => x.UpdatedAt).Select(x => x.Band).First() })
            .ToDictionaryAsync(x => x.AttemptId, x => x.Band, token);

        var testsBySkill = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var examBands = new List<(decimal Band, string Skill)>();
        foreach (var attempt in attempts)
        {
            var skill = ExtractAttemptSkill(attempt.PaperJson);
            if (!string.IsNullOrEmpty(skill))
            {
                testsBySkill[skill] = testsBySkill.GetValueOrDefault(skill) + 1;
            }

            if (placementBandsByAttempt.TryGetValue(attempt.Id, out var placementBand))
            {
                examBands.Add((IeltsBandConverter.RoundHalfBand(placementBand), "PLACEMENT"));
            }
            else if (attempt.ScaledScore.HasValue)
            {
                var isListening = string.Equals(skill, "LISTENING", StringComparison.OrdinalIgnoreCase);
                var band = IeltsBandConverter.FromScaledPercent(attempt.ScaledScore.Value, isListening: isListening);
                examBands.Add((band, string.IsNullOrEmpty(skill) ? "READING" : skill.ToUpperInvariant()));
            }
        }
        foreach (var act in examActivities)
        {
            var sk = act.Skill.Trim().ToUpperInvariant();
            testsBySkill[sk] = testsBySkill.GetValueOrDefault(sk) + 1;

            if (act.EvidenceWeight > 0 && act.NormalizedScore.HasValue)
            {
                decimal band;
                if (act.Score.HasValue && (act.MaxScore is 9.0 || (act.MaxScore is null && sk is "WRITING" or "SPEAKING" && act.Score.Value <= 9.0)))
                    band = IeltsBandConverter.RoundHalfBand((decimal)act.Score.Value);
                else if (sk is "READING" or "LISTENING")
                    band = IeltsBandConverter.FromScaledPercent((decimal)(act.NormalizedScore.Value * 100.0), isListening: sk == "LISTENING");
                else
                    band = IeltsBandConverter.RoundHalfBand((decimal)(act.NormalizedScore.Value * 9.0));

                if (band > 0) examBands.Add((band, sk));
            }
        }

        decimal? bestBand = null;
        string? bestBandSkill = null;
        decimal? averageBand = null;
        if (examBands.Count > 0)
        {
            var best = examBands.OrderByDescending(x => x.Band).First();
            bestBand = best.Band;
            bestBandSkill = best.Skill;
            averageBand = IeltsBandConverter.RoundHalfBand(examBands.Average(x => x.Band));
        }

        var summary = new AnalyticsSummaryDto(
            attempts.Count + examActivities.Count,
            totalStudyTimeMin,
            Math.Round(avgScore, 1),
            streak,
            testsBySkill,
            bestBand,
            averageBand,
            bestBandSkill
        );

        return Results.Ok(new ApiResultDto(true, "Summary fetched", summary));
    }

    public async Task<IResult> GetScoreTrend(Guid userId, int days, CancellationToken token, int? tzOffsetMin = null)
    {
        days = Math.Clamp(days, 7, 365);
        var tzOffset = tzOffsetMin.HasValue
            ? TimeSpan.FromMinutes(Math.Clamp(tzOffsetMin.Value, -840, 840))
            : TimeSpan.Zero;
        var startDate = DateTime.UtcNow.AddDays(-days);

        var attempts = await context.Attempts
            .AsNoTracking()
            .Where(a => a.UserId == userId 
                && a.Status == AttemptStatus.Graded 
                && a.SubmittedAt >= startDate
                && a.ScaledScore.HasValue)
            .OrderBy(a => a.SubmittedAt)
            .ToListAsync(token);

        var rawActivities = await context.LearnerActivities
            .AsNoTracking()
            .Where(a => a.UserId == userId
                && a.ActivityType != "EXAM_ATTEMPT"
                && a.OccurredAtUtc >= startDate
                && a.EvidenceWeight > 0
                && a.NormalizedScore.HasValue)
            .OrderBy(a => a.OccurredAtUtc)
            .ToListAsync(token);

        var activities = rawActivities
            .Where(a => IsIeltsExamSkill(a.Skill))
            .ToList();

        DateOnly ToBucketDate(DateTime utc) => DateOnly.FromDateTime(utc + tzOffset);

        var points = attempts
            .Select(a => (Date: ToBucketDate(a.SubmittedAt!.Value), Score: a.ScaledScore!.Value))
            .Concat(activities.Select(a => (Date: ToBucketDate(a.OccurredAtUtc), Score: Math.Round((decimal)(a.NormalizedScore!.Value * 100.0), 1))))
            .GroupBy(x => x.Date)
            .OrderBy(g => g.Key)
            .Select(g => new ScoreTrendPointDto(
                g.Key,
                Math.Round(g.Average(x => x.Score), 1),
                g.Count()
            ))
            .ToList();

        return Results.Ok(new ApiResultDto(true, "Score trend fetched", new ScoreTrendDto(points)));
    }

    private static bool IsIeltsExamSkill(string? skill)
    {
        if (string.IsNullOrWhiteSpace(skill)) return false;
        return skill.Trim().ToUpperInvariant() is "READING" or "LISTENING" or "WRITING" or "SPEAKING" or "PLACEMENT";
    }

    public async Task<IResult> GetStrengthsWeaknesses(Guid userId, CancellationToken token)
    {
        var (strengths, weaknesses) = await ComputeStrengthsWeaknessesAsync(context, userId, token);
        if (strengths.Count == 0 && weaknesses.Count == 0)
        {
            return Results.Ok(new ApiResultDto(true, "No data", new StrengthsWeaknessesDto(new(), new())));
        }

        return Results.Ok(new ApiResultDto(true, "Strengths/weaknesses fetched",
            new StrengthsWeaknessesDto(strengths, weaknesses)));
    }

    private static readonly HashSet<string> CoarseDiagnosticTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "overall",
        "placement",
        "reading",
        "listening",
        "writing",
        "speaking",
        "pronunciation",
        "grammar",
        "vocabulary",
    };

    private static readonly HashSet<string> SubjectiveQuestionTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "AUDIO_RESPONSE",
        "WRITING_TASK",
        "LONG_TEXT",
    };

    private static bool IsCoarseDiagnosticTag(string? kcTag)
    {
        var raw = (kcTag ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(raw)) return true;
        var dotIdx = raw.IndexOf('.');
        if (dotIdx > 0 && dotIdx < raw.Length - 1)
        {
            var prefix = raw[..dotIdx].ToLowerInvariant();
            if (prefix is "exam" or "skill" or "rubric" or "gram" or "phon" or "lex" or "qtype")
                raw = raw[(dotIdx + 1)..];
        }
        return string.IsNullOrWhiteSpace(raw) || CoarseDiagnosticTags.Contains(raw.Trim());
    }

    private static string? NormalizeIeltsSkillForQuestionType(string? skill)
    {
        if (string.IsNullOrWhiteSpace(skill)) return null;
        return skill.Trim().ToUpperInvariant() switch
        {
            "READING" => "READING",
            "LISTENING" => "LISTENING",
            "WRITING" => "WRITING",
            "SPEAKING" or "PRONUNCIATION" => "SPEAKING",
            _ => null
        };
    }

    internal static async Task<(List<QuestionTypeAccuracyDto> Strengths, List<QuestionTypeAccuracyDto> Weaknesses)>
        ComputeStrengthsWeaknessesAsync(AttemptDbContext context, Guid userId, CancellationToken token)
    {
        var attempts = await context.Attempts
            .AsNoTracking()
            .Include(a => a.Answers)
            .Where(a => a.UserId == userId
                && a.Status == AttemptStatus.Graded)
            .ToListAsync(token);

        var hasObjectiveAnswers = attempts.Any(a => a.Answers.Any(ans => ans.IsCorrect.HasValue));
        var diagnosticProfiles = await context.LearnerDiagnosticProfiles
            .AsNoTracking()
            .Where(p => p.UserId == userId && p.SampleCount > 0)
            .ToListAsync(token);

        if (!hasObjectiveAnswers && diagnosticProfiles.Count == 0)
        {
            return (new(), new());
        }

        // Group objective answers by (Skill, QuestionType) using each question's real skill from PaperJson
        // so Reading & Listening stay cleanly separated and Placement never leaks as a fake skill/type.
        var objectiveEntries = new List<(string? Skill, string Type, bool IsCorrect)>();
        foreach (var attempt in attempts)
        {
            var gradedAnswers = attempt.Answers.Where(a => a.IsCorrect.HasValue).ToList();
            if (gradedAnswers.Count == 0) continue;

            var questionMeta = new Dictionary<Guid, (string Type, string? Skill)>();
            ExtractQuestionMetadata(attempt.PaperJson, questionMeta);
            var fallbackSkill = NormalizeIeltsSkillForQuestionType(ExtractAttemptSkill(attempt.PaperJson));

            foreach (var answer in gradedAnswers)
            {
                if (!questionMeta.TryGetValue(answer.QuestionId, out var meta)) continue;
                if (string.IsNullOrWhiteSpace(meta.Type) || SubjectiveQuestionTypes.Contains(meta.Type.Trim()))
                    continue;

                var resolvedSkill = NormalizeIeltsSkillForQuestionType(meta.Skill) ?? fallbackSkill;
                objectiveEntries.Add((resolvedSkill, FormatQuestionType(meta.Type), answer.IsCorrect == true));
            }
        }

        var byQuestionType = objectiveEntries
            .GroupBy(e => (Skill: e.Skill ?? string.Empty, Type: e.Type),
                new SkillTypeKeyComparer())
            .Select(g => new QuestionTypeAccuracyDto(
                g.Key.Type,
                Math.Round((double)g.Count(x => x.IsCorrect) / g.Count() * 100, 1),
                g.Count(),
                g.Count(x => x.IsCorrect),
                string.IsNullOrEmpty(g.Key.Skill) ? null : g.Key.Skill
            ))
            .ToList();

        var existingKeys = byQuestionType
            .Select(x => $"{x.Skill ?? string.Empty}|{x.Type}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Merge meaningful sub-skill diagnostic KC profiles (e.g. Pronunciation: Read Aloud -> SPEAKING,
        // Writing rubric criteria -> WRITING), skipping coarse whole-skill/mode tags (Placement, Reading, Speaking, etc.).
        var weakKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in diagnosticProfiles)
        {
            if (!DiagnosticProfileService.HasQualifiedAcousticProfile(profile))
                continue;
            if (profile.KcTag.StartsWith("qtype.", StringComparison.OrdinalIgnoreCase))
                continue;
            if (IsCoarseDiagnosticTag(profile.KcTag))
                continue;

            var label = FormatDiagnosticKcLabel(profile.Skill, profile.KcTag);
            if (string.IsNullOrWhiteSpace(label)) continue;

            var mappedSkill = NormalizeIeltsSkillForQuestionType(profile.Skill);
            var key = $"{mappedSkill ?? string.Empty}|{label}";
            if (profile.IsWeak)
                weakKeys.Add(key);

            if (!existingKeys.Add(key))
                continue;

            var pct = Math.Round(profile.EwmaMastery * 100.0, 1);
            // EWMA is a continuous mastery estimate, not a count of correct answers.
            byQuestionType.Add(new QuestionTypeAccuracyDto(
                label,
                pct,
                null,
                null,
                mappedSkill,
                "diagnostic_mastery",
                profile.SampleCount));
        }

        var strengths = byQuestionType
            .Where(x => x.Accuracy >= 70)
            .GroupBy(x => x.Skill ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .SelectMany(g => g.OrderByDescending(x => x.Accuracy).ThenByDescending(x => x.SampleCount ?? x.TotalQuestions ?? 0).Take(10))
            .OrderByDescending(x => x.Accuracy)
            .ThenByDescending(x => x.SampleCount ?? x.TotalQuestions ?? 0)
            .ToList();

        var strengthKeySet = strengths
            .Select(x => $"{x.Skill ?? string.Empty}|{x.Type}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var weaknesses = byQuestionType
            .Where(x => !strengthKeySet.Contains($"{x.Skill ?? string.Empty}|{x.Type}")
                && (x.Accuracy < 60 || weakKeys.Contains($"{x.Skill ?? string.Empty}|{x.Type}")))
            .GroupBy(x => x.Skill ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .SelectMany(g => g.OrderBy(x => x.Accuracy).ThenByDescending(x => x.SampleCount ?? x.TotalQuestions ?? 0).Take(10))
            .OrderBy(x => x.Accuracy)
            .ThenByDescending(x => x.SampleCount ?? x.TotalQuestions ?? 0)
            .ToList();

        return (strengths, weaknesses);
    }

    private sealed class SkillTypeKeyComparer : IEqualityComparer<(string Skill, string Type)>
    {
        public bool Equals((string Skill, string Type) x, (string Skill, string Type) y) =>
            string.Equals(x.Skill, y.Skill, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.Type, y.Type, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Skill, string Type) obj) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Skill),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Type));
    }

    private static void ExtractQuestionMetadata(
        System.Text.Json.JsonDocument? paperJson,
        Dictionary<Guid, (string Type, string? Skill)> questionMeta)
    {
        if (paperJson == null) return;
        try
        {
            if (paperJson.RootElement.TryGetProperty("sections", out var sections) && sections.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                void CollectQuestions(System.Text.Json.JsonElement questionsEl, string? sectionSkill)
                {
                    foreach (var q in questionsEl.EnumerateArray())
                    {
                        if (q.TryGetProperty("id", out var idEl) && Guid.TryParse(idEl.GetString(), out var qId))
                        {
                            var type = TryGetString(q, "type", "Type");
                            var qSkill = TryGetString(q, "skill", "Skill") ?? sectionSkill;
                            if (!string.IsNullOrEmpty(type) && !questionMeta.ContainsKey(qId))
                            {
                                questionMeta[qId] = (type, qSkill);
                            }
                        }
                    }
                }

                foreach (var section in sections.EnumerateArray())
                {
                    var sectionSkill = TryGetString(section, "skill", "Skill");
                    if (section.TryGetProperty("questionGroups", out var groupsEl) && groupsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                    {
                        foreach (var grp in groupsEl.EnumerateArray())
                        {
                            if (grp.TryGetProperty("questions", out var questionsEl) && questionsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                            {
                                CollectQuestions(questionsEl, sectionSkill);
                            }
                        }
                    }

                    if (section.TryGetProperty("questions", out var directQuestionsEl) && directQuestionsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                    {
                        CollectQuestions(directQuestionsEl, sectionSkill);
                    }
                }
            }
        }
        catch { }
    }

    internal static string? ExtractAttemptSkill(System.Text.Json.JsonDocument? paperJson)
    {
        if (paperJson == null) return null;
        try
        {
            var category = TryGetString(paperJson.RootElement, "category", "Category");
            if (!string.IsNullOrWhiteSpace(category))
            {
                var catUpper = category.Trim().ToUpperInvariant();
                if (catUpper is "PLACEMENT" or "GRAMMAR")
                    return catUpper;
            }

            var skillCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            void CountSkill(string? raw)
            {
                if (string.IsNullOrWhiteSpace(raw)) return;
                var normalized = raw.Trim().ToUpperInvariant();
                skillCounts[normalized] = skillCounts.GetValueOrDefault(normalized) + 1;
            }

            if (paperJson.RootElement.TryGetProperty("sections", out var sections)
                && sections.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                foreach (var section in sections.EnumerateArray())
                {
                    var foundInQuestions = false;
                    if (section.TryGetProperty("questionGroups", out var groupsEl)
                        && groupsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                    {
                        foreach (var grp in groupsEl.EnumerateArray())
                        {
                            if (grp.TryGetProperty("questions", out var questionsEl)
                                && questionsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                            {
                                foreach (var q in questionsEl.EnumerateArray())
                                {
                                    var qSkill = TryGetString(q, "skill", "Skill");
                                    if (!string.IsNullOrWhiteSpace(qSkill))
                                    {
                                        CountSkill(qSkill);
                                        foundInQuestions = true;
                                    }
                                }
                            }
                        }
                    }

                    if (section.TryGetProperty("questions", out var directQuestionsEl)
                        && directQuestionsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                    {
                        foreach (var q in directQuestionsEl.EnumerateArray())
                        {
                            var qSkill = TryGetString(q, "skill", "Skill");
                            if (!string.IsNullOrWhiteSpace(qSkill))
                            {
                                CountSkill(qSkill);
                                foundInQuestions = true;
                            }
                        }
                    }

                    if (!foundInQuestions)
                    {
                        CountSkill(TryGetString(section, "skill", "Skill"));
                    }
                }
            }

            if (skillCounts.Count > 0)
            {
                return skillCounts.OrderByDescending(kv => kv.Value).First().Key;
            }

            if (!string.IsNullOrWhiteSpace(category))
            {
                var catUpper = category.Trim().ToUpperInvariant();
                if (catUpper is "READING" or "LISTENING" or "WRITING" or "SPEAKING" or "PLACEMENT" or "GRAMMAR")
                    return catUpper;
            }
        }
        catch { }
        return null;
    }

    internal static string FormatDiagnosticKcLabel(string? skill, string? kcTag)
    {
        var skillTitle = ToTitleWords(skill);
        var rawTag = (kcTag ?? string.Empty).Trim();
        var dotIdx = rawTag.IndexOf('.');
        if (dotIdx > 0 && dotIdx < rawTag.Length - 1)
        {
            var prefix = rawTag[..dotIdx].ToLowerInvariant();
            if (prefix is "exam" or "skill" or "rubric" or "gram" or "phon" or "lex" or "qtype")
                rawTag = rawTag[(dotIdx + 1)..];
        }

        var tagTitle = ToTitleWords(rawTag);
        if (string.IsNullOrEmpty(tagTitle)) return skillTitle;
        if (string.IsNullOrEmpty(skillTitle)) return tagTitle;
        if (string.Equals(tagTitle, skillTitle, StringComparison.OrdinalIgnoreCase)
            || tagTitle.StartsWith(skillTitle + " ", StringComparison.OrdinalIgnoreCase))
        {
            return tagTitle;
        }
        return $"{skillTitle}: {tagTitle}";
    }

    private static string ToTitleWords(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var words = Regex.Split(raw.Trim(), @"[._\-\s]+")
            .Where(w => !string.IsNullOrWhiteSpace(w))
            .Select(w => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(w.ToLowerInvariant()));
        return string.Join(" ", words);
    }

    private static string FormatQuestionType(string type)
    {
        return type.Replace("_", " ").ToUpperInvariant() switch
        {
            "TRUE FALSE NOT GIVEN" => "True/False/Not Given",
            "YES NO NOT GIVEN" => "Yes/No/Not Given",
            "MATCHING HEADING" => "Matching Headings",
            "MATCHING FEATURES" => "Matching Features",
            "MATCHING INFORMATION" => "Matching Information",
            "SUMMARY COMPLETION" => "Summary Completion",
            "SENTENCE COMPLETION" => "Sentence Completion",
            "MCQ SINGLE" or "MULTIPLE CHOICE SINGLE" or "MULTIPLE CHOICE SINGLE IMAGE" => "Multiple Choice",
            "MCQ MULTIPLE" or "MULTIPLE CHOICE MULTIPLE" => "Multiple Selection",
            "SHORT ANSWER" => "Short Answer",
            "TABLE COMPLETION" => "Table Completion",
            "MAP LABEL" => "Map Labelling",
            "DIAGRAM LABEL" => "Diagram Labelling",
            "AUDIO RESPONSE" => "Speaking",
            "WRITING TASK" => "Writing Task",
            "LONG TEXT" => "Writing",
            var x => x
        };
    }

    public async Task<IResult> GetRecentActivity(Guid userId, int limit, CancellationToken token)
    {
        limit = Math.Clamp(limit, 1, 50);

        var attempts = await context.Attempts
            .AsNoTracking()
            .Where(a => a.UserId == userId && a.Status == AttemptStatus.Graded)
            .OrderByDescending(a => a.SubmittedAt)
            .Take(limit)
            .ToListAsync(token);

        var learnerActivities = await context.LearnerActivities
            .AsNoTracking()
            .Where(a => a.UserId == userId && a.ActivityType != "EXAM_ATTEMPT")
            .OrderByDescending(a => a.OccurredAtUtc)
            .Take(limit)
            .ToListAsync(token);

        var activities = attempts.Select(a => new RecentActivityDto(
                "TEST",
                a.ExamId,
                ExtractExamTitle(a.PaperJson),
                a.ScaledScore,
                a.SubmittedAt ?? a.CreatedAt,
                a.DurationSec / 60,
                ExtractAttemptSkill(a.PaperJson),
                "objective_grader"
            ))
            .Concat(learnerActivities.Select(la => new RecentActivityDto(
                la.ActivityType,
                la.SourceId,
                $"{la.Skill} {la.ActivityType.Replace('_', ' ').ToLowerInvariant()}",
                la.NormalizedScore.HasValue && DiagnosticProfileService.HasQualifiedAcousticActivity(la)
                    ? Math.Round((decimal)(la.NormalizedScore.Value * 100.0), 1) : null,
                la.OccurredAtUtc,
                10,
                la.Skill,
                la.EvidenceSource
            )))
            .OrderByDescending(x => x.Date)
            .Take(limit)
            .ToList();

        return Results.Ok(new ApiResultDto(true, "Recent activities fetched", new RecentActivitiesDto(activities)));
    }

    private static string? ExtractExamTitle(System.Text.Json.JsonDocument? paperJson)
    {
        if (paperJson == null) return null;
        try
        {
            if (paperJson.RootElement.TryGetProperty("title", out var titleElement))
            {
                return titleElement.GetString();
            }
        }
        catch { }
        return null;
    }

    private static int CalculateStreakFromDates(IEnumerable<DateOnly> rawDates)
    {
        var dates = rawDates
            .Distinct()
            .OrderByDescending(d => d)
            .ToList();

        if (dates.Count == 0) return 0;

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (dates[0] < today.AddDays(-1)) return 0; // Streak broken

        int streak = 0;
        var expectedDate = dates[0];
        foreach (var date in dates)
        {
            if (date == expectedDate)
            {
                streak++;
                expectedDate = date.AddDays(-1);
            }
            else break;
        }

        return streak;
    }

    public async Task<IResult> GetWrongAnswers(Guid userId, string? skill, string? questionType, DateTime? fromDate, int page, int pageSize, CancellationToken token)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);
        fromDate ??= DateTime.UtcNow.AddMonths(-3);

        // Get attempts with answers
        var attemptsQuery = context.Attempts
            .AsNoTracking()
            .Include(a => a.Answers)
            .Where(a => a.UserId == userId 
                && a.Status == AttemptStatus.Graded
                && a.SubmittedAt >= fromDate);

        var attempts = await attemptsQuery.ToListAsync(token);

        // Build section/question info from PaperJson
        var wrongAnswers = new List<WrongAnswerDto>();
        var statsByType = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var attempt in attempts)
        {
            var paperInfo = ExtractPaperInfo(attempt.PaperJson);

            foreach (var answer in attempt.Answers.Where(a => a.IsCorrect == false))
            {
                var questionInfo = paperInfo.Questions.GetValueOrDefault(answer.QuestionId);
                var sectionInfo = paperInfo.Sections.GetValueOrDefault(answer.SectionId);
                var resolvedSkill = questionInfo?.Skill ?? sectionInfo?.Skill;

                // Filter by skill if specified
                if (!string.IsNullOrEmpty(skill) && !string.Equals(resolvedSkill, skill, StringComparison.OrdinalIgnoreCase))
                    continue;

                var qType = questionInfo?.Type ?? "UNKNOWN";
                statsByType[qType] = statsByType.GetValueOrDefault(qType) + 1;

                // Filter by question type if specified (after statsByType so filter pills stay visible)
                if (!string.IsNullOrEmpty(questionType) && !string.Equals(questionInfo?.Type, questionType, StringComparison.OrdinalIgnoreCase))
                    continue;

                var userAnswerText = ResolveUserAnswerText(answer, questionInfo);

                wrongAnswers.Add(new WrongAnswerDto(
                    answer.Id,
                    answer.QuestionId,
                    questionInfo?.Content ?? "Unknown question",
                    qType,
                    resolvedSkill ?? "READING",
                    sectionInfo?.Title ?? "Unknown section",
                    userAnswerText,
                    questionInfo?.CorrectAnswer ?? "",
                    questionInfo?.Explanation,
                    attempt.SubmittedAt ?? attempt.CreatedAt,
                    attempt.ExamId,
                    attempt.Id,
                    answer.RagFeedbackJson?.RootElement.Clone()
                ));
            }
        }

        // Sort by date descending and paginate
        var total = wrongAnswers.Count;
        var items = wrongAnswers
            .OrderByDescending(w => w.AttemptDate)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return Results.Ok(new ApiResultDto(true, "Wrong answers fetched", new WrongAnswersResultDto(
            items,
            total,
            page,
            pageSize,
            statsByType
        )));
    }

    private record PaperInfo(
        Dictionary<Guid, SectionInfo> Sections,
        Dictionary<Guid, QuestionInfo> Questions
    );

    private record SectionInfo(string? Title, string? Skill);
    private record QuestionInfo(
        string? Content,
        string? Type,
        string? CorrectAnswer,
        string? Explanation,
        Dictionary<Guid, string> Options,
        List<string> OptionTexts,
        string? Skill = null);

    private static string ResolveUserAnswerText(Domain.Entities.AttemptAnswer answer, QuestionInfo? questionInfo)
    {
        if (!string.IsNullOrWhiteSpace(answer.TextAnswer))
        {
            return FormatRawTextAnswer(answer.TextAnswer, questionInfo);
        }

        if (answer.SelectedOptionIds is { Count: > 0 } && questionInfo?.Options is { Count: > 0 })
        {
            var resolved = answer.SelectedOptionIds
                .Select(id => questionInfo.Options.TryGetValue(id, out var text) ? text : null)
                .Where(text => !string.IsNullOrWhiteSpace(text))
                .ToList();
            if (resolved.Count > 0)
                return string.Join(", ", resolved);
        }

        return "";
    }

    private static string FormatRawTextAnswer(string raw, QuestionInfo? questionInfo)
    {
        var trimmed = raw.Trim();
        if (trimmed.Length == 0) return "";

        if (Guid.TryParse(trimmed, out var textGuid))
        {
            if (questionInfo?.Options is { Count: > 0 }
                && questionInfo.Options.TryGetValue(textGuid, out var optionText)
                && !string.IsNullOrWhiteSpace(optionText))
            {
                return optionText;
            }
            return trimmed;
        }

        // Unwrap JSON object answers (completion blanks / matching pairs: {"1":"erosion"} or {"1":"A","2":"B"})
        if (trimmed.StartsWith('{') && trimmed.EndsWith('}'))
        {
            try
            {
                using var doc = JsonDocument.Parse(trimmed);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    var entries = doc.RootElement.EnumerateObject()
                        .OrderBy(p => NaturalKeyOrder(p.Name))
                        .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                        .Select(p => (Key: p.Name, Value: ExtractJsonValueText(p.Value, questionInfo)))
                        .Where(e => !string.IsNullOrWhiteSpace(e.Value))
                        .ToList();

                    if (entries.Count == 0) return "";
                    if (entries.Count == 1) return entries[0].Value;
                    return string.Join("; ", entries.Select(e => $"{e.Key}: {e.Value}"));
                }
            }
            catch { }
        }

        // Unwrap JSON array answers (FLOW_CHART ordering: ["step-a","step-b"] or multi-select arrays)
        if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
        {
            try
            {
                using var doc = JsonDocument.Parse(trimmed);
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    var items = new List<string>();
                    foreach (var el in doc.RootElement.EnumerateArray())
                    {
                        var text = ExtractJsonValueText(el, questionInfo);
                        if (!string.IsNullOrWhiteSpace(text)) items.Add(text);
                    }
                    if (items.Count == 0) return "";
                    var isFlowChart = string.Equals(questionInfo?.Type, "FLOW_CHART", StringComparison.OrdinalIgnoreCase);
                    return string.Join(isFlowChart ? " -> " : ", ", items);
                }
            }
            catch { }
        }

        return ResolveOptionLabel(trimmed, questionInfo?.OptionTexts) ?? trimmed;
    }

    private static string ExtractJsonValueText(JsonElement el, QuestionInfo? questionInfo)
    {
        if (el.ValueKind == JsonValueKind.String)
        {
            var s = (el.GetString() ?? "").Trim();
            if (s.Length == 0) return "";
            if (Guid.TryParse(s, out var g)
                && questionInfo?.Options is { Count: > 0 }
                && questionInfo.Options.TryGetValue(g, out var optText)
                && !string.IsNullOrWhiteSpace(optText))
            {
                return optText;
            }
            return ResolveOptionLabel(s, questionInfo?.OptionTexts) ?? s;
        }

        if (el.ValueKind == JsonValueKind.Array)
        {
            var parts = new List<string>();
            foreach (var child in el.EnumerateArray())
            {
                var text = ExtractJsonValueText(child, questionInfo);
                if (!string.IsNullOrWhiteSpace(text)) parts.Add(text);
            }
            return string.Join(", ", parts);
        }

        if (el.ValueKind is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False)
            return el.ToString();

        return "";
    }

    private static (int HasNum, int Num, string Raw) NaturalKeyOrder(string key)
    {
        var m = Regex.Match(key, @"(\d+)$");
        if (m.Success && int.TryParse(m.Groups[1].Value, out var n))
            return (0, n, key);
        return (1, int.MaxValue, key);
    }

    private static string? ResolveOptionLabel(string key, List<string>? options)
    {
        if (options is null || options.Count == 0 || string.IsNullOrWhiteSpace(key)) return null;
        var k = key.Trim();
        return options.FirstOrDefault(content =>
            !string.IsNullOrWhiteSpace(content) &&
            (content.StartsWith(k + ".", StringComparison.OrdinalIgnoreCase) ||
             content.StartsWith(k + ")", StringComparison.OrdinalIgnoreCase) ||
             content.StartsWith(k + ":", StringComparison.OrdinalIgnoreCase) ||
             content.StartsWith(k + " ", StringComparison.OrdinalIgnoreCase) ||
             content.StartsWith(k + " —", StringComparison.OrdinalIgnoreCase) ||
             content.StartsWith(k + " –", StringComparison.OrdinalIgnoreCase) ||
             content.StartsWith(k + " -", StringComparison.OrdinalIgnoreCase) ||
             content.Equals(k, StringComparison.OrdinalIgnoreCase)));
    }

    private static PaperInfo ExtractPaperInfo(System.Text.Json.JsonDocument? paperJson)
    {
        var sections = new Dictionary<Guid, SectionInfo>();
        var questions = new Dictionary<Guid, QuestionInfo>();
        
        if (paperJson == null) return new PaperInfo(sections, questions);
        
        try
        {
            if (paperJson.RootElement.TryGetProperty("sections", out var sectionsEl) && sectionsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                foreach (var section in sectionsEl.EnumerateArray())
                {
                    if (section.TryGetProperty("id", out var idEl) && Guid.TryParse(idEl.GetString(), out var sectionId))
                    {
                        var title = section.TryGetProperty("title", out var t) ? t.GetString() : null;
                        var skill = section.TryGetProperty("skill", out var s) ? s.GetString() : null;
                        sections[sectionId] = new SectionInfo(title, skill);

                        // Extract questions from questionGroups (new structure)
                        if (section.TryGetProperty("questionGroups", out var groupsEl) && groupsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                        {
                            foreach (var grp in groupsEl.EnumerateArray())
                            {
                                if (grp.TryGetProperty("questions", out var questionsEl) && questionsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                                {
                                    ExtractQuestionsFromArray(questionsEl, questions);
                                }
                            }
                        }
                        
                        // Also check direct questions array (old structure)
                        if (section.TryGetProperty("questions", out var directQuestionsEl) && directQuestionsEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                        {
                            ExtractQuestionsFromArray(directQuestionsEl, questions);
                        }
                    }
                }
            }
        }
        catch { }
        
        return new PaperInfo(sections, questions);
    }

    private static void ExtractQuestionsFromArray(System.Text.Json.JsonElement questionsEl, Dictionary<Guid, QuestionInfo> questions)
    {
        foreach (var q in questionsEl.EnumerateArray())
        {
            if (q.TryGetProperty("id", out var qIdEl) && Guid.TryParse(qIdEl.GetString(), out var qId))
            {
                // Try multiple property names for content (camelCase and PascalCase)
                var content = TryGetString(q, "promptMd", "PromptMd", "content", "Content", "text", "Text");
                
                var type = TryGetString(q, "type", "Type");
                
                // Build option maps first so matchPairs and user answers can resolve option keys to real text.
                var optionsMap = new Dictionary<Guid, string>();
                var optionTexts = new List<string>();
                if (q.TryGetProperty("options", out var allOpts) && allOpts.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    foreach (var opt in allOpts.EnumerateArray())
                    {
                        var optText = TryGetString(opt, "contentMd", "ContentMd", "label", "Label", "text", "Text");
                        if (!string.IsNullOrWhiteSpace(optText))
                        {
                            optionTexts.Add(optText);
                            if (opt.TryGetProperty("id", out var optIdEl) && Guid.TryParse(optIdEl.GetString(), out var optId))
                            {
                                optionsMap[optId] = optText;
                            }
                        }
                    }
                }

                var wordList = TryGetStringList(q, "wordList", "WordList");
                var resolvePool = optionTexts.Count > 0 ? optionTexts : wordList;

                // Try to get correct answer from different fields
                var correctAnswer = TryGetString(q, "correctAnswer", "CorrectAnswer", "correctText", "CorrectText", "modelAnswer", "ModelAnswer");

                // Try blankAcceptTexts (for fill-in-blank, diagram label, table completion)
                // Format: {"blank-1": ["answer1", "answer2"], ...}
                if (string.IsNullOrEmpty(correctAnswer))
                {
                    correctAnswer = TryGetObjectMapValues(q, wordList, "blankAcceptTexts", "BlankAcceptTexts");
                }

                // Try completionAccepts (for sentence/summary completion)
                if (string.IsNullOrEmpty(correctAnswer))
                {
                    correctAnswer = TryGetCompletionAccepts(q, wordList);
                }

                // Try shortAnswerAcceptTexts / shortAnswerAcceptRegex
                if (string.IsNullOrEmpty(correctAnswer))
                {
                    correctAnswer = TryGetStringArrayJoined(q, " / ", "shortAnswerAcceptTexts", "ShortAnswerAcceptTexts");
                }
                if (string.IsNullOrEmpty(correctAnswer))
                {
                    correctAnswer = TryGetStringArrayJoined(q, " / ", "shortAnswerAcceptRegex", "ShortAnswerAcceptRegex");
                }

                // Try orderCorrects (for FLOW_CHART)
                if (string.IsNullOrEmpty(correctAnswer))
                {
                    correctAnswer = TryGetStringArrayJoined(q, " -> ", "orderCorrects", "OrderCorrects");
                }

                // Try matchPairs (for matching/classification questions) — resolve keys against optionsMap/optionTexts
                if (string.IsNullOrEmpty(correctAnswer))
                {
                    correctAnswer = TryGetMatchPairs(q, resolvePool);
                }

                // If no direct correct answer, try to find from options (MCQ)
                if (string.IsNullOrEmpty(correctAnswer))
                {
                    if (q.TryGetProperty("options", out var opts) && opts.ValueKind == System.Text.Json.JsonValueKind.Array)
                    {
                        var correctAnswers = new List<string>();
                        foreach (var opt in opts.EnumerateArray())
                        {
                            // Check both isCorrect and IsCorrect
                            var isCorrectProp = opt.TryGetProperty("isCorrect", out var ic1) ? ic1
                                              : opt.TryGetProperty("IsCorrect", out var ic2) ? ic2
                                              : default;

                            if (isCorrectProp.ValueKind == System.Text.Json.JsonValueKind.True)
                            {
                                var label = TryGetString(opt, "label", "Label", "text", "Text", "contentMd", "ContentMd");
                                if (!string.IsNullOrEmpty(label))
                                {
                                    correctAnswers.Add(label);
                                }
                            }
                        }
                        if (correctAnswers.Count > 0)
                        {
                            correctAnswer = string.Join(", ", correctAnswers);
                        }
                    }
                }

                var explanation = TryGetString(q, "explanation", "Explanation", "explanationMd", "ExplanationMd");
                var qSkill = TryGetString(q, "skill", "Skill");

                questions[qId] = new QuestionInfo(content, type, correctAnswer, explanation, optionsMap, resolvePool, qSkill);
            }
        }
    }
    
    // For array properties like shortAnswerAcceptTexts: ["ans1", "ans2"]
    private static string? TryGetStringArrayJoined(System.Text.Json.JsonElement el, string separator, params string[] propNames)
    {
        foreach (var name in propNames)
        {
            if (el.TryGetProperty(name, out var prop) && prop.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                var items = new List<string>();
                foreach (var item in prop.EnumerateArray())
                {
                    if (item.ValueKind == System.Text.Json.JsonValueKind.String)
                    {
                        var val = item.GetString();
                        if (!string.IsNullOrEmpty(val)) items.Add(val);
                    }
                }
                if (items.Count > 0) return string.Join(separator, items);
            }
        }
        return null;
    }
    
    private static List<string> TryGetStringList(System.Text.Json.JsonElement el, params string[] propNames)
    {
        var items = new List<string>();
        foreach (var name in propNames)
        {
            if (el.TryGetProperty(name, out var prop) && prop.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                foreach (var item in prop.EnumerateArray())
                {
                    if (item.ValueKind == System.Text.Json.JsonValueKind.String)
                    {
                        var val = item.GetString();
                        if (!string.IsNullOrWhiteSpace(val)) items.Add(val.Trim());
                    }
                }
                if (items.Count > 0) return items;
            }
        }
        return items;
    }

    // For object/map properties like blankAcceptTexts: {"blank-1": ["ans1", "ans2"], "blank-2": ["ans3"]}
    private static string? TryGetObjectMapValues(System.Text.Json.JsonElement el, List<string>? wordList, params string[] propNames)
    {
        foreach (var name in propNames)
        {
            if (el.TryGetProperty(name, out var prop) && prop.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                var answers = new List<string>();
                foreach (var kvp in prop.EnumerateObject()
                    .OrderBy(p => NaturalKeyOrder(p.Name))
                    .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
                {
                    // Each value can be array of strings or single string
                    if (kvp.Value.ValueKind == System.Text.Json.JsonValueKind.Array)
                    {
                        var items = new List<string>();
                        foreach (var item in kvp.Value.EnumerateArray())
                        {
                            if (item.ValueKind == System.Text.Json.JsonValueKind.String)
                            {
                                var val = item.GetString();
                                if (!string.IsNullOrEmpty(val))
                                    items.Add(ResolveOptionLabel(val, wordList) ?? val);
                            }
                        }
                        if (items.Count > 0)
                        {
                            answers.Add(string.Join(" / ", items));
                        }
                    }
                    else if (kvp.Value.ValueKind == System.Text.Json.JsonValueKind.String)
                    {
                        var val = kvp.Value.GetString();
                        if (!string.IsNullOrEmpty(val))
                            answers.Add(ResolveOptionLabel(val, wordList) ?? val);
                    }
                }
                if (answers.Count > 0) return string.Join("; ", answers);
            }
        }
        return null;
    }

    private static string? TryGetCompletionAccepts(System.Text.Json.JsonElement q, List<string>? wordList)
    {
        // Protobuf format: completionAccepts: [{blankId: "blank-1", acceptedTexts: ["answer1"]}, ...]
        // JSON DTO format: completionAccepts: [{gapKey: "blank-1", acceptTexts: ["answer1"]}, ...]
        foreach (var name in new[] { "completionAccepts", "CompletionAccepts" })
        {
            if (q.TryGetProperty(name, out var accepts) && accepts.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                var answers = new List<string>();
                foreach (var gap in accepts.EnumerateArray())
                {
                    var texts = TryGetStringList(gap, "acceptedTexts", "AcceptedTexts", "acceptTexts", "AcceptTexts")
                        .Select(t => ResolveOptionLabel(t, wordList) ?? t)
                        .ToList();
                    if (texts.Count > 0)
                    {
                        answers.Add(string.Join(" / ", texts));
                    }
                }
                if (answers.Count > 0) return string.Join("; ", answers);
            }
        }
        return null;
    }

    private static string? TryGetMatchPairs(System.Text.Json.JsonElement q, List<string>? optionTexts)
    {
        foreach (var name in new[] { "matchPairs", "MatchPairs" })
        {
            if (!q.TryGetProperty(name, out var pairs)) continue;

            // Handle Object format: {"1": ["A", "prompt stem"], "2": ["B"]}
            // Convention: value[0] is the authoritative grading key (value[1] may be a prompt stem).
            if (pairs.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                var answers = new List<string>();
                foreach (var kvp in pairs.EnumerateObject()
                    .OrderBy(p => NaturalKeyOrder(p.Name))
                    .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
                {
                    string? answerKey = null;
                    if (kvp.Value.ValueKind == System.Text.Json.JsonValueKind.Array)
                    {
                        foreach (var item in kvp.Value.EnumerateArray())
                        {
                            if (item.ValueKind == System.Text.Json.JsonValueKind.String)
                            {
                                var val = item.GetString()?.Trim();
                                if (!string.IsNullOrEmpty(val))
                                {
                                    answerKey = val;
                                    break;
                                }
                            }
                        }
                    }
                    else if (kvp.Value.ValueKind == System.Text.Json.JsonValueKind.String)
                    {
                        var val = kvp.Value.GetString()?.Trim();
                        if (!string.IsNullOrEmpty(val)) answerKey = val;
                    }

                    if (!string.IsNullOrEmpty(answerKey))
                    {
                        answers.Add(ResolveOptionLabel(answerKey, optionTexts) ?? answerKey);
                    }
                }
                if (answers.Count > 0) return string.Join("; ", answers);
            }
            // Handle Array format: [{promptKey: "q1", acceptedValues: ["A","prompt stem"]}, ...] or [{correctKey: "A"}, ...]
            else if (pairs.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                var answers = new List<string>();
                foreach (var pair in pairs.EnumerateArray())
                {
                    string? answerKey = null;
                    if (pair.TryGetProperty("acceptedValues", out var acceptedVals) &&
                        acceptedVals.ValueKind == System.Text.Json.JsonValueKind.Array)
                    {
                        foreach (var item in acceptedVals.EnumerateArray())
                        {
                            if (item.ValueKind == System.Text.Json.JsonValueKind.String)
                            {
                                var val = item.GetString()?.Trim();
                                if (!string.IsNullOrEmpty(val))
                                {
                                    answerKey = val;
                                    break;
                                }
                            }
                        }
                    }
                    else
                    {
                        answerKey = TryGetString(pair, "correctKey", "CorrectKey", "answerKey", "AnswerKey")?.Trim();
                    }

                    if (!string.IsNullOrEmpty(answerKey))
                    {
                        answers.Add(ResolveOptionLabel(answerKey, optionTexts) ?? answerKey);
                    }
                }
                if (answers.Count > 0) return string.Join("; ", answers);
            }
        }
        return null;
    }

    private static string? TryGetString(System.Text.Json.JsonElement el, params string[] propNames)
    {
        foreach (var name in propNames)
        {
            if (el.TryGetProperty(name, out var prop) && prop.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                return prop.GetString();
            }
        }
        return null;
    }
}
