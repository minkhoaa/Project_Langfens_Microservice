using Microsoft.AspNetCore.Mvc;
using speaking_service.Features.Services.Helper;

namespace speaking_service.Features.Handler;

public static class WhisperHandler
{
    [DisableRequestSizeLimit]
    public static async Task<IResult> TranscriptHandler(
        IFormFile request,
        [FromServices] IWhisperService service,
        [FromServices] ILoggerFactory loggerFactory,
        CancellationToken token)
    {
        try { return Results.Text(await service.Transcript(request, token)); }
        catch (InvalidDataException ex)
        {
            loggerFactory.CreateLogger("speaking_service.WhisperHandler")
                .LogWarning(ex, "Invalid audio payload for transcript request");
            return Results.Problem("Invalid or unsupported audio recording.", statusCode: 422);
        }
    }

    public static Task HandleWebsocketAsync(HttpContext context, CancellationToken token, IWhisperService service)
        => service.HandleWebsocketAsync(context, token);
}
