using System.Text.RegularExpressions;
using exam_service.Contracts.Exams;
using exam_service.Domains.Entities;
using exam_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts.Exam.Enums;

namespace exam_service.Application.Common;

public sealed record SectionCatalogRow(int Idx, string Title, bool HasAudio);

public sealed record QuestionCatalogRow(string Type, string Skill, int Difficulty);

public sealed record ExamCatalogRow(
    Guid Id,
    string Slug,
    string Title,
    string? DescriptionMd,
    string Category,
    string Level,
    int DurationMin,
    DateTime? UpdatedAt,
    string? ImageUrl,
    string? SourceRunId,
    List<SectionCatalogRow> Sections,
    List<QuestionCatalogRow> Questions);

public static partial class ExamCatalogMapper
{
    public static async Task<List<ExamCatalogRow>> LoadCatalogRowsAsync(
        ExamDbContext db,
        IQueryable<Exam> query,
        CancellationToken ct)
    {
        var exams = await query
            .Select(x => new
            {
                x.Id,
                x.Slug,
                x.Title,
                x.DescriptionMd,
                x.Category,
                x.Level,
                x.DurationMin,
                UpdatedAt = x.UpdatedAt ?? x.CreatedAt,
                x.ImageUrl,
                x.SourceRunId
            })
            .ToListAsync(ct);

        if (exams.Count == 0)
            return [];

        var examIds = exams.Select(e => e.Id).ToList();

        var sectionRows = await db.ExamSections.AsNoTracking()
            .Where(s => examIds.Contains(s.ExamId))
            .OrderBy(s => s.Idx)
            .Select(s => new
            {
                s.ExamId,
                s.Idx,
                s.Title,
                HasAudio = s.AudioUrl != null && s.AudioUrl != ""
            })
            .ToListAsync(ct);

        var questionRows = await db.ExamQuestions.AsNoTracking()
            .Where(q => examIds.Contains(q.Section.ExamId))
            .Select(q => new
            {
                q.Section.ExamId,
                q.Type,
                q.Skill,
                q.Difficulty
            })
            .ToListAsync(ct);

        var sectionsByExam = sectionRows
            .GroupBy(s => s.ExamId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(s => new SectionCatalogRow(s.Idx, s.Title, s.HasAudio)).ToList());

        var questionsByExam = questionRows
            .GroupBy(q => q.ExamId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(q => new QuestionCatalogRow(q.Type, q.Skill, q.Difficulty)).ToList());

        return exams.Select(e => new ExamCatalogRow(
            e.Id,
            e.Slug,
            e.Title,
            e.DescriptionMd,
            e.Category,
            e.Level,
            e.DurationMin,
            e.UpdatedAt,
            e.ImageUrl,
            e.SourceRunId,
            sectionsByExam.GetValueOrDefault(e.Id) ?? [],
            questionsByExam.GetValueOrDefault(e.Id) ?? [])).ToList();
    }
    private static readonly Dictionary<string, string> QuestionTypeLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MULTIPLE_CHOICE_SINGLE"] = "Multiple Choice (One Answer)",
        ["MULTIPLE_CHOICE_SINGLE_IMAGE"] = "Multiple Choice (Visual)",
        ["MULTIPLE_CHOICE_MULTIPLE"] = "Multiple Choice (Multiple Answers)",
        ["TRUE_FALSE_NOT_GIVEN"] = "True / False / Not Given",
        ["YES_NO_NOT_GIVEN"] = "Yes / No / Not Given",
        ["SUMMARY_COMPLETION"] = "Summary Completion",
        ["SENTENCE_COMPLETION"] = "Sentence Completion",
        ["NOTE_COMPLETION"] = "Note Completion",
        ["FORM_COMPLETION"] = "Form Completion",
        ["TABLE_COMPLETION"] = "Table Completion",
        ["FLOW_CHART"] = "Flow-Chart Completion",
        ["DIAGRAM_LABEL"] = "Diagram Labelling",
        ["MAP_LABEL"] = "Map / Plan Labelling",
        ["MATCHING_HEADING"] = "Matching Headings",
        ["MATCHING_INFORMATION"] = "Matching Information",
        ["MATCHING_FEATURES"] = "Matching Features",
        ["MATCHING_ENDINGS"] = "Matching Sentence Endings",
        ["CLASSIFICATION"] = "Classification",
        ["SHORT_ANSWER"] = "Short Answer Questions",
    };

    public static Dto_Public.PublicExamRecord ToPublicExamRecord(ExamCatalogRow row)
    {
        var skill = ResolveSkill(row);
        var sectionCount = row.Sections.Count;
        var questionCount = row.Questions.Count;
        var examMode = ResolveExamMode(row, skill, sectionCount, questionCount);
        var partNumber = ResolvePartNumber(row, skill, examMode);
        var unitLabel = ResolveUnitLabel(skill, examMode, partNumber);
        var track = ResolveTrack(row);
        var sourceName = ResolveSourceName(row);
        var rawTypes = row.Questions
            .Select(q => q.Type)
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var typeLabels = rawTypes
            .Select(FormatQuestionTypeLabel)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var tags = ResolveTopicTags(row.Title, row.Slug, row.DescriptionMd, skill);
        var imageUrl = !string.IsNullOrWhiteSpace(row.ImageUrl)
            ? row.ImageUrl.Trim()
            : ResolveCoverImageUrl(row.Title, row.Slug, row.DescriptionMd, skill);

        return new Dto_Public.PublicExamRecord(
            Id: row.Id,
            Slug: row.Slug,
            Title: row.Title,
            Category: row.Category,
            Level: row.Level,
            DurationMin: row.DurationMin,
            updateAt: row.UpdatedAt,
            ImageUrl: imageUrl,
            QuestionTypes: rawTypes,
            DescriptionMd: row.DescriptionMd,
            Skill: skill,
            ExamMode: examMode,
            PartNumber: partNumber,
            UnitLabel: unitLabel,
            Track: track,
            SourceName: sourceName,
            SectionCount: sectionCount,
            QuestionCount: questionCount,
            QuestionTypeLabels: typeLabels,
            Tags: tags);
    }

    public static string ResolveSkill(ExamCatalogRow row)
    {
        if (string.Equals(row.Category, ExamCategory.GRAMMAR, StringComparison.OrdinalIgnoreCase))
            return "GRAMMAR";
        if (string.Equals(row.Category, ExamCategory.PLACEMENT, StringComparison.OrdinalIgnoreCase))
            return "PLACEMENT";

        if (row.Sections.Any(s => s.HasAudio))
            return QuestionSkill.Listening;

        if (row.Questions.Count > 0)
        {
            var listeningCount = row.Questions.Count(q =>
                string.Equals(q.Skill, QuestionSkill.Listening, StringComparison.OrdinalIgnoreCase));
            if (listeningCount * 2 >= row.Questions.Count)
                return QuestionSkill.Listening;

            var readingCount = row.Questions.Count(q =>
                string.Equals(q.Skill, QuestionSkill.Reading, StringComparison.OrdinalIgnoreCase));
            if (readingCount > 0)
                return QuestionSkill.Reading;
        }

        var slug = (row.Slug ?? string.Empty).ToLowerInvariant();
        if (slug.Contains("listening"))
            return QuestionSkill.Listening;

        return QuestionSkill.Reading;
    }

    public static string ResolveExamMode(ExamCatalogRow row, string skill, int sectionCount, int questionCount)
    {
        var hay = $"{row.Title} {row.Slug}";
        if (string.Equals(skill, QuestionSkill.Reading, StringComparison.OrdinalIgnoreCase))
        {
            if (sectionCount >= 3 || questionCount >= 30 || FullTestRegex().IsMatch(hay))
                return "FULL";
            return "SINGLE";
        }

        if (string.Equals(skill, QuestionSkill.Listening, StringComparison.OrdinalIgnoreCase))
        {
            if (sectionCount >= 4 || questionCount >= 30 || FullTestRegex().IsMatch(hay))
                return "FULL";
            return "SINGLE";
        }

        return FullTestRegex().IsMatch(hay) ? "FULL" : "SINGLE";
    }

    public static int? ResolvePartNumber(ExamCatalogRow row, string skill, string examMode)
    {
        if (string.Equals(examMode, "FULL", StringComparison.OrdinalIgnoreCase))
            return null;
        if (skill is not (QuestionSkill.Reading or QuestionSkill.Listening))
            return null;

        var maxPart = skill == QuestionSkill.Listening ? 4 : 3;
        var candidates = new[]
        {
            row.Title,
            row.Slug,
            row.Sections.OrderBy(s => s.Idx).FirstOrDefault()?.Title
        };

        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            var match = PartNumberRegex().Match(candidate);
            if (match.Success && int.TryParse(match.Groups[1].Value, out var parsed) && parsed >= 1 && parsed <= maxPart)
                return parsed;
        }

        var avgDiff = row.Questions.Count > 0 ? row.Questions.Average(q => (double)q.Difficulty) : 2.0;
        var levelUpper = (row.Level ?? string.Empty).ToUpperInvariant();

        if (skill == QuestionSkill.Reading)
        {
            if (levelUpper.Contains("C1") || levelUpper.Contains("C2") || avgDiff >= 2.68)
                return 3;
            if (avgDiff <= 2.15)
                return 1;
            return 2;
        }

        if (avgDiff <= 1.75 || levelUpper is "A1" or "A2" or "B1")
            return 1;
        if (avgDiff <= 2.25)
            return 2;
        if (avgDiff <= 2.70)
            return 3;
        return 4;
    }

    public static string ResolveUnitLabel(string skill, string examMode, int? partNumber)
    {
        if (string.Equals(skill, "GRAMMAR", StringComparison.OrdinalIgnoreCase))
            return "Grammar Drill";
        if (string.Equals(skill, "PLACEMENT", StringComparison.OrdinalIgnoreCase))
            return "Placement Test";
        if (string.Equals(examMode, "FULL", StringComparison.OrdinalIgnoreCase))
            return "Full Test";

        if (skill == QuestionSkill.Listening)
            return partNumber.HasValue ? $"Section {partNumber.Value}" : "Listening Practice";

        return partNumber.HasValue ? $"Passage {partNumber.Value}" : "Reading Practice";
    }

    public static string ResolveTrack(ExamCatalogRow row)
    {
        var hay = $"{row.Level} {row.Slug} {row.Title} {row.DescriptionMd}";
        return GeneralTrackRegex().IsMatch(hay) ? "GENERAL" : "ACADEMIC";
    }

    public static string ResolveSourceName(ExamCatalogRow row)
    {
        var hay = $"{row.Slug} {row.DescriptionMd}".ToLowerInvariant();
        if (hay.Contains("cambridge"))
            return "Cambridge IELTS";
        if (hay.Contains("ielts-mentor") || hay.Contains("ielts mentor"))
            return "IELTS Mentor";
        if (hay.Contains("mini-ielts") || hay.Contains("mini ielts"))
            return "Mini IELTS";
        if (hay.Contains("actual"))
            return "Recent Actual Tests";
        return "Langfens Original";
    }

    public static bool MatchesSource(string sourceName, string filter)
    {
        if (string.IsNullOrWhiteSpace(filter)) return true;
        var normName = NormalizeSlugKey(sourceName);
        var normFilter = NormalizeSlugKey(filter);
        return string.Equals(normName, normFilter, StringComparison.OrdinalIgnoreCase)
            || sourceName.Contains(filter.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public static string FormatQuestionTypeLabel(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var trimmed = raw.Trim();
        if (QuestionTypeLabels.TryGetValue(trimmed, out var mapped))
            return mapped;

        return string.Join(' ', trimmed.Split('_', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()));
    }

    public static string ResolveCoverImageUrl(string? title, string? slug, string? descriptionMd, string skill)
    {
        if (string.Equals(skill, QuestionSkill.Listening, StringComparison.OrdinalIgnoreCase))
            return "/uploads/exam-covers/listening-campus.svg";
        if (string.Equals(skill, QuestionSkill.Writing, StringComparison.OrdinalIgnoreCase))
        {
            var w = $"{title} {slug}".ToLowerInvariant();
            return w.Contains("task-1") || w.Contains("task 1") || w.Contains("chart") || w.Contains("graph")
                ? "/uploads/exam-covers/writing-analytics.svg"
                : "/uploads/exam-covers/writing-essay.svg";
        }
        if (string.Equals(skill, QuestionSkill.Speaking, StringComparison.OrdinalIgnoreCase))
            return "/uploads/exam-covers/speaking-dialogue.svg";

        var hay = $"{title} {slug} {descriptionMd}".ToLowerInvariant();

        if (ContainsAny(hay, "qanat", "ancient", "archaeolog", "roman", "rosetta", "shipbuilding", "megafauna", "palaeogen", "histor", "decipher"))
            return "/uploads/exam-covers/archaeology-history.svg";
        if (ContainsAny(hay, "mycorrhiz", "forest", "tree-ring", "tree ring", "botan", "plant", "biodivers", "spice", "nutmeg", "coffee", "ecosystem"))
            return "/uploads/exam-covers/ecology-forest.svg";
        if (ContainsAny(hay, "permafrost", "aerosol", "climate", "geothermal", "terrace", "mining", "soil", "glacier", "ice age", "carbon", "oil", "energy", "cloud"))
            return "/uploads/exam-covers/climate-earth.svg";
        if (ContainsAny(hay, "avian", "dinosaur", "feather", "hymenoptera", "ant", "bee", "wasp", "island", "spider", "silk", "biomimicry", "sensory", "dolphin", "marine", "mammal", "whale", "crow", "termite", "wildlife", "animal"))
            return "/uploads/exam-covers/wildlife-evolution.svg";
        if (ContainsAny(hay, "optogenetic", "neural", "mind", "grid-cell", "grid cell", "brain", "sanitary", "germ", "disease", "medical", "cognitive", "bilingual", "health", "humour"))
            return "/uploads/exam-covers/neuroscience-medicine.svg";
        if (ContainsAny(hay, "radio-burst", "radio burst", "extragalactic", "quantum", "atomic", "clock", "photosynthesis", "solar", "space", "meteorite", "astronaut", "sunlight", "hydrothermal", "physics"))
            return "/uploads/exam-covers/space-physics.svg";
        if (ContainsAny(hay, "robot", "swarm", "autonomous", "driverless", "automation", "television", "radio", "tech", "digital", "algorithm", "consensus"))
            return "/uploads/exam-covers/robotics-tech.svg";

        return "/uploads/exam-covers/society-language.svg";
    }

    public static List<string> ResolveTopicTags(string? title, string? slug, string? descriptionMd, string skill)
    {
        if (string.Equals(skill, "GRAMMAR", StringComparison.OrdinalIgnoreCase))
            return ["Grammar", "Accuracy"];
        if (string.Equals(skill, "PLACEMENT", StringComparison.OrdinalIgnoreCase))
            return ["Placement", "Diagnostic"];

        var hay = $"{title} {slug} {descriptionMd}".ToLowerInvariant();
        var tags = new List<string>();

        void AddIf(string tag, params string[] terms)
        {
            if (tags.Count < 3 && ContainsAny(hay, terms))
                tags.Add(tag);
        }

        AddIf("Archaeology & History", "qanat", "ancient", "archaeolog", "roman", "rosetta", "histor", "megafauna", "palaeogen");
        AddIf("Ecology & Forestry", "mycorrhiz", "forest", "tree-ring", "tree ring", "plant", "biodivers", "ecosystem", "soil");
        AddIf("Climate & Earth Science", "permafrost", "aerosol", "climate", "geothermal", "terrace", "carbon", "cloud", "sunlight");
        AddIf("Evolution & Wildlife", "avian", "dinosaur", "feather", "hymenoptera", "island", "spider", "biomimicry", "sensory", "dolphin", "mammal");
        AddIf("Neuroscience & Health", "optogenetic", "neural", "mind", "grid-cell", "grid cell", "sanitary", "germ", "disease", "cognitive");
        AddIf("Space & Physics", "radio-burst", "radio burst", "extragalactic", "quantum", "atomic", "photosynthesis", "solar", "space");
        AddIf("Robotics & Technology", "robot", "swarm", "autonomous", "driverless", "tech", "engineering");
        AddIf("Language & Society", "language", "societ", "bilingual", "education", "culture", "human");

        if (tags.Count == 0)
            tags.Add(skill == QuestionSkill.Listening ? "Listening Comprehension" : "Academic Reading");

        return tags;
    }

    private static bool ContainsAny(string haystack, params string[] needles) =>
        needles.Any(n => haystack.Contains(n, StringComparison.Ordinal));

    private static string NormalizeSlugKey(string input) =>
        NonAlphaNumRegex().Replace(input.Trim().ToLowerInvariant(), "-").Trim('-');

    [GeneratedRegex(@"\b(full|complete|40q|mock[\s_-]*test|full[\s_-]*test)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FullTestRegex();

    [GeneratedRegex(@"(?:passage|section|part|task)\s*[-_#]?\s*([1-4])\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PartNumberRegex();

    [GeneratedRegex(@"\b(general|gt)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GeneralTrackRegex();

    [GeneratedRegex(@"[^a-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex NonAlphaNumRegex();
}
