using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using vocabulary_service.Contracts.User;

namespace vocabulary_service.Features.User;

public static class UserHandler
{
    public static Task<IResult> SubscribeDecksHandler(
        Guid deckId,
        Guid userId,
        ClaimsPrincipal user,
        CancellationToken token,
        IUserService service)
        => !user.IsOwnerOrAdmin(userId)
            ? Task.FromResult(Results.StatusCode(StatusCodes.Status403Forbidden))
            : service.SubscribeDecks(deckId, userId, token);

    public static Task<IResult> UnsubscribeDeckHandler(
        Guid deckId,
        Guid userId,
        ClaimsPrincipal user,
        CancellationToken token,
        IUserService service)
        => !user.IsOwnerOrAdmin(userId)
            ? Task.FromResult(Results.StatusCode(StatusCodes.Status403Forbidden))
            : service.UnsubscribeDeck(deckId, userId, token);

    public static Task<IResult> GetSubscribedDecksHandler(
        Guid userId,
        ClaimsPrincipal user,
        CancellationToken token,
        IUserService service)
        => !user.IsOwnerOrAdmin(userId)
            ? Task.FromResult(Results.StatusCode(StatusCodes.Status403Forbidden))
            : service.GetSubscribedDeck(userId, token);

    public static Task<IResult> GetUserDecksHandler(
        Guid userId,
        ClaimsPrincipal user,
        CancellationToken token,
        IUserService service)
        => !user.IsOwnerOrAdmin(userId)
            ? Task.FromResult(Results.StatusCode(StatusCodes.Status403Forbidden))
            : service.GetUserDeck(userId, token);

    public static Task<IResult> GetDueFlashcardHandler(
        [FromRoute] Guid userId,
        ClaimsPrincipal user,
        CancellationToken token,
        IUserService service,
        int limit = 20)
        => !user.IsOwnerOrAdmin(userId)
            ? Task.FromResult(Results.StatusCode(StatusCodes.Status403Forbidden))
            : service.GetDueFlashcard(userId, token, limit);

    public static Task<IResult> ReviewFlashcardHandler(
        Guid userId,
        Guid cardId,
        ReviewRequest request,
        ClaimsPrincipal user,
        CancellationToken token,
        IUserService service)
        => !user.IsOwnerOrAdmin(userId)
            ? Task.FromResult(Results.StatusCode(StatusCodes.Status403Forbidden))
            : service.ReviewFlashcard(userId, cardId, request, token);

    public static Task<IResult> GetFlashcardProgressHandler(
        Guid userId,
        ClaimsPrincipal user,
        CancellationToken token,
        IUserService service)
        => !user.IsOwnerOrAdmin(userId)
            ? Task.FromResult(Results.StatusCode(StatusCodes.Status403Forbidden))
            : service.GetFlashcardProgress(userId, token);
}