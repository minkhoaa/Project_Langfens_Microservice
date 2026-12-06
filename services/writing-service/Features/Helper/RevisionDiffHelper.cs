using System.Text.RegularExpressions;
using writing_service.Contracts;
using writing_service.Domains.Entities;

namespace writing_service.Features.Helper;

public static partial class RevisionDiffHelper
{
    [GeneratedRegex(@"[A-Za-z0-9']+")]
    private static partial Regex WordRegex();

    public static WritingRevisionDiffDto ComputeDiff(
        WritingSubmission previous,
        WritingEvaluation? previousEval,
        WritingSubmission current,
        WritingEvaluation? currentEval)
    {
        var prevTokens = CountTokens(previous.EssayRaw);
        var currTokens = CountTokens(current.EssayRaw);

        var added = 0;
        var removed = 0;
        var allKeys = new HashSet<string>(prevTokens.Keys, StringComparer.OrdinalIgnoreCase);
        allKeys.UnionWith(currTokens.Keys);
        foreach (var key in allKeys)
        {
            prevTokens.TryGetValue(key, out var pCount);
            currTokens.TryGetValue(key, out var cCount);
            if (cCount > pCount) added += cCount - pCount;
            else if (pCount > cCount) removed += pCount - cCount;
        }

        double? overallDelta = (previousEval is not null && currentEval is not null)
            ? Math.Round(currentEval.OverallBand - previousEval.OverallBand, 2) : null;
        double? taDelta = (previousEval is not null && currentEval is not null)
            ? Math.Round(currentEval.TaskResponseBand - previousEval.TaskResponseBand, 2) : null;
        double? ccDelta = (previousEval is not null && currentEval is not null)
            ? Math.Round(currentEval.CoherenceAndCohesionBand - previousEval.CoherenceAndCohesionBand, 2) : null;
        double? lrDelta = (previousEval is not null && currentEval is not null)
            ? Math.Round(currentEval.LexicalResourceBand - previousEval.LexicalResourceBand, 2) : null;
        double? grDelta = (previousEval is not null && currentEval is not null)
            ? Math.Round(currentEval.GrammaticalRangeAndAccuracyBand - previousEval.GrammaticalRangeAndAccuracyBand, 2) : null;

        var wordCountDelta = current.WordCount - previous.WordCount;
        var notes = new List<string>
        {
            $"Word count changed by {(wordCountDelta >= 0 ? "+" : "")}{wordCountDelta} ({previous.WordCount} -> {current.WordCount}).",
            $"Text edits: +{added} added / -{removed} removed word occurrences."
        };
        if (overallDelta.HasValue)
        {
            notes.Add($"Overall band {(overallDelta.Value >= 0 ? "+" : "")}{overallDelta.Value:0.0} ({previousEval!.OverallBand:0.0} -> {currentEval!.OverallBand:0.0}).");
        }

        return new WritingRevisionDiffDto(
            ParentSubmissionId: previous.Id,
            PreviousRevisionNumber: previous.RevisionNumber,
            CurrentRevisionNumber: current.RevisionNumber,
            WordCountDelta: wordCountDelta,
            OverallBandDelta: overallDelta,
            TaskResponseDelta: taDelta,
            CoherenceDelta: ccDelta,
            LexicalDelta: lrDelta,
            GrammarDelta: grDelta,
            AddedWordsCount: added,
            RemovedWordsCount: removed,
            SummaryNotes: notes
        );
    }

    private static Dictionary<string, int> CountTokens(string? text)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(text)) return counts;
        foreach (Match m in WordRegex().Matches(text))
        {
            var token = m.Value.ToLowerInvariant();
            counts[token] = counts.TryGetValue(token, out var existing) ? existing + 1 : 1;
        }
        return counts;
    }
}
