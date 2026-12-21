using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using writing_service.Contracts;
using writing_service.Features.Service.User;
using writing_service.Infrastructure.Persistence;

namespace writing_service.Features.Helper;

public class WritingGradingJobWorker : BackgroundService
{
    private readonly WritingGradingJobQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<WritingGradingJobWorker> _logger;

    public WritingGradingJobWorker(
        WritingGradingJobQueue queue,
        IServiceScopeFactory scopeFactory,
        ILogger<WritingGradingJobWorker> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var jobId in _queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<WritingDbContext>();
                var writingService = scope.ServiceProvider.GetRequiredService<IWritingService>();

                var job = await db.WritingGradingJobs.FirstOrDefaultAsync(j => j.Id == jobId, stoppingToken);
                if (job is null) continue;

                job.Status = "PROCESSING";
                job.StartedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(stoppingToken);

                var request = JsonSerializer.Deserialize<WritingSubmissionRequest>(job.RequestJson);
                if (request is null)
                {
                    job.Status = "FAILED";
                    job.ErrorMessage = "Invalid job payload";
                    job.CompletedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync(stoppingToken);
                    continue;
                }

                var graded = await writingService.ExecuteGradingForUserAsync(job.UserId, request, stoppingToken);
                if (!graded.Success || graded.Response is null)
                {
                    job.Status = "FAILED";
                    job.ErrorMessage = graded.Error ?? "Grading failed";
                    job.CompletedAt = DateTime.UtcNow;
                }
                else
                {
                    job.Status = "SUCCEEDED";
                    job.SubmissionId = graded.Response.SubmissionId;
                    job.ResultJson = JsonSerializer.Serialize(graded.Response);
                    job.CompletedAt = DateTime.UtcNow;
                }
                await db.SaveChangesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Async writing grading job {JobId} failed", jobId);
                try
                {
                    using var errScope = _scopeFactory.CreateScope();
                    var db = errScope.ServiceProvider.GetRequiredService<WritingDbContext>();
                    var job = await db.WritingGradingJobs.FirstOrDefaultAsync(j => j.Id == jobId, CancellationToken.None);
                    if (job is not null)
                    {
                        job.Status = "FAILED";
                        job.ErrorMessage = ex.Message;
                        job.CompletedAt = DateTime.UtcNow;
                        await db.SaveChangesAsync(CancellationToken.None);
                    }
                }
                catch (Exception saveEx)
                {
                    _logger.LogError(saveEx, "Failed to persist error status for job {JobId}", jobId);
                }
            }
        }
    }
}
