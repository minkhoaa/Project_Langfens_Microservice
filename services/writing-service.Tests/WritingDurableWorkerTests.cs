using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Writing;
using writing_service.Contracts;
using writing_service.Domains.Entities;
using writing_service.Features.Helper;
using writing_service.Features.RabbitMq;
using writing_service.Features.Service.User;
using writing_service.Infrastructure.Persistence;
using Xunit;

namespace WritingService.Tests;

public sealed class WritingDurableWorkerTests
{
    private sealed class MutableClock(DateTimeOffset initial) : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = initial;
        public override DateTimeOffset GetUtcNow() => Current;
    }

    private sealed class StubUserContext(Guid userId, bool isAdmin = false) : IUserContext
    {
        public Guid UserId { get; } = userId;
        public ClaimsPrincipal User { get; } = new(new ClaimsIdentity(
            isAdmin
                ? [new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, "ADMIN")]
                : [new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, "USER")],
            "test"));
    }

    private static WritingGradeResult BuildFakeGradeResult(double band = 7.0) => new()
    {
        Response = new WritingGradeResponseDto
        {
            OverallBand = band,
            TaskResponse = new CriterionDto { Band = band, Comment = "Good" },
            CoherenceAndCohesion = new CriterionDto { Band = band, Comment = "Coherent" },
            LexicalResource = new CriterionDto { Band = band, Comment = "Varied" },
            GrammaticalRangeAndAccuracy = new CriterionDto { Band = band, Comment = "Accurate" },
            Suggestions = ["Expand conclusion."],
            ImprovedParagraph = "Improved paragraph.",
        },
        Compact = new LlmWritingScoreCompact
        {
            OverallBand = band,
            TaskResponse = new CriterionArray { Band = band, Comment = "Good" },
            CoherenceAndCohesion = new CriterionArray { Band = band, Comment = "Coherent" },
            LexicalResource = new CriterionArray { Band = band, Comment = "Varied" },
            GrammaticalRangeAndAccuracy = new CriterionArray { Band = band, Comment = "Accurate" },
            Suggestions = ["Expand conclusion."],
            ImprovedParagraph = "Improved paragraph.",
        },
    };

    private static ServiceProvider BuildProvider(
        string dbName,
        IWritingGrader grader,
        WritingGradingJobQueue? queue = null,
        Guid? userId = null)
    {
        var services = new ServiceCollection();
        services.AddDbContext<WritingDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddSingleton(grader);
        services.AddSingleton(queue ?? new WritingGradingJobQueue());
        services.AddSingleton(new Mock<IPublishEndpoint>().Object);
        services.AddSingleton<IUserContext>(new StubUserContext(userId ?? Guid.NewGuid()));
        services.AddScoped<IWritingService, writing_service.Features.Service.User.WritingService>();
        services.AddLogging();
        return services.BuildServiceProvider();
    }

    private static async Task<WritingExam> SeedExamAsync(IServiceProvider sp)
    {
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WritingDbContext>();
        var exam = new WritingExam
        {
            Id = Guid.NewGuid(),
            Title = "IELTS Task 2 Test",
            Slug = "ielts-task-2-" + Guid.NewGuid().ToString("N")[..8],
            TaskText = "Discuss the advantages and disadvantages of remote work.",
            ExamType = WritingCategory.WRITING_TASK2,
            ImageUrl = "",
            CreatedAt = DateTime.UtcNow,
            CreatedBy = Guid.NewGuid(),
        };
        db.WritingExams.Add(exam);
        await db.SaveChangesAsync();
        return exam;
    }

    [Fact]
    public void WritingModelSnapshotHasNoPendingModelChanges()
    {
        using var db = new WritingDbContext(new DbContextOptionsBuilder<WritingDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=model_only;Username=unused;Password=unused")
            .Options);

        Assert.Contains("20261224151000_AddWritingJobDurabilityLease", db.Database.GetMigrations());
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task EnqueueAsyncGrade_IsIdempotent_ByUserIdAndRequestId()
    {
        var userId = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var dbName = $"writing_idem_{Guid.NewGuid():N}";
        var grader = new Mock<IWritingGrader>();
        await using var sp = BuildProvider(dbName, grader.Object, userId: userId);
        var exam = await SeedExamAsync(sp);

        using var scope = sp.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<IWritingService>();
        var req = new WritingSubmissionRequest(exam.Id, "Remote work offers flexibility and lowers commute costs.", 120, "TASK_2", null, requestId);

        var r1 = await svc.EnqueueAsyncGrade(req, CancellationToken.None);
        var r2 = await svc.EnqueueAsyncGrade(req, CancellationToken.None);

        Assert.Equal(202, Assert.IsAssignableFrom<IStatusCodeHttpResult>(r1).StatusCode);
        Assert.Equal(202, Assert.IsAssignableFrom<IStatusCodeHttpResult>(r2).StatusCode);

        var db = scope.ServiceProvider.GetRequiredService<WritingDbContext>();
        var jobs = await db.WritingGradingJobs.ToListAsync();
        Assert.Single(jobs);
        Assert.Equal(requestId, jobs[0].RequestId);
    }

    [Fact]
    public async Task Worker_RecoversPendingAndExpiredProcessingJobs_AfterRestart()
    {
        var userId = Guid.NewGuid();
        var dbName = $"writing_restart_{Guid.NewGuid():N}";
        var grader = new Mock<IWritingGrader>();
        grader.Setup(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => BuildFakeGradeResult(7.5));

        var clock = new MutableClock(new DateTimeOffset(2026, 12, 24, 15, 0, 0, TimeSpan.Zero));
        // Empty channel simulates process restart where all in-memory channel signals were lost.
        var emptyChannelAfterRestart = new WritingGradingJobQueue();
        await using var sp = BuildProvider(dbName, grader.Object, emptyChannelAfterRestart, userId);
        var exam = await SeedExamAsync(sp);

        var reqJson = JsonSerializer.Serialize(new WritingSubmissionRequest(
            exam.Id, "This essay explores urban transit improvements.", 300, "TASK_2"));

        var pendingJobId = Guid.NewGuid();
        var crashedProcessingJobId = Guid.NewGuid();
        using (var setupScope = sp.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<WritingDbContext>();
            db.WritingGradingJobs.AddRange(
                new WritingGradingJob
                {
                    Id = pendingJobId,
                    UserId = userId,
                    ExamId = exam.Id,
                    Status = "PENDING",
                    RequestJson = reqJson,
                    CreatedAt = clock.Current.UtcDateTime.AddMinutes(-5),
                },
                new WritingGradingJob
                {
                    Id = crashedProcessingJobId,
                    UserId = userId,
                    ExamId = exam.Id,
                    Status = "PROCESSING",
                    AttemptCount = 1,
                    MaxAttempts = 3,
                    LeaseUntilUtc = clock.Current.UtcDateTime.AddSeconds(-30), // lease expired after crash
                    RequestJson = reqJson,
                    CreatedAt = clock.Current.UtcDateTime.AddMinutes(-4),
                    StartedAt = clock.Current.UtcDateTime.AddMinutes(-4),
                });
            await db.SaveChangesAsync();
        }

        var worker = new WritingGradingJobWorker(
            emptyChannelAfterRestart,
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<WritingGradingJobWorker>.Instance,
            clock);

        var processed = await worker.DrainRunnableJobsAsync(CancellationToken.None);
        Assert.Equal(2, processed);
        grader.Verify(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()), Times.Exactly(2));

        using var verifyScope = sp.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<WritingDbContext>();
        var pendingAfter = await verifyDb.WritingGradingJobs.SingleAsync(j => j.Id == pendingJobId);
        var crashedAfter = await verifyDb.WritingGradingJobs.SingleAsync(j => j.Id == crashedProcessingJobId);
        Assert.Equal("SUCCEEDED", pendingAfter.Status);
        Assert.NotNull(pendingAfter.SubmissionId);
        Assert.Null(pendingAfter.LeaseUntilUtc);

        Assert.Equal("SUCCEEDED", crashedAfter.Status);
        Assert.Equal(2, crashedAfter.AttemptCount);
        Assert.NotNull(crashedAfter.SubmissionId);
        Assert.Null(crashedAfter.LeaseUntilUtc);
        Assert.Equal(2, await verifyDb.WritingSubmissions.CountAsync());
    }

    [Fact]
    public async Task Worker_DoesNotDoubleGrade_ActiveUnexpiredLease_OnDuplicateSignal()
    {
        var userId = Guid.NewGuid();
        var dbName = $"writing_active_lease_{Guid.NewGuid():N}";
        var grader = new Mock<IWritingGrader>();
        grader.Setup(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => BuildFakeGradeResult(6.5));

        var clock = new MutableClock(new DateTimeOffset(2026, 12, 24, 15, 0, 0, TimeSpan.Zero));
        await using var sp = BuildProvider(dbName, grader.Object, userId: userId);
        var exam = await SeedExamAsync(sp);

        var activeJobId = Guid.NewGuid();
        using (var setupScope = sp.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<WritingDbContext>();
            db.WritingGradingJobs.Add(new WritingGradingJob
            {
                Id = activeJobId,
                UserId = userId,
                ExamId = exam.Id,
                Status = "PROCESSING",
                AttemptCount = 1,
                MaxAttempts = 3,
                LeaseUntilUtc = clock.Current.UtcDateTime.AddMinutes(2), // still active!
                RequestJson = JsonSerializer.Serialize(new WritingSubmissionRequest(exam.Id, "Active essay.", 100, "TASK_2")),
                CreatedAt = clock.Current.UtcDateTime.AddMinutes(-1),
                StartedAt = clock.Current.UtcDateTime.AddMinutes(-1),
            });
            await db.SaveChangesAsync();
        }

        var worker = new WritingGradingJobWorker(
            sp.GetRequiredService<WritingGradingJobQueue>(),
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<WritingGradingJobWorker>.Instance,
            clock);

        var handled = await worker.ProcessJobByIdAsync(activeJobId, CancellationToken.None);
        Assert.False(handled);
        grader.Verify(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Worker_IdempotencyGuard_DoesNotRegrade_WhenSubmissionIdAlreadyExists()
    {
        var userId = Guid.NewGuid();
        var dbName = $"writing_already_graded_{Guid.NewGuid():N}";
        var grader = new Mock<IWritingGrader>();
        var clock = new MutableClock(new DateTimeOffset(2026, 12, 24, 15, 0, 0, TimeSpan.Zero));
        await using var sp = BuildProvider(dbName, grader.Object, userId: userId);
        var exam = await SeedExamAsync(sp);

        var jobId = Guid.NewGuid();
        var existingSubId = Guid.NewGuid();
        using (var setupScope = sp.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<WritingDbContext>();
            db.WritingGradingJobs.Add(new WritingGradingJob
            {
                Id = jobId,
                UserId = userId,
                ExamId = exam.Id,
                Status = "PROCESSING",
                SubmissionId = existingSubId,
                AttemptCount = 1,
                LeaseUntilUtc = clock.Current.UtcDateTime.AddMinutes(-5),
                RequestJson = JsonSerializer.Serialize(new WritingSubmissionRequest(exam.Id, "Already graded.", 100, "TASK_2")),
            });
            await db.SaveChangesAsync();
        }

        var worker = new WritingGradingJobWorker(
            sp.GetRequiredService<WritingGradingJobQueue>(),
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<WritingGradingJobWorker>.Instance,
            clock);

        var handled = await worker.ProcessJobByIdAsync(jobId, CancellationToken.None);
        Assert.False(handled);
        grader.Verify(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()), Times.Never);

        using var verifyScope = sp.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<WritingDbContext>();
        var job = await verifyDb.WritingGradingJobs.SingleAsync(j => j.Id == jobId);
        Assert.Equal("SUCCEEDED", job.Status);
        Assert.Equal(existingSubId, job.SubmissionId);
        Assert.Null(job.LeaseUntilUtc);
    }

    [Fact]
    public async Task Worker_RetriesTransientFailure_WithBackoff_AndFailsAfterMaxAttempts()
    {
        var userId = Guid.NewGuid();
        var dbName = $"writing_retry_{Guid.NewGuid():N}";
        var grader = new Mock<IWritingGrader>();
        grader.Setup(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("503 Service Unavailable — raw internal stack detail"));

        var clock = new MutableClock(new DateTimeOffset(2026, 12, 24, 15, 0, 0, TimeSpan.Zero));
        await using var sp = BuildProvider(dbName, grader.Object, userId: userId);
        var exam = await SeedExamAsync(sp);

        var jobId = Guid.NewGuid();
        using (var setupScope = sp.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<WritingDbContext>();
            db.WritingGradingJobs.Add(new WritingGradingJob
            {
                Id = jobId,
                UserId = userId,
                ExamId = exam.Id,
                Status = "PENDING",
                MaxAttempts = 2,
                RequestJson = JsonSerializer.Serialize(new WritingSubmissionRequest(exam.Id, "Retry test essay.", 90, "TASK_2")),
            });
            await db.SaveChangesAsync();
        }

        var worker = new WritingGradingJobWorker(
            sp.GetRequiredService<WritingGradingJobQueue>(),
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<WritingGradingJobWorker>.Instance,
            clock);

        // Attempt 1 fails transiently -> requeued to PENDING with NextRetryAtUtc in future
        Assert.True(await worker.ProcessJobByIdAsync(jobId, CancellationToken.None));
        using (var s1 = sp.CreateScope())
        {
            var j1 = await s1.ServiceProvider.GetRequiredService<WritingDbContext>().WritingGradingJobs.SingleAsync(j => j.Id == jobId);
            Assert.Equal("PENDING", j1.Status);
            Assert.Equal(1, j1.AttemptCount);
            Assert.NotNull(j1.NextRetryAtUtc);
            Assert.True(j1.NextRetryAtUtc > clock.Current.UtcDateTime);
            Assert.DoesNotContain("raw internal stack detail", j1.ErrorMessage ?? "");
        }

        // Before backoff elapses, worker must skip
        Assert.False(await worker.ProcessJobByIdAsync(jobId, CancellationToken.None));

        // Advance clock past backoff -> Attempt 2 hits MaxAttempts -> terminal FAILED
        clock.Current = clock.Current.AddSeconds(30);
        Assert.True(await worker.ProcessJobByIdAsync(jobId, CancellationToken.None));
        using (var s2 = sp.CreateScope())
        {
            var j2 = await s2.ServiceProvider.GetRequiredService<WritingDbContext>().WritingGradingJobs.SingleAsync(j => j.Id == jobId);
            Assert.Equal("FAILED", j2.Status);
            Assert.Equal(2, j2.AttemptCount);
            Assert.NotNull(j2.CompletedAt);
            Assert.Null(j2.LeaseUntilUtc);
        }
    }

    [Fact]
    public async Task Worker_QueueFull_DoesNotBlockEnqueue_AndDbScanStillProcessesAllJobs()
    {
        var userId = Guid.NewGuid();
        var dbName = $"writing_qfull_{Guid.NewGuid():N}";
        var tinyQueue = new WritingGradingJobQueue(capacity: 1);
        var grader = new Mock<IWritingGrader>();
        grader.Setup(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => BuildFakeGradeResult(7.0));

        await using var sp = BuildProvider(dbName, grader.Object, tinyQueue, userId);
        var exam = await SeedExamAsync(sp);

        using (var scope = sp.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IWritingService>();
            // Enqueue 4 jobs into a capacity-1 channel: must NEVER block!
            for (var i = 0; i < 4; i++)
            {
                var res = await svc.EnqueueAsyncGrade(
                    new WritingSubmissionRequest(exam.Id, $"Essay number {i}.", 60, "TASK_2"),
                    CancellationToken.None);
                Assert.Equal(202, Assert.IsAssignableFrom<IStatusCodeHttpResult>(res).StatusCode);
            }
        }

        var worker = new WritingGradingJobWorker(
            tinyQueue,
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<WritingGradingJobWorker>.Instance);

        var processed = await worker.DrainRunnableJobsAsync(CancellationToken.None);
        Assert.Equal(4, processed);
        grader.Verify(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()), Times.Exactly(4));
    }

    [Fact]
    public async Task Worker_ReleasesLeaseOnGracefulShutdown_AndRecoversOnNextWorker()
    {
        var userId = Guid.NewGuid();
        var dbName = $"writing_shutdown_{Guid.NewGuid():N}";
        var callCount = 0;
        var grader = new Mock<IWritingGrader>();
        grader.Setup(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()))
            .Returns<ContentSubmission, CancellationToken>((_, ct) =>
            {
                if (Interlocked.Increment(ref callCount) == 1)
                    return Task.FromCanceled<WritingGradeResult>(ct);
                return Task.FromResult(BuildFakeGradeResult(8.0));
            });

        await using var sp = BuildProvider(dbName, grader.Object, userId: userId);
        var exam = await SeedExamAsync(sp);

        var jobId = Guid.NewGuid();
        using (var setupScope = sp.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<WritingDbContext>();
            db.WritingGradingJobs.Add(new WritingGradingJob
            {
                Id = jobId,
                UserId = userId,
                ExamId = exam.Id,
                Status = "PENDING",
                RequestJson = JsonSerializer.Serialize(new WritingSubmissionRequest(exam.Id, "Shutdown test.", 100, "TASK_2")),
            });
            await db.SaveChangesAsync();
        }

        using var cts = new CancellationTokenSource();
        cts.Cancel(); // Already cancelled -> simulates graceful host shutdown right during grading
        // Wait: TryClaimJobAsync passes stoppingToken to EF; use a live token that cancels inside GradeAsync!
        using var liveCts = new CancellationTokenSource();
        grader.Setup(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()))
            .Returns<ContentSubmission, CancellationToken>((_, ct) =>
            {
                if (Interlocked.Increment(ref callCount) == 2)
                {
                    liveCts.Cancel();
                    ct.ThrowIfCancellationRequested();
                }
                return Task.FromResult(BuildFakeGradeResult(8.0));
            });
        callCount = 1; // so next call increments to 2 and triggers shutdown cancellation

        var worker1 = new WritingGradingJobWorker(
            sp.GetRequiredService<WritingGradingJobQueue>(),
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<WritingGradingJobWorker>.Instance);

        var handled = await worker1.ProcessJobByIdAsync(jobId, liveCts.Token);
        Assert.False(handled);

        using (var midScope = sp.CreateScope())
        {
            var midJob = await midScope.ServiceProvider.GetRequiredService<WritingDbContext>().WritingGradingJobs.SingleAsync(j => j.Id == jobId);
            Assert.Equal("PENDING", midJob.Status);
            Assert.Null(midJob.LeaseUntilUtc);
        }

        // Restarted worker recovers immediately without waiting for lease timeout
        var worker2 = new WritingGradingJobWorker(
            new WritingGradingJobQueue(),
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<WritingGradingJobWorker>.Instance);

        Assert.Equal(1, await worker2.DrainRunnableJobsAsync(CancellationToken.None));
        using var endScope = sp.CreateScope();
        var endJob = await endScope.ServiceProvider.GetRequiredService<WritingDbContext>().WritingGradingJobs.SingleAsync(j => j.Id == jobId);
        Assert.Equal("SUCCEEDED", endJob.Status);
        Assert.NotNull(endJob.SubmissionId);
    }

    [Fact]
    public async Task CancelGradingJob_CancelsPendingJob_AndRejectsProcessingJob()
    {
        var userId = Guid.NewGuid();
        var dbName = $"writing_cancel_{Guid.NewGuid():N}";
        await using var sp = BuildProvider(dbName, new Mock<IWritingGrader>().Object, userId: userId);

        var pendingId = Guid.NewGuid();
        var processingId = Guid.NewGuid();
        using (var setupScope = sp.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<WritingDbContext>();
            db.WritingGradingJobs.AddRange(
                new WritingGradingJob { Id = pendingId, UserId = userId, Status = "PENDING" },
                new WritingGradingJob { Id = processingId, UserId = userId, Status = "PROCESSING", LeaseUntilUtc = DateTime.UtcNow.AddMinutes(2) });
            await db.SaveChangesAsync();
        }

        using var scope = sp.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<IWritingService>();
        var cancelPending = await svc.CancelGradingJob(pendingId, CancellationToken.None);
        var cancelProcessing = await svc.CancelGradingJob(processingId, CancellationToken.None);

        Assert.Equal(200, Assert.IsAssignableFrom<IStatusCodeHttpResult>(cancelPending).StatusCode);
        Assert.Equal(409, Assert.IsAssignableFrom<IStatusCodeHttpResult>(cancelProcessing).StatusCode);

        var dbAfter = scope.ServiceProvider.GetRequiredService<WritingDbContext>();
        Assert.Equal("CANCELLED", (await dbAfter.WritingGradingJobs.SingleAsync(j => j.Id == pendingId)).Status);
        Assert.Equal("PROCESSING", (await dbAfter.WritingGradingJobs.SingleAsync(j => j.Id == processingId)).Status);
    }

    [Fact]
    public void CircuitBreaker_Transitions_Closed_To_Open_And_ResetsOnSuccess()
    {
        var cb = new CircuitBreaker();
        Assert.Equal(CircuitState.Closed, cb.State);
        Assert.True(cb.CanExecute());

        // 4 failures remain Closed, success resets window count
        for (var i = 0; i < 4; i++) cb.RecordFailure();
        Assert.Equal(CircuitState.Closed, cb.State);
        cb.RecordSuccess();

        // 5 consecutive failures within 10s window -> Open
        for (var i = 0; i < 5; i++) cb.RecordFailure();
        Assert.Equal(CircuitState.Open, cb.State);
        Assert.True(cb.IsOpen);
        Assert.False(cb.CanExecute());
    }
    private sealed class GradeRequestHandler : HttpMessageHandler
    {
        public JsonElement Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("/api/v1/writing/grade", request.RequestUri!.AbsolutePath);
            Body = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = JsonContent.Create(BuildFakeGradeResult().Response)
            };
        }
    }

    [Theory]
    [InlineData(120)]
    [InlineData(null)]
    public async Task SubmittedConsumer_ForwardsOptionalMinimumToAiGrader(int? minimum)
    {
        var handler = new GradeRequestHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://fixture.invalid") };
        var grader = new AiWritingGrader(http, NullLogger<AiWritingGrader>.Instance, new CircuitBreaker());
        await using var db = new WritingDbContext(new DbContextOptionsBuilder<WritingDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var consumer = new WritingSubmittedConsumer(NullLogger<WritingSubmittedConsumer>.Instance,
            grader, Mock.Of<IPublishEndpoint>(), Mock.Of<IAiCompareClient>(), db);
        var message = new WritingGradeRequestMessage(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "WRITING", "Write 120 words.", "My short essay.");
        var context = new Mock<ConsumeContext<WritingGradeRequestMessage>>();
        context.SetupGet(c => c.Message).Returns(minimum is null ? message : message with { MinWordCount = minimum });

        await consumer.Consume(context.Object);

        Assert.Equal(minimum, handler.Body.GetProperty("min_word_count").Deserialize<int?>());
        Assert.Equal(3, handler.Body.GetProperty("word_count").GetInt32());
    }

    private sealed class StatusHandler(System.Net.HttpStatusCode status) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent("Synthetic status") });
        }
    }

    [Fact]
    public async Task Worker_413_IsTerminalWithoutRetry_AndClientRejectionsDoNotTripCircuit()
    {
        var userId = Guid.NewGuid();
        var handler = new StatusHandler(System.Net.HttpStatusCode.RequestEntityTooLarge);
        var breaker = new CircuitBreaker();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://fixture.invalid") };
        var grader = new AiWritingGrader(http, NullLogger<AiWritingGrader>.Instance, breaker);
        await using var sp = BuildProvider($"writing_413_{Guid.NewGuid():N}", grader, userId: userId);
        var exam = await SeedExamAsync(sp);
        var jobId = Guid.NewGuid();
        using (var scope = sp.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WritingDbContext>();
            db.WritingGradingJobs.Add(new WritingGradingJob {
                Id = jobId, UserId = userId, ExamId = exam.Id, Status = "PENDING", MaxAttempts = 3,
                RequestJson = JsonSerializer.Serialize(new WritingSubmissionRequest(exam.Id, "Synthetic essay.", 120, "TASK_2")),
            });
            await db.SaveChangesAsync();
        }
        var clock = new MutableClock(new DateTimeOffset(2026, 12, 25, 1, 0, 0, TimeSpan.Zero));
        var worker = new WritingGradingJobWorker(sp.GetRequiredService<WritingGradingJobQueue>(),
            sp.GetRequiredService<IServiceScopeFactory>(), NullLogger<WritingGradingJobWorker>.Instance, clock);
        Assert.True(await worker.ProcessJobByIdAsync(jobId, CancellationToken.None));
        using (var scope = sp.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WritingDbContext>();
            var job = await db.WritingGradingJobs.SingleAsync(j => j.Id == jobId);
            Assert.Equal("FAILED", job.Status);
            Assert.Equal(1, job.AttemptCount);
            Assert.Null(job.NextRetryAtUtc);
            Assert.Null(job.LeaseUntilUtc);
            Assert.Equal("Essay request exceeded the AI model token budget.", job.ErrorMessage);
            Assert.Empty(await db.WritingSubmissions.ToListAsync());
        }
        clock.Current = clock.Current.AddMinutes(30);
        Assert.False(await worker.ProcessJobByIdAsync(jobId, CancellationToken.None));
        Assert.Equal(1, handler.Calls);
        for (var i = 0; i < 6; i++)
        {
            var e = await Assert.ThrowsAsync<HttpRequestException>(() =>
                grader.GradeAsync(new ContentSubmission { Task = "Fixture", Answer = "Fixture", TaskType = "TASK_2" }, CancellationToken.None));
            Assert.Equal(System.Net.HttpStatusCode.RequestEntityTooLarge, e.StatusCode);
        }
        Assert.Equal(7, handler.Calls);
        Assert.Equal(CircuitState.Closed, breaker.State);
        Assert.True(breaker.CanExecute());
    }

    [Fact]
    public void Grader_SnakeCaseEvidenceIds_SurviveEvaluationRoundTrip()
    {
        var response = JsonSerializer.Deserialize<WritingGradeResponseDto>("""
            {"envelope":{
                "item_id":"writing-TASK_2",
                "criteria":[{"name":"task_response","band":7,"comment":"Urban transit","evidence_ids":["wrt-t2-16"]}],
                "evidence":[{"id":"wrt-t2-16","text":"Urban transit","source":"writing_samples","relevance":0.9}]
            }}
            """)!;
        var evaluation = WritingEvaluationMapper.MapToEvaluation(response, new LlmWritingScoreCompact());
        var envelope = WritingGradeResponseDto.BuildResponseDtoFromEvaluation(evaluation).EnvelopeContract!;
        Assert.Equal("wrt-t2-16", Assert.Single(Assert.Single(envelope.Criteria).EvidenceIds!));
        Assert.Equal("wrt-t2-16", Assert.Single(envelope.Evidence).Id);
    }

    [Fact]
    public async Task Grader_503_StillTripsCircuit_AfterRepeatedUpstreamFailures()
    {
        var handler = new StatusHandler(System.Net.HttpStatusCode.ServiceUnavailable);
        var breaker = new CircuitBreaker();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://fixture.invalid") };
        var grader = new AiWritingGrader(http, NullLogger<AiWritingGrader>.Instance, breaker);
        var submission = new ContentSubmission { Task = "Fixture", Answer = "Fixture", TaskType = "TASK_2" };
        for (var i = 0; i < 5; i++)
            await Assert.ThrowsAsync<HttpRequestException>(() => grader.GradeAsync(submission, CancellationToken.None));
        Assert.Equal(CircuitState.Open, breaker.State);
        Assert.False(breaker.CanExecute());
        await Assert.ThrowsAsync<InvalidOperationException>(() => grader.GradeAsync(submission, CancellationToken.None));
        Assert.Equal(5, handler.Calls);
    }

    [Fact]
    public async Task Worker_DrainRunnableJobs_ContinuesAfterRecoveringOrphanOrExhaustedRow()
    {
        var userId = Guid.NewGuid();
        var dbName = $"writing_drain_skip_{Guid.NewGuid():N}";
        var grader = new Mock<IWritingGrader>();
        grader.Setup(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => BuildFakeGradeResult(7.0));

        var clock = new MutableClock(new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero));
        await using var sp = BuildProvider(dbName, grader.Object, userId: userId);
        var exam = await SeedExamAsync(sp);
        var reqJson = JsonSerializer.Serialize(new WritingSubmissionRequest(exam.Id, "Urban parks improve health.", 260, "TASK_2"));

        var orphanJobId = Guid.NewGuid();
        var pending1Id = Guid.NewGuid();
        var pending2Id = Guid.NewGuid();
        using (var scope = sp.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WritingDbContext>();
            db.WritingGradingJobs.AddRange(
                new WritingGradingJob
                {
                    Id = orphanJobId,
                    UserId = userId,
                    ExamId = exam.Id,
                    Status = "PROCESSING",
                    SubmissionId = Guid.NewGuid(), // already completed earlier; must finalize without aborting drain
                    AttemptCount = 1,
                    LeaseUntilUtc = clock.Current.UtcDateTime.AddMinutes(-5),
                    RequestJson = reqJson,
                    CreatedAt = clock.Current.UtcDateTime.AddMinutes(-10),
                },
                new WritingGradingJob
                {
                    Id = pending1Id,
                    UserId = userId,
                    ExamId = exam.Id,
                    Status = "PENDING",
                    RequestJson = reqJson,
                    CreatedAt = clock.Current.UtcDateTime.AddMinutes(-9),
                },
                new WritingGradingJob
                {
                    Id = pending2Id,
                    UserId = userId,
                    ExamId = exam.Id,
                    Status = "PENDING",
                    RequestJson = reqJson,
                    CreatedAt = clock.Current.UtcDateTime.AddMinutes(-8),
                });
            await db.SaveChangesAsync();
        }

        var worker = new WritingGradingJobWorker(
            new WritingGradingJobQueue(),
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<WritingGradingJobWorker>.Instance,
            clock);

        var processed = await worker.DrainRunnableJobsAsync(CancellationToken.None);
        Assert.Equal(2, processed);
        grader.Verify(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()), Times.Exactly(2));

        using var verifyScope = sp.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<WritingDbContext>();
        Assert.Equal("SUCCEEDED", (await verifyDb.WritingGradingJobs.SingleAsync(j => j.Id == orphanJobId)).Status);
        Assert.Equal("SUCCEEDED", (await verifyDb.WritingGradingJobs.SingleAsync(j => j.Id == pending1Id)).Status);
        Assert.Equal("SUCCEEDED", (await verifyDb.WritingGradingJobs.SingleAsync(j => j.Id == pending2Id)).Status);
    }

    private sealed class RateLimitHandler(int retryAfterSeconds) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            var resp = new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent("Rate limited"),
            };
            resp.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(retryAfterSeconds));
            return Task.FromResult(resp);
        }
    }

    [Fact]
    public async Task Worker_429_HonorsRetryAfter_AndDoesNotTripCircuitBreaker()
    {
        var userId = Guid.NewGuid();
        var handler = new RateLimitHandler(retryAfterSeconds: 25);
        var breaker = new CircuitBreaker();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://fixture.invalid") };
        var grader = new AiWritingGrader(http, NullLogger<AiWritingGrader>.Instance, breaker);
        await using var sp = BuildProvider($"writing_429_{Guid.NewGuid():N}", grader, userId: userId);
        var exam = await SeedExamAsync(sp);

        var jobId = Guid.NewGuid();
        using (var scope = sp.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WritingDbContext>();
            db.WritingGradingJobs.Add(new WritingGradingJob
            {
                Id = jobId,
                UserId = userId,
                ExamId = exam.Id,
                Status = "PENDING",
                MaxAttempts = 3,
                RequestJson = JsonSerializer.Serialize(new WritingSubmissionRequest(exam.Id, "Synthetic essay.", 120, "TASK_2")),
            });
            await db.SaveChangesAsync();
        }

        var clock = new MutableClock(new DateTimeOffset(2026, 12, 31, 18, 0, 0, TimeSpan.Zero));
        var worker = new WritingGradingJobWorker(
            sp.GetRequiredService<WritingGradingJobQueue>(),
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<WritingGradingJobWorker>.Instance,
            clock);

        Assert.True(await worker.ProcessJobByIdAsync(jobId, CancellationToken.None));
        using (var scope = sp.CreateScope())
        {
            var job = await scope.ServiceProvider.GetRequiredService<WritingDbContext>().WritingGradingJobs.SingleAsync(j => j.Id == jobId);
            Assert.Equal("PENDING", job.Status);
            Assert.Equal(1, job.AttemptCount);
            Assert.NotNull(job.NextRetryAtUtc);
            // Retry-After: 25s must override the default 5s exponential backoff on attempt 1.
            Assert.Equal(clock.Current.UtcDateTime.AddSeconds(25), job.NextRetryAtUtc!.Value);
            Assert.Contains("rate-limited", job.ErrorMessage ?? "", StringComparison.OrdinalIgnoreCase);
        }

        // 6 repeated 429 responses must NEVER trip the circuit breaker Open.
        for (var i = 0; i < 6; i++)
        {
            var ex = await Assert.ThrowsAsync<AiRateLimitException>(() =>
                grader.GradeAsync(new ContentSubmission { Task = "Fixture", Answer = "Fixture", TaskType = "TASK_2" }, CancellationToken.None));
            Assert.Equal(System.Net.HttpStatusCode.TooManyRequests, ex.StatusCode);
            Assert.Equal(TimeSpan.FromSeconds(25), ex.RetryAfter);
        }
        Assert.Equal(7, handler.Calls);
        Assert.Equal(CircuitState.Closed, breaker.State);
        Assert.True(breaker.CanExecute());
    }

}
