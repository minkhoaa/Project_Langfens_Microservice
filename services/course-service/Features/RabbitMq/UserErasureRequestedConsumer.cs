using course_service.Infrastructure;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.PublicContracts.Events;

namespace course_service.Features.RabbitMq;

public class UserErasureRequestedConsumer(
    CourseDbContext db,
    ILogger<UserErasureRequestedConsumer> logger) : IConsumer<UserErasureRequestedEvent>
{
    public async Task Consume(ConsumeContext<UserErasureRequestedEvent> context)
    {
        var userId = context.Message.UserId;
        var ct = context.CancellationToken;

        var completions = await db.LessonCompletions
            .Where(x => x.UserId == userId)
            .ToListAsync(ct);
        if (completions.Count > 0)
            db.LessonCompletions.RemoveRange(completions);

        var enrollments = await db.Enrollments
            .Where(x => x.UserId == userId)
            .ToListAsync(ct);
        if (enrollments.Count > 0)
            db.Enrollments.RemoveRange(enrollments);

        if (completions.Count > 0 || enrollments.Count > 0)
            await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Processed UserErasureRequestedEvent {EventId} for user {UserId}: removed {Completions} completions, {Enrollments} enrollments",
            context.Message.EventId, userId, completions.Count, enrollments.Count);
    }
}
