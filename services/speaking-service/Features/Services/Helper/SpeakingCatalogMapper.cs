using System.Globalization;
using System.Text.RegularExpressions;
using speaking_service.Contracts;

namespace speaking_service.Features.Services.Helper;

public static partial class SpeakingCatalogMapper
{
    private static readonly HashSet<string> BoilerplateTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "ielts", "speaking", "part1", "part2", "part3", "part-1", "part-2", "part-3"
    };

    public static SpeakingExamResponse ToResponse(
        Guid id,
        string title,
        string taskText,
        SpeakingCategory examType,
        string? level,
        string? rawTags,
        string? imageUrl,
        DateTime createdAt,
        Guid createdBy,
        int attemptCount)
    {
        var partNumber = ResolvePartNumber(examType, title);
        var unitLabel = $"Part {partNumber}";
        var durationMin = partNumber == 2 ? 4 : 5;
        var categoryLabel = partNumber switch
        {
            1 => "Personal Interview",
            2 => "Cue Card (1–2 min)",
            _ => "Two-Way Discussion"
        };
        var slug = ToSlug(title);
        var tagsList = ParseTags(rawTags);
        var resolvedImage = !string.IsNullOrWhiteSpace(imageUrl)
            ? imageUrl.Trim()
            : "/uploads/exam-covers/speaking-dialogue.svg";

        return new SpeakingExamResponse(
            id,
            title,
            taskText,
            examType,
            level,
            rawTags,
            resolvedImage,
            createdAt,
            createdBy,
            slug,
            attemptCount,
            durationMin,
            partNumber,
            unitLabel,
            "Langfens Original",
            categoryLabel,
            tagsList);
    }

    private static int ResolvePartNumber(SpeakingCategory examType, string title)
    {
        var numeric = (int)examType;
        if (numeric is >= 1 and <= 3) return numeric;

        var match = PartRegex().Match(title ?? string.Empty);
        if (match.Success && int.TryParse(match.Groups[1].Value, out var parsed) && parsed is >= 1 and <= 3)
            return parsed;

        return 1;
    }

    private static string ToSlug(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return "speaking-prompt";
        var cleaned = NonAlphaNumRegex().Replace(title.Trim().ToLowerInvariant(), "-").Trim('-');
        return string.IsNullOrEmpty(cleaned) ? "speaking-prompt" : cleaned;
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

    [GeneratedRegex(@"part\s*[-_#]?\s*([1-3])\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PartRegex();

    [GeneratedRegex(@"[^a-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex NonAlphaNumRegex();
}
