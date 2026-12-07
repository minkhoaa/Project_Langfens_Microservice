using System.Security.Claims;
using Shared.ExamDto.Contracts;
using Shared.Security.Claims;
using Shared.Security.Roles;
using vocabulary_service.Application;
using vocabulary_service.Features.Admin;
using vocabulary_service.Features.Public;
using vocabulary_service.Features.User;

namespace vocabulary_service.Features;

internal static class VocabularyClaimsExtensions
{
    public static Guid? GetUserId(this ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true)
            return null;

        var sub = principal.FindFirstValue(CustomClaims.Sub)
            ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(sub, out var id) ? id : null;
    }

    public static bool IsOwnerOrAdmin(this ClaimsPrincipal? principal, Guid ownerUserId)
    {
        if (principal?.Identity?.IsAuthenticated != true)
            return false;

        if (principal.IsInRole(Roles.Admin))
            return true;

        return principal.GetUserId() is { } currentUserId && currentUserId == ownerUserId;
    }
}

public static class VocabularyEndpoint
{
    public static void MapPublicVocabularyEndpoints(this IEndpointRouteBuilder app)
    {
        var decks = app.MapGroup("/api/decks").AllowAnonymous();

        decks.MapGet("/", PublicHandler.GetAllPublishedHandler);
        decks.MapGet("/{slug}", PublicHandler.GetBySlugHandler);
        decks.MapGet("/slug:{slug}/cards", PublicHandler.GetCardsBySlugHandler);
        decks.MapGet("/deck:{deckId}/cards", PublicHandler.GetCardsByDeckIdHandler);
        
        var ai = app.MapGroup("/api/vocabulary").RequireAuthorization("LearnerAccess");
        ai.MapGet("/enrich", async (string word, IAiEnrichmentService service, CancellationToken token) =>
        {
            if (string.IsNullOrWhiteSpace(word))
                return Results.BadRequest(new ApiResultDto(false, "word is required", null!));

            var result = await service.EnrichWord(word, token);
            if (!result.IsSuccess)
            {
                var statusCode = result.IsUnavailable
                    ? StatusCodes.Status503ServiceUnavailable
                    : StatusCodes.Status502BadGateway;
                return Results.Json(
                    new ApiResultDto(false, result.ErrorMessage ?? "AI enrichment service is unavailable", null!),
                    statusCode: statusCode);
            }

            return Results.Ok(result.Data);
        });
        
        ai.MapPost("/extract", async (ExtractRequest request, IVocabularyExtractionService service, CancellationToken token) =>
        {
            if (string.IsNullOrWhiteSpace(request.PassageText))
                return Results.BadRequest(new ApiResultDto(false, "passageText is required", null!));

            var maxWords = request.MaxWords > 0 ? Math.Clamp(request.MaxWords, 1, 30) : 10;
            var result = await service.ExtractFromPassage(request.PassageText, maxWords, token);
            if (!result.IsSuccess)
            {
                var statusCode = result.IsUnavailable
                    ? StatusCodes.Status503ServiceUnavailable
                    : StatusCodes.Status502BadGateway;
                return Results.Json(
                    new ApiResultDto(false, result.ErrorMessage ?? "AI vocabulary extraction service is unavailable", null!),
                    statusCode: statusCode);
            }

            return Results.Ok(result.Data);
        });
    }

    public record ExtractRequest(string PassageText, int MaxWords = 10);

    public static void MapUserVocabularyEndpoints(this IEndpointRouteBuilder app)
    {
        var users = app.MapGroup("/api/users")
            .RequireAuthorization("LearnerAccess");

        users.MapPost("/{userId}/subscribe/{deckId}", UserHandler.SubscribeDecksHandler);
        users.MapDelete("/{userId}/subscribe/{deckId}", UserHandler.UnsubscribeDeckHandler);
        users.MapGet("/{userId}/subscribe", UserHandler.GetSubscribedDecksHandler);
        users.MapGet("/{userId}/own", UserHandler.GetUserDecksHandler);
        users.MapGet("/{userId}/flashcard/due", UserHandler.GetDueFlashcardHandler);
        users.MapPost("/{userId}/flashcard/{cardId}/review", UserHandler.ReviewFlashcardHandler);
        users.MapGet("/{userId}/flashcard/progress", UserHandler.GetFlashcardProgressHandler);
        users.MapPost("/deck", AdminHandler.CreateDeckHandler);
        users.MapPut("/deck/{deckId}", AdminHandler.UpdateDeckHandler);
        users.MapDelete("/deck/{deckId}", AdminHandler.DeleteDeckHandler);
        users.MapPost("/deck/{deckId}/card", AdminHandler.CreateCardHandler);
        users.MapPost("/deck/{deckId}/cards", AdminHandler.CreateBulkCardsHandler);
        users.MapPut("/deck/card/{cardId}", AdminHandler.UpdateCardHandler);
        users.MapDelete("/deck/card/{cardId}", AdminHandler.DeleteCardHandler);
        users.MapPost("/deck/{deckId}/publish", AdminHandler.PublishDeckHandler);
    }

}
