using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using writing_service.Contracts;

namespace writing_service.Features.Helper;

public static partial class Task1ArithmeticChecker
{
    [GeneratedRegex(@"(?<![A-Za-z0-9.])(-?\d{1,3}(?:,\d{3})+|-?\d+(?:\.\d+)?)\s*(%|percent)?", RegexOptions.IgnoreCase)]
    private static partial Regex NumberRegex();

    public static Task1ArithmeticCheckDto? Check(string? essayText, string? chartDataSpecJson)
    {
        if (string.IsNullOrWhiteSpace(chartDataSpecJson) || string.IsNullOrWhiteSpace(essayText))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(chartDataSpecJson);
            var specNumbers = new HashSet<double>();
            var yearNumbers = new HashSet<double>();
            CollectNumbers(doc.RootElement, specNumbers, yearNumbers, parentKey: null);

            if (specNumbers.Count == 0)
            {
                return new Task1ArithmeticCheckDto(
                    Checked: false,
                    ClaimedNumbersCount: 0,
                    MatchedNumbersCount: 0,
                    Passed: true,
                    Mismatches: new(),
                    Summary: "ChartDataSpecJson contained no numeric values to verify."
                );
            }

            // Allow pairwise sums and differences of spec numbers (common in Task 1 comparisons)
            var derivedValues = new HashSet<double>(specNumbers);
            var specList = specNumbers.Take(40).ToList();
            for (var i = 0; i < specList.Count; i++)
            {
                for (var j = i + 1; j < specList.Count; j++)
                {
                    derivedValues.Add(Math.Round(specList[i] + specList[j], 2));
                    derivedValues.Add(Math.Round(Math.Abs(specList[i] - specList[j]), 2));
                }
            }

            var mismatches = new List<Task1ArithmeticMismatchDto>();
            var claimedCount = 0;
            var matchedCount = 0;

            foreach (Match match in NumberRegex().Matches(essayText))
            {
                var rawNum = match.Groups[1].Value.Replace(",", "");
                if (!double.TryParse(rawNum, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                    continue;

                // Skip standalone 4-digit years present in spec or typical calendar range unless tagged as %
                var hasPercent = match.Groups[2].Success;
                if (!hasPercent && value is >= 1900 and <= 2099 && Math.Abs(value - Math.Round(value)) < 1e-6)
                {
                    if (yearNumbers.Contains(value) || specNumbers.Contains(value))
                        continue;
                    continue;
                }

                // Skip ordinal-like tiny numbers (1, 2, 3) when not followed by % unless exact spec match
                if (!hasPercent && value is >= 1 and <= 5 && Math.Abs(value - Math.Round(value)) < 1e-6 && !specNumbers.Contains(value))
                    continue;

                claimedCount++;
                var isMatch = derivedValues.Any(target =>
                {
                    var tol = Math.Max(0.5, Math.Abs(target) * 0.02);
                    return Math.Abs(target - value) <= tol;
                });

                if (isMatch)
                {
                    matchedCount++;
                }
                else
                {
                    var start = Math.Max(0, match.Index - 25);
                    var len = Math.Min(essayText.Length - start, match.Length + 50);
                    var snippet = essayText.Substring(start, len).Replace('\n', ' ').Trim();
                    mismatches.Add(new Task1ArithmeticMismatchDto(
                        ClaimedValue: value,
                        Context: snippet,
                        Reason: "Claimed numeric figure does not match ChartDataSpecJson values or derived totals/differences."
                    ));
                }
            }

            var passed = mismatches.Count == 0;
            var summary = claimedCount == 0
                ? "No numeric claims checked in Task 1 essay."
                : $"Verified {matchedCount}/{claimedCount} numeric claims against ChartDataSpecJson.";

            return new Task1ArithmeticCheckDto(
                Checked: true,
                ClaimedNumbersCount: claimedCount,
                MatchedNumbersCount: matchedCount,
                Passed: passed,
                Mismatches: mismatches,
                Summary: summary
            );
        }
        catch (JsonException)
        {
            return new Task1ArithmeticCheckDto(
                Checked: false,
                ClaimedNumbersCount: 0,
                MatchedNumbersCount: 0,
                Passed: true,
                Mismatches: new(),
                Summary: "ChartDataSpecJson could not be parsed."
            );
        }
    }

    public static string? BuildFallbackDescription(string? chartDataSpecJson)
    {
        if (string.IsNullOrWhiteSpace(chartDataSpecJson)) return null;
        return chartDataSpecJson.Length <= 1200 ? chartDataSpecJson : chartDataSpecJson[..1200];
    }

    private static void CollectNumbers(JsonElement element, HashSet<double> numbers, HashSet<double> years, string? parentKey)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Number:
                if (element.TryGetDouble(out var d) && double.IsFinite(d))
                {
                    if (parentKey is not null && parentKey.Contains("year", StringComparison.OrdinalIgnoreCase))
                        years.Add(d);
                    else
                        numbers.Add(d);
                }
                break;
            case JsonValueKind.Object:
                foreach (var prop in element.EnumerateObject())
                    CollectNumbers(prop.Value, numbers, years, prop.Name);
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                    CollectNumbers(item, numbers, years, parentKey);
                break;
        }
    }
}
