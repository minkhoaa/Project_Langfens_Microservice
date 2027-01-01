using System.Security.Claims;
using System.Text.Json;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using Shared.ExamDto.Contracts.Writing;
using writing_service.Contracts;
using writing_service.Domains.Entities;
using writing_service.Features.Helper;
using writing_service.Features.Service.User;
using writing_service.Infrastructure.Persistence;
using Xunit;

namespace WritingService.Tests;

/// <summary>
/// Real PostgreSQL 16 durability, migration, and atomic transaction tests for C04-C06.
/// Gated by WRITING_TEST_PG_CONNECTION so default offline test runs stay fast while
/// disposable PostgreSQL 16 runs verify real SQL migrations, unique constraints, and ACID rollbacks.
/// </summary>
public sealed class WritingPostgresDurabilityTests
{
    private static string? GetPgConnection() =>
        Environment.GetEnvironmentVariable("WRITING_TEST_PG_CONNECTION");

    private sealed class MutableClock(DateTimeOffset initial) : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = initial;
        public override DateTimeOffset GetUtcNow() => Current;
    }

    private sealed class StubUserContext(Guid userId) : IUserContext
    {
        public Guid UserId { get; } = userId;
        public ClaimsPrincipal User { get; } = new(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, "USER")], "test"));
    }

    private static WritingGradeResult BuildFakeGradeResult(double band = 7.5) => new()
    {
        Response = new WritingGradeResponseDto
        {
            OverallBand = band,
            TaskResponse = new CriterionDto { Band = band, Comment = "Good" },
            CoherenceAndCohesion = new CriterionDto { Band = band, Comment = "Coherent" },
            LexicalResource = new CriterionDto { Band = band, Comment = "Varied" },
            GrammaticalRangeAndAccuracy = new CriterionDto { Band = band, Comment = "Accurate" },
            Suggestions = ["Tighten thesis."],
            ImprovedParagraph = "Improved paragraph.",
        },
        Compact = new LlmWritingScoreCompact
        {
            OverallBand = band,
            TaskResponse = new CriterionArray { Band = band, Comment = "Good" },
            CoherenceAndCohesion = new CriterionArray { Band = band, Comment = "Coherent" },
            LexicalResource = new CriterionArray { Band = band, Comment = "Varied" },
            GrammaticalRangeAndAccuracy = new CriterionArray { Band = band, Comment = "Accurate" },
            Suggestions = ["Tighten thesis."],
            ImprovedParagraph = "Improved paragraph.",
        },
    };

    private static async Task<string> CreateIsolatedDatabaseAsync(string baseConn)
    {
        var dbName = "writing_test_" + Guid.NewGuid().ToString("N")[..12];
        var adminBuilder = new NpgsqlConnectionStringBuilder(baseConn);
        await using (var conn = new NpgsqlConnection(adminBuilder.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"CREATE DATABASE \"{dbName}\";", conn);
            await cmd.ExecuteNonQueryAsync();
        }
        var isolated = new NpgsqlConnectionStringBuilder(baseConn) { Database = dbName };
        return isolated.ConnectionString;
    }

    private static async Task DropIsolatedDatabaseAsync(string baseConn, string isolatedConn)
    {
        var dbName = new NpgsqlConnectionStringBuilder(isolatedConn).Database;
        if (string.IsNullOrWhiteSpace(dbName)) return;
        await using var conn = new NpgsqlConnection(baseConn);
        await conn.OpenAsync();
        await using var killCmd = new NpgsqlCommand(
            "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = @db AND pid <> pg_backend_pid();", conn);
        killCmd.Parameters.AddWithValue("db", dbName);
        await killCmd.ExecuteNonQueryAsync();
        await using var dropCmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{dbName}\";", conn);
        await dropCmd.ExecuteNonQueryAsync();
    }

    private static ServiceProvider BuildPostgresProvider(
        string connString,
        IWritingGrader grader,
        Guid userId)
    {
        var services = new ServiceCollection();
        services.AddDbContext<WritingDbContext>(o => o.UseNpgsql(connString));
        services.AddSingleton(grader);
        services.AddSingleton(new WritingGradingJobQueue());
        services.AddSingleton(new Mock<IPublishEndpoint>().Object);
        services.AddSingleton<IUserContext>(new StubUserContext(userId));
        services.AddScoped<IWritingService, writing_service.Features.Service.User.WritingService>();
        services.AddLogging();
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task Postgres_Migrations_AtomicCommit_LostLeaseRollback_AndDuplicateGradingJobIdGuard()
    {
        var baseConn = GetPgConnection();
        if (string.IsNullOrWhiteSpace(baseConn))
            return; // Run when WRITING_TEST_PG_CONNECTION is set (disposable PostgreSQL 16).

        var isolatedConn = await CreateIsolatedDatabaseAsync(baseConn);
        try
        {
            var userId = Guid.NewGuid();
            var graderCalls = 0;
            var worker1EnteredGrader = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseWorker1 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var grader = new Mock<IWritingGrader>();
            grader.Setup(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()))
                .Returns<ContentSubmission, CancellationToken>(async (_, _) =>
                {
                    var call = Interlocked.Increment(ref graderCalls);
                    if (call == 1)
                    {
                        // Simulate slow/stalled Worker 1 whose lease expires while AI call is in flight.
                        worker1EnteredGrader.TrySetResult();
                        await releaseWorker1.Task;
                        return BuildFakeGradeResult(6.0);
                    }
                    return BuildFakeGradeResult(8.0);
                });

            await using var sp = BuildPostgresProvider(isolatedConn, grader.Object, userId);

            // 1. Apply ALL real EF Core migrations from scratch against empty PostgreSQL 16 DB.
            using (var migScope = sp.CreateScope())
            {
                var db = migScope.ServiceProvider.GetRequiredService<WritingDbContext>();
                await db.Database.MigrateAsync();
                Assert.False(db.Database.HasPendingModelChanges());
                var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
                Assert.Contains("20261224151000_AddWritingJobDurabilityLease", applied);
            }

            // Seed WritingExam + durable job
            var examId = Guid.NewGuid();
            var jobId = Guid.NewGuid();
            var clock = new MutableClock(new DateTimeOffset(2026, 12, 24, 16, 0, 0, TimeSpan.Zero));
            using (var seedScope = sp.CreateScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<WritingDbContext>();
                db.WritingExams.Add(new WritingExam
                {
                    Id = examId,
                    Title = "PG Atomic Durability Test",
                    Slug = "pg-atomic-test-" + Guid.NewGuid().ToString("N")[..6],
                    TaskText = "Discuss technology in education.",
                    ExamType = WritingCategory.WRITING_TASK2,
                    ImageUrl = "",
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = userId,
                });
                db.WritingGradingJobs.Add(new WritingGradingJob
                {
                    Id = jobId,
                    UserId = userId,
                    ExamId = examId,
                    RequestId = Guid.NewGuid(),
                    Status = "PENDING",
                    MaxAttempts = 3,
                    RequestJson = JsonSerializer.Serialize(new WritingSubmissionRequest(
                        examId, "Technology enhances personalized learning across classrooms.", 240, "TASK_2")),
                    CreatedAt = clock.Current.UtcDateTime,
                });
                await db.SaveChangesAsync();
            }

            // 2. Lost-lease concurrent race test:
            //    Worker 1 claims the job and stalls in GradeAsync.
            //    Clock advances past 3-minute lease -> Worker 2 reclaims and commits atomically.
            //    Worker 1 wakes up and tries to commit -> atomic Version guard rolls back Worker 1!
            var worker1 = new WritingGradingJobWorker(
                new WritingGradingJobQueue(),
                sp.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<WritingGradingJobWorker>.Instance,
                clock);
            var worker2 = new WritingGradingJobWorker(
                new WritingGradingJobQueue(),
                sp.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<WritingGradingJobWorker>.Instance,
                clock);

            var worker1Task = worker1.ProcessJobByIdAsync(jobId, CancellationToken.None);
            await worker1EnteredGrader.Task;

            // Advance past lease expiry -> Worker 2 reclaims & completes atomically
            clock.Current = clock.Current.AddMinutes(4);
            var worker2Handled = await worker2.ProcessJobByIdAsync(jobId, CancellationToken.None);
            Assert.True(worker2Handled);

            // Release stalled Worker 1 -> MUST roll back cleanly (returns false, 0 duplicate rows!)
            releaseWorker1.TrySetResult();
            var worker1Handled = await worker1Task;
            Assert.False(worker1Handled);

            using (var verifyScope = sp.CreateScope())
            {
                var db = verifyScope.ServiceProvider.GetRequiredService<WritingDbContext>();
                var job = await db.WritingGradingJobs.AsNoTracking().SingleAsync(j => j.Id == jobId);
                var submissions = await db.WritingSubmissions.AsNoTracking().Where(s => s.GradingJobId == jobId).ToListAsync();
                var evaluations = await db.WritingEvaluations.AsNoTracking().ToListAsync();

                Assert.Equal("SUCCEEDED", job.Status);
                Assert.NotNull(job.SubmissionId);
                Assert.Single(submissions);
                Assert.Equal(job.SubmissionId, submissions[0].Id);
                Assert.Single(evaluations);
                Assert.Equal(8.0, evaluations[0].OverallBand); // Worker 2 won, Worker 1 rolled back!

                // 3. Verify PostgreSQL UNIQUE filtered index IX_writing_submissions_GradingJobId rejects duplicates at DB level
                db.WritingSubmissions.Add(new WritingSubmission
                {
                    UserId = userId,
                    ExamId = examId,
                    GradingJobId = jobId,
                    TaskTextSnapshot = "dup",
                    EssayRaw = "dup",
                    EssayNormalized = "dup",
                    ExamType = WritingCategory.WRITING_TASK2,
                    SubmittedAt = DateTime.UtcNow,
                });
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
                db.ChangeTracker.Clear();
            }

            // 4. Verify crash-window recovery when WritingSubmission exists with GradingJobId
            //    even if WritingGradingJob.SubmissionId is NULL (never seeded!).
            var job2Id = Guid.NewGuid();
            using (var gapScope = sp.CreateScope())
            {
                var db = gapScope.ServiceProvider.GetRequiredService<WritingDbContext>();
                db.WritingGradingJobs.Add(new WritingGradingJob
                {
                    Id = job2Id,
                    UserId = userId,
                    ExamId = examId,
                    Status = "PROCESSING",
                    SubmissionId = null, // NOT seeded!
                    AttemptCount = 1,
                    LeaseUntilUtc = clock.Current.UtcDateTime.AddMinutes(-2),
                    RequestJson = JsonSerializer.Serialize(new WritingSubmissionRequest(
                        examId, "Already persisted before crash.", 120, "TASK_2")),
                    CreatedAt = clock.Current.UtcDateTime.AddMinutes(-5),
                });
                var orphanSub = new WritingSubmission
                {
                    UserId = userId,
                    ExamId = examId,
                    GradingJobId = job2Id,
                    TaskTextSnapshot = "Discuss technology in education.",
                    EssayRaw = "Already persisted before crash.",
                    EssayNormalized = "Already persisted before crash.",
                    ExamType = WritingCategory.WRITING_TASK2,
                    WordCount = 4,
                    SubmittedAt = clock.Current.UtcDateTime.AddMinutes(-4),
                };
                db.WritingSubmissions.Add(orphanSub);
                await db.SaveChangesAsync();
            }

            var callsBeforeJob2 = graderCalls;
            var recoveryHandled = await worker2.ProcessJobByIdAsync(job2Id, CancellationToken.None);
            Assert.False(recoveryHandled);
            Assert.Equal(callsBeforeJob2, graderCalls); // AI grader MUST NOT be invoked again!

            using (var finalScope = sp.CreateScope())
            {
                var db = finalScope.ServiceProvider.GetRequiredService<WritingDbContext>();
                var job2 = await db.WritingGradingJobs.AsNoTracking().SingleAsync(j => j.Id == job2Id);
                var sub2 = await db.WritingSubmissions.AsNoTracking().SingleAsync(s => s.GradingJobId == job2Id);
                Assert.Equal("SUCCEEDED", job2.Status);
                Assert.Equal(sub2.Id, job2.SubmissionId);
                Assert.Null(job2.LeaseUntilUtc);
            }
        }
        finally
        {
            await DropIsolatedDatabaseAsync(baseConn, isolatedConn);
        }
    }

    [Fact]
    public async Task Postgres_MultiReplica_SkipLocked_DrainDistributesJobsWithoutDuplicates()
    {
        var baseConn = GetPgConnection();
        if (string.IsNullOrWhiteSpace(baseConn))
            return;

        var isolatedConn = await CreateIsolatedDatabaseAsync(baseConn);
        try
        {
            var userId = Guid.NewGuid();
            var graderCalls = 0;
            var grader = new Mock<IWritingGrader>();
            grader.Setup(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()))
                .Returns<ContentSubmission, CancellationToken>(async (_, ct) =>
                {
                    Interlocked.Increment(ref graderCalls);
                    await Task.Delay(50, ct);
                    return BuildFakeGradeResult(7.0);
                });

            await using var sp = BuildPostgresProvider(isolatedConn, grader.Object, userId);
            using (var migScope = sp.CreateScope())
                await migScope.ServiceProvider.GetRequiredService<WritingDbContext>().Database.MigrateAsync();

            var examId = Guid.NewGuid();
            var clock = new MutableClock(new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero));
            using (var seedScope = sp.CreateScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<WritingDbContext>();
                db.WritingExams.Add(new WritingExam
                {
                    Id = examId,
                    Title = "PG Multi-Replica SkipLocked Test",
                    Slug = "pg-skiplocked-" + Guid.NewGuid().ToString("N")[..6],
                    TaskText = "Discuss public transit.",
                    ExamType = WritingCategory.WRITING_TASK2,
                    ImageUrl = "",
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = userId,
                });
                for (var i = 0; i < 6; i++)
                {
                    db.WritingGradingJobs.Add(new WritingGradingJob
                    {
                        Id = Guid.NewGuid(),
                        UserId = userId,
                        ExamId = examId,
                        RequestId = Guid.NewGuid(),
                        Status = "PENDING",
                        MaxAttempts = 3,
                        RequestJson = JsonSerializer.Serialize(new WritingSubmissionRequest(
                            examId, $"Essay batch item {i} discussing urban transit.", 250, "TASK_2")),
                        CreatedAt = clock.Current.UtcDateTime.AddSeconds(i),
                    });
                }
                await db.SaveChangesAsync();
            }

            var replica1 = new WritingGradingJobWorker(
                new WritingGradingJobQueue(),
                sp.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<WritingGradingJobWorker>.Instance,
                clock);
            var replica2 = new WritingGradingJobWorker(
                new WritingGradingJobQueue(),
                sp.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<WritingGradingJobWorker>.Instance,
                clock);

            var counts = await Task.WhenAll(
                replica1.DrainRunnableJobsAsync(CancellationToken.None),
                replica2.DrainRunnableJobsAsync(CancellationToken.None));

            Assert.Equal(6, counts[0] + counts[1]);
            Assert.True(counts[0] >= 1 && counts[1] >= 1, $"Expected both replicas to claim work via SKIP LOCKED, got [{counts[0]}, {counts[1]}].");
            Assert.Equal(6, graderCalls);

            using var verifyScope = sp.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<WritingDbContext>();
            Assert.Equal(6, await verifyDb.WritingGradingJobs.CountAsync(j => j.Status == "SUCCEEDED"));
            Assert.Equal(6, await verifyDb.WritingSubmissions.CountAsync());
        }
        finally
        {
            await DropIsolatedDatabaseAsync(baseConn, isolatedConn);
        }
    }
}
