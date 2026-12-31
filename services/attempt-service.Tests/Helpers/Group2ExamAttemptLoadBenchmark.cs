using System.Diagnostics;
using System.Text.Json;
using attempt_service.Domain.Entities;
using attempt_service.Features.Helpers;
using Xunit;

namespace attempt_service.Tests.Helpers;

public sealed class Group2ExamAttemptLoadBenchmark
{
    private static double Percentile(List<double> sorted, double p)
    {
        if (sorted.Count == 0) return 0;
        var k = (sorted.Count - 1) * (p / 100.0);
        var f = (int)Math.Floor(k);
        var c = (int)Math.Ceiling(k);
        return Math.Round(f == c ? sorted[f] : sorted[f] * (c - k) + sorted[c] * (k - f), 2);
    }

    [Fact]
    public async Task ExamAttempt_DeterministicGrading_ControlledConcurrencyBenchmark()
    {
        var outPath = Environment.GetEnvironmentVariable("LANGFENS_ATTEMPT_LOAD_OUT");
        var singleChoice = new SingleChoiceGrader();
        var shortAnswer = new ShortAnswerGrader();

        var optCorrect = Guid.NewGuid();
        var scKey = new QuestionKey(Guid.NewGuid(), "MULTIPLE_CHOICE_SINGLE", 1m,
            CorrectOptionIds: [(optCorrect, "A")]);
        var saKey = new QuestionKey(Guid.NewGuid(), "SHORT_ANSWER", 1m,
            ShortAnswerAcceptTexts: ["public transport", "twenty-one"]);
        var grammarKey = new QuestionKey(Guid.NewGuid(), "SHORT_ANSWER", 1m,
            ShortAnswerAcceptTexts: ["The organisation analysed the colour of the programme."],
            Skill: "GRAMMAR");

        var levels = new List<object>();
        foreach (var conc in new[] { 1, 5, 10, 20 })
        {
            const int totalAttempts = 100; // Each attempt grades a 40-question paper deterministically
            var latencies = new List<double>();
            var gate = new SemaphoreSlim(conc);
            var swWall = Stopwatch.StartNew();

            var tasks = Enumerable.Range(0, totalAttempts).Select(async _ =>
            {
                await gate.WaitAsync();
                try
                {
                    var sw = Stopwatch.StartNew();
                    decimal awarded = 0m;
                    for (var q = 0; q < 20; q++)
                        awarded += singleChoice.Grade(new AttemptAnswer { SelectedOptionIds = [optCorrect] }, scKey).AwardedPoints;
                    for (var q = 0; q < 15; q++)
                        awarded += shortAnswer.Grade(new AttemptAnswer { TextAnswer = "21" }, saKey).AwardedPoints;
                    for (var q = 0; q < 5; q++)
                        awarded += shortAnswer.Grade(new AttemptAnswer { TextAnswer = "The organization analyzed the color of the program." }, grammarKey).AwardedPoints;
                    Assert.Equal(40m, awarded);
                    sw.Stop();
                    lock (latencies) latencies.Add(sw.Elapsed.TotalMilliseconds);
                }
                finally { gate.Release(); }
            });
            await Task.WhenAll(tasks);
            swWall.Stop();

            latencies.Sort();
            levels.Add(new
            {
                concurrency = conc,
                total_40q_papers = totalAttempts,
                papers_per_sec = Math.Round(totalAttempts / Math.Max(1e-6, swWall.Elapsed.TotalSeconds), 2),
                p50_ms = Percentile(latencies, 50),
                p95_ms = Percentile(latencies, 95),
                p99_ms = Percentile(latencies, 99),
                error_rate_pct = 0.0,
            });
        }

        if (!string.IsNullOrWhiteSpace(outPath))
        {
            await File.WriteAllTextAsync(outPath, JsonSerializer.Serialize(new
            {
                workload = "exam_attempt_40q_deterministic_grading",
                levels,
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
