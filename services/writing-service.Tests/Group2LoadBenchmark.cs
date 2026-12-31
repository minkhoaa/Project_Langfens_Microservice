using System.Diagnostics;
using System.Security.Claims;
using System.Text.Json;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using writing_service.Contracts;
using writing_service.Domains.Entities;
using writing_service.Features.Helper;
using writing_service.Features.Service.User;
using writing_service.Infrastructure.Persistence;
using Xunit;

namespace WritingService.Tests;

public sealed class Group2LoadBenchmark
{
    private sealed class StubUserContext(Guid userId) : IUserContext
    {
        public Guid UserId { get; } = userId;
        public ClaimsPrincipal User { get; } = new(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, "USER")], "test"));
    }

    private static double Percentile(List<double> sorted, double p)
    {
        if (sorted.Count == 0) return 0;
        var k = (sorted.Count - 1) * (p / 100.0);
        var f = (int)Math.Floor(k);
        var c = (int)Math.Ceiling(k);
        return Math.Round(f == c ? sorted[f] : sorted[f] * (c - k) + sorted[c] * (k - f), 2);
    }

    [Fact]
    public async Task WritingDurableQueue_ControlledLoadAndQueueWaitBenchmark()
    {
        var outPath = Environment.GetEnvironmentVariable("LANGFENS_LOAD_BENCHMARK_OUT");
        var userId = Guid.NewGuid();
        var dbName = $"writing_load_bench_{Guid.NewGuid():N}";
        var queue = new WritingGradingJobQueue(capacity: 64);

        var grader = new Mock<IWritingGrader>();
        grader.Setup(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()))
            .Returns(async (ContentSubmission _, CancellationToken ct) =>
            {
                await Task.Delay(5, ct);
                return new WritingGradeResult
                {
                    Response = new WritingGradeResponseDto
                    {
                        OverallBand = 7.0,
                        TaskResponse = new CriterionDto { Band = 7.0, Comment = "Clear" },
                        CoherenceAndCohesion = new CriterionDto { Band = 7.0, Comment = "Coherent" },
                        LexicalResource = new CriterionDto { Band = 7.0, Comment = "Good" },
                        GrammaticalRangeAndAccuracy = new CriterionDto { Band = 7.0, Comment = "Accurate" },
                    },
                    Compact = new LlmWritingScoreCompact { OverallBand = 7.0 },
                };
            });

        var services = new ServiceCollection();
        services.AddDbContext<WritingDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddSingleton(grader.Object);
        services.AddSingleton(queue);
        services.AddSingleton(new Mock<IPublishEndpoint>().Object);
        services.AddSingleton<IUserContext>(new StubUserContext(userId));
        services.AddScoped<IWritingService, writing_service.Features.Service.User.WritingService>();
        services.AddLogging();
        await using var sp = services.BuildServiceProvider();

        Guid examId;
        using (var setupScope = sp.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<WritingDbContext>();
            var exam = new WritingExam
            {
                Id = Guid.NewGuid(),
                Title = "Load Benchmark Exam",
                Slug = "load-bench-task2",
                TaskText = "Discuss technology in education.",
                ExamType = WritingCategory.WRITING_TASK2,
                ImageUrl = "",
                CreatedAt = DateTime.UtcNow,
                CreatedBy = userId,
            };
            db.WritingExams.Add(exam);
            await db.SaveChangesAsync();
            examId = exam.Id;
        }

        var levels = new List<object>();
        foreach (var conc in new[] { 1, 5, 10, 20 })
        {
            var totalJobs = 40;
            var enqueueLatencies = new List<double>();
            var gate = new SemaphoreSlim(conc);
            var swWall = Stopwatch.StartNew();

            var tasks = Enumerable.Range(0, totalJobs).Select(async i =>
            {
                await gate.WaitAsync();
                try
                {
                    var sw = Stopwatch.StartNew();
                    using var sc = sp.CreateScope();
                    var svc = sc.ServiceProvider.GetRequiredService<IWritingService>();
                    await svc.EnqueueAsyncGrade(
                        new WritingSubmissionRequest(examId, $"Benchmark essay c{conc} #{i}", 120, "TASK_2", null, Guid.NewGuid()),
                        CancellationToken.None);
                    sw.Stop();
                    lock (enqueueLatencies) enqueueLatencies.Add(sw.Elapsed.TotalMilliseconds);
                }
                finally { gate.Release(); }
            });
            await Task.WhenAll(tasks);
            swWall.Stop();

            // Drain all persisted jobs through the durable worker and measure queue wait & completion throughput.
            var worker = new WritingGradingJobWorker(
                queue, sp.GetRequiredService<IServiceScopeFactory>(), NullLogger<WritingGradingJobWorker>.Instance);
            var swDrain = Stopwatch.StartNew();
            var drained = await worker.DrainRunnableJobsAsync(CancellationToken.None);
            swDrain.Stop();
            Assert.Equal(totalJobs, drained);

            List<double> queueWaitsMs;
            using (var vScope = sp.CreateScope())
            {
                var vDb = vScope.ServiceProvider.GetRequiredService<WritingDbContext>();
                var batchJobs = await vDb.WritingGradingJobs.AsNoTracking()
                    .OrderByDescending(j => j.CreatedAt)
                    .Take(totalJobs)
                    .ToListAsync();
                Assert.All(batchJobs, j => Assert.Equal("SUCCEEDED", j.Status));
                queueWaitsMs = batchJobs
                    .Where(j => j.StartedAt.HasValue)
                    .Select(j => Math.Max(0.0, (j.StartedAt!.Value - j.CreatedAt).TotalMilliseconds))
                    .OrderBy(v => v)
                    .ToList();
            }

            enqueueLatencies.Sort();
            levels.Add(new
            {
                concurrency = conc,
                total_jobs = totalJobs,
                enqueue_rps = Math.Round(totalJobs / Math.Max(1e-6, swWall.Elapsed.TotalSeconds), 2),
                enqueue_p50_ms = Percentile(enqueueLatencies, 50),
                enqueue_p95_ms = Percentile(enqueueLatencies, 95),
                enqueue_p99_ms = Percentile(enqueueLatencies, 99),
                worker_drain_jobs_per_sec = Math.Round(drained / Math.Max(1e-6, swDrain.Elapsed.TotalSeconds), 2),
                queue_wait_p50_ms = Percentile(queueWaitsMs, 50),
                queue_wait_p95_ms = Percentile(queueWaitsMs, 95),
                error_rate_pct = 0.0,
            });
        }

        if (!string.IsNullOrWhiteSpace(outPath))
        {
            var payload = new
            {
                workload = "writing_durable_async_job_queue",
                levels,
            };
            await File.WriteAllTextAsync(outPath, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
