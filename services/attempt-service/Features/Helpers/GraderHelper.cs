using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using attempt_service.Contracts.Attempt;
using Shared.ExamDto.Contracts.Exam.Enums;

namespace attempt_service.Features.Helpers;

public sealed record QuestionKey(
    Guid QuestionId,
    string QuestionType,
    decimal QuestionPoints = 1,
    HashSet<(Guid id, string content)>? CorrectOptionIds = null, // MC/TF/YN
    Dictionary<string, string[]?>? BlankAcceptTexts = null,
    Dictionary<string, string[]?>? BlankAcceptRegex = null,
    // Matching: leftKey -> accepted right values
    Dictionary<string, string[]?>? MatchPairs = null,
    // Flow chart / ordering:
    List<string>? OrderCorrects = null,
    IReadOnlyList<string>? ShortAnswerAcceptTexts = null,
    IReadOnlyList<string>? ShortAnswerAcceptRegex = null,
    IReadOnlyList<string>? WordList = null,
    string? Skill = null
);


internal static class TextNorm
{
    // IELTS Listening short-answer: "2" == "two", "ten" == "10"
    private static readonly Dictionary<string, string> WordToNumber = new(StringComparer.OrdinalIgnoreCase)
    {
        {"zero", "0"}, {"one", "1"}, {"two", "2"}, {"three", "3"}, {"four", "4"},
        {"five", "5"}, {"six", "6"}, {"seven", "7"}, {"eight", "8"}, {"nine", "9"},
        {"ten", "10"}, {"eleven", "11"}, {"twelve", "12"}, {"thirteen", "13"},
        {"fourteen", "14"}, {"fifteen", "15"}, {"sixteen", "16"}, {"seventeen", "17"},
        {"eighteen", "18"}, {"nineteen", "19"}, {"twenty", "20"}, {"thirty", "30"},
        {"forty", "40"}, {"fifty", "50"}, {"sixty", "60"}, {"seventy", "70"},
        {"eighty", "80"}, {"ninety", "90"}, {"hundred", "100"}, {"thousand", "1000"},
        {"million", "1000000"}
    };

    public static string Normalize(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var x = s.Trim()
            .Replace('\u2018', '\'')
            .Replace('\u2019', '\'')
            .Replace('\u201C', '"')
            .Replace('\u201D', '"')
            .Replace('\u2013', '-')
            .Replace('\u2014', '-')
            .ToLowerInvariant();
        x = x.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(x.Length);
        foreach (var ch in x)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        }

        var noDia = sb.ToString().Normalize(NormalizationForm.FormC);
        var normalized = Regex.Replace(noDia, "\\s+", " ").Trim();
        // Strip leading quotes and trailing punctuation/quotes without touching internal apostrophes/hyphens.
        normalized = Regex.Replace(normalized, @"^[""']+", "");
        normalized = Regex.Replace(normalized, @"[.,;:!?""']+$", "").Trim();

        // Normalize written numbers: "two" -> "2", "twenty one" -> "21"
        normalized = NormalizeWrittenNumbers(normalized);
        return normalized;
    }

    private static bool TryParseNumberWord(string token, out long value)
    {
        var clean = token.ToLowerInvariant().Trim(',', '.', ';', ':', '!', '?', '"', '\'');
        if (WordToNumber.TryGetValue(clean, out var numStr) && long.TryParse(numStr, out value))
            return true;

        // Support hyphenated compounds like "twenty-one"
        var dashIdx = clean.IndexOf('-');
        if (dashIdx > 0 && dashIdx < clean.Length - 1)
        {
            var left = clean[..dashIdx];
            var right = clean[(dashIdx + 1)..];
            if (WordToNumber.TryGetValue(left, out var lStr) && long.TryParse(lStr, out var lVal)
                && WordToNumber.TryGetValue(right, out var rStr) && long.TryParse(rStr, out var rVal)
                && lVal is >= 20 and < 100 && lVal % 10 == 0 && rVal is >= 1 and < 10)
            {
                value = lVal + rVal;
                return true;
            }
        }

        value = 0;
        return false;
    }

    private static string NormalizeWrittenNumbers(string input)
    {
        var words = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return input;

        var output = new List<string>();
        int i = 0;
        while (i < words.Length)
        {
            var w = words[i].ToLowerInvariant().Trim(',');
            long? compound = null;

            if (w == "a" && i + 1 < words.Length && TryParseNumberWord(words[i + 1], out var scaleA) && scaleA >= 100)
            {
                // "a hundred", "a thousand", "a million"
                long total = scaleA;
                i += 2;
                if (i < words.Length && words[i].Equals("and", StringComparison.OrdinalIgnoreCase)
                    && i + 1 < words.Length && TryParseNumberWord(words[i + 1], out var remAnd) && remAnd < scaleA)
                {
                    total += remAnd;
                    i += 2;
                    if (remAnd is >= 20 and < 100 && remAnd % 10 == 0 && i < words.Length && TryParseNumberWord(words[i], out var u) && u is >= 1 and < 10)
                    {
                        total += u;
                        i++;
                    }
                }
                else if (i < words.Length && TryParseNumberWord(words[i], out var rem) && rem < scaleA)
                {
                    total += rem;
                    i++;
                    if (rem is >= 20 and < 100 && rem % 10 == 0 && i < words.Length && TryParseNumberWord(words[i], out var u) && u is >= 1 and < 10)
                    {
                        total += u;
                        i++;
                    }
                }
                compound = total;
            }
            else if (TryParseNumberWord(w, out var val))
            {
                if (val is >= 20 and < 100 && val % 10 == 0
                    && i + 1 < words.Length
                    && TryParseNumberWord(words[i + 1], out var unitVal) && unitVal is >= 1 and < 10)
                {
                    // tens + units: "twenty one" -> 21; "twenty cats one" stays "20 cats 1"
                    compound = val + unitVal;
                    i += 2;
                }
                else if (val >= 100)
                {
                    long total = val;
                    i++;
                    if (i < words.Length && words[i].Equals("and", StringComparison.OrdinalIgnoreCase)
                        && i + 1 < words.Length && TryParseNumberWord(words[i + 1], out var remAnd) && remAnd < val)
                    {
                        total += remAnd;
                        i += 2;
                        if (remAnd is >= 20 and < 100 && remAnd % 10 == 0 && i < words.Length && TryParseNumberWord(words[i], out var u) && u is >= 1 and < 10)
                        {
                            total += u;
                            i++;
                        }
                    }
                    else if (i < words.Length && TryParseNumberWord(words[i], out var rem) && rem < val)
                    {
                        total += rem;
                        i++;
                        if (rem is >= 20 and < 100 && rem % 10 == 0 && i < words.Length && TryParseNumberWord(words[i], out var u) && u is >= 1 and < 10)
                        {
                            total += u;
                            i++;
                        }
                    }
                    compound = total;
                }
                else if (val is >= 1 and < 100 && i + 1 < words.Length && TryParseNumberWord(words[i + 1], out var mult) && mult >= 100)
                {
                    // e.g. "two hundred" -> 200, "one hundred and five" -> 105
                    long total = val * mult;
                    i += 2;
                    if (i < words.Length && words[i].Equals("and", StringComparison.OrdinalIgnoreCase)
                        && i + 1 < words.Length && TryParseNumberWord(words[i + 1], out var remAnd) && remAnd < mult)
                    {
                        total += remAnd;
                        i += 2;
                        if (remAnd is >= 20 and < 100 && remAnd % 10 == 0 && i < words.Length && TryParseNumberWord(words[i], out var u) && u is >= 1 and < 10)
                        {
                            total += u;
                            i++;
                        }
                    }
                    else if (i < words.Length && TryParseNumberWord(words[i], out var rem) && rem < mult)
                    {
                        total += rem;
                        i++;
                        if (rem is >= 20 and < 100 && rem % 10 == 0 && i < words.Length && TryParseNumberWord(words[i], out var u) && u is >= 1 and < 10)
                        {
                            total += u;
                            i++;
                        }
                    }
                    compound = total;
                }
                else
                {
                    compound = val;
                    i++;
                }
            }
            else
            {
                output.Add(words[i]);
                i++;
            }

            if (compound.HasValue)
            {
                output.Add(compound.Value.ToString());
            }
        }

        return string.Join(" ", output);
    }
}

public interface IAnswerValidator
{
    string? Validate(AnswerItem answerItem, Dictionary<Guid, QMeta> idx);
    bool IsSingleChoice(string? type);

}
public class AnswerValidator : IAnswerValidator
{
    public string? Validate(AnswerItem answerItem, Dictionary<Guid, QMeta> idx)
    {
        if (!idx.TryGetValue(answerItem.QuestionId, out var meta))
            return $"Unknown question {answerItem.QuestionId}";
        if (answerItem.SelectedOptionIds is { Count: > 0 })
        {
            var normalized = answerItem.SelectedOptionIds.Distinct().OrderBy(x => x).ToList()
                             ?? new List<Guid>();
            var allowedIds = meta.OptionIds.Select(t => t.id).ToHashSet();
            if (normalized.Any(x => !allowedIds.Contains(x)))
                return $"Invalid option for Q{answerItem.QuestionId}";
            if (IsSingleChoice(meta.Type) && normalized.Count() > 1)
                return $"Too many options for single-choice Q{answerItem.QuestionId}";
        }

        return null!;
    }
    // validate answer type
    public bool IsSingleChoice(string? type)
    {
        var t = (type ?? "").ToUpperInvariant();
        return t is QuestionType.MultipleChoiceSingle
            or QuestionType.TrueFalseNotGiven
            or QuestionType.YesNoNotGiven
            or QuestionType.MultipleChoiceSingleImage;
    }
}
