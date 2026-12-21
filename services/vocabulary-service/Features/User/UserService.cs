using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.FlashCard;
using Shared.PublicContracts.Events;
using vocabulary_service.Application.Helper;
using vocabulary_service.Contracts.User;
using vocabulary_service.Domains.Entities;
using vocabulary_service.Infrastructure.Persistence;

namespace vocabulary_service.Features.User;

public interface IUserService
{
    Task<IResult> SubscribeDecks(Guid deckId, Guid userId, CancellationToken token);
    Task<IResult> UnsubscribeDeck(Guid deckId, Guid userId, CancellationToken token);
    Task<IResult> GetSubscribedDeck(Guid userId, CancellationToken token);
    Task<IResult> GetUserDeck(Guid userId, CancellationToken token);
    
    Task<IResult> GetDueFlashcard(Guid userId, CancellationToken token, int limit = 20);

    Task<IResult> ReviewFlashcard(Guid userId, Guid cardId, ReviewRequest request, CancellationToken token);
    Task<IResult> GetFlashcardProgress(Guid userId, CancellationToken token);
}

public class UserService(
    VocabularyDbContext context,
    IPublishEndpoint publishEndpoint,
    ILogger<UserService> logger,
    IHttpContextAccessor? httpContextAccessor = null) : IUserService
{
    private bool IsAuthorizedForUser(Guid targetUserId)
    {
        var principal = httpContextAccessor?.HttpContext?.User;
        if (principal?.Identity?.IsAuthenticated != true)
            return false;

        return principal.IsOwnerOrAdmin(targetUserId);
    }

    public async Task<IResult> SubscribeDecks(Guid deckId, Guid userId, CancellationToken token)
    {
        if (!IsAuthorizedForUser(userId))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        var exists = await context.Decks.AsNoTracking().Where(a => a.Id == deckId)
            .Select(x => new { x.Id, x.Title, x.DescriptionMd, x.Status, x.UserId }).FirstOrDefaultAsync(token);
        if (exists == null) return Results.NotFound();
        if (exists.Status != FlashCardStatus.Published && exists.UserId != userId)
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        var sub = await context.UserDecks.FirstOrDefaultAsync(x => x.UserId == userId && x.DeckId == deckId, token);
        if (sub is null)
        {
            sub = new UserDeck
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                DeckId = deckId,
                Status = "ACTIVE",
                SubscribeAt = DateTime.UtcNow
            };
            context.UserDecks.Add(sub);
        }
        else if (sub.Status != "ACTIVE")
        {
            sub.Status = "ACTIVE";
        }
        await context.SaveChangesAsync(token);
        return Results.Ok(new SubscribeResponse(sub.Id, sub.DeckId, exists.Title, sub.Status));
    }

    public async Task<IResult> UnsubscribeDeck(Guid deckId, Guid userId, CancellationToken token)
    {
        if (!IsAuthorizedForUser(userId))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        var sub = await context.UserDecks
            .FirstOrDefaultAsync(x => x.UserId == userId && x.DeckId == deckId, token);
        if (sub is null)
            return Results.NotFound(new ApiResultDto(false, "Subscription not found", null!));

        context.UserDecks.Remove(sub);
        await context.SaveChangesAsync(token);
        return Results.Ok(new ApiResultDto(true, "Unsubscribed successfully", null!));
    }

    private sealed record DeckStats(int CardCount, int DueCount, int MasteredCount, int Mastery, DateTime? LastStudied);

    private async Task<Dictionary<Guid, DeckStats>> LoadDeckStatsAsync(
        Guid userId,
        IReadOnlyCollection<Guid> deckIds,
        CancellationToken token)
    {
        if (deckIds.Count == 0)
            return [];

        var today = DateTime.UtcNow.Date;
        var cardCounts = await context.Cards.AsNoTracking()
            .Where(c => deckIds.Contains(c.DeckId))
            .GroupBy(c => c.DeckId)
            .Select(g => new { DeckId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.DeckId, x => x.Count, token);

        var reviews = await context.UserCardReviews.AsNoTracking()
            .Join(context.Cards.AsNoTracking(), r => r.CardId, c => c.Id, (r, c) => new { r, c.DeckId })
            .Where(x => x.r.UserId == userId && deckIds.Contains(x.DeckId))
            .Select(x => new { x.DeckId, x.r.Repetition, x.r.DueAt, x.r.LastReviewedAt })
            .ToListAsync(token);

        var reviewsByDeck = reviews.GroupBy(x => x.DeckId).ToDictionary(g => g.Key, g => g.ToList());
        var result = new Dictionary<Guid, DeckStats>(deckIds.Count);
        foreach (var deckId in deckIds)
        {
            cardCounts.TryGetValue(deckId, out var total);
            reviewsByDeck.TryGetValue(deckId, out var deckReviews);
            var reviewedCount = deckReviews?.Count ?? 0;
            var reviewedDueCount = deckReviews?.Count(r => r.DueAt <= today) ?? 0;
            var dueCount = Math.Max(0, total - reviewedCount) + reviewedDueCount;
            var masteredCount = deckReviews?.Count(r => r.Repetition >= 1) ?? 0;
            var mastery = total == 0 ? 0 : (int)Math.Round(masteredCount * 100.0 / total);
            var lastStudied = deckReviews?.Max(r => r.LastReviewedAt);
            result[deckId] = new DeckStats(total, dueCount, masteredCount, mastery, lastStudied);
        }
        return result;
    }

    public async Task<IResult> GetSubscribedDeck(Guid userId, CancellationToken token)
    {
        if (!IsAuthorizedForUser(userId))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        try
        {
            var rows = await context.UserDecks.AsNoTracking()
                .Where(x => x.UserId == userId && x.Status == UserDeckStatus.Active)
                .Select(x => new
                {
                    SubscriptionId = x.Id,
                    DeckId = x.DeckId,
                    Title = x.Deck.Title,
                    Slug = x.Deck.Slug,
                    DescriptionMd = x.Deck.DescriptionMd,
                    Category = x.Deck.Category,
                    x.Status,
                    x.SubscribeAt
                }).ToListAsync(token);

            var stats = await LoadDeckStatsAsync(userId, rows.Select(r => r.DeckId).Distinct().ToList(), token);
            var subscribedDeck = rows.Select(x =>
            {
                stats.TryGetValue(x.DeckId, out var s);
                return new
                {
                    x.SubscriptionId,
                    deckId = x.DeckId,
                    title = x.Title,
                    slug = x.Slug,
                    descriptionMd = x.DescriptionMd,
                    category = x.Category,
                    x.Status,
                    x.SubscribeAt,
                    cardCount = s?.CardCount ?? 0,
                    dueCount = s?.DueCount ?? 0,
                    masteredCount = s?.MasteredCount ?? 0,
                    mastery = s?.Mastery ?? 0,
                    lastStudied = s?.LastStudied
                };
            }).ToList();
            return Results.Ok(new ApiResultDto(true, "Success", subscribedDeck));
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to get subscribed decks for user {UserId}", userId);
            return Results.BadRequest(new ApiResultDto(false, "An error occurred", null!));
        }
    }

    public async Task<IResult> GetUserDeck(Guid userId, CancellationToken token)
    {
        if (!IsAuthorizedForUser(userId))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        try
        {
            var rows = await context.Decks.AsNoTracking()
                .Where(x => x.UserId == userId)
                .Select(x => new
                {
                    x.Id,
                    x.UserId,
                    x.Title,
                    x.Slug,
                    x.DescriptionMd,
                    x.Status,
                    x.Category,
                    x.CreatedAt,
                    x.UpdatedAt,
                }).ToListAsync(token);

            var stats = await LoadDeckStatsAsync(userId, rows.Select(r => r.Id).ToList(), token);
            var userDecks = rows.Select(x =>
            {
                stats.TryGetValue(x.Id, out var s);
                return new
                {
                    x.Id,
                    x.UserId,
                    x.Title,
                    x.Slug,
                    x.DescriptionMd,
                    x.Status,
                    x.Category,
                    x.CreatedAt,
                    x.UpdatedAt,
                    cardCount = s?.CardCount ?? 0,
                    dueCount = s?.DueCount ?? 0,
                    masteredCount = s?.MasteredCount ?? 0,
                    mastery = s?.Mastery ?? 0,
                    lastStudied = s?.LastStudied
                };
            }).ToList();
            return Results.Ok(new ApiResultDto(true, "Success", userDecks));
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to get owned decks for user {UserId}", userId);
            return Results.BadRequest(new ApiResultDto(false, "An error occurred", null!));
        }
    }


    public async Task<IResult> GetDueFlashcard(Guid userId, CancellationToken token, int limit = 20)
    {
        if (!IsAuthorizedForUser(userId))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        limit = Math.Clamp(limit, 1, 20);
        var today = DateTime.UtcNow.Date;
        var deckIds = await context.UserDecks.AsNoTracking()
            .Where(x => x.UserId == userId && x.Status == UserDeckStatus.Active)
            .Select(x => x.DeckId)
            .ToListAsync(token);
        if (deckIds.Count == 0)
            return Results.Ok(Array.Empty<DueCardDto>());
        
        var deckSlugs = await context.Decks.AsNoTracking()
            .Where(d => deckIds.Contains(d.Id))
            .Select(d => new { d.Id, d.Slug })
            .ToDictionaryAsync(a => a.Id, a => a.Slug, token);

        var dueRows = await (
            from c in context.Cards.AsNoTracking()
            where deckIds.Contains(c.DeckId)
            join review in context.UserCardReviews.AsNoTracking().Where(r => r.UserId == userId)
                on c.Id equals review.CardId into reviews
            from s in reviews.DefaultIfEmpty()
            where s == null || s.DueAt <= today
            orderby (s != null ? s.DueAt : today), c.Idx
            select new
            {
                c.Id,
                c.DeckId,
                c.Idx,
                c.FrontMd,
                c.BackMd,
                c.HintMd,
                DueAt = s != null ? s.DueAt : today
            })
            .Take(limit)
            .ToListAsync(token);

        var due = dueRows.Select(x => new DueCardDto(
            x.Id,
            x.DeckId,
            deckSlugs[x.DeckId],
            x.Idx,
            x.FrontMd,
            x.BackMd,
            x.HintMd,
            x.DueAt
        )).ToList();

        return Results.Ok(new ApiResultDto(true, "List of due flashcard", due));
    }

    public async Task<IResult> ReviewFlashcard(Guid userId, Guid cardId, ReviewRequest request, CancellationToken token)
    {
        if (!IsAuthorizedForUser(userId))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        var now = DateTime.UtcNow;
        var grade = Math.Clamp(request.Grade, 0, 5);
        var card = await context.Cards.AsNoTracking().Where(c => c.Id == cardId)
            .Select(c => new { c.Id, c.DeckId, c.FrontMd, DeckStatus = c.Deck.Status, DeckOwnerId = c.Deck.UserId })
            .FirstOrDefaultAsync(token);
        if (card is null) return Results.NotFound();

        var userDeck = await context.UserDecks
            .FirstOrDefaultAsync(x => x.UserId == userId && x.DeckId == card.DeckId, token);
        if (userDeck is null || userDeck.Status != UserDeckStatus.Active)
        {
            var canAutoSubscribe =
                string.Equals(card.DeckStatus, FlashCardStatus.Published, StringComparison.OrdinalIgnoreCase) ||
                card.DeckOwnerId == userId;
            if (!canAutoSubscribe) return Results.StatusCode(StatusCodes.Status403Forbidden);

            // ponytail: idempotent auto-subscribe on first SM-2 review of a public or owned deck
            if (userDeck is null)
            {
                context.UserDecks.Add(new UserDeck
                {
                    Id = Guid.NewGuid(),
                    UserId = userId,
                    DeckId = card.DeckId,
                    Status = UserDeckStatus.Active,
                    SubscribeAt = now
                });
            }
            else
            {
                userDeck.Status = UserDeckStatus.Active;
            }
        }
        var st = await context.UserCardReviews.FirstOrDefaultAsync(x => x.UserId == userId && x.CardId == cardId, token);
        if (st is null)
        {
            st = new UserCardReview()
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                CardId = cardId,
                Repetition = 0,
                EaseFactor = 2.5,
                IntervalDays = 0,
                DueAt = now.Date,
                LastReviewedAt = null,
                TotalReviews = 0
            };
            context.UserCardReviews.Add(st);
        }

        var wasMastered = st.Repetition >= 3 && st.EaseFactor >= 2.0 && st.IntervalDays >= 6;
        var (rep, ef, interval, nextDue) = Sm2Scheduler.Apply(st.Repetition, st.EaseFactor, st.IntervalDays , grade, now);
        st.Repetition = rep;
        st.EaseFactor = ef;
        st.IntervalDays = interval;
        st.LastReviewedAt = now;
        st.TotalReviews++;
        st.DueAt = nextDue;
        var reviewLog = new ReviewLog
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            CardId = cardId,
            Grade = grade,
            ReviewedAt = now,
            EaseFactor = ef,
            IntervalDays = interval,
            Repetition = rep
        };
        context.ReviewLogs.Add(reviewLog);

        // Publish gamification + vocabulary activation events before SaveChangesAsync for EF Core Outbox atomicity
        var isCorrect = grade >= 3; // SM-2: grade >= 3 means correct recall
        await publishEndpoint.Publish(new CardReviewedEvent(
            userId,
            cardId,
            grade,
            isCorrect,
            reviewLog.Id
        ), token);

        var isNowMastered = st.Repetition >= 3 && st.EaseFactor >= 2.0 && st.IntervalDays >= 6;
        if (!wasMastered && isNowMastered)
        {
            await publishEndpoint.Publish(new VocabularyActivatedEvent(
                Guid.NewGuid(),
                userId,
                card.FrontMd,
                null,
                null,
                now
            ), token);
        }

        await context.SaveChangesAsync(token);

        return Results.Ok(new ReviewResponse(cardId, st.Repetition, st.EaseFactor, st.IntervalDays, st.DueAt));
    }

    public async Task<IResult> GetFlashcardProgress(Guid userId, CancellationToken token)
    {
        if (!IsAuthorizedForUser(userId))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        var today = DateTime.UtcNow.Date;
        var deckIds = await context.UserDecks.AsNoTracking()
            .Where(x => x.UserId == userId && x.Status == UserDeckStatus.Active)
            .Select(x => x.DeckId).Distinct().ToListAsync(token);
        if (deckIds.Count == 0) 
            return Results.Ok(new MyFlashProgressDto([]));
        var infos = await context.Decks.AsNoTracking()
            .Where(d => deckIds.Contains(d.Id))
            .Select(d => new { d.Id, d.Slug, d.Title })
            .ToListAsync(token);
        
        var totals = await context.Cards.AsNoTracking()
            .Where(c => deckIds.Contains(c.DeckId))
            .GroupBy(c => c.DeckId)
            .Select(g => new { DeckId = g.Key, Total = g.Count() })
            .ToListAsync(token);
        
        var states = await context.UserCardReviews.AsNoTracking()
            .Join(context.Cards.AsNoTracking(), s => s.CardId, c => c.Id, (s, c) => new { s, c })
            .Where(x => deckIds.Contains(x.c.DeckId) && x.s.UserId == userId)
            .ToListAsync(token);
        
        var totalMap = totals.ToDictionary(x => x.DeckId, x => x.Total);
        var reviewedMap = states.GroupBy(x => x.c.DeckId).ToDictionary(g => g.Key, g => g.Count());
        var dueMap = states.Where(x => x.s.DueAt <= today).GroupBy(x => x.c.DeckId).ToDictionary(g => g.Key, g => g.Count());
        var avgEfMap = states.GroupBy(x => x.c.DeckId).ToDictionary(g => g.Key, g => g.Average(x => x.s.EaseFactor));
        var items = infos.Select(i =>
            {
                totalMap.TryGetValue(i.Id, out var total);
                reviewedMap.TryGetValue(i.Id, out var reviewed);
                dueMap.TryGetValue(i.Id, out var due);
                avgEfMap.TryGetValue(i.Id, out var avgEf);
                return new DeckProgressItem(i.Id, i.Slug, i.Title, total, reviewed, due, Math.Round(avgEf, 2));
            })
            .OrderBy(x => x.Title)
            .ToList();
        return Results.Ok(new MyFlashProgressDto(items));
    }
}