using System.Globalization;
using gamification_service.Domains.Entities;
using gamification_service.Infrastructure.Persistence;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.PublicContracts.Events;

namespace gamification_service.Features.Consumers;

public class AttemptCompletedConsumer : IConsumer<AttemptCompletedEvent>
{
    private readonly GamificationDbContext _context;
    private readonly INotificationService _notificationService;

    public AttemptCompletedConsumer(
        GamificationDbContext context,
        INotificationService notificationService)
    {
        _context = context;
        _notificationService = notificationService;
    }

    public async Task Consume(ConsumeContext<AttemptCompletedEvent> context)
    {
        var msg = context.Message;
        var token = context.CancellationToken;
        var sourceId = msg.AttemptId.ToString();

        var alreadyProcessed = await _context.XpTransactions
            .AsNoTracking()
            .AnyAsync(x => x.UserId == msg.UserId && x.Source == XpSource.TestCompleted && x.SourceId == sourceId, token);
        if (alreadyProcessed)
        {
            return;
        }

        // Determine XP based on skill
        var xp = msg.Skill?.ToUpperInvariant() switch
        {
            "WRITING" => XpRewards.WritingTest,
            "SPEAKING" => XpRewards.SpeakingTest,
            "LISTENING" => XpRewards.ListeningTest,
            "READING" => XpRewards.ReadingTest,
            _ => XpRewards.ReadingTest
        };

        // Update user stats
        var stats = await GetOrCreateUserStats(msg.UserId, token);
        var previousLevel = stats.Level;
        var previousStreak = stats.CurrentStreak;

        stats.TotalTestsCompleted++;
        stats.TotalXp += xp;
        stats.Level = UserStats.CalculateLevel(stats.TotalXp);
        stats.UpdatedAt = DateTime.UtcNow;

        // Record activity for streak
        RecordActivity(stats);

        // Add XP transaction
        _context.XpTransactions.Add(new XpTransaction
        {
            Id = Guid.NewGuid(),
            UserId = msg.UserId,
            Amount = xp,
            Source = XpSource.TestCompleted,
            SourceId = sourceId,
            CreatedAt = DateTime.UtcNow
        });

        // Check achievements
        var newAchievements = await CheckTestAchievements(msg.UserId, stats, token);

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
                .AnyAsync(x => x.UserId == msg.UserId && x.Source == XpSource.TestCompleted && x.SourceId == sourceId, token))
                return;
            throw;
        }

        // === NOTIFICATION TRIGGERS ===

        // 1. Test completed notification
        var skillName = string.IsNullOrWhiteSpace(msg.Skill) ? "Reading" : msg.Skill;
        var skillDisplay = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(skillName.ToLowerInvariant());
        var isBandSkill = skillName.Equals("WRITING", StringComparison.OrdinalIgnoreCase)
            || skillName.Equals("SPEAKING", StringComparison.OrdinalIgnoreCase)
            || skillName.Equals("PLACEMENT", StringComparison.OrdinalIgnoreCase);

        var countDisplay = Math.Abs(msg.Score - Math.Round(msg.Score)) < 1e-9
            ? ((int)Math.Round(msg.Score)).ToString(CultureInfo.InvariantCulture)
            : msg.Score.ToString("0.0", CultureInfo.InvariantCulture);

        var scoreSummary = isBandSkill
            ? (msg.Score > 0 ? $"Band {msg.Score.ToString("0.0", CultureInfo.InvariantCulture)}" : "completed")
            : $"{countDisplay} {(Math.Abs(msg.Score - 1.0) < 1e-9 ? "correct answer" : "correct answers")}";

        // PLACEMENT completion carries the objective correct count, not its overall band.
        // Grammar also allows an optional later manual review after initial completion.
        // Neither should advertise an immutable final score in a completion notification.
        var isRevisionableScore = skillName.Equals("PLACEMENT", StringComparison.OrdinalIgnoreCase)
            || skillName.Equals("GRAMMAR", StringComparison.OrdinalIgnoreCase);
        var completionMessage = isRevisionableScore
            ? $"You completed your {skillDisplay} test. Open your result for the latest score. Keep up the great work!"
            : isBandSkill && msg.Score <= 0
                ? $"Your {skillDisplay} test is {scoreSummary}. Keep up the great work!"
                : $"You completed your {skillDisplay} test with {scoreSummary}. Keep up the great work!";

        await _notificationService.CreateNotification(
            msg.UserId,
            Notification.Types.TestCompleted,
            "Test Completed!",
            completionMessage,
            FormattableString.Invariant($"{{\"attemptId\":\"{msg.AttemptId}\",\"skill\":\"{skillName}\",\"score\":{msg.Score}}}")
        );

        // 2. Level up notification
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

        // 3. Achievement notifications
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

        // 4. Streak milestone notifications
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

    private async Task<List<Achievement>> CheckTestAchievements(Guid userId, UserStats stats, CancellationToken token)
    {
        var newlyUnlocked = new List<Achievement>();
        
        var testAchievements = await _context.Achievements
            .Where(a => a.Category == AchievementCategory.Test)
            .ToListAsync(token);

        var unlocked = await _context.UserAchievements
            .Where(x => x.UserId == userId)
            .Select(x => x.AchievementId)
            .ToListAsync(token);

        foreach (var achievement in testAchievements.Where(a => !unlocked.Contains(a.Id)))
        {
            if (stats.TotalTestsCompleted >= achievement.RequiredValue)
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
