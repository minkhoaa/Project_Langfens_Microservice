using email_service.Features.Handler;

namespace email_service.Features;

public static class EmailEndpoint
{
    public static void MapEmailEndpoint(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/mail");
        group.MapGet("/verify-email", EmailSenderHandler.VerifyEmailHandler);
    }
}