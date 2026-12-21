using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.PublicContracts.Events;
using vocabulary_service.Infrastructure.Persistence;

namespace vocabulary_service.Features.RabbitMq;

public class UserErasureRequestedConsumer(
    VocabularyDbContext db,
    ILogger<UserErasureRequestedConsumer> logger) : IConsumer<UserErasureRequestedEvent>
{
    public async Task Consume(ConsumeContext<UserErasureRequestedEvent> context)
    {
        var userId = context.Message.UserId;
        var ct = context.CancellationToken;

        var reviewLogs = await db.ReviewLogs.Where(x => x.UserId == userId).ToListAsync(ct);
        if (reviewLogs.Count > 0)
            db.ReviewLogs.RemoveRange(reviewLogs);

        var cardReviews = await db.UserCardReviews.Where(x => x.UserId == userId).ToListAsync(ct);
        if (cardReviews.Count > 0)
            db.UserCardReviews.RemoveRange(cardReviews);

        var userDecks = await db.UserDecks.Where(x => x.UserId == userId).ToListAsync(ct);
        if (userDecks.Count > 0)
            db.UserDecks.RemoveRange(userDecks);

        var ownedDecks = await db.Decks.Where(x => x.UserId == userId).ToListAsync(ct);
        if (ownedDecks.Count > 0)
            db.Decks.RemoveRange(ownedDecks);

        if (reviewLogs.Count > 0 || cardReviews.Count > 0 || userDecks.Count > 0 || ownedDecks.Count > 0)
            await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Processed UserErasureRequestedEvent {EventId} for user {UserId}: removed {Logs} logs, {Reviews} reviews, {UserDecks} subscriptions, {Decks} owned decks",
            context.Message.EventId, userId, reviewLogs.Count, cardReviews.Count, userDecks.Count, ownedDecks.Count);
    }
}
