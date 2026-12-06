using System.Globalization;
using gamification_service.Domains.Entities;
using gamification_service.Infrastructure.Persistence;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.PublicContracts.Events;

namespace gamification_service.Features.Consumers;

public class LearningActivityCompletedConsumer : IConsumer<LearningActivityCompletedEvent>
{
    private readonly GamificationDbContext _context;
    private readonly INotificationService _notificationService;

    public LearningActivityCompletedConsumer(
        GamificationDbContext context,
        INotificationService notificationService)
    {
        _context = context;
        _notificationService = notificationService;
    }

    public async Task Consume(ConsumeContext<LearningActivityCompletedEvent> context)
    {
        var msg = context.Message;
        var token = context.CancellationToken;
        var activityType = string.IsNullOrWhiteSpace(msg.ActivityType) ? "ACTIVITY" : msg.ActivityType.Trim().ToUpperInvariant();
        var sourceId = msg.SourceId != Guid.Empty ? $"{activityType}:{msg.SourceId}" : msg.EventId.ToString();

        var alreadyProcessed = await _context.XpTransactions
            .AsNoTracking()
            .AnyAsync(x => x.UserId == msg.UserId && x.Source == XpSource.LearningActivityCompleted && x.SourceId == sourceId, token);
        if (alreadyProcessed)
        {
            return;
        }

        var skillUpper = (msg.Skill ?? string.Empty).Trim().ToUpperInvariant();
        var xp = (skillUpper, activityType) switch
        {
            ("WRITING", _) => XpRewards.WritingTest,
            ("SPEAKING", var at) when at.Contains("ROLEPLAY", StringComparison.Ordinal) => XpRewards.RoleplaySession,
            ("SPEAKING", _) => XpRewards.SpeakingTest,
            ("PRONUNCIATION", _) => XpRewards.PronunciationPractice,
            ("GRAMMAR", _) => XpRewards.GrammarDrill,
            _ when activityType.Contains("ROLEPLAY", StringComparison.Ordinal) => XpRewards.RoleplaySession,
            _ when activityType.Contains("PRONUNCIATION", StringComparison.Ordinal) => XpRewards.PronunciationPractice,
            _ => XpRewards.DefaultActivity
        };

        var stats = await GetOrCreateUserStats(msg.UserId, token);
        var previousLevel = stats.Level;
        var previousStreak = stats.CurrentStreak;

        if (skillUpper is "WRITING" or "SPEAKING" && !activityType.Contains("ROLEPLAY", StringComparison.Ordinal))
        {
            stats.TotalTestsCompleted++;
        }

        stats.TotalXp += xp;
        stats.Level = UserStats.CalculateLevel(stats.TotalXp);
        stats.UpdatedAt = DateTime.UtcNow;

        RecordActivity(stats);

        _context.XpTransactions.Add(new XpTransaction
        {
            Id = Guid.NewGuid(),
            UserId = msg.UserId,
            Amount = xp,
            Source = XpSource.LearningActivityCompleted,
            SourceId = sourceId,
            CreatedAt = DateTime.UtcNow
        });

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
                .AnyAsync(x => x.UserId == msg.UserId && x.Source == XpSource.LearningActivityCompleted && x.SourceId == sourceId, token))
                return;
            throw;
        }

        var skillDisplay = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(
            (string.IsNullOrWhiteSpace(msg.Skill) ? "Practice" : msg.Skill).ToLowerInvariant());
        var scoreSuffix = msg.Score.HasValue && msg.Score.Value > 0
            ? skillUpper == "PRONUNCIATION"
                ? FormattableString.Invariant($" (Score: {Math.Round(msg.Score.Value <= 1.0 ? msg.Score.Value * 100.0 : msg.Score.Value):0}%)")
                : FormattableString.Invariant($" (Score: {msg.Score.Value:0.0})")
            : string.Empty;

        await _notificationService.CreateNotification(
            msg.UserId,
            Notification.Types.TestCompleted,
            $"{skillDisplay} Practice Completed!",
            $"You earned +{xp} XP for completing {skillDisplay} practice{scoreSuffix}.",
            FormattableString.Invariant($"{{\"sourceId\":\"{msg.SourceId}\",\"skill\":\"{skillUpper}\",\"activityType\":\"{activityType}\",\"xp\":{xp}}}")
        );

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
}
