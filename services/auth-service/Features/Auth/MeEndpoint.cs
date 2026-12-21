using System.Security.Claims;
using auth_service.Application.Auth;
using auth_service.Application.Common;
using Microsoft.AspNetCore.Mvc;
using Shared.Security.Roles;

namespace auth_service.Features.Auth;

public static class MeEndpoint
{
    public static RouteHandlerBuilder MapMeEndpoint(this RouteGroupBuilder group)
    {
        group.MapPut("/me", UpdateMeAsync)
            .RequireAuthorization(policy => policy.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin))
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapPatch("/me", UpdateMeAsync)
            .RequireAuthorization(policy => policy.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin))
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapPut("/profile", UpdateMeAsync)
            .RequireAuthorization(policy => policy.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin))
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapPatch("/profile", UpdateMeAsync)
            .RequireAuthorization(policy => policy.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin))
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapDelete("/me", DeleteMeAsync)
            .RequireAuthorization(policy => policy.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin))
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);

        return group.MapGet("/me", MeAsync)
            .RequireAuthorization(policy => policy.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin))
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);
    }

    private static async Task<IResult> MeAsync(ClaimsPrincipal principal,
        [FromServices] IAuthService authService)
    {
        var result = await authService.GetCurrentUserAsync(principal);
        return result.ToHttpResult();
    }

    private static async Task<IResult> UpdateMeAsync(
        ClaimsPrincipal principal,
        [FromBody] UpdateProfileDto dto,
        [FromServices] IAuthService authService,
        CancellationToken ct)
    {
        var result = await authService.UpdateCurrentUserAsync(principal, dto, ct);
        return result.ToHttpResult();
    }

    private static async Task<IResult> DeleteMeAsync(
        HttpContext httpContext,
        ClaimsPrincipal principal,
        [FromServices] IAuthService authService,
        [FromServices] ICookieService cookieService,
        CancellationToken ct)
    {
        var requestContext = RequestContext.FromHttpContext(httpContext);
        var result = await authService.DeleteCurrentUserAsync(principal, requestContext, ct);
        if (result.ShouldClearSessionCookie)
        {
            var options = cookieService.CreateRemovalCookie();
            httpContext.Response.Cookies.Append("sid", string.Empty, options);
        }

        return result.ToHttpResult();
    }
}
