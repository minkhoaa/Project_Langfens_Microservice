using auth_service.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace auth_service.Features.Auth;

public static class JwksEndpoint
{
    public static RouteHandlerBuilder MapJwksEndpoint(this RouteGroupBuilder group)
    {
        return group.MapGet("/.well-known/jwks.json", (HttpContext ctx, [FromServices] IJwtTokenFactory factory) =>
            {
                ctx.Response.Headers.CacheControl = "public, max-age=300";
                return Results.Ok(factory.GetJwks());
            })
            .AllowAnonymous()
            .Produces(StatusCodes.Status200OK);
    }
}
