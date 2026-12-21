using System.Globalization;
using System.Text.RegularExpressions;
using writing_service.Contracts;

namespace writing_service.Features.Helper;

public static partial class WritingCatalogMapper
{
    private static readonly HashSet<string> BoilerplateTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "ielts", "writing", "task1", "task2", "task-1", "task-2", "academic", "gt", "general"
    };

    public static ListWritingExamResponse ToListResponse(
        Guid id,
        string title,
        string taskText,
        string slug,
        WritingCategory examType,
        string? level,
        string? rawTags,
        string? imageUrl,
        DateTime createdAt,
        Guid createdBy,
        Guid? sourceExamId,
        int attemptCount)
    {
        var meta = Resolve(title, slug, examType, rawTags, imageUrl);
        return new ListWritingExamResponse(
            id,
            title,
            taskText,
            slug,
            examType,
            level,
            rawTags,
            meta.ImageUrl,
            createdAt,
            createdBy,
            sourceExamId,
            attemptCount,
            meta.DurationMin,
            meta.MinWords,
            meta.PartNumber,
            meta.UnitLabel,
            meta.Track,
            meta.SourceName,
            meta.CategoryLabel,
            meta.TagsList);
    }

    public static WritingExamResponse ToDetailResponse(
        Guid id,
        string title,
        string slug,
        string taskText,
        WritingCategory examType,
        string? level,
        string? rawTags,
        List<string>? modelAnswers,
        string? imageUrl,
        DateTime createdAt,
        Guid createdBy,
        Guid? sourceExamId,
        Guid? sourceSectionId,
        int attemptCount)
    {
        var meta = Resolve(title, slug, examType, rawTags, imageUrl);
        // ponytail: only list cards fall back to decorative covers; detail/start keep raw DB task chart URL so Task 2 never renders a cover as a chart
        var taskImageUrl = !string.IsNullOrWhiteSpace(imageUrl) ? imageUrl.Trim() : string.Empty;
        return new WritingExamResponse(
            id,
            title,
            slug,
            taskText,
            examType,
            level,
            rawTags,
            modelAnswers,
            taskImageUrl,
            createdAt,
            createdBy,
            sourceExamId,
            sourceSectionId,
            attemptCount,
            meta.DurationMin,
            meta.MinWords,
            meta.PartNumber,
            meta.UnitLabel,
            meta.Track,
            meta.SourceName,
            meta.CategoryLabel,
            meta.TagsList);
    }

    public static StartWritingExamResponse ToStartResponse(
        Guid id,
        string title,
        string slug,
        string taskText,
        WritingCategory examType,
        string? rawTags,
        string? imageUrl,
        DateTime createdAt,
        Guid createdBy,
        Guid startedBy)
    {
        var meta = Resolve(title, slug, examType, rawTags, imageUrl);
        var taskImageUrl = !string.IsNullOrWhiteSpace(imageUrl) ? imageUrl.Trim() : string.Empty;
        return new StartWritingExamResponse(
            id,
            title,
            slug,
            taskText,
            rawTags,
            null,
            taskImageUrl,
            createdAt,
            createdBy,
            startedBy,
            examType,
            meta.DurationMin,
            meta.MinWords,
            meta.PartNumber,
            meta.UnitLabel);
    }

    private sealed record WritingMeta(
        int PartNumber,
        string UnitLabel,
        int DurationMin,
        int MinWords,
        string Track,
        string SourceName,
        string CategoryLabel,
        List<string> TagsList,
        string ImageUrl);

    private static WritingMeta Resolve(
        string title,
        string slug,
        WritingCategory examType,
        string? rawTags,
        string? imageUrl)
    {
        var hay = $"{rawTags} {slug} {title}".ToLowerInvariant();
        var partNumber = examType == WritingCategory.WRITING_TASK1 ? 1
            : examType == WritingCategory.WRITING_TASK2 ? 2
            : hay.Contains("task1") || hay.Contains("task-1") || hay.Contains("task 1") ? 1 : 2;
        var unitLabel = partNumber == 1 ? "Task 1" : "Task 2";
        var durationMin = partNumber == 1 ? 20 : 40;
        var minWords = partNumber == 1 ? 150 : 250;
        var track = GeneralRegex().IsMatch(hay) ? "GENERAL" : "ACADEMIC";

        var sourceName = slug.StartsWith("ielts-mentor", StringComparison.OrdinalIgnoreCase)
            ? "IELTS Mentor"
            : slug.StartsWith("cambridge", StringComparison.OrdinalIgnoreCase)
                ? "Cambridge IELTS"
                : "Langfens Original";

        var categoryLabel = ResolveCategoryLabel(hay, partNumber);
        var tagsList = ParseTags(rawTags);
        var resolvedImage = !string.IsNullOrWhiteSpace(imageUrl)
            ? imageUrl.Trim()
            : partNumber == 1
                ? "/uploads/exam-covers/writing-analytics.svg"
                : "/uploads/exam-covers/writing-essay.svg";

        return new WritingMeta(partNumber, unitLabel, durationMin, minWords, track, sourceName, categoryLabel, tagsList, resolvedImage);
    }

    private static string ResolveCategoryLabel(string hay, int partNumber)
    {
        if (partNumber == 1)
        {
            if (hay.Contains("bar-chart") || hay.Contains("bar chart")) return "Bar Chart";
            if (hay.Contains("line-graph") || hay.Contains("line graph")) return "Line Graph";
            if (hay.Contains("pie-chart") || hay.Contains("pie chart")) return "Pie Chart";
            if (hay.Contains("process") || hay.Contains("diagram")) return "Process Diagram";
            if (hay.Contains("map")) return "Map";
            if (hay.Contains("table")) return "Table";
            if (hay.Contains("letter")) return "Formal / Informal Letter";
            return "Visual Report";
        }

        if (hay.Contains("opinion") || hay.Contains("agree")) return "Opinion Essay";
        if (hay.Contains("discuss")) return "Discussion Essay";
        if (hay.Contains("problem") || hay.Contains("solution")) return "Problem & Solution";
        if (hay.Contains("advantage") || hay.Contains("disadvantage")) return "Advantages & Disadvantages";
        if (hay.Contains("two-part") || hay.Contains("direct")) return "Two-Part Question";
        return "Academic Essay";
    }

    private static List<string> ParseTags(string? rawTags)
    {
        if (string.IsNullOrWhiteSpace(rawTags)) return [];
        var ti = CultureInfo.InvariantCulture.TextInfo;
        return rawTags.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim())
            .Where(t => t.Length > 0 && !BoilerplateTags.Contains(t))
            .Select(t => ti.ToTitleCase(t.Replace('-', ' ').Replace('_', ' ')))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(4)
            .ToList();
    }

    [GeneratedRegex(@"\b(gt|general|letter)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GeneralRegex();
}
