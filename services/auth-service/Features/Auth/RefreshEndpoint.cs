using auth_service.Application.Auth;
using auth_service.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace auth_service.Features.Auth;

public static class RefreshEndpoint
{
    public static RouteHandlerBuilder MapRefreshEndpoint(this RouteGroupBuilder group)
    {
        return group.MapPost("/refresh", RefreshAsync)
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);
    }

    private static async Task<IResult> RefreshAsync(HttpContext httpContext,
        [FromServices] IAuthService authService,
        [FromServices] ICookieService cookieService,
        CancellationToken ct)
    {
        var requestContext = RequestContext.FromHttpContext(httpContext);
        var result = await authService.RefreshAsync(requestContext, ct);
        if (result.SessionTicket is { } ticket)
        {
            var options = cookieService.CreateSessionCookie(ticket.ExpiresAt);
            httpContext.Response.Cookies.Append("sid", ticket.SessionId, options);
        }
        else if (result.ShouldClearSessionCookie)
        {
            var options = cookieService.CreateRemovalCookie();
            httpContext.Response.Cookies.Append("sid", string.Empty, options);
        }

        return result.ToHttpResult();
    }
}
