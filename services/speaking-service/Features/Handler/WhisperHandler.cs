using Microsoft.AspNetCore.Mvc;
using speaking_service.Features.Services.Helper;

namespace speaking_service.Features.Handler;

public static class WhisperHandler
{
    [DisableRequestSizeLimit]
    public static async Task<IResult> TranscriptHandler(IFormFile request, IWhisperService service, CancellationToken token)
    {
        try { return Results.Text(await service.Transcript(request, token)); }
        catch (InvalidDataException ex) { return Results.Problem(ex.Message, statusCode: 422); }
    }

    public static Task HandleWebsocketAsync(HttpContext context, CancellationToken token, IWhisperService service)
        => service.HandleWebsocketAsync(context, token);
}
