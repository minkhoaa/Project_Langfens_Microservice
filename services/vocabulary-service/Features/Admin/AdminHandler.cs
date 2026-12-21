using System.Security.Claims;
using vocabulary_service.Contracts.Admin;

namespace vocabulary_service.Features.Admin;

public static class AdminHandler
{
    public static Task<IResult> CreateDeckHandler(
        CreateDeckRequest dto,
        ClaimsPrincipal user,
        CancellationToken token,
        IAdminService service)
        => service.CreateDeck(dto, user, token);

    public static Task<IResult> UpdateDeckHandler(
        UpdateDeckRequest dto,
        Guid deckId,
        ClaimsPrincipal user,
        CancellationToken token,
        IAdminService service)
        => service.UpdateDeck(dto, deckId, user, token);

    public static Task<IResult> DeleteDeckHandler(
        Guid deckId,
        ClaimsPrincipal user,
        CancellationToken token,
        IAdminService service)
        => service.DeleteDeck(deckId, user, token);

    public static Task<IResult> CreateCardHandler(
        Guid deckId,
        CreateCardRequest request,
        ClaimsPrincipal user,
        CancellationToken token,
        IAdminService service)
        => service.CreateCards(deckId, request, user, token);

    public static Task<IResult> CreateBulkCardsHandler(
        Guid deckId,
        CreateBulkCardsRequest request,
        ClaimsPrincipal user,
        CancellationToken token,
        IAdminService service)
        => service.CreateBulkCards(deckId, request, user, token);

    public static Task<IResult> UpdateCardHandler(
        Guid cardId,
        UpdateCardRequest request,
        ClaimsPrincipal user,
        CancellationToken token,
        IAdminService service)
        => service.UpdateCards(cardId, request, user, token);

    public static Task<IResult> DeleteCardHandler(
        Guid cardId,
        ClaimsPrincipal user,
        CancellationToken token,
        IAdminService service)
        => service.DeleteCards(cardId, user, token);

    public static Task<IResult> PublishDeckHandler(
        Guid deckId,
        ClaimsPrincipal user,
        CancellationToken token,
        IAdminService service)
        => service.MakeDeckPublic(deckId, user, token);
}