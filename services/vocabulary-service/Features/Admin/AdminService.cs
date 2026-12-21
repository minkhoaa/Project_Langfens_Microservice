using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Deck;
using Shared.ExamDto.Contracts.FlashCard;
using vocabulary_service.Application.Helper;
using vocabulary_service.Contracts.Admin;
using vocabulary_service.Domains.Entities;
using vocabulary_service.Infrastructure.Persistence;

namespace vocabulary_service.Features.Admin;

public interface IAdminService
{
    Task<IResult> CreateDeck(CreateDeckRequest dto, ClaimsPrincipal user, CancellationToken token);
    Task<IResult> UpdateDeck(UpdateDeckRequest dto, Guid deckId, ClaimsPrincipal user, CancellationToken token);
    Task<IResult> DeleteDeck(Guid deckId, ClaimsPrincipal user, CancellationToken token);
    Task<IResult> MakeDeckPublic(Guid deckId, ClaimsPrincipal user, CancellationToken token);

    Task<IResult> CreateCards(Guid deckId, CreateCardRequest request, ClaimsPrincipal user, CancellationToken token);
    Task<IResult> CreateBulkCards(Guid deckId, CreateBulkCardsRequest request, ClaimsPrincipal user, CancellationToken token);
    Task<IResult> UpdateCards(Guid cardId, UpdateCardRequest request, ClaimsPrincipal user, CancellationToken token);
    Task<IResult> DeleteCards(Guid cardId, ClaimsPrincipal user, CancellationToken token);
}

public class AdminService(VocabularyDbContext context, ILogger<AdminService> logger) : IAdminService
{
    public async Task<IResult> CreateDeck(CreateDeckRequest dto, ClaimsPrincipal user, CancellationToken token)
    {
        var ownerId = dto.UserId == Guid.Empty ? user.GetUserId() ?? Guid.Empty : dto.UserId;
        if (ownerId == Guid.Empty || !user.IsOwnerOrAdmin(ownerId))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        var slug = SlugHelper.ToSlug(dto.Slug);
        var now = DateTime.UtcNow;
        var newDeck = new Deck
        {
            Id = Guid.NewGuid(),
            Slug = slug,
            Category = dto.Category,
            DescriptionMd = dto.DescriptionMd,
            Title = dto.Title,
            UserId = ownerId,
            Status = DeckStatus.Draft,
            CreatedAt = now,
            UpdatedAt = now
        };
        context.Decks.Add(newDeck);
        context.UserDecks.Add(new UserDeck
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            DeckId = newDeck.Id,
            Deck = newDeck,
            Status = UserDeckStatus.Active,
            SubscribeAt = now
        });
        await context.SaveChangesAsync(token);
        return Results.Ok(new ApiResultDto(true,
            "Created successfully", new DeckCreatedDto(newDeck.Id, newDeck.Slug)));
    }

    public async Task<IResult> UpdateDeck(UpdateDeckRequest dto, Guid deckId, ClaimsPrincipal user, CancellationToken token)
    {
        var existed = await context.Decks
            .Where(x => x.Id == deckId)
            .FirstOrDefaultAsync(token);
        if (existed is null)
            return Results.NotFound();
        if (!user.IsOwnerOrAdmin(existed.UserId))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        if (!string.IsNullOrEmpty(dto.Slug)) existed.Slug = dto.Slug;
        if (!string.IsNullOrEmpty(dto.Title)) existed.Title = dto.Title;
        if (!string.IsNullOrEmpty(dto.DescriptionMd)) existed.DescriptionMd = dto.DescriptionMd;
        if (!string.IsNullOrEmpty(dto.Category) && DeckCategory.IsValid(dto.Category)) existed.Category = dto.Category;
        if (!string.IsNullOrEmpty(dto.Status) && DeckStatus.IsValid(dto.Status)) existed.Status = dto.Status;
        try
        {
            existed.UpdatedAt = DateTime.UtcNow;
            context.Update(existed);
            await context.SaveChangesAsync(token);
            return Results.Ok(new ApiResultDto(true, "Updated successfully", existed));
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to update deck {DeckId}", deckId);
            return Results.BadRequest(new ApiResultDto(false, "An error occurred", null!));
        }
    }

    public async Task<IResult> DeleteDeck(Guid deckId, ClaimsPrincipal user, CancellationToken token)
    {
        var deck = await context.Decks.AsNoTracking()
            .Where(x => x.Id == deckId)
            .Select(x => new { x.Id, x.UserId })
            .FirstOrDefaultAsync(token);
        if (deck is null)
            return Results.NotFound();
        if (!user.IsOwnerOrAdmin(deck.UserId))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        try
        {
            var deletedRow = await context.Decks.Where(x => x.Id == deckId)
                .ExecuteDeleteAsync(token);
            return Results.Ok(new ApiResultDto(true, $"Deleted {deletedRow}", null!));
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to delete deck {DeckId}", deckId);
            return Results.BadRequest(new ApiResultDto(false, "An error occurred", null!));
        }
    }

    public async Task<IResult> MakeDeckPublic(Guid deckId, ClaimsPrincipal user, CancellationToken token)
    {
        var deck = await context.Decks.AsNoTracking()
            .Where(x => x.Id == deckId)
            .Select(x => new { x.Id, x.UserId })
            .FirstOrDefaultAsync(token);
        if (deck is null)
            return Results.NotFound();
        if (!user.IsOwnerOrAdmin(deck.UserId))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        try
        {
            await context.Decks.Where(x => x.Id == deckId)
                .ExecuteUpdateAsync(x => x.SetProperty(a => a.Status, FlashCardStatus.Published), token);
            return Results.NoContent();
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to publish deck {DeckId}", deckId);
            return Results.BadRequest(new ApiResultDto(false, "An error occurred", null!));
        }
    }

    public async Task<IResult> CreateCards(Guid deckId, CreateCardRequest request, ClaimsPrincipal user, CancellationToken token)
    {
        var deck = await context.Decks.AsNoTracking()
            .Where(x => x.Id == deckId)
            .FirstOrDefaultAsync(token);
        if (deck is null)
            return Results.NotFound();
        if (!user.IsOwnerOrAdmin(deck.UserId))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        var inserted = await InsertCardsAsync(
            deckId,
            [(request.FrontMd, request.BackMd, request.HintMd)],
            token);
        return Results.Ok(new ApiResultDto(true, "Created successfully", inserted[0]));
    }

    public async Task<IResult> CreateBulkCards(Guid deckId, CreateBulkCardsRequest request, ClaimsPrincipal user, CancellationToken token)
    {
        var deck = await context.Decks.AsNoTracking()
            .Where(x => x.Id == deckId)
            .FirstOrDefaultAsync(token);
        if (deck is null)
            return Results.NotFound("Deck not found");
        if (!user.IsOwnerOrAdmin(deck.UserId))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        if (request.Cards == null || request.Cards.Count == 0)
            return Results.BadRequest("No cards provided");

        var items = request.Cards
            .Select(c => (c.FrontMd, c.BackMd, (string?)c.HintMd))
            .ToList();
        var newCards = await InsertCardsAsync(deckId, items, token);

        return Results.Ok(new ApiResultDto(true, $"Created {newCards.Count} cards successfully",
            new { count = newCards.Count, ids = newCards.Select(c => c.Id) }));
    }

    private async Task<List<Card>> InsertCardsAsync(
        Guid deckId,
        IReadOnlyList<(string FrontMd, string BackMd, string? HintMd)> cards,
        CancellationToken token)
    {
        const int maxAttempts = 5;
        var lockKey = BitConverter.ToInt64(deckId.ToByteArray(), 0);

        for (var attempt = 1; ; attempt++)
        {
            var isRelational = context.Database.IsRelational();
            await using var tx = isRelational
                ? await context.Database.BeginTransactionAsync(token)
                : null;

            List<Card> staged = [];
            try
            {
                if (isRelational)
                {
                    await context.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT pg_advisory_xact_lock({lockKey})", token);
                }

                var nextIdx = await context.Cards.AsNoTracking()
                    .Where(x => x.DeckId == deckId)
                    .Select(x => (int?)x.Idx)
                    .MaxAsync(token) + 1 ?? 1;

                staged = cards.Select((card, i) => new Card
                {
                    DeckId = deckId,
                    FrontMd = card.FrontMd,
                    BackMd = card.BackMd,
                    Idx = nextIdx + i,
                    HintMd = card.HintMd ?? string.Empty
                }).ToList();

                context.Cards.AddRange(staged);
                await context.SaveChangesAsync(token);

                if (tx is not null)
                    await tx.CommitAsync(token);

                return staged;
            }
            catch (DbUpdateException ex) when (attempt < maxAttempts && IsUniqueViolation(ex))
            {
                foreach (var card in staged)
                    context.Entry(card).State = EntityState.Detached;

                if (tx is not null)
                    await tx.RollbackAsync(token);

                logger.LogWarning(ex,
                    "Concurrent card index collision for deck {DeckId} on attempt {Attempt}; retrying",
                    deckId, attempt);
            }
        }
    }

    private static bool IsUniqueViolation(DbUpdateException ex)
        => ex.InnerException is PostgresException pg && pg.SqlState == PostgresErrorCodes.UniqueViolation;

    public async Task<IResult> UpdateCards(Guid cardId, UpdateCardRequest request, ClaimsPrincipal user, CancellationToken token)
    {
        var card = await context.Cards
            .Include(x => x.Deck)
            .Where(x => x.Id == cardId)
            .FirstOrDefaultAsync(token);
        if (card is null)
            return Results.NotFound();
        if (!user.IsOwnerOrAdmin(card.Deck.UserId))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        if (request.Idx is not null) card.Idx = (int)request.Idx;
        if (!string.IsNullOrEmpty(request.BackMd)) card.BackMd = request.BackMd;
        if (!string.IsNullOrEmpty(request.FrontMd)) card.FrontMd = request.FrontMd;
        if (!string.IsNullOrEmpty(request.HintMd)) card.HintMd = request.HintMd;
        await context.SaveChangesAsync(token);
        return Results.Ok(new ApiResultDto(true, "Updated successfully",
            new { card.FrontMd, card.BackMd, card.Idx }));
    }

    public async Task<IResult> DeleteCards(Guid cardId, ClaimsPrincipal user, CancellationToken token)
    {
        var card = await context.Cards.AsNoTracking()
            .Where(x => x.Id == cardId)
            .Select(x => new { x.Id, OwnerId = x.Deck.UserId })
            .FirstOrDefaultAsync(token);
        if (card is null)
            return Results.NotFound();
        if (!user.IsOwnerOrAdmin(card.OwnerId))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        try
        {
            var affectedRow = await context.Cards.Where(x => x.Id == cardId)
                .ExecuteDeleteAsync(token);
            return Results.Ok(new ApiResultDto(true, $"Deleted {affectedRow} rows", null!));
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to delete card {CardId}", cardId);
            return Results.BadRequest(new ApiResultDto(false, "An error occurred", null!));
        }
    }
}
