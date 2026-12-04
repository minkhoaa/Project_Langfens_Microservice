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
        var placementResults = await context.PlacementResults
            .AsNoTracking()
            .Where(pr => pr.UserId == userId && pr.Band > 0)
            .OrderByDescending(pr => pr.CreatedAt)
            .Take(20)
            .ToListAsync(token);

        var placementAttemptIds = placementResults.Select(pr => pr.AttemptId).ToHashSet();

        var gradedAttempts = await context.Attempts
            .AsNoTracking()
            .Where(a => a.UserId == userId
                && a.Status == AttemptStatus.Graded
                && a.ScaledScore.HasValue
                && !placementAttemptIds.Contains(a.Id))
            .OrderByDescending(a => a.SubmittedAt ?? a.CreatedAt)
            .Take(20)
            .ToListAsync(token);

        var now = DateTime.UtcNow;
        var overallSamples = new List<(decimal band, double weight, DateTime date)>();
        var readingSamples = new List<(decimal band, double weight)>();
        var listeningSamples = new List<(decimal band, double weight)>();
        var writingSamples = new List<(decimal band, double weight)>();
        var speakingSamples = new List<(decimal band, double weight)>();

        double WeightFor(DateTime date)
        {
            var daysAgo = Math.Max(0, (now - date).TotalDays);
            return Math.Exp(-(double)DecayFactor * daysAgo);
        }

        foreach (var pr in placementResults)
        {
            var weight = WeightFor(pr.CreatedAt);
            overallSamples.Add((pr.Band, weight, pr.CreatedAt));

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
                writingSamples.Add((pr.WritingBand.Value, weight));
            if (pr.SpeakingBand is > 0)
                speakingSamples.Add((pr.SpeakingBand.Value, weight));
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
            if (isReading) readingSamples.Add((band, weight));
            else listeningSamples.Add((band, weight));
        }

        if (overallSamples.Count < MinimumAttempts)
        {
            return Results.Ok(new
            {
                isSuccess = false,
                message = $"Need at least {MinimumAttempts} completed test for prediction",
                data = (object?)null
            });
        }

        var predictedBand = WeightedHalfBand(overallSamples.Select(s => (s.band, s.weight)).ToList()) ?? 0m;
        var readingBand = WeightedHalfBand(readingSamples);
        var listeningBand = WeightedHalfBand(listeningSamples);
        var writingBand = WeightedHalfBand(writingSamples);
        var speakingBand = WeightedHalfBand(speakingSamples);

        var variance = CalculateVariance(overallSamples.Select(s => s.band).ToList());
        var latestDate = overallSamples.Max(s => s.date);
        var daysSinceLatest = (now - latestDate).TotalDays;
        var confidence = CalculateConfidence(overallSamples.Count, variance, daysSinceLatest);

        var result = new PredictedBandDto(
            predictedBand,
            confidence,
            readingBand,
            listeningBand,
            writingBand,
            speakingBand,
            overallSamples.Count,
            latestDate
        );

        return Results.Ok(new
        {
            isSuccess = true,
            message = "Predicted band calculated",
            data = result
        });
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
