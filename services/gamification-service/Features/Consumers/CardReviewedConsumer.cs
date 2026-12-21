using gamification_service.Domains.Entities;
using gamification_service.Infrastructure.Persistence;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.PublicContracts.Events;

namespace gamification_service.Features.Consumers;

public class CardReviewedConsumer : IConsumer<CardReviewedEvent>
{
    private readonly GamificationDbContext _context;
    private readonly INotificationService _notificationService;

    public CardReviewedConsumer(GamificationDbContext context, INotificationService notificationService)
    {
        _context = context;
        _notificationService = notificationService;
    }

    public async Task Consume(ConsumeContext<CardReviewedEvent> context)
    {
        var msg = context.Message;
        var token = context.CancellationToken;
        var sourceId = msg.ReviewId.HasValue && msg.ReviewId.Value != Guid.Empty
            ? msg.ReviewId.Value.ToString()
            : msg.CardId.ToString();

        var alreadyProcessed = await _context.XpTransactions
            .AsNoTracking()
            .AnyAsync(x => x.UserId == msg.UserId && x.Source == XpSource.CardReviewed && x.SourceId == sourceId, token);
        if (alreadyProcessed)
        {
            return;
        }

        var xp = msg.IsCorrect ? XpRewards.CardReviewedCorrect : XpRewards.CardReviewedWrong;

        var stats = await GetOrCreateUserStats(msg.UserId, token);
        var previousLevel = stats.Level;
        var previousStreak = stats.CurrentStreak;
        
        stats.TotalCardsReviewed++;
        stats.TotalXp += xp;
        stats.Level = UserStats.CalculateLevel(stats.TotalXp);
        stats.UpdatedAt = DateTime.UtcNow;

        // Record activity
        RecordActivity(stats);

        _context.XpTransactions.Add(new XpTransaction
        {
            Id = Guid.NewGuid(),
            UserId = msg.UserId,
            Amount = xp,
            Source = XpSource.CardReviewed,
            SourceId = sourceId,
            CreatedAt = DateTime.UtcNow
        });

        // Check vocabulary achievements
        var newAchievements = await CheckVocabAchievements(msg.UserId, stats, token);

        try
        {
            await _context.SaveChangesAsync(token);
        }
        catch (DbUpdateException)
        {
            if (_context.Database.CurrentTransaction != null)
                throw;

            _context.ChangeTracker.Clear();
            if (await _context.XpTransactions.AsNoTracking()
                .AnyAsync(x => x.UserId == msg.UserId && x.Source == XpSource.CardReviewed && x.SourceId == sourceId, token))
                return;
            throw;
        }

        // === NOTIFICATION TRIGGERS ===

        // 1. Level up notification
        if (stats.Level > previousLevel)
        {
            await _notificationService.CreateNotification(
                msg.UserId,
                Notification.Types.LevelUp,
                $"Level {stats.Level} Reached!",
                $"Congratulations! You earned enough XP to reach Level {stats.Level}. Keep studying to unlock new milestones!",
                $"{{\"level\":{stats.Level},\"totalXp\":{stats.TotalXp}}}"
            );
        }

        // 2. Achievement notifications
        foreach (var achievement in newAchievements)
        {
            await _notificationService.CreateNotification(
                msg.UserId,
                Notification.Types.Achievement,
                $"Achievement Unlocked: {achievement.Title}",
                $"You unlocked the \"{achievement.Title}\" achievement! {achievement.Description}",
                $"{{\"achievementId\":\"{achievement.Id}\",\"slug\":\"{achievement.Slug}\",\"xpReward\":{achievement.XpReward}}}"
            );
        }

        // 3. Streak milestone notifications
        var streakMilestones = new[] { 7, 14, 30, 60, 100 };
        if (stats.CurrentStreak != previousStreak && streakMilestones.Contains(stats.CurrentStreak))
        {
            await _notificationService.CreateNotification(
                msg.UserId,
                Notification.Types.Streak,
                $"{stats.CurrentStreak}-Day Streak!",
                $"Awesome work! You have studied for {stats.CurrentStreak} consecutive days. Keep your momentum going!",
                $"{{\"streak\":{stats.CurrentStreak}}}"
            );
        }

        // 4. Vocabulary milestone notifications (every 50 cards)
        var vocabMilestones = new[] { 50, 100, 250, 500, 1000 };
        if (vocabMilestones.Contains(stats.TotalCardsReviewed))
        {
            await _notificationService.CreateNotification(
                msg.UserId,
                Notification.Types.Achievement,
                $"Vocabulary Milestone: {stats.TotalCardsReviewed} Cards!",
                $"You have reviewed {stats.TotalCardsReviewed} vocabulary cards. Your lexical range is growing steadily!",
                $"{{\"totalCardsReviewed\":{stats.TotalCardsReviewed}}}"
            );
        }
    }

    private async Task<UserStats> GetOrCreateUserStats(Guid userId, CancellationToken token)
    {
        var stats = await _context.UserStats.FirstOrDefaultAsync(x => x.UserId == userId, token);
        if (stats == null)
        {
            stats = new UserStats { Id = Guid.NewGuid(), UserId = userId };
            _context.UserStats.Add(stats);
        }
        return stats;
    }

    private static void RecordActivity(UserStats stats)
    {
        var today = DateTime.UtcNow.Date;
        var lastActivity = stats.LastActivityDate?.Date;

        if (lastActivity != today)
        {
            if (lastActivity == today.AddDays(-1))
            {
                stats.CurrentStreak++;
            }
            else
            {
                stats.CurrentStreak = 1;
            }
            if (stats.CurrentStreak > stats.LongestStreak)
                stats.LongestStreak = stats.CurrentStreak;
            stats.LastActivityDate = today;
        }
    }

    private async Task<List<Achievement>> CheckVocabAchievements(Guid userId, UserStats stats, CancellationToken token)
    {
        var newlyUnlocked = new List<Achievement>();
        
        var achievements = await _context.Achievements
            .Where(a => a.Category == AchievementCategory.Vocabulary)
            .ToListAsync(token);

        var unlocked = await _context.UserAchievements
            .Where(x => x.UserId == userId)
            .Select(x => x.AchievementId)
            .ToListAsync(token);

        foreach (var achievement in achievements.Where(a => !unlocked.Contains(a.Id)))
        {
            if (stats.TotalCardsReviewed >= achievement.RequiredValue)
            {
                _context.UserAchievements.Add(new UserAchievement
                {
                    Id = Guid.NewGuid(),
                    UserId = userId,
                    AchievementId = achievement.Id,
                    UnlockedAt = DateTime.UtcNow
                });

                stats.TotalXp += achievement.XpReward;
                stats.Level = UserStats.CalculateLevel(stats.TotalXp);
                _context.XpTransactions.Add(new XpTransaction
                {
                    Id = Guid.NewGuid(),
                    UserId = userId,
                    Amount = achievement.XpReward,
                    Source = XpSource.AchievementUnlocked,
                    SourceId = achievement.Slug,
                    CreatedAt = DateTime.UtcNow
                });
                
                newlyUnlocked.Add(achievement);
            }
        }
        
        return newlyUnlocked;
    }
}
