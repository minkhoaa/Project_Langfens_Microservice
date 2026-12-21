using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.PublicContracts.Events;
using writing_service.Infrastructure.Persistence;

namespace writing_service.Features.RabbitMq;

public class UserErasureRequestedConsumer : IConsumer<UserErasureRequestedEvent>
{
    private readonly WritingDbContext _db;
    private readonly ILogger<UserErasureRequestedConsumer> _logger;

    public UserErasureRequestedConsumer(
        WritingDbContext db,
        ILogger<UserErasureRequestedConsumer> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<UserErasureRequestedEvent> context)
    {
        var userId = context.Message.UserId;
        var ct = context.CancellationToken;

        var jobs = await _db.WritingGradingJobs
            .Where(j => j.UserId == userId)
            .ToListAsync(ct);
        if (jobs.Count > 0)
            _db.WritingGradingJobs.RemoveRange(jobs);

        var submissions = await _db.WritingSubmissions
            .Include(s => s.WritingEvaluations)
            .Where(s => s.UserId == userId)
            .ToListAsync(ct);

        var evalCount = 0;
        foreach (var submission in submissions)
        {
            if (submission.WritingEvaluations.Count > 0)
            {
                evalCount += submission.WritingEvaluations.Count;
                _db.WritingEvaluations.RemoveRange(submission.WritingEvaluations);
            }
        }
        if (submissions.Count > 0)
            _db.WritingSubmissions.RemoveRange(submissions);

        await _db.SaveChangesAsync(ct);
        _logger.LogInformation(
            "Erased writing data for UserId={UserId}: submissions={Submissions}, evaluations={Evaluations}, jobs={Jobs}",
            userId, submissions.Count, evalCount, jobs.Count);
    }
}
