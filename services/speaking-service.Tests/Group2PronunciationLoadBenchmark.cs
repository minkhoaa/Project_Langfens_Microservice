using System.Diagnostics;
using System.Text.Json;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using speaking_service.Domains.Entities;
using speaking_service.Features.Pronunciation;
using speaking_service.Infrastructure.Persistence;
using Xunit;

namespace SpeakingPronunciation.Tests;

public sealed class Group2PronunciationLoadBenchmark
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
    public async Task PronunciationDispatchAndConsumer_ControlledConcurrencyBenchmark()
    {
        var outPath = Environment.GetEnvironmentVariable("LANGFENS_PRON_LOAD_OUT");
        var dbName = $"pron_load_bench_{Guid.NewGuid():N}";
        var dbOpts = new DbContextOptionsBuilder<SpeakingDbContext>().UseInMemoryDatabase(dbName).Options;

        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredPronunciationAudio(new string('b', 64), new string('a', 64)));
        audioStore.Setup(s => s.Open(It.IsAny<Guid>())).Returns(() => new MemoryStream([1, 2, 3, 4]));

        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .Returns(async (Stream _, CancellationToken ct) =>
            {
                await Task.Delay(5, ct);
                return new PronunciationTranscript("base.en", new string('a', 64), [new("hello", 0, 1, 0.95f)]);
            });

        var reportJson = JsonSerializer.Serialize(new
        {
            status = "completed",
            coverage = new { phones = 4, phones_analyzed = 4 },
            words = new[] { new { text = "hello", status = "analyzed", phones = new[] { new { index = 0, ipa = "h", status = "analyzed", call = "C" } } } },
            gaps = Array.Empty<object>(),
        });
        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async (Stream _, string _, string _, string _, PronunciationTranscript _, string _, CancellationToken ct) =>
            {
                await Task.Delay(5, ct);
                using var doc = JsonDocument.Parse(reportJson);
                return doc.RootElement.Clone();
            });

        var bus = new Mock<IPublishEndpoint>();
        var levels = new List<object>();

        foreach (var conc in new[] { 1, 5, 10, 20 })
        {
            const int totalJobs = 40;
            var submitLatencies = new List<double>();
            var jobIds = new List<Guid>();
            var gate = new SemaphoreSlim(conc);
            var swWall = Stopwatch.StartNew();

            var submitTasks = Enumerable.Range(0, totalJobs).Select(async i =>
            {
                await gate.WaitAsync();
                try
                {
                    var sw = Stopwatch.StartNew();
                    await using var db = new SpeakingDbContext(dbOpts);
                    var svc = new PronunciationService(db, audioStore.Object, worker.Object, bus.Object,
                        TimeProvider.System, NullLogger<PronunciationService>.Instance);
                    var uid = Guid.NewGuid(); // distinct user per job to test system throughput without 3-pending/user cap
                    var reqId = Guid.NewGuid();
                    var audio = new FormFile(new MemoryStream([1, 2, 3, 4]), 0, 4, "audio", $"clip_{i}.wav");
                    var res = await svc.SubmitAsync(uid, reqId, audio, "read_aloud", "Hello world.", "us", CancellationToken.None);
                    Assert.Equal(202, Assert.IsAssignableFrom<IStatusCodeHttpResult>(res).StatusCode);
                    var saved = await db.PronunciationAnalyses.AsNoTracking().SingleAsync(a => a.UserId == uid && a.RequestId == reqId);
                    sw.Stop();
                    lock (submitLatencies)
                    {
                        submitLatencies.Add(sw.Elapsed.TotalMilliseconds);
                        jobIds.Add(saved.Id);
                    }
                }
                finally { gate.Release(); }
            });
            await Task.WhenAll(submitTasks);
            swWall.Stop();

            // Drain sequentially (matching ConcurrentMessageLimit = 1 in PronunciationConsumerDefinition)
            var consumerLatencies = new List<double>();
            var swConsume = Stopwatch.StartNew();
            foreach (var id in jobIds)
            {
                var swOne = Stopwatch.StartNew();
                await using var db = new SpeakingDbContext(dbOpts);
                var consumer = new PronunciationConsumer(db, audioStore.Object, transcriber.Object, worker.Object,
                    TimeProvider.System, bus.Object, NullLogger<PronunciationConsumer>.Instance);
                var ctx = new Mock<ConsumeContext<PronunciationRequested>>();
                ctx.SetupGet(c => c.Message).Returns(new PronunciationRequested(id));
                ctx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
                await consumer.Consume(ctx.Object);
                swOne.Stop();
                consumerLatencies.Add(swOne.Elapsed.TotalMilliseconds);
            }
            swConsume.Stop();

            submitLatencies.Sort();
            consumerLatencies.Sort();
            levels.Add(new
            {
                concurrency = conc,
                total_jobs = totalJobs,
                submit_rps = Math.Round(totalJobs / Math.Max(1e-6, swWall.Elapsed.TotalSeconds), 2),
                submit_p50_ms = Percentile(submitLatencies, 50),
                submit_p95_ms = Percentile(submitLatencies, 95),
                submit_p99_ms = Percentile(submitLatencies, 99),
                consumer_drain_jobs_per_sec = Math.Round(totalJobs / Math.Max(1e-6, swConsume.Elapsed.TotalSeconds), 2),
                consumer_p50_ms = Percentile(consumerLatencies, 50),
                consumer_p95_ms = Percentile(consumerLatencies, 95),
                error_rate_pct = 0.0,
            });
        }

        if (!string.IsNullOrWhiteSpace(outPath))
        {
            await File.WriteAllTextAsync(outPath, JsonSerializer.Serialize(new
            {
                workload = "pronunciation_submit_and_sequential_consumer",
                levels,
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
