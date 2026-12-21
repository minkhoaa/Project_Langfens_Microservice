using gamification_service.Infrastructure.Persistence;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.PublicContracts.Events;

namespace gamification_service.Features.Consumers;

public class UserErasureRequestedConsumer(
    GamificationDbContext db,
    ILogger<UserErasureRequestedConsumer> logger) : IConsumer<UserErasureRequestedEvent>
{
    public async Task Consume(ConsumeContext<UserErasureRequestedEvent> context)
    {
        var userId = context.Message.UserId;
        var ct = context.CancellationToken;

        var xp = await db.XpTransactions.Where(x => x.UserId == userId).ToListAsync(ct);
        if (xp.Count > 0) db.XpTransactions.RemoveRange(xp);

        var achievements = await db.UserAchievements.Where(x => x.UserId == userId).ToListAsync(ct);
        if (achievements.Count > 0) db.UserAchievements.RemoveRange(achievements);

        var notifications = await db.Notifications.Where(x => x.UserId == userId).ToListAsync(ct);
        if (notifications.Count > 0) db.Notifications.RemoveRange(notifications);

        var notifSettings = await db.UserNotificationSettings.Where(x => x.UserId == userId).ToListAsync(ct);
        if (notifSettings.Count > 0) db.UserNotificationSettings.RemoveRange(notifSettings);

        var stats = await db.UserStats.Where(x => x.UserId == userId).ToListAsync(ct);
        if (stats.Count > 0) db.UserStats.RemoveRange(stats);

        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Processed UserErasureRequestedEvent {EventId} for user {UserId}: removed {XpCount} xp transactions, {NotifCount} notifications, {StatsCount} stats",
            context.Message.EventId, userId, xp.Count, notifications.Count, stats.Count);
    }
}
