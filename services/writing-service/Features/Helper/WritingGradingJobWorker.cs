using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using writing_service.Contracts;
using writing_service.Domains.Entities;
using writing_service.Features.Service.User;
using writing_service.Infrastructure.Persistence;

namespace writing_service.Features.Helper;

public class WritingGradingJobWorker : BackgroundService
{
    public static readonly TimeSpan ProcessingLeaseDuration = TimeSpan.FromMinutes(3);
    public static readonly TimeSpan PerAttemptTimeout = TimeSpan.FromMinutes(2.5);
    public static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(5);

    private readonly WritingGradingJobQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<WritingGradingJobWorker> _logger;
    private readonly TimeProvider _clock;
    private readonly TimeSpan _pollInterval;

    public WritingGradingJobWorker(
        WritingGradingJobQueue queue,
        IServiceScopeFactory scopeFactory,
        ILogger<WritingGradingJobWorker> logger,
        TimeProvider? clock = null,
        TimeSpan? pollInterval = null)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
        _clock = clock ?? TimeProvider.System;
        _pollInterval = pollInterval ?? DefaultPollInterval;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Startup recovery: immediately drain any PENDING jobs or expired PROCESSING leases persisted before restart.
        await DrainRunnableJobsAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await WaitForSignalOrPollAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            // Drain any signaled job IDs first (fast path), then scan DB for any missed/recovered jobs.
            while (_queue.TryDequeue(out var signaledJobId) && !stoppingToken.IsCancellationRequested)
            {
                await ProcessJobByIdAsync(signaledJobId, stoppingToken);
            }

            await DrainRunnableJobsAsync(stoppingToken);
        }
    }

    private async Task WaitForSignalOrPollAsync(CancellationToken stoppingToken)
    {
        using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        delayCts.CancelAfter(_pollInterval);
        try
        {
            await _queue.WaitToReadAsync(delayCts.Token);
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            // Poll timer elapsed — fall through to DB recovery scan.
        }
    }

    /// <summary>
    /// Scans the durable <c>writing_grading_jobs</c> table for runnable PENDING jobs and
    /// stale PROCESSING leases (worker crash recovery) and processes them sequentially.
    /// On PostgreSQL, claims rows atomically via <c>FOR UPDATE SKIP LOCKED</c> so multiple
    /// writing-service replicas can drain concurrently without lock contention or duplicate work.
    /// </summary>
    public async Task<int> DrainRunnableJobsAsync(CancellationToken stoppingToken)
    {
        var processed = 0;
        var skippedIds = new HashSet<Guid>();
        const int maxContentionSkips = 32;
        var contentionSkips = 0;

        while (!stoppingToken.IsCancellationRequested)
        {
            var (hasMore, claimed) = await TryClaimNextRunnableJobAsync(skippedIds, stoppingToken);
            if (!hasMore)
                break;

            if (claimed is null)
            {
                if (++contentionSkips >= maxContentionSkips)
                    break;
                continue;
            }

            contentionSkips = 0;
            var handled = await ExecuteClaimedJobAsync(claimed, stoppingToken);
            if (handled)
                processed++;
            else
                skippedIds.Add(claimed.Id);
        }
        return processed;
    }

    private async Task<(bool HasMore, ClaimedJob? Claimed)> TryClaimNextRunnableJobAsync(
        HashSet<Guid> skippedIds,
        CancellationToken ct)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<WritingDbContext>();
            var now = _clock.GetUtcNow().UtcDateTime;

            if (db.Database.IsRelational())
            {
                return await TryClaimNextRunnableJobRelationalAsync(db, now, ct);
            }

            var nextJobId = await db.WritingGradingJobs.AsNoTracking()
                .Where(j =>
                    !skippedIds.Contains(j.Id) &&
                    ((j.Status == "PENDING" && (j.NextRetryAtUtc == null || j.NextRetryAtUtc <= now)) ||
                     (j.Status == "PROCESSING" && (j.LeaseUntilUtc == null || j.LeaseUntilUtc <= now))))
                .OrderBy(j => j.CreatedAt)
                .Select(j => (Guid?)j.Id)
                .FirstOrDefaultAsync(ct);

            if (!nextJobId.HasValue)
                return (false, null);

            var claimed = await TryClaimJobAsync(nextJobId.Value, ct);
            if (claimed is null)
                skippedIds.Add(nextJobId.Value);
            return (true, claimed);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return (false, null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error claiming runnable job from writing_grading_jobs");
            return (false, null);
        }
    }

    private async Task<(bool HasMore, ClaimedJob? Claimed)> TryClaimNextRunnableJobRelationalAsync(
        WritingDbContext db,
        DateTime now,
        CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var job = await db.WritingGradingJobs
            .FromSqlInterpolated($"""
                SELECT * FROM writing_grading_jobs
                WHERE ("Status" = 'PENDING' AND ("NextRetryAtUtc" IS NULL OR "NextRetryAtUtc" <= {now}))
                   OR ("Status" = 'PROCESSING' AND ("LeaseUntilUtc" IS NULL OR "LeaseUntilUtc" <= {now}))
                ORDER BY "CreatedAt" ASC
                FOR UPDATE SKIP LOCKED
                LIMIT 1
                """)
            .FirstOrDefaultAsync(ct);

        if (job is null)
        {
            await tx.CommitAsync(ct);
            return (false, null);
        }

        // Idempotency guard inside the row-locked transaction: never double-grade an already-persisted submission.
        var linkedSubmissionId = job.SubmissionId;
        if (!linkedSubmissionId.HasValue)
        {
            linkedSubmissionId = await db.WritingSubmissions.AsNoTracking()
                .Where(s => s.GradingJobId == job.Id)
                .Select(s => (Guid?)s.Id)
                .FirstOrDefaultAsync(ct);
        }

        if (linkedSubmissionId.HasValue)
        {
            job.Status = "SUCCEEDED";
            job.SubmissionId = linkedSubmissionId.Value;
            job.LeaseUntilUtc = null;
            job.NextRetryAtUtc = null;
            job.CompletedAt ??= now;
            job.Version = Guid.NewGuid();
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return (true, null);
        }

        var maxAttempts = job.MaxAttempts > 0 ? job.MaxAttempts : 3;
        if (job.AttemptCount >= maxAttempts)
        {
            job.Status = "FAILED";
            job.ErrorMessage = "AI grading exceeded maximum retry attempts after worker interruptions. Please submit again.";
            job.LeaseUntilUtc = null;
            job.NextRetryAtUtc = null;
            job.CompletedAt = now;
            job.Version = Guid.NewGuid();
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return (true, null);
        }

        var nextAttempt = job.AttemptCount + 1;
        var leaseUntil = now.Add(ProcessingLeaseDuration);
        var claimVersion = Guid.NewGuid();
        var startedAt = job.StartedAt ?? now;

        job.Status = "PROCESSING";
        job.AttemptCount = nextAttempt;
        job.StartedAt = startedAt;
        job.LeaseUntilUtc = leaseUntil;
        job.NextRetryAtUtc = null;
        job.Version = claimVersion;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return (true, new ClaimedJob(job.Id, job.UserId, job.RequestJson, nextAttempt, maxAttempts, claimVersion));
    }

    /// <summary>
    /// Attempts to claim and execute a single writing grading job with lease protection,
    /// idempotency guard, bounded retry with backoff, and sanitized error reporting.
    /// Returns <c>true</c> if this worker claimed or finalized the job; <c>false</c> if skipped.
    /// </summary>
    public async Task<bool> ProcessJobByIdAsync(Guid jobId, CancellationToken stoppingToken)
    {
        ClaimedJob? claimed;
        try
        {
            claimed = await TryClaimJobAsync(jobId, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to claim writing grading job {JobId}", jobId);
            return false;
        }

        if (claimed is null)
            return false;

        return await ExecuteClaimedJobAsync(claimed, stoppingToken);
    }

    private async Task<bool> ExecuteClaimedJobAsync(ClaimedJob claimed, CancellationToken stoppingToken)
    {
        var jobId = claimed.Id;

        WritingSubmissionRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<WritingSubmissionRequest>(claimed.RequestJson);
        }
        catch (JsonException)
        {
            request = null;
        }

        if (request is null)
        {
            await CompleteAsFailedAsync(claimed, "Invalid job payload.", CancellationToken.None);
            return true;
        }

        using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        attemptCts.CancelAfter(PerAttemptTimeout);

        try
        {
            using var execScope = _scopeFactory.CreateScope();
            var writingService = execScope.ServiceProvider.GetRequiredService<IWritingService>();
            var graded = await writingService.ExecuteGradingForUserAsync(
                claimed.UserId, request, attemptCts.Token, claimed.Id, claimed.ClaimVersion);

            if (graded.Success && graded.Response is not null)
            {
                // WritingService atomically finalizes the job alongside WritingSubmission + Evaluation.
                // CompleteAsSucceededAsync remains an idempotent fallback (guarded by Status=="PROCESSING" && Version)
                // for unit tests using a mocked IWritingService or recovered pre-existing submissions.
                await CompleteAsSucceededAsync(claimed, graded.Response, CancellationToken.None);
                return true;
            }

            // 409 means another worker reclaimed/completed or the job was cancelled while we ran:
            // do not overwrite the winning state or schedule a retry.
            if (graded.HttpStatus == 409)
                return false;

            var isPermanentClientError = graded.HttpStatus is 400 or 403 or 404 or 413 or 422;
            var safeError = SanitizeErrorMessage(graded.Error, isTimeout: false);
            if (isPermanentClientError || claimed.AttemptCount >= claimed.MaxAttempts)
            {
                await CompleteAsFailedAsync(claimed, safeError, CancellationToken.None);
            }
            else
            {
                await ScheduleRetryAsync(claimed, safeError, CancellationToken.None);
            }
            return true;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            await ReleaseLeaseOnShutdownAsync(claimed);
            return false;
        }
        catch (OperationCanceledException)
        {
            // Per-attempt timeout elapsed (not host shutdown).
            var timeoutMsg = "AI grading timed out while processing your essay.";
            if (claimed.AttemptCount >= claimed.MaxAttempts)
                await CompleteAsFailedAsync(claimed, timeoutMsg, CancellationToken.None);
            else
                await ScheduleRetryAsync(claimed, timeoutMsg, CancellationToken.None);
            return true;
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.RequestEntityTooLarge)
        {
            // Retrying an unchanged over-budget payload cannot succeed.
            await CompleteAsFailedAsync(claimed, "Essay request exceeded the AI model token budget.", CancellationToken.None);
            return true;
        }
        catch (AiRateLimitException ex)
        {
            _logger.LogWarning(
                "Async writing grading job {JobId} hit upstream rate limit (429, Retry-After={RetryAfter}s) on attempt {Attempt}/{MaxAttempts}",
                jobId, ex.RetryAfter?.TotalSeconds, claimed.AttemptCount, claimed.MaxAttempts);
            var safeError = SanitizeErrorMessage("429 rate limit", isTimeout: false);
            if (claimed.AttemptCount >= claimed.MaxAttempts)
            {
                await CompleteAsFailedAsync(claimed, safeError, CancellationToken.None);
            }
            else
            {
                var retryDelay = ex.RetryAfter.HasValue
                    ? Math.Clamp((int)Math.Ceiling(ex.RetryAfter.Value.TotalSeconds), 5, 120)
                    : 15;
                await ScheduleRetryAsync(claimed, safeError, CancellationToken.None, overrideBackoffSeconds: retryDelay);
            }
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Async writing grading job {JobId} failed on attempt {Attempt}/{MaxAttempts}",
                jobId, claimed.AttemptCount, claimed.MaxAttempts);

            var safeError = SanitizeErrorMessage(ex.Message, isTimeout: ex is TimeoutException);
            if (claimed.AttemptCount >= claimed.MaxAttempts)
                await CompleteAsFailedAsync(claimed, safeError, CancellationToken.None);
            else
                await ScheduleRetryAsync(claimed, safeError, CancellationToken.None);
            return true;
        }
    }

    private sealed record ClaimedJob(
        Guid Id,
        Guid UserId,
        string RequestJson,
        int AttemptCount,
        int MaxAttempts,
        Guid ClaimVersion);

    private async Task<ClaimedJob?> TryClaimJobAsync(Guid jobId, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WritingDbContext>();
        var now = _clock.GetUtcNow().UtcDateTime;

        var job = await db.WritingGradingJobs.FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job is null)
            return null;

        // Terminal states are never re-claimed.
        if (job.Status is "SUCCEEDED" or "FAILED" or "CANCELLED")
            return null;

        // Idempotency guard: if a prior execution already persisted a WritingSubmission linked to this job
        // (via WritingSubmission.GradingJobId or WritingGradingJob.SubmissionId), finalize the job as
        // SUCCEEDED without invoking AI grading a second time.
        var linkedSubmissionId = job.SubmissionId;
        if (!linkedSubmissionId.HasValue)
        {
            linkedSubmissionId = await db.WritingSubmissions.AsNoTracking()
                .Where(s => s.GradingJobId == jobId)
                .Select(s => (Guid?)s.Id)
                .FirstOrDefaultAsync(ct);
        }

        if (linkedSubmissionId.HasValue)
        {
            var recoveredVersion = Guid.NewGuid();
            if (db.Database.IsRelational())
            {
                await db.WritingGradingJobs
                    .Where(j => j.Id == jobId && j.Version == job.Version)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(j => j.Status, "SUCCEEDED")
                        .SetProperty(j => j.SubmissionId, linkedSubmissionId.Value)
                        .SetProperty(j => j.LeaseUntilUtc, (DateTime?)null)
                        .SetProperty(j => j.NextRetryAtUtc, (DateTime?)null)
                        .SetProperty(j => j.CompletedAt, job.CompletedAt ?? now)
                        .SetProperty(j => j.Version, recoveredVersion), ct);
            }
            else
            {
                job.Status = "SUCCEEDED";
                job.SubmissionId = linkedSubmissionId.Value;
                job.LeaseUntilUtc = null;
                job.NextRetryAtUtc = null;
                job.CompletedAt ??= now;
                job.Version = recoveredVersion;
                await db.SaveChangesAsync(ct);
            }
            return null;
        }

        // Active lease guard: never claim a job currently being processed with an unexpired lease.
        if (job.Status == "PROCESSING" && job.LeaseUntilUtc.HasValue && job.LeaseUntilUtc.Value > now)
            return null;

        // Backoff guard: respect retry delay for PENDING jobs.
        if (job.Status == "PENDING" && job.NextRetryAtUtc.HasValue && job.NextRetryAtUtc.Value > now)
            return null;

        var maxAttempts = job.MaxAttempts > 0 ? job.MaxAttempts : 3;

        // Exhausted retries (e.g. crashed on final attempt and lease expired).
        if (job.AttemptCount >= maxAttempts)
        {
            var failVersion = Guid.NewGuid();
            const string exhaustedMsg = "AI grading exceeded maximum retry attempts after worker interruptions. Please submit again.";
            if (db.Database.IsRelational())
            {
                await db.WritingGradingJobs
                    .Where(j => j.Id == jobId && j.Version == job.Version)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(j => j.Status, "FAILED")
                        .SetProperty(j => j.ErrorMessage, exhaustedMsg)
                        .SetProperty(j => j.LeaseUntilUtc, (DateTime?)null)
                        .SetProperty(j => j.NextRetryAtUtc, (DateTime?)null)
                        .SetProperty(j => j.CompletedAt, now)
                        .SetProperty(j => j.Version, failVersion), ct);
            }
            else
            {
                job.Status = "FAILED";
                job.ErrorMessage = exhaustedMsg;
                job.LeaseUntilUtc = null;
                job.NextRetryAtUtc = null;
                job.CompletedAt = now;
                job.Version = failVersion;
                try { await db.SaveChangesAsync(ct); }
                catch (DbUpdateConcurrencyException) { /* another worker won */ }
            }
            return null;
        }

        var nextAttempt = job.AttemptCount + 1;
        var leaseUntil = now.Add(ProcessingLeaseDuration);
        var claimVersion = Guid.NewGuid();
        var startedAt = job.StartedAt ?? now;

        if (db.Database.IsRelational())
        {
            var claimedRows = await db.WritingGradingJobs
                .Where(j => j.Id == jobId
                    && j.Version == job.Version
                    && j.SubmissionId == null
                    && ((j.Status == "PENDING" && (j.NextRetryAtUtc == null || j.NextRetryAtUtc <= now))
                        || (j.Status == "PROCESSING" && (j.LeaseUntilUtc == null || j.LeaseUntilUtc <= now))))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(j => j.Status, "PROCESSING")
                    .SetProperty(j => j.AttemptCount, nextAttempt)
                    .SetProperty(j => j.StartedAt, startedAt)
                    .SetProperty(j => j.LeaseUntilUtc, leaseUntil)
                    .SetProperty(j => j.NextRetryAtUtc, (DateTime?)null)
                    .SetProperty(j => j.Version, claimVersion), ct);

            if (claimedRows == 0)
                return null;
        }
        else
        {
            job.Status = "PROCESSING";
            job.AttemptCount = nextAttempt;
            job.StartedAt = startedAt;
            job.LeaseUntilUtc = leaseUntil;
            job.NextRetryAtUtc = null;
            job.Version = claimVersion;
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return null;
            }
        }

        return new ClaimedJob(job.Id, job.UserId, job.RequestJson, nextAttempt, maxAttempts, claimVersion);
    }

    private async Task CompleteAsSucceededAsync(ClaimedJob claimed, WritingGradeResponse response, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WritingDbContext>();
        var now = _clock.GetUtcNow().UtcDateTime;
        var resultJson = JsonSerializer.Serialize(response);
        var nextVersion = Guid.NewGuid();

        if (db.Database.IsRelational())
        {
            await db.WritingGradingJobs
                .Where(j => j.Id == claimed.Id && j.Status == "PROCESSING" && j.Version == claimed.ClaimVersion)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(j => j.Status, "SUCCEEDED")
                    .SetProperty(j => j.SubmissionId, response.SubmissionId)
                    .SetProperty(j => j.ResultJson, resultJson)
                    .SetProperty(j => j.ErrorMessage, (string?)null)
                    .SetProperty(j => j.LeaseUntilUtc, (DateTime?)null)
                    .SetProperty(j => j.NextRetryAtUtc, (DateTime?)null)
                    .SetProperty(j => j.CompletedAt, now)
                    .SetProperty(j => j.Version, nextVersion), ct);
            return;
        }

        var job = await db.WritingGradingJobs.FirstOrDefaultAsync(
            j => j.Id == claimed.Id && j.Status == "PROCESSING" && j.Version == claimed.ClaimVersion, ct);
        if (job is null) return;
        job.Status = "SUCCEEDED";
        job.SubmissionId = response.SubmissionId;
        job.ResultJson = resultJson;
        job.ErrorMessage = null;
        job.LeaseUntilUtc = null;
        job.NextRetryAtUtc = null;
        job.CompletedAt = now;
        job.Version = nextVersion;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { /* lease reclaimed by another worker */ }
    }

    private async Task ScheduleRetryAsync(
        ClaimedJob claimed,
        string safeError,
        CancellationToken ct,
        int? overrideBackoffSeconds = null)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WritingDbContext>();
        var now = _clock.GetUtcNow().UtcDateTime;
        var defaultBackoff = Math.Min(60, 5 * (1 << Math.Max(0, claimed.AttemptCount - 1)));
        var backoffSeconds = overrideBackoffSeconds.HasValue
            ? Math.Max(defaultBackoff, Math.Clamp(overrideBackoffSeconds.Value, 1, 120))
            : defaultBackoff;
        var nextRetryAt = now.AddSeconds(backoffSeconds);
        var nextVersion = Guid.NewGuid();

        if (db.Database.IsRelational())
        {
            await db.WritingGradingJobs
                .Where(j => j.Id == claimed.Id && j.Status == "PROCESSING" && j.Version == claimed.ClaimVersion)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(j => j.Status, "PENDING")
                    .SetProperty(j => j.ErrorMessage, safeError)
                    .SetProperty(j => j.LeaseUntilUtc, (DateTime?)null)
                    .SetProperty(j => j.NextRetryAtUtc, nextRetryAt)
                    .SetProperty(j => j.Version, nextVersion), ct);
            return;
        }

        var job = await db.WritingGradingJobs.FirstOrDefaultAsync(
            j => j.Id == claimed.Id && j.Status == "PROCESSING" && j.Version == claimed.ClaimVersion, ct);
        if (job is null) return;
        job.Status = "PENDING";
        job.ErrorMessage = safeError;
        job.LeaseUntilUtc = null;
        job.NextRetryAtUtc = nextRetryAt;
        job.Version = nextVersion;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { }
    }

    private async Task CompleteAsFailedAsync(ClaimedJob claimed, string safeError, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WritingDbContext>();
        var now = _clock.GetUtcNow().UtcDateTime;
        var nextVersion = Guid.NewGuid();

        if (db.Database.IsRelational())
        {
            await db.WritingGradingJobs
                .Where(j => j.Id == claimed.Id && j.Status == "PROCESSING" && j.Version == claimed.ClaimVersion)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(j => j.Status, "FAILED")
                    .SetProperty(j => j.ErrorMessage, safeError)
                    .SetProperty(j => j.LeaseUntilUtc, (DateTime?)null)
                    .SetProperty(j => j.NextRetryAtUtc, (DateTime?)null)
                    .SetProperty(j => j.CompletedAt, now)
                    .SetProperty(j => j.Version, nextVersion), ct);
            return;
        }

        var job = await db.WritingGradingJobs.FirstOrDefaultAsync(
            j => j.Id == claimed.Id && j.Status == "PROCESSING" && j.Version == claimed.ClaimVersion, ct);
        if (job is null) return;
        job.Status = "FAILED";
        job.ErrorMessage = safeError;
        job.LeaseUntilUtc = null;
        job.NextRetryAtUtc = null;
        job.CompletedAt = now;
        job.Version = nextVersion;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { }
    }

    private async Task ReleaseLeaseOnShutdownAsync(ClaimedJob claimed)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<WritingDbContext>();
            var nextVersion = Guid.NewGuid();

            if (db.Database.IsRelational())
            {
                await db.WritingGradingJobs
                    .Where(j => j.Id == claimed.Id && j.Status == "PROCESSING" && j.Version == claimed.ClaimVersion)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(j => j.Status, "PENDING")
                        .SetProperty(j => j.LeaseUntilUtc, (DateTime?)null)
                        .SetProperty(j => j.NextRetryAtUtc, (DateTime?)null)
                        .SetProperty(j => j.Version, nextVersion), CancellationToken.None);
                return;
            }

            var job = await db.WritingGradingJobs.FirstOrDefaultAsync(
                j => j.Id == claimed.Id && j.Status == "PROCESSING" && j.Version == claimed.ClaimVersion,
                CancellationToken.None);
            if (job is null) return;
            job.Status = "PENDING";
            job.LeaseUntilUtc = null;
            job.NextRetryAtUtc = null;
            job.Version = nextVersion;
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not release writing grading lease for job {JobId} on shutdown", claimed.Id);
        }
    }

    private static string SanitizeErrorMessage(string? raw, bool isTimeout)
    {
        if (isTimeout)
            return "AI grading timed out while processing your essay.";
        if (string.IsNullOrWhiteSpace(raw))
            return "AI grading failed temporarily. Please retry.";

        var lower = raw.ToLowerInvariant();
        if (lower.Contains("circuit breaker"))
            return "AI grading service is temporarily paused due to upstream errors. Retrying shortly.";
        if (lower.Contains("429") || lower.Contains("rate limit") || lower.Contains("quota"))
            return "AI grading service is currently rate-limited. Retrying shortly.";
        if (lower.Contains("413") || lower.Contains("payload too large") || lower.Contains("token"))
            return "Essay request exceeded the AI model token budget.";
        if (lower.Contains("503") || lower.Contains("502") || lower.Contains("unavailable") || lower.Contains("http"))
            return "AI grading service is temporarily unavailable. Retrying shortly.";
        if (lower.Contains("exam not found") || lower.Contains("answer is required") || lower.Contains("exceeds maximum length") || lower.Contains("invalid job payload"))
            return raw;

        return "AI grading failed due to an internal processing error.";
    }
}
