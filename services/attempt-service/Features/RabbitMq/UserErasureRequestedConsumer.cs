using attempt_service.Infrastructure.Persistence;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.PublicContracts.Events;

namespace attempt_service.Features.RabbitMq;

public class UserErasureRequestedConsumer(
    AttemptDbContext db,
    ILogger<UserErasureRequestedConsumer> logger) : IConsumer<UserErasureRequestedEvent>
{
    public async Task Consume(ConsumeContext<UserErasureRequestedEvent> context)
    {
        var userId = context.Message.UserId;
        var ct = context.CancellationToken;

        var placements = await db.PlacementResults.Where(x => x.UserId == userId).ToListAsync(ct);
        if (placements.Count > 0) db.PlacementResults.RemoveRange(placements);

        var attempts = await db.Attempts.Include(a => a.Answers).Where(x => x.UserId == userId).ToListAsync(ct);
        if (attempts.Count > 0) db.Attempts.RemoveRange(attempts);

        var goals = await db.StudyGoals.Where(x => x.UserId == userId).ToListAsync(ct);
        if (goals.Count > 0) db.StudyGoals.RemoveRange(goals);

        var bookmarks = await db.QuestionBookmarks.Where(x => x.UserId == userId).ToListAsync(ct);
        if (bookmarks.Count > 0) db.QuestionBookmarks.RemoveRange(bookmarks);

        var notes = await db.Notes.Where(x => x.UserId == userId).ToListAsync(ct);
        if (notes.Count > 0) db.Notes.RemoveRange(notes);

        var activities = await db.LearnerActivities.Where(x => x.UserId == userId).ToListAsync(ct);
        if (activities.Count > 0) db.LearnerActivities.RemoveRange(activities);

        var profiles = await db.LearnerDiagnosticProfiles.Where(x => x.UserId == userId).ToListAsync(ct);
        if (profiles.Count > 0) db.LearnerDiagnosticProfiles.RemoveRange(profiles);

        var snapshots = await db.LearnerSkillSnapshots.Where(x => x.UserId == userId).ToListAsync(ct);
        if (snapshots.Count > 0) db.LearnerSkillSnapshots.RemoveRange(snapshots);

        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Processed UserErasureRequestedEvent {EventId} for user {UserId}: removed {Attempts} attempts, {Placements} placements, {Activities} activities",
            context.Message.EventId, userId, attempts.Count, placements.Count, activities.Count);
    }
}
