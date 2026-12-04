using gamification_service.Domains.Entities;
using gamification_service.Infrastructure.Persistence;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.PublicContracts.Events;

namespace gamification_service.Features.Consumers;

public class UserCreatedConsumer : IConsumer<UserCreatedEvent>
{
    private readonly GamificationDbContext _context;
    private readonly INotificationService _notificationService;

    public UserCreatedConsumer(GamificationDbContext context, INotificationService notificationService)
    {
        _context = context;
        _notificationService = notificationService;
    }

    public async Task Consume(ConsumeContext<UserCreatedEvent> context)
    {
        var msg = context.Message;
        var token = context.CancellationToken;

        // Create initial user stats if not exists
        var existingStats = await _context.UserStats.FirstOrDefaultAsync(x => x.UserId == msg.UserId, token);
        if (existingStats == null)
        {
            var stats = new UserStats
            {
                Id = Guid.NewGuid(),
                UserId = msg.UserId,
                DisplayName = UserStats.SanitizeDisplayName(msg.Email),
                TotalXp = 0,
                Level = 1,
                CurrentStreak = 0,
                LongestStreak = 0,
                TotalTestsCompleted = 0,
                TotalCardsReviewed = 0,
                TotalLessonsCompleted = 0,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            _context.UserStats.Add(stats);
            await _context.SaveChangesAsync(token);
        }

        // Send welcome notification
        await _notificationService.CreateNotification(
            msg.UserId,
            Notification.Types.Welcome,
            "Welcome to Langfens!",
            "Welcome to the Langfens IELTS learning community! Start your IELTS preparation journey today.",
            $"{{\"email\":\"{msg.Email}\",\"joinedAt\":\"{msg.CreatedAt:O}\"}}"
        );

        // Send first tip notification
        await _notificationService.CreateNotification(
            msg.UserId,
            Notification.Types.StudyReminder,
            "Study Tip",
            "Take the Placement Test to assess your current IELTS level and unlock a personalized study plan.",
            null
        );
    }
}
