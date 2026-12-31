using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using attempt_service.Domain.Entities;
using Shared.ExamDto.Contracts.Exam.Enums;

namespace attempt_service.Features.Helpers;

public sealed record GradeResult(
    decimal AwardedPoints,
    bool? IsCorrect,
    bool NeedsManualReview = false,
    string? Feedback = null);
public interface IQuestionGrader
{
    GradeResult Grade(AttemptAnswer answer, QuestionKey key);
}

/// <summary>
/// D1 invariant helpers: <c>AwardedPoints ∈ { 0, QuestionPoints }</c>.
/// Multi-blank graders MUST collapse partial credit to 0 (all-or-nothing).
/// </summary>
internal static class GraderScoring
{
    public static decimal ScoreFor(bool isCorrect, decimal questionPoints)
        => isCorrect ? questionPoints : 0m;

    /// <summary>
    /// Union of <c>texts.Keys</c> and <c>regs.Keys</c> sorted numerically with
    /// ordinal fallback. PostgreSQL jsonb_object_keys order and .NET Dictionary
    /// hash iteration are not guaranteed to match the UI's blank order — sorting
    /// here keeps rendering and grading aligned independent of insertion order.
    /// </summary>
    public static IEnumerable<string> SortedUnionKeys(
        IDictionary<string, string[]?> texts,
        IDictionary<string, string[]?> regs)
    {
        return texts.Keys
            .Union(regs.Keys, StringComparer.OrdinalIgnoreCase)
            .OrderBy(k => k, Comparer<string>.Create((a, b) =>
            {
                if (long.TryParse(a, out var la) && long.TryParse(b, out var lb))
                    return la.CompareTo(lb);
                return string.CompareOrdinal(a, b);
            }));
    }
}

/// <summary>
/// Grades single-choice questions (TRUE_FALSE_NOT_GIVEN, YES_NO_NOT_GIVEN, CLASSIFICATION, MULTIPLE_CHOICE_SINGLE).
///
/// Canonical wire format: <c>answer.SelectedOptionIds = [optionGuid]</c>
/// where <c>optionGuid</c> is the row with <c>ExamOption.IsCorrect = true</c>.
///
/// Legacy fallback: if <c>TextAnswer</c> holds a GUID string or equals the correct option's
/// <c>contentMd</c>, accept the answer so historical rows grade accurately.
/// </summary>
public sealed class SingleChoiceGrader : IQuestionGrader
{
    public GradeResult Grade(AttemptAnswer answer, QuestionKey key)
    {
        var selection = (answer.SelectedOptionIds ?? new List<Guid>()).ToHashSet();
        var correct = key.CorrectOptionIds ?? new HashSet<(Guid id, string content)>();
        var correctIds = correct.Select(t => t.id).ToHashSet();
        // Accept match via SelectedOptionIds when present; only fall back to
        // legacy TextAnswer when no option IDs were submitted (selection.Count == 0).
        var ok = selection.Count > 0
            ? (selection.Count == 1 && correctIds.Contains(selection.First()))
            : (!string.IsNullOrWhiteSpace(answer.TextAnswer) && (
                (Guid.TryParse(answer.TextAnswer, out var tGuid) && correctIds.Contains(tGuid))
                || correct.Any(c => !string.IsNullOrEmpty(c.content)
                    && string.Equals(c.content.Trim(), answer.TextAnswer.Trim(), StringComparison.OrdinalIgnoreCase))
            ));
        return new GradeResult(ok ? key.QuestionPoints : 0m, ok);
    }
}

// Multiple choice with multiple correct answers (e.g., "Choose THREE letters A-F")
// Order doesn't matter - checks if selected set equals correct set
public sealed class MultipleChoiceGrader : IQuestionGrader
{
    public GradeResult Grade(AttemptAnswer answer, QuestionKey key)
    {
        var selection = (answer.SelectedOptionIds ?? new List<Guid>()).ToHashSet();
        var correctIds = (key.CorrectOptionIds ?? new HashSet<(Guid id, string content)>())
            .Select(t => t.id)
            .ToHashSet();

        // Set equality - order doesn't matter, just need to match all correct options (and key must be non-empty)
        var isCorrect = correctIds.Count > 0 && selection.SetEquals(correctIds);
        return new GradeResult(isCorrect ? key.QuestionPoints : 0m, isCorrect);
    }
}

// SUMMARY_COMPLETION / TABLE_COMPLETION / NOTE_COMPLETION
// - user.TextAnswer: JSON {"blankId1":"value1","blankId2":"value2", ...}
public sealed class CompletionGrader : IQuestionGrader
{
    public GradeResult Grade(AttemptAnswer answer, QuestionKey key)
    {
        if (string.IsNullOrWhiteSpace(answer.TextAnswer))
            return new GradeResult(0, false);
        Dictionary<string, string>? map = null;


        var texts = key.BlankAcceptTexts ?? new Dictionary<string, string[]?>();
        var regs = key.BlankAcceptRegex ?? new Dictionary<string, string[]?>();
        var raw = answer.TextAnswer.Trim();

        var looksLikeJson = raw.StartsWith("{") && raw.EndsWith("}");
        if (looksLikeJson)
        {
            try
            {
                map = JsonSerializer.Deserialize<Dictionary<string, string>>(raw) ??
                      new Dictionary<string, string>();
            }
            catch
            {
                // Keep map null and fall through to plaintext matching below
            }
        }

        if (map is not null)
        {
            decimal get = 0, total = 0;
            foreach (var blankId in GraderScoring.SortedUnionKeys(texts, regs))
            {

                texts.TryGetValue(blankId, out var accepted);
                regs.TryGetValue(blankId, out var patterns);

                var hasText = accepted is { Length: > 0 };
                var hasRegex = patterns is { Length: > 0 };
                if (!hasRegex && !hasText) continue;
                total += 1;

                map.TryGetValue(blankId, out var userRaw);
                var matched = hasText && MatchesCompletionText(userRaw, accepted!, key.WordList);
                if (!matched && hasRegex)
                    foreach (var rx in patterns!)
                    {
                        if (string.IsNullOrWhiteSpace(rx)) continue;
                        try
                        {
                            var pat = rx.StartsWith('^') || rx.EndsWith('$') ? rx : $"^{rx}$";
                            if (Regex.IsMatch((userRaw ?? "").Trim(),
                                    pat, RegexOptions.IgnoreCase
                                         | RegexOptions.CultureInvariant))
                            {
                                matched = true;
                                break;
                            }
                        }
                        catch
                        {
                            // ignored
                        }
                    }

                if (matched) get++;

            }

            var isAllMatched = total > 0 && get == total;
            return new GradeResult(GraderScoring.ScoreFor(isAllMatched, key.QuestionPoints), isAllMatched);
        }
        // Non-JSON payload: fall back to plaintext matching
        var blankIds = GraderScoring.SortedUnionKeys(texts, regs).ToList();
        var blankCount = blankIds.Count;
        if (blankCount == 0)
        {
            return new GradeResult(0, false, Feedback: "No answer key");
        }
        if (blankCount == 1)
        {
            var userRaw = (answer.TextAnswer ?? string.Empty).Trim();
            var allAcceptTexts = texts.Values.SelectMany(k => k ?? Array.Empty<string>())
                        .Where(k => !string.IsNullOrWhiteSpace(k));
            var matched = MatchesCompletionText(userRaw, allAcceptTexts, key.WordList);
            if (!matched)
            {
                var allPatterns = regs.Values.SelectMany(k => k ?? Array.Empty<string>());
                foreach (var reg in allPatterns)
                {
                    if (string.IsNullOrWhiteSpace(reg))
                        continue;
                    try
                    {
                        var pat = reg.StartsWith('^') || reg.EndsWith('$') ? reg : $"^{reg}$";
                        if (Regex.IsMatch(userRaw,
                                pat,
                                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                        {
                            matched = true;
                            break;
                        }
                    }
                    catch
                    {
                        // ignored
                    }
                }
            }
            return new GradeResult(GraderScoring.ScoreFor(matched, key.QuestionPoints), matched);
        }
        // Multi-blank positional fallback: the FE packs user answers as
        // newline-separated values (e.g. "answer1\nanswer2"). Match each part
        // to the corresponding blank ID. Sort blank IDs by numeric value
        // (then alphabetically for non-numeric legacy keys) so the positional
        // match is stable across JSONB deserialization order and .NET
        // Dictionary hash iteration — both are not guaranteed to match the
        // UI's blank order. Extra trailing parts are ignored; missing parts
        // count as unmatched for that blank.
        var userParts = raw.Split('\n')
            .Select(p => p.Trim())
            .ToArray();
        decimal positionalGet = 0m, positionalTotal = 0m;
        for (var i = 0; i < blankIds.Count; i++)
        {
            var blankId = blankIds[i];
            texts.TryGetValue(blankId, out var accepted);
            regs.TryGetValue(blankId, out var patterns);
            var hasText = accepted is { Length: > 0 };
            var hasRegex = patterns is { Length: > 0 };
            if (!hasRegex && !hasText) continue;
            positionalTotal += 1;

            var userRaw = i < userParts.Length ? userParts[i] : string.Empty;
            var matched = hasText && MatchesCompletionText(userRaw, accepted!, key.WordList);
            if (!matched && hasRegex)
            {
                foreach (var rx in patterns!)
                {
                    if (string.IsNullOrWhiteSpace(rx)) continue;
                    try
                    {
                        var pat = rx.StartsWith('^') || rx.EndsWith('$') ? rx : $"^{rx}$";
                        if (Regex.IsMatch(userRaw, pat,
                                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                        {
                            matched = true;
                            break;
                        }
                    }
                    catch
                    {
                        // ignored
                    }
                }
            }

            if (matched) positionalGet++;
        }
        var isPositionalAllMatched = positionalTotal > 0 && positionalGet == positionalTotal;
        return new GradeResult(GraderScoring.ScoreFor(isPositionalAllMatched, key.QuestionPoints), isPositionalAllMatched);
    }

    // ponytail: map "A. erosion" <-> "A" / "erosion" when WordList uses letter prefixes
    private static readonly Regex WordListPrefixRegex = new(@"^([A-Z0-9]+)[.)]\s+(.+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static bool MatchesCompletionText(string? userRaw, IEnumerable<string?> accepted, IReadOnlyList<string>? wordList)
    {
        var userNorm = TextNorm.Normalize(userRaw);
        if (string.IsNullOrEmpty(userNorm)) return false;

        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { userNorm };
        if (wordList is { Count: > 0 })
        {
            foreach (var entry in wordList)
            {
                if (string.IsNullOrWhiteSpace(entry)) continue;
                var m = WordListPrefixRegex.Match(entry.Trim());
                if (!m.Success) continue;
                var keyNorm = TextNorm.Normalize(m.Groups[1].Value);
                var wordNorm = TextNorm.Normalize(m.Groups[2].Value);
                if (userNorm == wordNorm && !string.IsNullOrEmpty(keyNorm)) candidates.Add(keyNorm);
                if (userNorm == keyNorm && !string.IsNullOrEmpty(wordNorm)) candidates.Add(wordNorm);
            }
        }

        return accepted.Any(x =>
        {
            var norm = TextNorm.Normalize(x);
            return !string.IsNullOrEmpty(norm) && candidates.Contains(norm);
        });
    }
}

// answer.TextAnswer = {"labelNodeId":"user text", ...}.
public sealed class LabelGrader : IQuestionGrader
{
    private readonly CompletionGrader _inner = new();

    public GradeResult Grade(AttemptAnswer answer, QuestionKey key)
        => _inner.Grade(answer, key);
}

public sealed class MatchingHeadingGrader : IQuestionGrader
{
    public GradeResult Grade(AttemptAnswer answer, QuestionKey key)
    {
        if (string.IsNullOrWhiteSpace(answer.TextAnswer))
            return new GradeResult(0, false);

        var pairs = key.MatchPairs ??
                    new Dictionary<string, string[]?>(StringComparer.OrdinalIgnoreCase);
        if (pairs.Count == 0)
            return new GradeResult(0, false, Feedback: "No answer key");

        var raw = answer.TextAnswer.Trim();


        Dictionary<string, string>? map = null;
        var looksLikeJson = raw.StartsWith("{") && raw.EndsWith("}");
        if (looksLikeJson)
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(raw);
                map = parsed is not null
                    ? new Dictionary<string, string>(parsed, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                // Ignore invalid JSON and fall through to single-pair plaintext matching below
            }
        }
        if (map is not null)
        {
            decimal got = 0m, total = pairs.Count;
            foreach (var (left, right) in pairs)
            {
                map.TryGetValue(left, out var userRight);
                var trimmedUser = (userRight ?? string.Empty).Trim();
                // ponytail: MatchPairs[k][0] is the sole authoritative grading key; [1] holds display/prompt stem metadata
                var acceptedKey = right is { Length: > 0 } ? right[0]?.Trim() : null;
                if (!string.IsNullOrEmpty(acceptedKey) &&
                    string.Equals(acceptedKey, trimmedUser, StringComparison.OrdinalIgnoreCase))
                {
                    got++;
                }
            }
            var isAllMatched = total > 0 && got == total;
            return new GradeResult(
                GraderScoring.ScoreFor(isAllMatched, key.QuestionPoints),
                isAllMatched,
                Feedback: isAllMatched ? null : "One or more pairs do not match");
        }
        if (pairs.Count == 1)
        {
            var (_, accepted) = pairs.First();
            var acceptedKey = accepted is { Length: > 0 } ? accepted[0]?.Trim() : null;
            var matched = !string.IsNullOrEmpty(acceptedKey) &&
                          string.Equals(acceptedKey, raw, StringComparison.OrdinalIgnoreCase);
            return new GradeResult(
                GraderScoring.ScoreFor(matched, key.QuestionPoints),
                matched,
                Feedback: matched ? null : "One or more pairs do not match");
        }
        return new GradeResult(0, false, Feedback: "One or more pairs do not match");

    }
}

public sealed class FlowChartGrader : IQuestionGrader
{
    public GradeResult Grade(AttemptAnswer answer, QuestionKey key)
    {
        var correctRaw = key.OrderCorrects ?? new List<string>();
        if (correctRaw.Count == 0)
            return new GradeResult(0m, null, true, "No answer key");
        var correct = correctRaw.Select(NormNode)
            .Where(k => !string.IsNullOrEmpty(k))
            .ToList();
        if (correct.Count == 0)
            return new GradeResult(0m, null, true, "No answer key");

        // Structured payload {steps: [...], labels: {"1": "soak", ...}} when BlankAcceptTexts is present.
        var payload = ParseUserPayload(answer.TextAnswer);
        List<string> userSteps;
        Dictionary<string, string> userLabels;
        if (payload.Steps != null && payload.Steps.Count > 0)
        {
            userSteps = payload.Steps;
            userLabels = payload.Labels ?? new Dictionary<string, string>();
        }
        else
        {
            // Legacy fallback: plain array of step keys.
            userSteps = ParseUserSequence(answer.TextAnswer);
            userLabels = new Dictionary<string, string>();
        }

        if (userSteps.Count == 0)
            return new GradeResult(0m, false, false, "Malformed or empty sequence payload");

        var user = userSteps
            .Where(k => !string.IsNullOrEmpty(k))
            .Select(NormNode)
            .ToList();
        if (user.Count == 0)
            return new GradeResult(0m, false, false, "Malformed or empty sequence payload");

        var isOrderMatched = user.Count == correct.Count
                             && user.SequenceEqual(correct, StringComparer.Ordinal);

        // Grade labels against BlankAcceptTexts (case-insensitive trim compare).
        var isLabelsMatched = true;
        if (key.BlankAcceptTexts is { Count: > 0 })
        {
            foreach (var kv in key.BlankAcceptTexts)
            {
                var stepKey = kv.Key; // "1", "2", ...
                var acceptTexts = kv.Value ?? Array.Empty<string>();
                var userLabel = (userLabels.TryGetValue(stepKey, out var v) ? v : "").Trim();
                if (string.IsNullOrEmpty(userLabel) ||
                    !acceptTexts.Any(a => string.Equals(a?.Trim(), userLabel, StringComparison.OrdinalIgnoreCase)))
                {
                    isLabelsMatched = false;
                    break;
                }
            }
        }

        var isAllMatched = isOrderMatched && isLabelsMatched;
        return new GradeResult(
            GraderScoring.ScoreFor(isAllMatched, key.QuestionPoints),
            isAllMatched,
            Feedback: isAllMatched ? null : "Sequence order or labels do not match answer key");
    }

    private static string NormNode(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;
        s = s.ToLowerInvariant();
        s = s.Replace('-', ' ');
        s = Regex.Replace(s, @"[^a-z0-9\s]", " ");
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return s;
    }

    private sealed class FlowChartPayload
    {
        [JsonPropertyName("steps")]
        public List<string>? Steps { get; set; }

        [JsonPropertyName("labels")]
        public Dictionary<string, string>? Labels { get; set; }
    }

    private static readonly JsonSerializerOptions FlowJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static FlowChartPayload ParseUserPayload(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new FlowChartPayload();
        try
        {
            return JsonSerializer.Deserialize<FlowChartPayload>(raw, FlowJsonOptions) ?? new FlowChartPayload();
        }
        catch
        {
            return new FlowChartPayload();
        }
    }

    private static List<string> ParseUserSequence(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new List<string>();
        try
        {
            return JsonSerializer.Deserialize<List<string>>(raw) ?? new List<string>();
        }
        catch
        {
            return new List<string>();
        }
    }
}

public sealed class ShortAnswerGrader : IQuestionGrader
{
    public GradeResult Grade(AttemptAnswer answer, QuestionKey key)
    {
        var input = (answer.TextAnswer ?? string.Empty).Trim();
        // ponytail: unwrap single-blank JSON payload (e.g. {"1":"three"}) if FE submitted map form
        if (input.StartsWith("{") && input.EndsWith("}"))
        {
            try
            {
                var map = JsonSerializer.Deserialize<Dictionary<string, string>>(input);
                if (map is { Count: 1 })
                    input = (map.Values.First() ?? string.Empty).Trim();
            }
            catch
            {
                // Keep raw input as plaintext
            }
        }

        var normalized = TextNorm.Normalize(input);
        var accepts = key.ShortAnswerAcceptTexts is { Count: > 0 }
            ? key.ShortAnswerAcceptTexts
            // ponytail: fall back to BlankAcceptTexts when a SHORT_ANSWER item stores its key in BlankAcceptTexts
            : (key.BlankAcceptTexts?.Values
                .Where(v => v is { Length: > 0 })
                .SelectMany(v => v!)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToArray() ?? Array.Empty<string>());
        var regexes = key.ShortAnswerAcceptRegex is { Count: > 0 }
            ? key.ShortAnswerAcceptRegex
            : (key.BlankAcceptRegex?.Values
                .Where(v => v is { Length: > 0 })
                .SelectMany(v => v!)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToArray() ?? Array.Empty<string>());

        var matched = !string.IsNullOrEmpty(normalized) && accepts.Any(x => TextNorm.Normalize(x) == normalized);

        if (!matched && !string.IsNullOrEmpty(input))
        {
            foreach (var rx in regexes)
            {
                if (string.IsNullOrWhiteSpace(rx)) continue;
                try
                {
                    var pat = rx.StartsWith('^') || rx.EndsWith('$') ? rx : $"^{rx}$";
                    if (Regex.IsMatch(input, pat, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline))
                    {
                        matched = true;
                        break;
                    }
                }
                catch
                {
                    // ignore malformed regex
                }
            }
        }

        // D04: Controlled Grammar transformation / error-correction normalization.
        // STRICTLY isolated to Skill == GRAMMAR so Reading and Listening SHORT_ANSWER items
        // remain 100% deterministic binary grading (TextNorm + acceptRegex only).
        var isGrammarSkill = string.Equals(key.Skill, QuestionSkill.Grammar, StringComparison.OrdinalIgnoreCase);
        if (isGrammarSkill && !matched && !string.IsNullOrEmpty(normalized) && accepts.Count > 0)
        {
            if (GrammarShortAnswerMatcher.IsSafeGrammarVariantMatch(input, accepts))
            {
                matched = true;
            }
            else if (GrammarShortAnswerMatcher.ShouldFlagForManualReview(input, accepts))
            {
                return new GradeResult(
                    0m,
                    false,
                    NeedsManualReview: true,
                    Feedback: "Close sentence transformation or error-correction variant flagged for manual grammar review.");
            }
        }

        return new GradeResult(matched ? key.QuestionPoints : 0m, matched);
    }
}

internal static class GrammarShortAnswerMatcher
{
    private static readonly Regex ArrowRegex = new(@"\s*(?:->|→|=>)\s*", RegexOptions.Compiled);
    private static readonly Regex InternalPunctRegex = new(@"[,;:]", RegexOptions.Compiled);

    // Unambiguous UK/US spelling pairs that do not change grammatical class (excludes practise/practice).
    private static readonly Dictionary<string, string> SafeOrthographyMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["colour"] = "color", ["colours"] = "colors", ["coloured"] = "colored",
        ["favour"] = "favor", ["favours"] = "favors", ["favourite"] = "favorite",
        ["behaviour"] = "behavior", ["honour"] = "honor", ["neighbour"] = "neighbor",
        ["organise"] = "organize", ["organised"] = "organized", ["organising"] = "organizing",
        ["organisation"] = "organization", ["analyse"] = "analyze", ["analysed"] = "analyzed",
        ["realise"] = "realize", ["realised"] = "realized", ["recognise"] = "recognize",
        ["centre"] = "center", ["theatre"] = "theater", ["metre"] = "meter",
        ["programme"] = "program", ["travelling"] = "traveling", ["travelled"] = "traveled",
        ["cancelled"] = "canceled", ["fulfil"] = "fulfill", ["defence"] = "defense",
    };

    // Contraction canonicalization used ONLY for near-miss manual-review detection (never auto-pass).
    private static readonly (Regex Pattern, string Expanded)[] ContractionPatterns =
    [
        (new Regex(@"\bcan't\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "cannot"),
        (new Regex(@"\bwon't\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "will not"),
        (new Regex(@"\bshan't\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "shall not"),
        (new Regex(@"\b(\w+)n't\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "$1 not"),
        (new Regex(@"\b(i|you|we|they)'ve\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "$1 have"),
        (new Regex(@"\b(i|you|we|they|he|she|it)'ll\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "$1 will"),
        (new Regex(@"\b(i|you|we|they|he|she|it)'d\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "$1 would"),
        (new Regex(@"\b(he|she|it|that|there|what|who)'s\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "$1 is"),
        (new Regex(@"\b(you|we|they)'re\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "$1 are"),
        (new Regex(@"\bi'm\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "i am"),
    ];

    private static string NormalizeSafeOrthography(string text)
    {
        var norm = TextNorm.Normalize(text);
        if (string.IsNullOrEmpty(norm)) return norm;
        var tokens = norm.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < tokens.Length; i++)
        {
            var raw = tokens[i];
            var trimmed = raw.Trim(',', ';', ':');
            if (SafeOrthographyMap.TryGetValue(trimmed, out var canonical))
                tokens[i] = raw.Replace(trimmed, canonical, StringComparison.Ordinal);
        }
        return string.Join(' ', tokens);
    }

    public static bool IsSafeGrammarVariantMatch(string rawInput, IReadOnlyList<string> accepts)
    {
        var inputCanonical = NormalizeSafeOrthography(ArrowRegex.Replace(rawInput, " -> "));
        var inputRightOnly = ArrowRegex.IsMatch(rawInput)
            ? NormalizeSafeOrthography(ArrowRegex.Split(rawInput)[^1])
            : inputCanonical;

        foreach (var acc in accepts)
        {
            if (string.IsNullOrWhiteSpace(acc)) continue;
            var isErrorCorrection = ArrowRegex.IsMatch(acc);
            var accCanonical = NormalizeSafeOrthography(ArrowRegex.Replace(acc, " -> "));
            if (string.Equals(inputCanonical, accCanonical, StringComparison.Ordinal))
                return true;

            if (isErrorCorrection)
            {
                var parts = ArrowRegex.Split(acc);
                var rightCanonical = NormalizeSafeOrthography(parts[^1]);
                // Learner typed just the corrected form (or matching "wrong -> right" arrow spacing).
                if (!string.IsNullOrEmpty(rightCanonical) &&
                    string.Equals(inputRightOnly, rightCanonical, StringComparison.Ordinal))
                    return true;
            }
        }
        return false;
    }

    public static bool ShouldFlagForManualReview(string rawInput, IReadOnlyList<string> accepts)
    {
        var inputNorm = NormalizeSafeOrthography(rawInput);
        if (string.IsNullOrWhiteSpace(inputNorm)) return false;

        foreach (var acc in accepts)
        {
            if (string.IsNullOrWhiteSpace(acc)) continue;
            var target = ArrowRegex.IsMatch(acc) ? ArrowRegex.Split(acc)[^1] : acc;
            var accNorm = NormalizeSafeOrthography(target);
            var accWords = accNorm.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            // Restrict near-miss manual-review routing to sentence-length grammar keys (>= 5 words)
            // so 1-3 word IELTS Reading/Listening short answers remain strictly binary.
            if (accWords.Length < 5) continue;

            var inputWords = inputNorm.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (inputWords.Length < 4) continue;

            // Case 1: Differs ONLY in internal punctuation (e.g., comma placement) or contractions.
            if (string.Equals(RelaxForReviewDetection(inputNorm), RelaxForReviewDetection(accNorm), StringComparison.Ordinal))
                return true;

            // Case 2: High lexical overlap sentence paraphrase/transformation near-miss (Jaccard >= 0.75).
            var setA = inputWords.Select(w => w.Trim(',', ';', ':')).Where(w => w.Length > 0).ToHashSet(StringComparer.Ordinal);
            var setB = accWords.Select(w => w.Trim(',', ';', ':')).Where(w => w.Length > 0).ToHashSet(StringComparer.Ordinal);
            var unionCount = setA.Union(setB).Count();
            if (unionCount > 0)
            {
                var jaccard = (double)setA.Intersect(setB).Count() / unionCount;
                if (jaccard >= 0.75 && Math.Abs(inputWords.Length - accWords.Length) <= 3)
                    return true;
            }
        }
        return false;
    }

    private static string RelaxForReviewDetection(string norm)
    {
        var s = InternalPunctRegex.Replace(norm, " ");
        foreach (var (pattern, expanded) in ContractionPatterns)
            s = pattern.Replace(s, expanded);
        return Regex.Replace(s, @"\s+", " ").Trim();
    }
}
