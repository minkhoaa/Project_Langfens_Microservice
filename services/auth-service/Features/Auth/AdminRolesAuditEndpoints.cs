using System.Security.Claims;
using auth_service.Application.Auth;
using auth_service.Application.Common;
using Microsoft.AspNetCore.Mvc;
using Shared.Security.Roles;

namespace auth_service.Features.Auth;

public static class AdminRolesAuditEndpoints
{
    public static void MapAdminRolesAndAuditEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/users/{id}/roles", (string id, [FromServices] IAuthService authService, CancellationToken ct)
                => authService.GetUserRolesAsync(id, ct))
            .RequireAuthorization(Roles.Admin)
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPut("/users/{id}/roles", (
                string id,
                [FromBody] UpdateUserRolesDto dto,
                HttpContext httpContext,
                ClaimsPrincipal actor,
                [FromServices] IAuthService authService,
                CancellationToken ct)
                => authService.UpdateUserRolesAsync(id, dto, actor, RequestContext.FromHttpContext(httpContext), ct))
            .RequireAuthorization(Roles.Admin)
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound);

        group.MapGet("/audit-logs", (
                [FromServices] IAuthService authService,
                CancellationToken ct,
                [FromQuery] int page = 1,
                [FromQuery] int pageSize = 50,
                [FromQuery] string? action = null,
                [FromQuery] string? userId = null)
                => authService.GetAuditLogsAsync(page, pageSize, action, userId, ct))
            .RequireAuthorization(Roles.Admin)
            .Produces(StatusCodes.Status200OK);
    }
}
