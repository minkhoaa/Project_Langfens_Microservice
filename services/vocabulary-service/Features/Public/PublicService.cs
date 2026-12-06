using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts.Deck;
using Shared.ExamDto.Contracts.FlashCard;
using Shared.Security.Roles;
using vocabulary_service.Contracts;
using vocabulary_service.Domains.Entities;
using vocabulary_service.Infrastructure.Persistence;

namespace vocabulary_service.Features.Public;

public interface IPublicService
{
    Task<IResult> GetAllPublished(string? status, string? category, CancellationToken token, int page, int? pageSize = 5);
    Task<IResult> GetBySlug(string slug, CancellationToken token);
    Task<IResult> GetCardsBySlug(string slug, CancellationToken token);
    Task<IResult> GetCardsByDeckId(Guid deckId, CancellationToken token);

}
public class PublicService(VocabularyDbContext context, IHttpContextAccessor? httpContextAccessor = null) : IPublicService
{
    private bool IsAdmin => httpContextAccessor?.HttpContext?.User.IsInRole(Roles.Admin) == true;
    private Guid? CurrentUserId => httpContextAccessor?.HttpContext?.User.GetUserId();

    public async Task<IResult> GetAllPublished(string? status, string? category, CancellationToken token, int page, int? pageSize)
    {
        page = Math.Max(1, page);
        int size = Math.Clamp(pageSize ?? 20, 1, 100);
        IQueryable<Deck> q = context.Decks.AsNoTracking();

        var effectiveStatus = IsAdmin && !string.IsNullOrWhiteSpace(status) && DeckStatus.IsValid(status)
            ? status
            : FlashCardStatus.Published;
        q = q.Where(x => x.Status == effectiveStatus);

        if (!string.IsNullOrWhiteSpace(category))
        {
            var normalizedCategory = category.Trim().ToLower();
            q = q.Where(x => x.Category != null && x.Category.ToLower() == normalizedCategory);
        }

        var items = await q.OrderBy(x => x.Title)
            .Skip((page - 1) * size)
            .Take(size)
            .Select(x => new DeckListItemDto(x.Id, x.Slug, x.Title, x.Category, x.Status, x.DescriptionMd, x.Cards.Count))
            .ToListAsync(token);
        return Results.Ok(items);
    }

    public async Task<IResult> GetBySlug(string slug, CancellationToken token)
    {
        var isAdmin = IsAdmin;
        var currentUserId = CurrentUserId;
        var deck = await context.Decks.AsNoTracking()
            .Where(d => d.Slug == slug && (d.Status == FlashCardStatus.Published || isAdmin || (currentUserId.HasValue && d.UserId == currentUserId.Value)))
            .Select(d => new DeckDetailDto(d.Id, d.Slug, d.Title, d.DescriptionMd, d.Category, d.Status))
            .FirstOrDefaultAsync(token);
        return deck is null ? Results.NotFound() : Results.Ok(deck);
    }

    public async Task<IResult> GetCardsBySlug(string slug, CancellationToken token)
    {
        var isAdmin = IsAdmin;
        var currentUserId = CurrentUserId;
        var deckId = await context.Decks.AsNoTracking()
            .Where(d => d.Slug == slug && (d.Status == FlashCardStatus.Published || isAdmin || (currentUserId.HasValue && d.UserId == currentUserId.Value)))
            .Select(d => d.Id)
            .FirstOrDefaultAsync(token);
        if (deckId == Guid.Empty) return Results.NotFound("Deck not found");
        var cards = await context.Cards.AsNoTracking()
            .Where(c => c.DeckId == deckId)
            .OrderBy(c => c.Idx)
            .Select(c => new CardItemDto(c.Id, c.Idx, c.FrontMd, c.BackMd, c.HintMd))
            .ToListAsync(token);
        return Results.Ok(cards);
    }

    public async Task<IResult> GetCardsByDeckId(Guid id, CancellationToken token)
    {
        var isAdmin = IsAdmin;
        var currentUserId = CurrentUserId;
        var deckId = await context.Decks.AsNoTracking()
            .Where(d => d.Id == id && (d.Status == FlashCardStatus.Published || isAdmin || (currentUserId.HasValue && d.UserId == currentUserId.Value)))
            .Select(d => d.Id)
            .FirstOrDefaultAsync(token);
        if (deckId == Guid.Empty) return Results.NotFound("Deck not found");
        var cards = await context.Cards.AsNoTracking()
            .Where(c => c.DeckId == deckId)
            .OrderBy(c => c.Idx)
            .Select(c => new CardItemDto(c.Id, c.Idx, c.FrontMd, c.BackMd, c.HintMd))
            .ToListAsync(token);
        return Results.Ok(cards);
    }
}