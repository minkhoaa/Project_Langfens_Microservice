using attempt_service.Domain.Enums;
using attempt_service.Features.Helpers;
using attempt_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace attempt_service.Features.Analytics;

public interface IBandPredictorService
{
    Task<IResult> GetPredictedBand(Guid userId, CancellationToken token);
}

public class BandPredictorService(AttemptDbContext context) : IBandPredictorService
{
    private const decimal DecayFactor = 0.05m; // λ for exponential decay
    private const int MinimumAttempts = 1;

    public async Task<IResult> GetPredictedBand(Guid userId, CancellationToken token)
    {
        var result = await ComputePredictedBandAsync(context, userId, token);
        if (result is null)
        {
            return Results.Ok(new
            {
                isSuccess = false,
                message = $"Need at least {MinimumAttempts} completed test for prediction",
                data = (object?)null
            });
        }

        return Results.Ok(new
        {
            isSuccess = true,
            message = "Predicted band calculated",
            data = result
        });
    }

    internal static async Task<PredictedBandDto?> ComputePredictedBandAsync(
        AttemptDbContext context,
        Guid userId,
        CancellationToken token)
    {
        var allPlacementResults = (await context.PlacementResults
            .AsNoTracking()
            .Where(pr => pr.UserId == userId)
            .OrderByDescending(pr => pr.UpdatedAt)
            .ThenByDescending(pr => pr.CreatedAt)
            .Take(20)
            .ToListAsync(token))
            .GroupBy(pr => pr.AttemptId)
            .Select(g => g.First())
            .ToList();

        var placementAttemptIds = allPlacementResults.Select(pr => pr.AttemptId).ToHashSet();
        var placementAttemptStatuses = placementAttemptIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await context.Attempts
                .AsNoTracking()
                .Where(a => placementAttemptIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, a => a.Status, token);

        // Include graded placements even when Band == 0 so sampleSize matches AnalyticsSummary.TotalAttempts.
        var placementResults = allPlacementResults
            .Where(pr => pr.Band >= 0
                && (!placementAttemptStatuses.TryGetValue(pr.AttemptId, out var status)
                    || status == AttemptStatus.Graded))
            .ToList();

        var gradedAttempts = await context.Attempts
            .AsNoTracking()
            .Where(a => a.UserId == userId
                && a.Status == AttemptStatus.Graded
                && a.ScaledScore.HasValue
                && !placementAttemptIds.Contains(a.Id))
            .OrderByDescending(a => a.SubmittedAt ?? a.CreatedAt)
            .Take(20)
            .ToListAsync(token);

        var recentActivities = await context.LearnerActivities
            .AsNoTracking()
            .Where(a => a.UserId == userId
                && a.ActivityType != "EXAM_ATTEMPT"
                && a.EvidenceWeight > 0
                && a.NormalizedScore.HasValue)
            .OrderByDescending(a => a.OccurredAtUtc)
            .Take(40)
            .ToListAsync(token);

        var snapshots = await context.LearnerSkillSnapshots
            .AsNoTracking()
            .Where(s => s.UserId == userId)
            .ToListAsync(token);

        var now = DateTime.UtcNow;
        var overallSamples = new List<(decimal band, double weight, DateTime date)>();
        var readingSamples = new List<(decimal band, double weight)>();
        var listeningSamples = new List<(decimal band, double weight)>();
        var writingSamples = new List<(decimal band, double weight)>();
        var speakingSamples = new List<(decimal band, double weight)>();
        var provenanceSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        double WeightFor(DateTime date)
        {
            var daysAgo = Math.Max(0, (now - date).TotalDays);
            return Math.Exp(-(double)DecayFactor * daysAgo);
        }

        foreach (var pr in placementResults)
        {
            var weight = WeightFor(pr.CreatedAt);
            overallSamples.Add((pr.Band, weight, pr.CreatedAt));
            provenanceSources.Add("placement");

            if (pr.ReadingTotal > 0)
            {
                var readingPct = (decimal)pr.ReadingCorrect / pr.ReadingTotal * 100m;
                readingSamples.Add((IeltsBandConverter.FromScaledPercent(readingPct), weight));
            }
            if (pr.ListeningTotal > 0)
            {
                var listeningPct = (decimal)pr.ListeningCorrect / pr.ListeningTotal * 100m;
                listeningSamples.Add((IeltsBandConverter.FromScaledPercent(listeningPct, isListening: true), weight));
            }
            if (pr.WritingBand is > 0)
                writingSamples.Add((pr.WritingBand.Value, weight * 0.85));
            if (pr.SpeakingBand is > 0)
                speakingSamples.Add((pr.SpeakingBand.Value, weight * 0.85));
        }

        foreach (var attempt in gradedAttempts)
        {
            var skill = AnalyticsService.ExtractAttemptSkill(attempt.PaperJson);
            var isReading = string.Equals(skill, "READING", StringComparison.OrdinalIgnoreCase);
            var isListening = string.Equals(skill, "LISTENING", StringComparison.OrdinalIgnoreCase);
            if (!isReading && !isListening) continue;

            var attemptDate = attempt.SubmittedAt ?? attempt.CreatedAt;
            var weight = WeightFor(attemptDate);
            var band = IeltsBandConverter.FromScaledPercent(attempt.ScaledScore!.Value, isListening: isListening);

            overallSamples.Add((band, weight, attemptDate));
            provenanceSources.Add("objective_grader");
            if (isReading) readingSamples.Add((band, weight));
            else listeningSamples.Add((band, weight));
        }

        foreach (var act in recentActivities)
        {
            var skill = act.Skill.ToUpperInvariant();
            if (skill is not ("READING" or "LISTENING" or "WRITING" or "SPEAKING"))
                continue;

            decimal band;
            if (act.Score.HasValue && (act.MaxScore is 9.0 || (act.MaxScore is null && skill is "WRITING" or "SPEAKING" && act.Score.Value <= 9.0)))
                band = IeltsBandConverter.RoundHalfBand((decimal)act.Score.Value);
            else if (skill is "READING" or "LISTENING")
                band = IeltsBandConverter.FromScaledPercent((decimal)(act.NormalizedScore!.Value * 100.0), isListening: skill == "LISTENING");
            else
                band = IeltsBandConverter.RoundHalfBand((decimal)(act.NormalizedScore!.Value * 9.0));

            if (band <= 0) continue;

            var weight = WeightFor(act.OccurredAtUtc) * act.EvidenceWeight;
            if (weight <= 0) continue;

            overallSamples.Add((band, weight, act.OccurredAtUtc));
            provenanceSources.Add(act.EvidenceSource);
            switch (skill)
            {
                case "READING": readingSamples.Add((band, weight)); break;
                case "LISTENING": listeningSamples.Add((band, weight)); break;
                case "WRITING": writingSamples.Add((band, weight)); break;
                case "SPEAKING": speakingSamples.Add((band, weight)); break;
            }
        }

        var snapshotBySkill = snapshots
            .GroupBy(s => s.Skill.Trim().ToUpperInvariant())
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.UpdatedAtUtc).First(), StringComparer.OrdinalIgnoreCase);

        decimal? ResolveSkillBand(string skill, List<(decimal band, double weight)> samples)
        {
            var fromSamples = WeightedHalfBand(samples);
            if (fromSamples.HasValue) return fromSamples;
            if (snapshotBySkill.TryGetValue(skill, out var snap) && snap.EstimatedBand is > 0)
                return IeltsBandConverter.RoundHalfBand(snap.EstimatedBand.Value);
            return null;
        }

        var readingBand = ResolveSkillBand("READING", readingSamples);
        var listeningBand = ResolveSkillBand("LISTENING", listeningSamples);
        var writingBand = ResolveSkillBand("WRITING", writingSamples);
        var speakingBand = ResolveSkillBand("SPEAKING", speakingSamples);

        var availableSkillBands = new[] { readingBand, listeningBand, writingBand, speakingBand }
            .Where(b => b.HasValue)
            .Select(b => b!.Value)
            .ToList();

        if (overallSamples.Count < MinimumAttempts && availableSkillBands.Count == 0)
            return null;

        // Standard IELTS overall band: mean of available skill bands rounded to nearest 0.5
        var predictedBand = availableSkillBands.Count > 0
            ? IeltsBandConverter.RoundHalfBand(availableSkillBands.Average())
            : WeightedHalfBand(overallSamples.Select(s => (s.band, s.weight)).ToList()) ?? 0m;

        var sampleSize = overallSamples.Count > 0
            ? overallSamples.Count
            : Math.Max(availableSkillBands.Count, snapshots.Sum(s => s.ActivityCount));
        DateTime? latestDate = overallSamples.Count > 0
            ? overallSamples.Max(s => s.date)
            : snapshots.Max(s => s.LastActivityAtUtc);
        var variance = CalculateVariance(overallSamples.Select(s => s.band).ToList());
        var daysSinceLatest = latestDate.HasValue ? (now - latestDate.Value).TotalDays : double.MaxValue;
        var confidence = overallSamples.Count > 0
            ? CalculateConfidence(sampleSize, variance, daysSinceLatest)
            : "Low";

        var canonicalSkillBands = new Dictionary<string, decimal?>(StringComparer.OrdinalIgnoreCase)
        {
            ["READING"] = readingBand,
            ["LISTENING"] = listeningBand,
            ["WRITING"] = writingBand,
            ["SPEAKING"] = speakingBand,
        };

        // Keep skillProvenance[].band identical to top-level skill bands so cards and API never contradict.
        var skillProvenance = snapshots
            .OrderBy(s => s.Skill)
            .Select(s =>
            {
                var key = s.Skill.Trim().ToUpperInvariant();
                var syncedBand = canonicalSkillBands.TryGetValue(key, out var b)
                    ? b
                    : (s.EstimatedBand.HasValue ? IeltsBandConverter.RoundHalfBand(s.EstimatedBand.Value) : null);
                return new SkillProvenanceDto(
                    s.Skill,
                    syncedBand,
                    Math.Round(s.EwmaMastery, 3),
                    Math.Round(s.WeightedSampleCount, 2),
                    s.ScorerProvenance);
            })
            .ToList();

        return new PredictedBandDto(
            predictedBand,
            confidence,
            readingBand,
            listeningBand,
            writingBand,
            speakingBand,
            sampleSize,
            latestDate,
            string.Join(",", provenanceSources.OrderBy(x => x)),
            skillProvenance.Count > 0 ? skillProvenance : null
        );
    }

    private static decimal? WeightedHalfBand(List<(decimal band, double weight)> samples)
    {
        if (samples.Count == 0) return null;
        var totalWeight = samples.Sum(s => s.weight);
        if (totalWeight <= 0) return null;
        var avg = samples.Sum(s => s.band * (decimal)s.weight) / (decimal)totalWeight;
        return IeltsBandConverter.RoundHalfBand(avg);
    }

    private static decimal CalculateVariance(List<decimal> values)
    {
        if (values.Count < 2) return 0;

        var mean = values.Average();
        var sumOfSquares = values.Sum(v => (v - mean) * (v - mean));
        return sumOfSquares / values.Count;
    }

    private static string CalculateConfidence(int sampleSize, decimal variance, double daysSinceLatest)
    {
        if (sampleSize >= 5 && variance < 0.5m && daysSinceLatest < 7)
            return "High";

        if (sampleSize >= 3 && variance < 1.0m && daysSinceLatest < 14)
            return "Medium";

        return "Low";
    }
}
