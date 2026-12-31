using System.Collections.Concurrent;
using System.Data.Common;
using System.Text.Json;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using Shared.ExamDto.Contracts.Speaking;
using Shared.PublicContracts.Events;
using speaking_service.Contracts;
using speaking_service.Domains.Entities;
using speaking_service.Features.Helper;
using speaking_service.Features.Pronunciation;
using speaking_service.Features.RabbitMq;
using speaking_service.Features.Roleplay;
using speaking_service.Features.Services.Helper;
using speaking_service.Features.Storage;
using speaking_service.Infrastructure.Persistence;
using Xunit;

namespace SpeakingPronunciation.Tests;

public sealed class DisposablePostgresFactAttribute : FactAttribute
{
    public DisposablePostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LANGFENS_SPEAKING_TEST_POSTGRES")))
            Skip = "Opt-in: set LANGFENS_SPEAKING_TEST_POSTGRES to an explicitly selected disposable PostgreSQL 16 connection string.";
    }
}

public sealed class OutboxScopingRegressionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class ThrowConcurrencyOnSecondSaveDbContext(DbContextOptions<SpeakingDbContext> options)
        : SpeakingDbContext(options)
    {
        private int _saveCalls;

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _saveCalls) == 2)
                throw new DbUpdateConcurrencyException("Simulated late cancel/delete race.");
            return base.SaveChangesAsync(cancellationToken);
        }
    }

    private sealed class ThrowDbErrorOnSecondSaveDbContext(DbContextOptions<SpeakingDbContext> options)
        : SpeakingDbContext(options)
    {
        private int _saveCalls;

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            // Call 1: queued -> processing, Call 2: SpeakingAudioPipeline save, Call 3: final job completion save.
            if (Interlocked.Increment(ref _saveCalls) == 3)
                throw new DbUpdateException("Simulated transient DB failure during final commit.");
            return base.SaveChangesAsync(cancellationToken);
        }
    }

    private sealed class EventRecorder
    {
        public ConcurrentQueue<LearningActivityCompletedEvent> LearningActivities { get; } = new();
        public ConcurrentQueue<SpeakingGradingResponseMessage> SpeakingGrades { get; } = new();
        private readonly SemaphoreSlim _learningSignal = new(0);
        private readonly SemaphoreSlim _gradeSignal = new(0);

        public void Record(LearningActivityCompletedEvent ev)
        {
            LearningActivities.Enqueue(ev);
            _learningSignal.Release();
        }

        public void Record(SpeakingGradingResponseMessage msg)
        {
            SpeakingGrades.Enqueue(msg);
            _gradeSignal.Release();
        }

        public async Task<LearningActivityCompletedEvent?> WaitForLearningActivityAsync(
            Func<LearningActivityCompletedEvent, bool> predicate,
            TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                var match = LearningActivities.FirstOrDefault(predicate);
                if (match is not null) return match;
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero) break;
                await _learningSignal.WaitAsync(remaining < TimeSpan.FromMilliseconds(200) ? remaining : TimeSpan.FromMilliseconds(200));
            }
            return LearningActivities.FirstOrDefault(predicate);
        }

        public async Task<SpeakingGradingResponseMessage?> WaitForSpeakingGradeAsync(
            Func<SpeakingGradingResponseMessage, bool> predicate,
            TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                var match = SpeakingGrades.FirstOrDefault(predicate);
                if (match is not null) return match;
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero) break;
                await _gradeSignal.WaitAsync(remaining < TimeSpan.FromMilliseconds(200) ? remaining : TimeSpan.FromMilliseconds(200));
            }
            return SpeakingGrades.FirstOrDefault(predicate);
        }
    }

    private sealed class CaptureLearningActivityConsumer(EventRecorder recorder) : IConsumer<LearningActivityCompletedEvent>
    {
        public Task Consume(ConsumeContext<LearningActivityCompletedEvent> context)
        {
            recorder.Record(context.Message);
            return Task.CompletedTask;
        }
    }

    private sealed class CaptureSpeakingGradeConsumer(EventRecorder recorder) : IConsumer<SpeakingGradingResponseMessage>
    {
        public Task Consume(ConsumeContext<SpeakingGradingResponseMessage> context)
        {
            recorder.Record(context.Message);
            return Task.CompletedTask;
        }
    }

    private static JsonElement BuildValidPronunciationReport(int subs = 1)
    {
        var phones = Enumerable.Range(0, 4)
            .Select(i => new { index = i, ipa = "t", status = "analyzed", call = i < subs ? "S" : "C" })
            .ToArray();
        var json = JsonSerializer.Serialize(new
        {
            status = "completed",
            coverage = new { phones = 4, phones_analyzed = 4 },
            words = new[] { new { text = "test", status = "analyzed", phones } },
            gaps = Array.Empty<object>(),
        });
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    private static SpeakingGradeResult BuildGradeResult(double band = 7.0) => new()
    {
        Response = new SpeakingGradeResponseDto
        {
            OverallBand = band,
            WordCount = 30,
            FluencyAndCoherence = new CriterionScore { Band = band },
            LexicalResource = new CriterionScore { Band = band },
            GrammaticalRangeAndAccuracy = new CriterionScore { Band = band },
            Pronunciation = new CriterionScore { Band = band },
        },
        Compact = new LlmSpeakingScoreCompact(),
        Model = "test-model",
        ModelProvider = "groq",
    };

    private static SpeakingEvaluation MapEvaluation(SpeakingGradeResponse req, LlmSpeakingScoreCompact _) => new()
    {
        Id = Guid.NewGuid(),
        SubmissionId = req.SubmissionId,
        OverallBand = req.OverallBand,
        FluencyAndCoherenceBand = req.FluencyAndCoherence.Band,
        LexicalResourceBand = req.LexicalResource.Band,
        GrammaticalRangeAndAccuracyBand = req.GrammaticalRangeAndAccuracy.Band,
        PronunciationBand = req.Pronunciation.Band,
        Model = req.Model,
        Provider = req.ModelProvider ?? "groq",
    };

    private static PronunciationAnalysis NewPronunciationRow(Guid? userId = null) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId ?? Guid.NewGuid(),
        RequestId = Guid.NewGuid(),
        Mode = "read_aloud",
        Accent = "us",
        Reference = "The quick brown fox.",
        Status = "queued",
        AudioSha256 = new string('a', 64),
        OriginalSha256 = new string('b', 64),
        CreatedAt = Now,
        Deadline = Now.AddMinutes(10),
        ExpiresAt = Now.AddHours(24),
    };

    private static string FindReceiveEndpointProbeJson(JsonElement root, string endpointName)
    {
        static string? Search(JsonElement el, string name)
        {
            if (el.ValueKind == JsonValueKind.Object)
            {
                if (el.TryGetProperty("name", out var nameProp) &&
                    nameProp.ValueKind == JsonValueKind.String &&
                    string.Equals(nameProp.GetString(), name, StringComparison.OrdinalIgnoreCase) &&
                    el.TryGetProperty("receiveTransport", out _))
                {
                    return el.GetRawText();
                }

                foreach (var prop in el.EnumerateObject())
                {
                    var found = Search(prop.Value, name);
                    if (found is not null) return found;
                }
            }
            else if (el.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in el.EnumerateArray())
                {
                    var found = Search(item, name);
                    if (found is not null) return found;
                }
            }
            return null;
        }

        return Search(root, endpointName)
            ?? throw new InvalidOperationException($"Receive endpoint '{endpointName}' not found in probe: {root.GetRawText()}");
    }

    // -----------------------------------------------------------------------
    // 1. Always-on deterministic MassTransit pipeline topology test
    // -----------------------------------------------------------------------

    [Fact]
    public async Task SpeakingBus_ScopesEntityFrameworkOutbox_ToPlacementAndErasureEndpointsOnly()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<SpeakingDbContext>(o =>
            o.UseNpgsql("Host=127.0.0.1;Port=1;Database=topology_probe;Username=unused;Password=unused"));
        services.AddSingleton<TimeProvider>(new FixedClock());
        services.AddSingleton(new Mock<IPronunciationAudioStore>().Object);
        services.AddSingleton(new Mock<IPronunciationTranscriber>().Object);
        services.AddSingleton(new Mock<IPronunciationWorkerClient>().Object);
        services.AddSingleton(new Mock<ISpeakingGrader>().Object);
        services.AddSingleton(new Mock<ISpeakingObjectStorage>().Object);
        services.AddSingleton(new Mock<IAudioDownloader>().Object);
        services.AddSingleton(new Mock<IAiMemoryClient>().Object);
        services.AddScoped<SpeakingAudioPipeline>();

        services.AddMassTransit(cfg =>
        {
            SpeakingMessagingConfiguration.ConfigureSpeakingBus(cfg, o =>
            {
                o.DisableInboxCleanupService();
                o.UseBusOutbox(b => b.DisableDeliveryService());
            });
            cfg.UsingInMemory((ctx, bus) => bus.ConfigureEndpoints(ctx));
        });

        await using var sp = services.BuildServiceProvider();
        var bus = sp.GetRequiredService<IBusControl>();
        await bus.StartAsync();
        try
        {
            var probeJson = JsonSerializer.Serialize(bus.GetProbeResult());
            using var doc = JsonDocument.Parse(probeJson);

            var speakingGradingProbe = FindReceiveEndpointProbeJson(doc.RootElement, "SpeakingGrading");
            var erasureProbe = FindReceiveEndpointProbeJson(doc.RootElement, "UserErasureRequested");
            var pronunciationProbe = FindReceiveEndpointProbeJson(doc.RootElement, "pronunciation-analysis");
            var gradingJobProbe = FindReceiveEndpointProbeJson(doc.RootElement, "SpeakingGradingJob");

            // Placement Speaking & GDPR erasure MUST keep retry wrapping EF Outbox/Inbox.
            var gradingRetryIdx = speakingGradingProbe.IndexOf("\"filterType\":\"retry\"", StringComparison.OrdinalIgnoreCase);
            var gradingOutboxIdx = speakingGradingProbe.IndexOf("\"filterType\":\"outbox\"", StringComparison.OrdinalIgnoreCase);
            Assert.True(gradingRetryIdx >= 0, $"SpeakingGrading missing retry filter: {speakingGradingProbe}");
            Assert.True(gradingOutboxIdx > gradingRetryIdx,
                $"SpeakingGrading must place retry outside EF Outbox: {speakingGradingProbe}");

            var erasureRetryIdx = erasureProbe.IndexOf("\"filterType\":\"retry\"", StringComparison.OrdinalIgnoreCase);
            var erasureOutboxIdx = erasureProbe.IndexOf("\"filterType\":\"outbox\"", StringComparison.OrdinalIgnoreCase);
            Assert.True(erasureRetryIdx >= 0, $"UserErasureRequested missing retry filter: {erasureProbe}");
            Assert.True(erasureOutboxIdx > erasureRetryIdx,
                $"UserErasureRequested must place retry outside EF Outbox: {erasureProbe}");

            // Long-running AI consumers MUST opt out of endpoint-wide EF Outbox while retaining retry.
            Assert.Contains("\"filterType\":\"retry\"", pronunciationProbe, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("\"filterType\":\"outbox\"", pronunciationProbe, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("\"concurrentMessageLimit\":1", pronunciationProbe, StringComparison.OrdinalIgnoreCase);

            Assert.Contains("\"filterType\":\"retry\"", gradingJobProbe, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("\"filterType\":\"outbox\"", gradingJobProbe, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await bus.StopAsync();
        }
    }

    // -----------------------------------------------------------------------
    // 2. Always-on deterministic consumer concurrency & publish-ordering tests
    // -----------------------------------------------------------------------

    [Fact]
    public async Task PronunciationConsumer_ExposesProcessingMidInference_HandlesConcurrentDelete_WithoutResurrectionOrEvent()
    {
        var dbOptions = new DbContextOptionsBuilder<SpeakingDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var row = NewPronunciationRow();
        await using (var seedDb = new SpeakingDbContext(dbOptions))
        {
            seedDb.PronunciationAnalyses.Add(row);
            await seedDb.SaveChangesAsync();
        }

        string? observedStatusMidInference = null;
        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.Open(row.Id)).Returns(() => new MemoryStream([1, 2, 3]));
        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("test", 0, 1, 0.95f)]));

        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                await using var concurrentDb = new SpeakingDbContext(dbOptions);
                var current = await concurrentDb.PronunciationAnalyses.SingleAsync(a => a.Id == row.Id);
                observedStatusMidInference = current.Status;

                // Concurrent user DELETE while inference is in progress.
                concurrentDb.PronunciationAnalyses.Remove(current);
                await concurrentDb.SaveChangesAsync();

                return BuildValidPronunciationReport();
            });

        var bus = new Mock<IPublishEndpoint>();
        var ctx = new Mock<ConsumeContext<PronunciationRequested>>();
        ctx.SetupGet(c => c.Message).Returns(new PronunciationRequested(row.Id));
        ctx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        await using var consumerDb = new SpeakingDbContext(dbOptions);
        var consumer = new PronunciationConsumer(
            consumerDb, audioStore.Object, transcriber.Object, worker.Object, new FixedClock(), bus.Object,
            NullLogger<PronunciationConsumer>.Instance);
        await consumer.Consume(ctx.Object);

        Assert.Equal("processing", observedStatusMidInference);
        await using var verifyDb = new SpeakingDbContext(dbOptions);
        Assert.Empty(await verifyDb.PronunciationAnalyses.ToListAsync());
        Assert.Empty(await verifyDb.PronunciationDiagnosticSummaries.ToListAsync());
        bus.Verify(b => b.Publish(It.IsAny<LearningActivityCompletedEvent>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PronunciationConsumer_DoesNotPublishLearningActivity_WhenFinalSaveLosesConcurrencyRace()
    {
        var dbOptions = new DbContextOptionsBuilder<SpeakingDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var row = NewPronunciationRow();
        await using (var seedDb = new SpeakingDbContext(dbOptions))
        {
            seedDb.PronunciationAnalyses.Add(row);
            await seedDb.SaveChangesAsync();
        }

        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.Open(row.Id)).Returns(() => new MemoryStream([1, 2, 3]));
        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("test", 0, 1, 0.95f)]));
        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildValidPronunciationReport());

        var bus = new Mock<IPublishEndpoint>();
        var ctx = new Mock<ConsumeContext<PronunciationRequested>>();
        ctx.SetupGet(c => c.Message).Returns(new PronunciationRequested(row.Id));
        ctx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        await using var racingDb = new ThrowConcurrencyOnSecondSaveDbContext(dbOptions);
        var consumer = new PronunciationConsumer(
            racingDb, audioStore.Object, transcriber.Object, worker.Object, new FixedClock(), bus.Object,
            NullLogger<PronunciationConsumer>.Instance);
        await consumer.Consume(ctx.Object);

        // SaveChangesAsync threw DbUpdateConcurrencyException -> event MUST NOT be published.
        bus.Verify(b => b.Publish(It.IsAny<LearningActivityCompletedEvent>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PronunciationConsumer_NormalCompletion_PersistsSummaryBeforePublishingLearningActivity()
    {
        var dbOptions = new DbContextOptionsBuilder<SpeakingDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var row = NewPronunciationRow();
        await using (var seedDb = new SpeakingDbContext(dbOptions))
        {
            seedDb.PronunciationAnalyses.Add(row);
            await seedDb.SaveChangesAsync();
        }

        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.Open(row.Id)).Returns(() => new MemoryStream([1, 2, 3]));
        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("test", 0, 1, 0.95f)]));
        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildValidPronunciationReport(subs: 1));

        var summaryPersistedAtPublishTime = false;
        string? statusAtPublishTime = null;
        LearningActivityCompletedEvent? published = null;

        var bus = new Mock<IPublishEndpoint>();
        bus.Setup(b => b.Publish(It.IsAny<LearningActivityCompletedEvent>(), It.IsAny<CancellationToken>()))
            .Callback<LearningActivityCompletedEvent, CancellationToken>((ev, _) =>
            {
                published = ev;
                using var checkDb = new SpeakingDbContext(dbOptions);
                summaryPersistedAtPublishTime = checkDb.PronunciationDiagnosticSummaries.Any(s => s.AnalysisId == row.Id);
                statusAtPublishTime = checkDb.PronunciationAnalyses.Single(a => a.Id == row.Id).Status;
            })
            .Returns(Task.CompletedTask);

        var ctx = new Mock<ConsumeContext<PronunciationRequested>>();
        ctx.SetupGet(c => c.Message).Returns(new PronunciationRequested(row.Id));
        ctx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        await using var consumerDb = new SpeakingDbContext(dbOptions);
        var consumer = new PronunciationConsumer(
            consumerDb, audioStore.Object, transcriber.Object, worker.Object, new FixedClock(), bus.Object,
            NullLogger<PronunciationConsumer>.Instance);
        await consumer.Consume(ctx.Object);

        Assert.NotNull(published);
        Assert.Equal(0.75, published!.Score);
        Assert.True(summaryPersistedAtPublishTime, "PronunciationDiagnosticSummary must be committed before publishing event.");
        Assert.Equal("completed", statusAtPublishTime);
    }

    [Fact]
    public async Task SpeakingGradingJobConsumer_DoesNotPublishLearningActivity_WhenDeletedOrFinalSaveFails()
    {
        var dbOptions = new DbContextOptionsBuilder<SpeakingDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var userId = Guid.NewGuid();
        var examId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var audioKey = $"speaking/{userId:N}/20261207/job.wav";

        await using (var seedDb = new SpeakingDbContext(dbOptions))
        {
            seedDb.SpeakingExams.Add(new SpeakingExam { Id = examId, Title = "Part 2", TaskText = "Describe a place." });
            seedDb.SpeakingGradingJobs.Add(new SpeakingGradingJob
            {
                Id = jobId,
                UserId = userId,
                ExamId = examId,
                Mode = "free_speech",
                Accent = "us",
                AudioObjectKey = audioKey,
                Status = "queued",
                CreatedAt = Now,
                UpdatedAt = Now,
            });
            await seedDb.SaveChangesAsync();
        }

        var storage = new Mock<ISpeakingObjectStorage>();
        storage.Setup(s => s.OpenAsync(audioKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream([1, 2, 3, 4]));

        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredPronunciationAudio("orig", "norm"));
        audioStore.Setup(s => s.Open(It.IsAny<Guid>())).Returns(() => new MemoryStream([1, 2, 3, 4]));

        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("test", 0, 1, 0.95f)]));

        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildValidPronunciationReport());

        var grader = new Mock<ISpeakingGrader>();
        grader.Setup(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildGradeResult(7.0));
        grader.Setup(g => g.MapToEvaluation(It.IsAny<SpeakingGradeResponse>(), It.IsAny<LlmSpeakingScoreCompact>()))
            .Returns(MapEvaluation);

        var bus = new Mock<IPublishEndpoint>();
        var ctx = new Mock<ConsumeContext<SpeakingGradingJobRequested>>();
        ctx.SetupGet(c => c.Message).Returns(new SpeakingGradingJobRequested(jobId));
        ctx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        await using var failingDb = new ThrowDbErrorOnSecondSaveDbContext(dbOptions);
        var pipeline = new SpeakingAudioPipeline(
            failingDb, audioStore.Object, transcriber.Object, worker.Object, grader.Object,
            new FixedClock(), NullLogger<SpeakingAudioPipeline>.Instance);
        var consumer = new SpeakingGradingJobConsumer(
            failingDb, storage.Object, pipeline, grader.Object, bus.Object, new FixedClock(),
            NullLogger<SpeakingGradingJobConsumer>.Instance);

        await consumer.Consume(ctx.Object);

        // Final DB commit failed -> LearningActivityCompletedEvent MUST NOT be published!
        bus.Verify(b => b.Publish(It.IsAny<LearningActivityCompletedEvent>(), It.IsAny<CancellationToken>()), Times.Never);

        // And the catch block marking the job "failed" MUST NOT commit stale ChangeTracker entities!
        await using var verifyDb = new SpeakingDbContext(dbOptions);
        var savedJob = await verifyDb.SpeakingGradingJobs.AsNoTracking().SingleAsync(j => j.Id == jobId);
        Assert.Equal("failed", savedJob.Status);
        Assert.Empty(await verifyDb.SpeakingSubmissions.AsNoTracking().ToListAsync());
        Assert.Empty(await verifyDb.SpeakingEvaluations.AsNoTracking().ToListAsync());
    }

    // -----------------------------------------------------------------------
    // 3. Real disposable PostgreSQL 16 end-to-end integration tests
    // -----------------------------------------------------------------------

    private static string RequireDisposablePostgresConnectionString() =>
        Environment.GetEnvironmentVariable("LANGFENS_SPEAKING_TEST_POSTGRES")
        ?? throw new InvalidOperationException("Set LANGFENS_SPEAKING_TEST_POSTGRES to a disposable PostgreSQL 16 connection string.");

    private static SpeakingDbContext CreatePostgresDb(string cs) =>
        new(new DbContextOptionsBuilder<SpeakingDbContext>()
            .UseNpgsql(cs, o => o.ExecutionStrategy(d => new NonRetryingExecutionStrategy(d)))
            .Options);

    private static async Task<IHost> StartPostgresSpeakingHostAsync(
        string cs,
        EventRecorder recorder,
        IPronunciationAudioStore audioStore,
        IPronunciationTranscriber transcriber,
        IPronunciationWorkerClient worker,
        ISpeakingGrader grader,
        ISpeakingObjectStorage objectStorage,
        IAudioDownloader audioDownloader,
        IAiMemoryClient aiMemory)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddDbContext<SpeakingDbContext>(opts =>
            opts.UseNpgsql(cs, npgsqlOpts =>
                npgsqlOpts.ExecutionStrategy(deps => new NonRetryingExecutionStrategy(deps))));
        builder.Services.AddSingleton<TimeProvider>(new FixedClock());
        builder.Services.AddSingleton(recorder);
        builder.Services.AddSingleton(audioStore);
        builder.Services.AddSingleton(transcriber);
        builder.Services.AddSingleton(worker);
        builder.Services.AddSingleton(grader);
        builder.Services.AddSingleton(objectStorage);
        builder.Services.AddSingleton(audioDownloader);
        builder.Services.AddSingleton(aiMemory);
        builder.Services.AddScoped<PronunciationService>();
        builder.Services.AddScoped<SpeakingAudioPipeline>();

        builder.Services.AddMassTransit(cfg =>
        {
            SpeakingMessagingConfiguration.ConfigureSpeakingBus(cfg, o =>
            {
                o.QueryDelay = TimeSpan.FromMilliseconds(150);
            });
            cfg.AddConsumer<CaptureLearningActivityConsumer>();
            cfg.AddConsumer<CaptureSpeakingGradeConsumer>();
            cfg.UsingInMemory((ctx, bus) => bus.ConfigureEndpoints(ctx));
        });
        builder.Services.Configure<MassTransitHostOptions>(o => o.WaitUntilStarted = true);

        var host = builder.Build();
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
            await db.Database.MigrateAsync();
        }
        await host.StartAsync();
        return host;
    }

    [DisposablePostgresFact]
    public async Task Postgres_PronunciationConsumer_ProcessingVisibleMidInference_ConcurrentDeleteUnblocked_NoResurrectionOrEvent()
    {
        var cs = RequireDisposablePostgresConnectionString();
        var recorder = new EventRecorder();
        var row = NewPronunciationRow();

        var workerEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseWorker = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);

        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.Open(row.Id)).Returns(() => new MemoryStream([1, 2, 3]));
        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("test", 0, 1, 0.95f)]));
        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                workerEntered.TrySetResult();
                return await releaseWorker.Task;
            });

        using var host = await StartPostgresSpeakingHostAsync(
            cs, recorder, audioStore.Object, transcriber.Object, worker.Object,
            new Mock<ISpeakingGrader>().Object, new Mock<ISpeakingObjectStorage>().Object,
            new Mock<IAudioDownloader>().Object, new Mock<IAiMemoryClient>().Object);
        try
        {
            await using (var seedDb = CreatePostgresDb(cs))
            {
                seedDb.PronunciationAnalyses.Add(row);
                await seedDb.SaveChangesAsync();
            }

            await host.Services.GetRequiredService<IBus>().Publish(new PronunciationRequested(row.Id));
            await workerEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));

            // 1. Separate PostgreSQL connection MUST immediately observe "processing" while mid-inference.
            await using (var observerDb = CreatePostgresDb(cs))
            {
                var status = await observerDb.PronunciationAnalyses
                    .AsNoTracking()
                    .Where(a => a.Id == row.Id)
                    .Select(a => a.Status)
                    .SingleAsync();
                Assert.Equal("processing", status);
            }

            // 2. Concurrent DELETE on a separate connection MUST succeed immediately without blocking on a row lock.
            using (var deleteTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(3)))
            await using (var deleteScope = host.Services.CreateAsyncScope())
            {
                var svc = deleteScope.ServiceProvider.GetRequiredService<PronunciationService>();
                var deleteResult = await svc.DeleteAsync(row.UserId, row.Id, deleteTimeout.Token);
                var statusCode = Assert.IsAssignableFrom<IStatusCodeHttpResult>(deleteResult).StatusCode;
                Assert.Equal(204, statusCode);
            }

            // 3. Release worker with a valid "completed" report; ReloadAsync MUST detect deletion.
            releaseWorker.SetResult(BuildValidPronunciationReport(subs: 1));
            await Task.Delay(600);

            await using (var verifyDb = CreatePostgresDb(cs))
            {
                Assert.Null(await verifyDb.PronunciationAnalyses.AsNoTracking().SingleOrDefaultAsync(a => a.Id == row.Id));
                Assert.Null(await verifyDb.PronunciationDiagnosticSummaries.AsNoTracking().SingleOrDefaultAsync(s => s.AnalysisId == row.Id));
            }
            Assert.DoesNotContain(recorder.LearningActivities, e => e.SourceId == row.Id);
        }
        finally
        {
            releaseWorker.TrySetCanceled();
            await host.StopAsync();
        }
    }

    [DisposablePostgresFact]
    public async Task Postgres_PronunciationConsumer_ConcurrentCancelOrExpiry_DetectedByReloadAsync_NoEventOrOverwrite()
    {
        var cs = RequireDisposablePostgresConnectionString();
        var recorder = new EventRecorder();
        var row = NewPronunciationRow();

        var workerEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseWorker = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);

        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.Open(row.Id)).Returns(() => new MemoryStream([1, 2, 3]));
        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("test", 0, 1, 0.95f)]));
        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                workerEntered.TrySetResult();
                return await releaseWorker.Task;
            });

        using var host = await StartPostgresSpeakingHostAsync(
            cs, recorder, audioStore.Object, transcriber.Object, worker.Object,
            new Mock<ISpeakingGrader>().Object, new Mock<ISpeakingObjectStorage>().Object,
            new Mock<IAudioDownloader>().Object, new Mock<IAiMemoryClient>().Object);
        try
        {
            await using (var seedDb = CreatePostgresDb(cs))
            {
                seedDb.PronunciationAnalyses.Add(row);
                await seedDb.SaveChangesAsync();
            }

            await host.Services.GetRequiredService<IBus>().Publish(new PronunciationRequested(row.Id));
            await workerEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));

            // Concurrent expiry/cancellation update on a separate PG connection MUST NOT block.
            using (var cancelTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(3)))
            await using (var cancelDb = CreatePostgresDb(cs))
            {
                var updated = await cancelDb.PronunciationAnalyses
                    .Where(a => a.Id == row.Id && a.Status == "processing")
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(a => a.Status, "failed")
                        .SetProperty(a => a.Error, "Cancelled by user.")
                        .SetProperty(a => a.Version, Guid.NewGuid()), cancelTimeout.Token);
                Assert.Equal(1, updated);
            }

            releaseWorker.SetResult(BuildValidPronunciationReport(subs: 0));
            await Task.Delay(600);

            await using (var verifyDb = CreatePostgresDb(cs))
            {
                var persisted = await verifyDb.PronunciationAnalyses.AsNoTracking().SingleAsync(a => a.Id == row.Id);
                Assert.Equal("failed", persisted.Status);
                Assert.Equal("Cancelled by user.", persisted.Error);
                Assert.Null(await verifyDb.PronunciationDiagnosticSummaries.AsNoTracking().SingleOrDefaultAsync(s => s.AnalysisId == row.Id));
            }
            Assert.DoesNotContain(recorder.LearningActivities, e => e.SourceId == row.Id);
        }
        finally
        {
            releaseWorker.TrySetCanceled();
            await host.StopAsync();
        }
    }

    [DisposablePostgresFact]
    public async Task Postgres_PronunciationConsumer_NormalCompletion_PersistsSummaryAndDeliversEventViaBusOutbox()
    {
        var cs = RequireDisposablePostgresConnectionString();
        var recorder = new EventRecorder();
        var row = NewPronunciationRow();
        var msgId = Guid.NewGuid();

        var workerEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseWorker = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);

        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.Open(row.Id)).Returns(() => new MemoryStream([1, 2, 3]));
        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("test", 0, 1, 0.95f)]));
        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                workerEntered.TrySetResult();
                return await releaseWorker.Task;
            });

        using var host = await StartPostgresSpeakingHostAsync(
            cs, recorder, audioStore.Object, transcriber.Object, worker.Object,
            new Mock<ISpeakingGrader>().Object, new Mock<ISpeakingObjectStorage>().Object,
            new Mock<IAudioDownloader>().Object, new Mock<IAiMemoryClient>().Object);
        try
        {
            await using (var seedDb = CreatePostgresDb(cs))
            {
                seedDb.PronunciationAnalyses.Add(row);
                await seedDb.SaveChangesAsync();
            }

            await host.Services.GetRequiredService<IBus>()
                .Publish(new PronunciationRequested(row.Id), ctx => ctx.MessageId = msgId);
            await workerEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));

            await using (var observerDb = CreatePostgresDb(cs))
            {
                var status = await observerDb.PronunciationAnalyses.AsNoTracking()
                    .Where(a => a.Id == row.Id).Select(a => a.Status).SingleAsync();
                Assert.Equal("processing", status);
            }

            releaseWorker.SetResult(BuildValidPronunciationReport(subs: 1)); // WER = 0.25 -> score = 0.75

            // LearningActivityCompletedEvent MUST actually be delivered by BusOutboxDeliveryService!
            var delivered = await recorder.WaitForLearningActivityAsync(
                e => e.SourceId == row.Id, TimeSpan.FromSeconds(10));
            Assert.NotNull(delivered);
            Assert.Equal(row.UserId, delivered!.UserId);
            Assert.Equal("PRONUNCIATION", delivered.Skill);
            Assert.Equal("READ_ALOUD", delivered.ActivityType);
            Assert.Equal(0.75, delivered.Score);

            await using (var verifyDb = CreatePostgresDb(cs))
            {
                var persisted = await verifyDb.PronunciationAnalyses.AsNoTracking().SingleAsync(a => a.Id == row.Id);
                Assert.Equal("completed", persisted.Status);

                var summary = await verifyDb.PronunciationDiagnosticSummaries.AsNoTracking()
                    .SingleOrDefaultAsync(s => s.AnalysisId == row.Id);
                Assert.NotNull(summary);
                Assert.Equal(0.25, summary!.WeightedErrorRate);
            }

            // Confirm PronunciationConsumer did NOT create an InboxState row (endpoint Outbox opted out).
            await using var conn = new NpgsqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand("SELECT COUNT(*) FROM \"InboxState\" WHERE \"MessageId\" = @mid", conn);
            cmd.Parameters.AddWithValue("mid", msgId);
            Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
        }
        finally
        {
            releaseWorker.TrySetCanceled();
            await host.StopAsync();
        }
    }

    [DisposablePostgresFact]
    public async Task Postgres_SpeakingGradingJobConsumer_ProcessingVisible_DeleteUnblocked_AndNormalCompletionDeliversEvent()
    {
        var cs = RequireDisposablePostgresConnectionString();
        var recorder = new EventRecorder();
        var userId = Guid.NewGuid();
        var examId = Guid.NewGuid();
        var deletedJobId = Guid.NewGuid();
        var normalJobId = Guid.NewGuid();
        var deletedAudioKey = $"speaking/{userId:N}/20261207/del-job.wav";
        var normalAudioKey = $"speaking/{userId:N}/20261207/ok-job.wav";

        var deletedWorkerEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseDeletedWorker = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        var analyzeCalls = 0;

        var storage = new Mock<ISpeakingObjectStorage>();
        storage.Setup(s => s.OpenAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream([1, 2, 3, 4]));

        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredPronunciationAudio("orig", "norm"));
        audioStore.Setup(s => s.Open(It.IsAny<Guid>())).Returns(() => new MemoryStream([1, 2, 3, 4]));

        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("hello world", 0, 1.5, 0.95f)]));

        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                var call = Interlocked.Increment(ref analyzeCalls);
                if (call == 1)
                {
                    deletedWorkerEntered.TrySetResult();
                    return await releaseDeletedWorker.Task;
                }
                return BuildValidPronunciationReport(subs: 0);
            });

        var grader = new Mock<ISpeakingGrader>();
        grader.Setup(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildGradeResult(7.5));
        grader.Setup(g => g.MapToEvaluation(It.IsAny<SpeakingGradeResponse>(), It.IsAny<LlmSpeakingScoreCompact>()))
            .Returns(MapEvaluation);

        using var host = await StartPostgresSpeakingHostAsync(
            cs, recorder, audioStore.Object, transcriber.Object, worker.Object,
            grader.Object, storage.Object, new Mock<IAudioDownloader>().Object, new Mock<IAiMemoryClient>().Object);
        try
        {
            await using (var seedDb = CreatePostgresDb(cs))
            {
                seedDb.SpeakingExams.Add(new SpeakingExam { Id = examId, Title = "Cue Card", TaskText = "Describe a book." });
                seedDb.SpeakingGradingJobs.AddRange(
                    new SpeakingGradingJob
                    {
                        Id = deletedJobId, UserId = userId, ExamId = examId, Mode = "free_speech", Accent = "us",
                        AudioObjectKey = deletedAudioKey, Status = "queued", CreatedAt = Now, UpdatedAt = Now
                    },
                    new SpeakingGradingJob
                    {
                        Id = normalJobId, UserId = userId, ExamId = examId, Mode = "free_speech", Accent = "us",
                        AudioObjectKey = normalAudioKey, Status = "queued", CreatedAt = Now, UpdatedAt = Now
                    });
                await seedDb.SaveChangesAsync();
            }

            // Part A: Mid-inference "processing" visibility + non-blocking concurrent DELETE -> no submission/event.
            await host.Services.GetRequiredService<IBus>().Publish(new SpeakingGradingJobRequested(deletedJobId));
            await deletedWorkerEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));

            await using (var observerDb = CreatePostgresDb(cs))
            {
                var status = await observerDb.SpeakingGradingJobs.AsNoTracking()
                    .Where(j => j.Id == deletedJobId).Select(j => j.Status).SingleAsync();
                Assert.Equal("processing", status);
            }

            using (var deleteTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(3)))
            await using (var deleteDb = CreatePostgresDb(cs))
            {
                var removed = await deleteDb.SpeakingGradingJobs
                    .Where(j => j.Id == deletedJobId)
                    .ExecuteDeleteAsync(deleteTimeout.Token);
                Assert.Equal(1, removed);
            }

            releaseDeletedWorker.SetResult(BuildValidPronunciationReport(subs: 0));
            await Task.Delay(500);

            await using (var verifyDelDb = CreatePostgresDb(cs))
            {
                Assert.Null(await verifyDelDb.SpeakingGradingJobs.AsNoTracking().SingleOrDefaultAsync(j => j.Id == deletedJobId));
                Assert.Empty(await verifyDelDb.SpeakingSubmissions.AsNoTracking().Where(s => s.UserId == userId).ToListAsync());
                Assert.Empty(await verifyDelDb.PronunciationAnalyses.AsNoTracking().Where(a => a.UserId == userId).ToListAsync());
                Assert.Empty(await verifyDelDb.PronunciationDiagnosticSummaries.AsNoTracking().Where(s => s.UserId == userId).ToListAsync());
            }
            Assert.DoesNotContain(recorder.LearningActivities, e => e.UserId == userId);

            // Part B: Normal completion -> persists SpeakingSubmission + SpeakingEvaluation + delivers LearningActivityCompletedEvent.
            await host.Services.GetRequiredService<IBus>().Publish(new SpeakingGradingJobRequested(normalJobId));
            var delivered = await recorder.WaitForLearningActivityAsync(
                e => e.UserId == userId && e.ActivityType == "SPEAKING_EXAM_SUBMISSION",
                TimeSpan.FromSeconds(10));
            Assert.NotNull(delivered);
            Assert.Equal(7.5, delivered!.Score);
            Assert.NotEqual(Guid.Empty, delivered.SourceId);

            await using (var verifyOkDb = CreatePostgresDb(cs))
            {
                var job = await verifyOkDb.SpeakingGradingJobs.AsNoTracking().SingleAsync(j => j.Id == normalJobId);
                Assert.Equal("completed", job.Status);
                Assert.Equal(delivered.SourceId, job.SubmissionId);

                var sub = await verifyOkDb.SpeakingSubmissions.AsNoTracking()
                    .Include(s => s.SpeakingEvaluations)
                    .SingleAsync(s => s.Id == delivered.SourceId);
                Assert.Single(sub.SpeakingEvaluations);
                Assert.Equal(7.5, sub.SpeakingEvaluations.Single().OverallBand);
            }

            // Duplicate delivery of the already-completed job must not re-run inference.
            var callsBeforeDup = Volatile.Read(ref analyzeCalls);
            await host.Services.GetRequiredService<IBus>().Publish(new SpeakingGradingJobRequested(normalJobId));
            await Task.Delay(300);
            Assert.Equal(callsBeforeDup, Volatile.Read(ref analyzeCalls));
        }
        finally
        {
            releaseDeletedWorker.TrySetCanceled();
            await host.StopAsync();
        }
    }

    [DisposablePostgresFact]
    public async Task Postgres_SpeakingGradingConsumer_And_UserErasureConsumer_RetainInboxStateDeduplicationAndRetryOutsideOutbox()
    {
        var cs = RequireDisposablePostgresConnectionString();
        var recorder = new EventRecorder();

        var ownerId = Guid.NewGuid();
        var ownedKey = $"speaking/{ownerId:N}/20261207/placement.wav";
        var placementGradingCalls = 0;

        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredPronunciationAudio("orig", "norm"));
        audioStore.Setup(s => s.Open(It.IsAny<Guid>())).Returns(() => new MemoryStream([1, 2, 3, 4]));

        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("hello world", 0, 1.5, 0.95f)]));

        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildValidPronunciationReport(subs: 0));

        var grader = new Mock<ISpeakingGrader>();
        grader.Setup(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()))
            .Callback(() => Interlocked.Increment(ref placementGradingCalls))
            .ReturnsAsync(BuildGradeResult(6.5));

        var downloader = new Mock<IAudioDownloader>();
        downloader.Setup(d => d.GetAudioStreamAsync(ownedKey, It.IsAny<CancellationToken>(), It.IsAny<string>()))
            .ReturnsAsync(() =>
            {
                var ms = new MemoryStream([1, 2, 3, 4]);
                return (new FormFile(ms, 0, ms.Length, "file", "placement.wav"), ms);
            });

        var erasureUserId = Guid.NewGuid();
        var erasureAttempts = 0;
        var aiMemory = new Mock<IAiMemoryClient>();
        aiMemory.Setup(m => m.DeleteAllUserMemoryAsync(erasureUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        // Attempt 1 fails transiently to prove retry wraps EF Outbox (rolls back InboxState cleanly); attempt 2 succeeds!
        aiMemory.Setup(m => m.WipeAssistantL1L2MemoryAsync(erasureUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Interlocked.Increment(ref erasureAttempts) >= 2);

        using var host = await StartPostgresSpeakingHostAsync(
            cs, recorder, audioStore.Object, transcriber.Object, worker.Object,
            grader.Object, new Mock<ISpeakingObjectStorage>().Object, downloader.Object, aiMemory.Object);
        try
        {
            var bus = host.Services.GetRequiredService<IBus>();

            // 1. Placement Speaking: delivery + duplicate MessageId deduplicated by InboxState.
            var placementMsgId = Guid.NewGuid();
            var attemptId = Guid.NewGuid();
            var placementReq = new SpeakingGradingRequestMessage(
                attemptId, ownerId, Guid.NewGuid(), "SPEAKING",
                "Describe your hometown.", ownedKey, "wav", 15, 1024, ownedKey);

            await bus.Publish(placementReq, ctx => ctx.MessageId = placementMsgId);
            var gradeMsg = await recorder.WaitForSpeakingGradeAsync(
                g => g.AttemptId == attemptId, TimeSpan.FromSeconds(10));
            Assert.NotNull(gradeMsg);
            Assert.Equal(6.5, gradeMsg!.OverallBand);

            var placementActivity = await recorder.WaitForLearningActivityAsync(
                e => e.UserId == ownerId && e.ActivityType == "PLACEMENT_SPEAKING",
                TimeSpan.FromSeconds(10));
            Assert.NotNull(placementActivity);

            // Re-deliver with the EXACT SAME MessageId -> InboxState MUST deduplicate it.
            await bus.Publish(placementReq, ctx => ctx.MessageId = placementMsgId);
            await Task.Delay(500);
            Assert.Equal(1, Volatile.Read(ref placementGradingCalls));

            await using (var conn = new NpgsqlConnection(cs))
            {
                await conn.OpenAsync();
                await using var cmd = new NpgsqlCommand(
                    "SELECT \"ReceiveCount\", \"Consumed\" IS NOT NULL FROM \"InboxState\" WHERE \"MessageId\" = @mid", conn);
                cmd.Parameters.AddWithValue("mid", placementMsgId);
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync(), "SpeakingGradingConsumer must persist InboxState.");
                Assert.True(reader.GetInt32(0) >= 2, $"Expected ReceiveCount >= 2 after duplicate delivery, got {reader.GetInt32(0)}");
                Assert.True(reader.GetBoolean(1), "Expected InboxState.Consumed to be set.");
            }

            // 2. GDPR Erasure: retry succeeds on attempt 2, wipes DB rows, commits InboxState, and deduplicates duplicate MessageId.
            await using (var seedDb = CreatePostgresDb(cs))
            {
                seedDb.LearnerMemoryFacts.Add(new LearnerMemoryFact
                {
                    Id = Guid.NewGuid(),
                    UserId = erasureUserId,
                    Skill = "speaking",
                    Topic = "fluency",
                    FactType = "weakness",
                    CanonicalKey = $"speaking:fluency:{erasureUserId:N}",
                    Summary = "Pause frequency",
                    Status = "RECURRING",
                    CreatedAt = Now,
                    UpdatedAt = Now,
                    LastSeenAt = Now,
                });
                await seedDb.SaveChangesAsync();
            }

            var erasureMsgId = Guid.NewGuid();
            var erasureEvent = new UserErasureRequestedEvent(Guid.NewGuid(), erasureUserId, Now.UtcDateTime);
            await bus.Publish(erasureEvent, ctx => ctx.MessageId = erasureMsgId);

            // Wait for retry attempt 2 to succeed and delete the DB row.
            var deadline = DateTime.UtcNow.AddSeconds(15);
            var wiped = false;
            while (DateTime.UtcNow < deadline)
            {
                await using var checkDb = CreatePostgresDb(cs);
                if (!await checkDb.LearnerMemoryFacts.AsNoTracking().AnyAsync(f => f.UserId == erasureUserId))
                {
                    wiped = true;
                    break;
                }
                await Task.Delay(150);
            }
            Assert.True(wiped, "UserErasureRequestedConsumer retry should wipe user rows on attempt 2.");
            Assert.Equal(2, Volatile.Read(ref erasureAttempts));

            // Re-deliver with the EXACT SAME MessageId -> InboxState MUST deduplicate it.
            await bus.Publish(erasureEvent, ctx => ctx.MessageId = erasureMsgId);
            await Task.Delay(500);
            Assert.Equal(2, Volatile.Read(ref erasureAttempts));

            await using (var conn = new NpgsqlConnection(cs))
            {
                await conn.OpenAsync();
                await using var cmd = new NpgsqlCommand(
                    "SELECT \"ReceiveCount\", \"Consumed\" IS NOT NULL FROM \"InboxState\" WHERE \"MessageId\" = @mid", conn);
                cmd.Parameters.AddWithValue("mid", erasureMsgId);
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync(), "UserErasureRequestedConsumer must persist InboxState.");
                Assert.True(reader.GetInt32(0) >= 2, $"Expected ReceiveCount >= 2 after duplicate delivery, got {reader.GetInt32(0)}");
                Assert.True(reader.GetBoolean(1), "Expected InboxState.Consumed to be set.");
            }
        }
        finally
        {
            await host.StopAsync();
        }
    }

    private sealed class BeforeSaveActionInterceptor(Func<DbContext, CancellationToken, Task> onBeforeSave) : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context is not null)
                await onBeforeSave(eventData.Context, cancellationToken);
            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class BeforeNonQueryActionInterceptor(Func<DbCommand, CancellationToken, Task> onBeforeNonQuery) : DbCommandInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            await onBeforeNonQuery(command, cancellationToken);
            return await base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private static async Task<IHost> StartPostgresSpeakingHostWithOptionsAsync(
        string cs,
        EventRecorder recorder,
        IPronunciationAudioStore audioStore,
        IPronunciationTranscriber transcriber,
        IPronunciationWorkerClient worker,
        ISpeakingGrader grader,
        ISpeakingObjectStorage objectStorage,
        IAudioDownloader audioDownloader,
        IAiMemoryClient aiMemory,
        bool usePool = false,
        TimeSpan? queryDelay = null,
        params IInterceptor[] interceptors)
    {
        var builder = Host.CreateApplicationBuilder();
        void ConfigureDb(DbContextOptionsBuilder opts)
        {
            opts.UseNpgsql(cs, npgsqlOpts =>
                npgsqlOpts.ExecutionStrategy(deps => new NonRetryingExecutionStrategy(deps)));
            if (interceptors.Length > 0)
                opts.AddInterceptors(interceptors);
        }

        if (usePool)
            builder.Services.AddDbContextPool<SpeakingDbContext>(ConfigureDb);
        else
            builder.Services.AddDbContext<SpeakingDbContext>(ConfigureDb);

        builder.Services.AddSingleton<TimeProvider>(new FixedClock());
        builder.Services.AddSingleton(recorder);
        builder.Services.AddSingleton(audioStore);
        builder.Services.AddSingleton(transcriber);
        builder.Services.AddSingleton(worker);
        builder.Services.AddSingleton(grader);
        builder.Services.AddSingleton(objectStorage);
        builder.Services.AddSingleton(audioDownloader);
        builder.Services.AddSingleton(aiMemory);
        builder.Services.AddScoped<PronunciationService>();
        builder.Services.AddScoped<SpeakingAudioPipeline>();

        builder.Services.AddMassTransit(cfg =>
        {
            SpeakingMessagingConfiguration.ConfigureSpeakingBus(cfg, o =>
            {
                o.QueryDelay = queryDelay ?? TimeSpan.FromMilliseconds(150);
            });
            cfg.AddConsumer<CaptureLearningActivityConsumer>();
            cfg.AddConsumer<CaptureSpeakingGradeConsumer>();
            cfg.UsingInMemory((ctx, bus) => bus.ConfigureEndpoints(ctx));
        });
        builder.Services.Configure<MassTransitHostOptions>(o => o.WaitUntilStarted = true);

        var host = builder.Build();
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
            await db.Database.MigrateAsync();
        }
        await host.StartAsync();
        return host;
    }

    [DisposablePostgresFact]
    public async Task Postgres_PronunciationConsumer_LateDeleteRightBeforeFinalCommit_RollsBackSummaryAndOutboxAtomically()
    {
        var cs = RequireDisposablePostgresConnectionString();
        var recorder = new EventRecorder();
        var row = NewPronunciationRow();
        var deleteInjected = 0;

        // Intercept the final guarded ExecuteUpdateAsync (after ReloadAsync() succeeded) right before
        // it executes on PostgreSQL, simulating a 1ms late DELETE race.
        var interceptor = new BeforeNonQueryActionInterceptor(async (cmd, ct) =>
        {
            if (cmd.CommandText.Contains("UPDATE pronunciation_analyses", StringComparison.OrdinalIgnoreCase) &&
                cmd.CommandText.Contains("\"ResultJson\"", StringComparison.OrdinalIgnoreCase) &&
                Interlocked.Exchange(ref deleteInjected, 1) == 0)
            {
                await using var attackerDb = CreatePostgresDb(cs);
                await attackerDb.PronunciationAnalyses.Where(a => a.Id == row.Id).ExecuteDeleteAsync(ct);
            }
        });

        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.Open(row.Id)).Returns(() => new MemoryStream([1, 2, 3]));
        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("test", 0, 1, 0.95f)]));
        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildValidPronunciationReport(subs: 1));

        using var host = await StartPostgresSpeakingHostWithOptionsAsync(
            cs, recorder, audioStore.Object, transcriber.Object, worker.Object,
            new Mock<ISpeakingGrader>().Object, new Mock<ISpeakingObjectStorage>().Object,
            new Mock<IAudioDownloader>().Object, new Mock<IAiMemoryClient>().Object,
            interceptors: [interceptor]);
        try
        {
            await using (var seedDb = CreatePostgresDb(cs))
            {
                seedDb.PronunciationAnalyses.Add(row);
                await seedDb.SaveChangesAsync();
            }

            await host.Services.GetRequiredService<IBus>().Publish(new PronunciationRequested(row.Id));
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (Volatile.Read(ref deleteInjected) == 0 && DateTime.UtcNow < deadline)
                await Task.Delay(50);
            Assert.Equal(1, Volatile.Read(ref deleteInjected));
            await Task.Delay(800);

            await using var verifyDb = CreatePostgresDb(cs);
            Assert.Null(await verifyDb.PronunciationAnalyses.AsNoTracking().SingleOrDefaultAsync(a => a.Id == row.Id));
            Assert.Null(await verifyDb.PronunciationDiagnosticSummaries.AsNoTracking().SingleOrDefaultAsync(s => s.AnalysisId == row.Id));
            Assert.DoesNotContain(recorder.LearningActivities, e => e.SourceId == row.Id);
        }
        finally
        {
            await host.StopAsync();
        }
    }

    [DisposablePostgresFact]
    public async Task Postgres_PronunciationConsumer_LateCancelWithoutVersionBump_DoesNotOverwriteOrPublish()
    {
        var cs = RequireDisposablePostgresConnectionString();
        var recorder = new EventRecorder();
        var row = NewPronunciationRow();
        var cancelInjected = 0;

        // Even if a concurrent cancel sets Status = 'cancelled' WITHOUT bumping Version right after
        // ReloadAsync() and right before final commit, the atomic Status == 'processing' guard MUST hold.
        var interceptor = new BeforeNonQueryActionInterceptor(async (cmd, ct) =>
        {
            if (cmd.CommandText.Contains("UPDATE pronunciation_analyses", StringComparison.OrdinalIgnoreCase) &&
                cmd.CommandText.Contains("\"ResultJson\"", StringComparison.OrdinalIgnoreCase) &&
                Interlocked.Exchange(ref cancelInjected, 1) == 0)
            {
                await using var attackerDb = CreatePostgresDb(cs);
                await attackerDb.PronunciationAnalyses
                    .Where(a => a.Id == row.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, "cancelled"), ct);
            }
        });

        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.Open(row.Id)).Returns(() => new MemoryStream([1, 2, 3]));
        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("test", 0, 1, 0.95f)]));
        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildValidPronunciationReport(subs: 1));

        using var host = await StartPostgresSpeakingHostWithOptionsAsync(
            cs, recorder, audioStore.Object, transcriber.Object, worker.Object,
            new Mock<ISpeakingGrader>().Object, new Mock<ISpeakingObjectStorage>().Object,
            new Mock<IAudioDownloader>().Object, new Mock<IAiMemoryClient>().Object,
            interceptors: [interceptor]);
        try
        {
            await using (var seedDb = CreatePostgresDb(cs))
            {
                seedDb.PronunciationAnalyses.Add(row);
                await seedDb.SaveChangesAsync();
            }

            await host.Services.GetRequiredService<IBus>().Publish(new PronunciationRequested(row.Id));
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (Volatile.Read(ref cancelInjected) == 0 && DateTime.UtcNow < deadline)
                await Task.Delay(50);
            Assert.Equal(1, Volatile.Read(ref cancelInjected));
            await Task.Delay(800);

            await using var verifyDb = CreatePostgresDb(cs);
            var persisted = await verifyDb.PronunciationAnalyses.AsNoTracking().SingleAsync(a => a.Id == row.Id);
            Assert.Equal("cancelled", persisted.Status);
            Assert.Null(await verifyDb.PronunciationDiagnosticSummaries.AsNoTracking().SingleOrDefaultAsync(s => s.AnalysisId == row.Id));
            Assert.DoesNotContain(recorder.LearningActivities, e => e.SourceId == row.Id);
        }
        finally
        {
            await host.StopAsync();
        }
    }

    [DisposablePostgresFact]
    public async Task Postgres_SpeakingGradingJobConsumer_LateCancelRightBeforeFinalCommit_DoesNotOverwriteOrPublish()
    {
        var cs = RequireDisposablePostgresConnectionString();
        var recorder = new EventRecorder();
        var userId = Guid.NewGuid();
        var examId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var audioKey = $"speaking/{userId:N}/20261207/late-cancel.wav";
        var cancelInjected = 0;

        var interceptor = new BeforeNonQueryActionInterceptor(async (cmd, ct) =>
        {
            if (cmd.CommandText.Contains("UPDATE speaking_grading_jobs", StringComparison.OrdinalIgnoreCase) &&
                cmd.CommandText.Contains("\"ResultJson\"", StringComparison.OrdinalIgnoreCase) &&
                Interlocked.Exchange(ref cancelInjected, 1) == 0)
            {
                await using var attackerDb = CreatePostgresDb(cs);
                await attackerDb.SpeakingGradingJobs
                    .Where(j => j.Id == jobId)
                    .ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, "cancelled"), ct);
            }
        });

        var storage = new Mock<ISpeakingObjectStorage>();
        storage.Setup(s => s.OpenAsync(audioKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream([1, 2, 3, 4]));
        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredPronunciationAudio("orig", "norm"));
        audioStore.Setup(s => s.Open(It.IsAny<Guid>())).Returns(() => new MemoryStream([1, 2, 3, 4]));
        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("hello world", 0, 1.5, 0.95f)]));
        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildValidPronunciationReport(subs: 0));
        var grader = new Mock<ISpeakingGrader>();
        grader.Setup(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildGradeResult(7.0));
        grader.Setup(g => g.MapToEvaluation(It.IsAny<SpeakingGradeResponse>(), It.IsAny<LlmSpeakingScoreCompact>()))
            .Returns(MapEvaluation);

        using var host = await StartPostgresSpeakingHostWithOptionsAsync(
            cs, recorder, audioStore.Object, transcriber.Object, worker.Object,
            grader.Object, storage.Object, new Mock<IAudioDownloader>().Object, new Mock<IAiMemoryClient>().Object,
            interceptors: [interceptor]);
        try
        {
            await using (var seedDb = CreatePostgresDb(cs))
            {
                seedDb.SpeakingExams.Add(new SpeakingExam { Id = examId, Title = "Part 2", TaskText = "Describe a place." });
                seedDb.SpeakingGradingJobs.Add(new SpeakingGradingJob
                {
                    Id = jobId, UserId = userId, ExamId = examId, Mode = "free_speech", Accent = "us",
                    AudioObjectKey = audioKey, Status = "queued", CreatedAt = Now, UpdatedAt = Now
                });
                await seedDb.SaveChangesAsync();
            }

            await host.Services.GetRequiredService<IBus>().Publish(new SpeakingGradingJobRequested(jobId));
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (Volatile.Read(ref cancelInjected) == 0 && DateTime.UtcNow < deadline)
                await Task.Delay(50);
            Assert.Equal(1, Volatile.Read(ref cancelInjected));
            await Task.Delay(800);

            await using var verifyDb = CreatePostgresDb(cs);
            var persisted = await verifyDb.SpeakingGradingJobs.AsNoTracking().SingleAsync(j => j.Id == jobId);
            Assert.Equal("cancelled", persisted.Status);
            Assert.Empty(await verifyDb.SpeakingSubmissions.AsNoTracking().Where(s => s.UserId == userId).ToListAsync());
            Assert.DoesNotContain(recorder.LearningActivities, e => e.UserId == userId);
        }
        finally
        {
            await host.StopAsync();
        }
    }

    [DisposablePostgresFact]
    public async Task Postgres_PronunciationConsumer_TransientFinalCommitFailure_DoesNotDropEventOrLeaveStuckProcessing()
    {
        var cs = RequireDisposablePostgresConnectionString();
        var recorder = new EventRecorder();
        var row = NewPronunciationRow();
        var transientInjected = 0;

        var interceptor = new BeforeSaveActionInterceptor((ctx, _) =>
        {
            if (ctx.ChangeTracker.Entries<PronunciationDiagnosticSummary>().Any(e => e.State == EntityState.Added && e.Entity.AnalysisId == row.Id)
                && Interlocked.Exchange(ref transientInjected, 1) == 0)
            {
                throw new PostgresException("Simulated serialization failure", "ERROR", "ERROR", "40001");
            }
            return Task.CompletedTask;
        });

        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.Open(row.Id)).Returns(() => new MemoryStream([1, 2, 3]));
        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("test", 0, 1, 0.95f)]));
        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildValidPronunciationReport(subs: 1));

        using var host = await StartPostgresSpeakingHostWithOptionsAsync(
            cs, recorder, audioStore.Object, transcriber.Object, worker.Object,
            new Mock<ISpeakingGrader>().Object, new Mock<ISpeakingObjectStorage>().Object,
            new Mock<IAudioDownloader>().Object, new Mock<IAiMemoryClient>().Object,
            interceptors: [interceptor]);
        try
        {
            await using (var seedDb = CreatePostgresDb(cs))
            {
                seedDb.PronunciationAnalyses.Add(row);
                await seedDb.SaveChangesAsync();
            }

            await host.Services.GetRequiredService<IBus>().Publish(new PronunciationRequested(row.Id));
            var delivered = await recorder.WaitForLearningActivityAsync(
                e => e.SourceId == row.Id, TimeSpan.FromSeconds(8));
            Assert.Equal(1, Volatile.Read(ref transientInjected));
            Assert.NotNull(delivered);

            await using var verifyDb = CreatePostgresDb(cs);
            var persisted = await verifyDb.PronunciationAnalyses.AsNoTracking().SingleAsync(a => a.Id == row.Id);
            Assert.Equal("completed", persisted.Status);
            Assert.NotNull(await verifyDb.PronunciationDiagnosticSummaries.AsNoTracking().SingleOrDefaultAsync(s => s.AnalysisId == row.Id));
        }
        finally
        {
            await host.StopAsync();
        }
    }

    [DisposablePostgresFact]
    public async Task Postgres_SpeakingGradingJobConsumer_TransientFinalCommitFailure_DoesNotDropEventOrFailJob()
    {
        var cs = RequireDisposablePostgresConnectionString();
        var recorder = new EventRecorder();
        var userId = Guid.NewGuid();
        var examId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var audioKey = $"speaking/{userId:N}/20261207/transient-commit.wav";
        var transientInjected = 0;

        var interceptor = new BeforeSaveActionInterceptor((ctx, _) =>
        {
            if (ctx.ChangeTracker.Entries<SpeakingSubmission>().Any(e => e.State == EntityState.Added && e.Entity.UserId == userId)
                && Interlocked.Exchange(ref transientInjected, 1) == 0)
            {
                throw new PostgresException("Simulated serialization failure", "ERROR", "ERROR", "40001");
            }
            return Task.CompletedTask;
        });

        var storage = new Mock<ISpeakingObjectStorage>();
        storage.Setup(s => s.OpenAsync(audioKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream([1, 2, 3, 4]));
        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredPronunciationAudio("orig", "norm"));
        audioStore.Setup(s => s.Open(It.IsAny<Guid>())).Returns(() => new MemoryStream([1, 2, 3, 4]));
        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("hello world", 0, 1.5, 0.95f)]));
        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildValidPronunciationReport(subs: 0));
        var grader = new Mock<ISpeakingGrader>();
        grader.Setup(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildGradeResult(8.0));
        grader.Setup(g => g.MapToEvaluation(It.IsAny<SpeakingGradeResponse>(), It.IsAny<LlmSpeakingScoreCompact>()))
            .Returns(MapEvaluation);

        using var host = await StartPostgresSpeakingHostWithOptionsAsync(
            cs, recorder, audioStore.Object, transcriber.Object, worker.Object,
            grader.Object, storage.Object, new Mock<IAudioDownloader>().Object, new Mock<IAiMemoryClient>().Object,
            interceptors: [interceptor]);
        try
        {
            await using (var seedDb = CreatePostgresDb(cs))
            {
                seedDb.SpeakingExams.Add(new SpeakingExam { Id = examId, Title = "Part 3", TaskText = "Discuss technology." });
                seedDb.SpeakingGradingJobs.Add(new SpeakingGradingJob
                {
                    Id = jobId, UserId = userId, ExamId = examId, Mode = "free_speech", Accent = "us",
                    AudioObjectKey = audioKey, Status = "queued", CreatedAt = Now, UpdatedAt = Now
                });
                await seedDb.SaveChangesAsync();
            }

            await host.Services.GetRequiredService<IBus>().Publish(new SpeakingGradingJobRequested(jobId));
            var delivered = await recorder.WaitForLearningActivityAsync(
                e => e.UserId == userId && e.ActivityType == "SPEAKING_EXAM_SUBMISSION",
                TimeSpan.FromSeconds(8));
            Assert.Equal(1, Volatile.Read(ref transientInjected));
            Assert.NotNull(delivered);
            Assert.Equal(8.0, delivered!.Score);

            await using var verifyDb = CreatePostgresDb(cs);
            var persisted = await verifyDb.SpeakingGradingJobs.AsNoTracking().SingleAsync(j => j.Id == jobId);
            Assert.Equal("completed", persisted.Status);
            Assert.Equal(delivered.SourceId, persisted.SubmissionId);
            var sub = await verifyDb.SpeakingSubmissions.AsNoTracking()
                .Include(s => s.SpeakingEvaluations)
                .SingleAsync(s => s.Id == delivered.SourceId);
            Assert.Single(sub.SpeakingEvaluations);
        }
        finally
        {
            await host.StopAsync();
        }
    }

    [DisposablePostgresFact]
    public async Task Postgres_PooledDbContext_SubmitToCompletionLoop_TriggersImmediateBusOutboxNotification()
    {
        var cs = RequireDisposablePostgresConnectionString();
        var recorder = new EventRecorder();
        var userId = Guid.NewGuid();
        var requestId = Guid.NewGuid();

        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredPronunciationAudio(new string('b', 64), new string('a', 64)));
        audioStore.Setup(s => s.Open(It.IsAny<Guid>())).Returns(() => new MemoryStream([1, 2, 3]));
        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("test", 0, 1, 0.95f)]));
        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildValidPronunciationReport(subs: 1));

        // Use AddDbContextPool (matching Aspire's AddNpgsqlDbContext in Program.cs) and a 30s QueryDelay
        // so delivery within 5s ONLY succeeds if EntityFrameworkScopedBusContext.Dispose() notifies immediately!
        using var host = await StartPostgresSpeakingHostWithOptionsAsync(
            cs, recorder, audioStore.Object, transcriber.Object, worker.Object,
            new Mock<ISpeakingGrader>().Object, new Mock<ISpeakingObjectStorage>().Object,
            new Mock<IAudioDownloader>().Object, new Mock<IAiMemoryClient>().Object,
            usePool: true,
            queryDelay: TimeSpan.FromSeconds(30));
        try
        {
            await using (var submitScope = host.Services.CreateAsyncScope())
            {
                var svc = submitScope.ServiceProvider.GetRequiredService<PronunciationService>();
                var audio = new FormFile(new MemoryStream([1, 2, 3]), 0, 3, "audio", "clip.webm");
                var res = await svc.SubmitAsync(userId, requestId, audio, "read_aloud", "Hello world.", "us", CancellationToken.None);
                Assert.Equal(202, Assert.IsAssignableFrom<IStatusCodeHttpResult>(res).StatusCode);
            }

            var delivered = await recorder.WaitForLearningActivityAsync(
                e => e.UserId == userId, TimeSpan.FromSeconds(5));
            Assert.NotNull(delivered);
        }
        finally
        {
            await host.StopAsync();
        }
    }

    [DisposablePostgresFact]
    public async Task Postgres_SpeakingGradingConsumer_UnauthorizedAccess_IsNotRetried_AndRollsBackInboxState()
    {
        var cs = RequireDisposablePostgresConnectionString();
        var recorder = new EventRecorder();
        var requesterId = Guid.NewGuid();
        var victimId = Guid.NewGuid();
        var maliciousKey = $"speaking/{victimId:N}/20261207/victim.wav";
        var msgId = Guid.NewGuid();

        var downloader = new Mock<IAudioDownloader>(MockBehavior.Strict);
        using var host = await StartPostgresSpeakingHostWithOptionsAsync(
            cs, recorder,
            new Mock<IPronunciationAudioStore>().Object,
            new Mock<IPronunciationTranscriber>().Object,
            new Mock<IPronunciationWorkerClient>().Object,
            new Mock<ISpeakingGrader>().Object,
            new Mock<ISpeakingObjectStorage>().Object,
            downloader.Object,
            new Mock<IAiMemoryClient>().Object);
        try
        {
            var req = new SpeakingGradingRequestMessage(
                Guid.NewGuid(), requesterId, Guid.NewGuid(), "SPEAKING",
                "Describe a hobby.", maliciousKey, "wav", 10, 1024, maliciousKey);
            await host.Services.GetRequiredService<IBus>().Publish(req, ctx => ctx.MessageId = msgId);
            await Task.Delay(700);

            // MassTransit Outbox Phase 1 inserts InboxState (ReceiveCount=0, Consumed=NULL);
            // Phase 2 rolls back on UnauthorizedAccessException and r.Ignore<UnauthorizedAccessException>()
            // prevents exponential retry, leaving ReceiveCount == 0 and Consumed IS NULL.
            await using var conn = new NpgsqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "SELECT \"ReceiveCount\", \"Consumed\" IS NULL FROM \"InboxState\" WHERE \"MessageId\" = @mid", conn);
            cmd.Parameters.AddWithValue("mid", msgId);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync(), "Expected MassTransit Outbox Phase 1 InboxState record.");
            Assert.Equal(0, reader.GetInt32(0));
            Assert.True(reader.GetBoolean(1), "UnauthorizedAccessException must roll back Phase 2 so Consumed remains NULL.");
            Assert.DoesNotContain(recorder.SpeakingGrades, g => g.UserId == requesterId);
            Assert.DoesNotContain(recorder.LearningActivities, e => e.UserId == requesterId);
        }
        finally
        {
            await host.StopAsync();
        }
    }

    [DisposablePostgresFact]
    public async Task Postgres_PronunciationSubmit_AtomicallyStagesRowAndOutbox_AndRecoversExpiredLease()
    {
        var cs = RequireDisposablePostgresConnectionString();
        var recorder = new EventRecorder();
        var userId = Guid.NewGuid();
        var requestId = Guid.NewGuid();

        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredPronunciationAudio(new string('b', 64), new string('a', 64)));
        audioStore.Setup(s => s.Open(It.IsAny<Guid>())).Returns(() => new MemoryStream([1, 2, 3]));
        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("test", 0, 1, 0.95f)]));
        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildValidPronunciationReport(subs: 1));

        // Disable delivery service so we can assert both PronunciationAnalysis AND OutboxMessage
        // were staged atomically inside the exact same PostgreSQL commit!
        using var host = await StartPostgresSpeakingHostWithOptionsAsync(
            cs, recorder, audioStore.Object, transcriber.Object, worker.Object,
            new Mock<ISpeakingGrader>().Object, new Mock<ISpeakingObjectStorage>().Object,
            new Mock<IAudioDownloader>().Object, new Mock<IAiMemoryClient>().Object,
            queryDelay: TimeSpan.FromMinutes(10));
        try
        {
            Guid analysisId;
            await using (var submitScope = host.Services.CreateAsyncScope())
            {
                var svc = submitScope.ServiceProvider.GetRequiredService<PronunciationService>();
                var audio = new FormFile(new MemoryStream([1, 2, 3]), 0, 3, "audio", "clip.webm");
                var res = await svc.SubmitAsync(userId, requestId, audio, "read_aloud", "Hello world.", "us", CancellationToken.None);
                Assert.Equal(202, Assert.IsAssignableFrom<IStatusCodeHttpResult>(res).StatusCode);

                var db = submitScope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
                var row = await db.PronunciationAnalyses.AsNoTracking().SingleAsync(a => a.UserId == userId && a.RequestId == requestId);
                analysisId = row.Id;
            }

            // Verify atomic Outbox dispatch completed end-to-end on real PostgreSQL 16 (C01)
            var delivered = await recorder.WaitForLearningActivityAsync(
                e => e.UserId == userId && e.SourceId == analysisId, TimeSpan.FromSeconds(5));
            Assert.NotNull(delivered);

            // Simulate a separate crashed worker row left in status="processing" with expired lease,
            // and verify RecoverStaleProcessingAsync atomically requeues it + stages Outbox message (C02).
            var crashedId = Guid.NewGuid();
            await using (var recScope = host.Services.CreateAsyncScope())
            {
                var db = recScope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
                var bus = recScope.ServiceProvider.GetRequiredService<IPublishEndpoint>();
                db.PronunciationAnalyses.Add(new PronunciationAnalysis
                {
                    Id = crashedId,
                    UserId = userId,
                    RequestId = Guid.NewGuid(),
                    Mode = "read_aloud",
                    Accent = "us",
                    Reference = "Recovery test.",
                    Status = "processing",
                    AudioSha256 = new string('c', 64),
                    OriginalSha256 = new string('d', 64),
                    CreatedAt = Now.AddMinutes(-4),
                    Deadline = Now.AddMinutes(10),
                    ExpiresAt = Now.AddHours(24),
                    LeaseExpiresAt = Now.AddMinutes(-1),
                    RecoveryCount = 0,
                });
                await db.SaveChangesAsync();

                var recovered = await PronunciationConsumer.RecoverStaleProcessingAsync(db, bus, Now, CancellationToken.None);
                Assert.Equal(1, recovered);

                var after = await db.PronunciationAnalyses.AsNoTracking().SingleAsync(a => a.Id == crashedId);
                Assert.True(after.RecoveryCount >= 1);
                Assert.True(after.Status is "queued" or "processing" or "completed");
            }
        }
        finally
        {
            await host.StopAsync();
        }
    }

    [DisposablePostgresFact]
    public async Task Postgres_PronunciationMigration_BackfillsLegacyProcessingRow_AndHeartbeatProtectsLongRunningWorker()
    {
        var baseCs = RequireDisposablePostgresConnectionString();
        var dbName = "speaking_mig_" + Guid.NewGuid().ToString("N")[..12];
        await using (var adminConn = new NpgsqlConnection(baseCs))
        {
            await adminConn.OpenAsync();
            await using var createCmd = new NpgsqlCommand($"CREATE DATABASE \"{dbName}\";", adminConn);
            await createCmd.ExecuteNonQueryAsync();
        }
        var cs = new NpgsqlConnectionStringBuilder(baseCs) { Database = dbName }.ConnectionString;
        try
        {
        var userId = Guid.NewGuid();
        var legacyRowId = Guid.NewGuid();

        // Part A: Apply migrations up to the migration BEFORE AddPronunciationRecoveryLease,
        // insert a pre-migration "processing" row (before LeaseExpiresAt existed), then apply latest migration.
        await using (var preDb = CreatePostgresDb(cs))
        {
            var migrator = Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions
                .GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>(preDb.Database);
            var migrations = preDb.Database.GetMigrations().ToList();
            var idx = migrations.IndexOf("20261224150000_AddPronunciationRecoveryLease");
            Assert.True(idx > 0, "Expected prior migration before AddPronunciationRecoveryLease");
            var previousMigration = migrations[idx - 1];
            await migrator.MigrateAsync(previousMigration);

            await using var conn = new NpgsqlConnection(cs);
            await conn.OpenAsync();
            await using var insertCmd = new NpgsqlCommand(
                """
                INSERT INTO pronunciation_analyses
                    ("Id","UserId","RequestId","Mode","Accent","Reference","AudioSha256","OriginalSha256","Status","Version","CreatedAt","Deadline","ExpiresAt")
                VALUES
                    (@id,@uid,@req,'read_aloud','us','Legacy processing row',@sha,@osha,'processing',@ver,@created,@deadline,@expires);
                """, conn);
            var created = DateTimeOffset.UtcNow.AddMinutes(-5);
            insertCmd.Parameters.AddWithValue("id", legacyRowId);
            insertCmd.Parameters.AddWithValue("uid", userId);
            insertCmd.Parameters.AddWithValue("req", Guid.NewGuid());
            insertCmd.Parameters.AddWithValue("sha", new string('e', 64));
            insertCmd.Parameters.AddWithValue("osha", new string('f', 64));
            insertCmd.Parameters.AddWithValue("ver", Guid.NewGuid());
            insertCmd.Parameters.AddWithValue("created", created);
            insertCmd.Parameters.AddWithValue("deadline", created.AddMinutes(10));
            insertCmd.Parameters.AddWithValue("expires", created.AddHours(24));
            await insertCmd.ExecuteNonQueryAsync();
        }

        // Apply AddPronunciationRecoveryLease -> SQL backfill MUST populate LeaseExpiresAt for legacy processing row!
        await using (var postDb = CreatePostgresDb(cs))
        {
            await postDb.Database.MigrateAsync();
            var legacy = await postDb.PronunciationAnalyses.AsNoTracking().SingleAsync(a => a.Id == legacyRowId);
            Assert.Equal("processing", legacy.Status);
            Assert.NotNull(legacy.LeaseExpiresAt);
            Assert.True(legacy.LeaseExpiresAt <= DateTimeOffset.UtcNow);

            var busMock = new Mock<IPublishEndpoint>();
            var recovered = await PronunciationConsumer.RecoverStaleProcessingAsync(
                postDb, busMock.Object, DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.Equal(1, recovered);
            var afterRecovery = await postDb.PronunciationAnalyses.AsNoTracking().SingleAsync(a => a.Id == legacyRowId);
            Assert.Equal("queued", afterRecovery.Status);
            Assert.Equal(1, afterRecovery.RecoveryCount);
        }

        // Part B: Real PostgreSQL 16 lease heartbeat protects a healthy long-running analysis (> 2.5x base lease).
        var longId = Guid.NewGuid();
        var services = new ServiceCollection();
        services.AddDbContext<SpeakingDbContext>(o => o.UseNpgsql(cs));
        await using var sp = services.BuildServiceProvider();

        var startUtc = DateTimeOffset.UtcNow;
        await using (var seedScope = sp.CreateAsyncScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
            db.PronunciationAnalyses.Add(new PronunciationAnalysis
            {
                Id = longId,
                UserId = userId,
                RequestId = Guid.NewGuid(),
                Mode = "read_aloud",
                Accent = "us",
                Reference = "Heartbeat long run.",
                AudioSha256 = new string('1', 64),
                OriginalSha256 = new string('2', 64),
                Status = "queued",
                CreatedAt = startUtc,
                Deadline = startUtc.AddMinutes(10),
                ExpiresAt = startUtc.AddHours(24),
            });
            await db.SaveChangesAsync();
        }

        var initialLeaseTcs = new TaskCompletionSource<DateTimeOffset>(TaskCreationOptions.RunContinuationsAsynchronously);
        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.Open(It.IsAny<Guid>())).Returns(() => new MemoryStream([1, 2, 3]));
        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('1', 64), [new("hello", 0, 1, 0.95f)]));
        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns<Stream, string, string, string, PronunciationTranscript, string, CancellationToken>(async (_, _, _, _, _, _, ct) =>
            {
                await using var checkScope = sp.CreateAsyncScope();
                var cur = await checkScope.ServiceProvider.GetRequiredService<SpeakingDbContext>()
                    .PronunciationAnalyses.AsNoTracking().SingleAsync(a => a.Id == longId, ct);
                initialLeaseTcs.TrySetResult(cur.LeaseExpiresAt!.Value);
                await Task.Delay(550, ct); // > 2.5x 200ms lease!
                return BuildValidPronunciationReport(subs: 0);
            });

        var bus = new Mock<IPublishEndpoint>();
        await using var execScope = sp.CreateAsyncScope();
        var consumer = new PronunciationConsumer(
            execScope.ServiceProvider.GetRequiredService<SpeakingDbContext>(),
            audioStore.Object,
            transcriber.Object,
            worker.Object,
            TimeProvider.System,
            bus.Object,
            NullLogger<PronunciationConsumer>.Instance,
            sp.GetRequiredService<IServiceScopeFactory>(),
            new PronunciationLeaseOptions(TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(55)));

        var msgCtx = new Mock<ConsumeContext<PronunciationRequested>>();
        msgCtx.SetupGet(c => c.Message).Returns(new PronunciationRequested(longId));
        msgCtx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        var runTask = consumer.Consume(msgCtx.Object);
        var initialLease = await initialLeaseTcs.Task;

        // Wait past initial 200ms lease while worker is still running -> PostgreSQL LeaseExpiresAt must advance!
        await Task.Delay(320);
        await using (var midScope = sp.CreateAsyncScope())
        {
            var midDb = midScope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
            var mid = await midDb.PronunciationAnalyses.AsNoTracking().SingleAsync(a => a.Id == longId);
            Assert.Equal("processing", mid.Status);
            Assert.True(mid.LeaseExpiresAt > initialLease, $"Expected renewed PG lease > {initialLease:O}, got {mid.LeaseExpiresAt:O}");
            var stolen = await PronunciationConsumer.RecoverStaleProcessingAsync(midDb, bus.Object, DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.Equal(0, stolen);
        }

        await runTask;
        await using (var endScope = sp.CreateAsyncScope())
        {
            var endDb = endScope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
            var done = await endDb.PronunciationAnalyses.AsNoTracking().SingleAsync(a => a.Id == longId);
            Assert.Equal("completed", done.Status);
            Assert.Equal(0, done.RecoveryCount);
            Assert.Single(await endDb.PronunciationDiagnosticSummaries.AsNoTracking().Where(s => s.AnalysisId == longId).ToListAsync());
        }
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var adminConn = new NpgsqlConnection(baseCs);
            await adminConn.OpenAsync();
            await using var killCmd = new NpgsqlCommand(
                "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = @db AND pid <> pg_backend_pid();", adminConn);
            killCmd.Parameters.AddWithValue("db", dbName);
            await killCmd.ExecuteNonQueryAsync();
            await using var dropCmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{dbName}\";", adminConn);
            await dropCmd.ExecuteNonQueryAsync();
        }
    }
}
