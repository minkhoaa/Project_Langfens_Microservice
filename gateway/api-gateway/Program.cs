using System.Security.Claims;
using Shared.Security.Claims;
using Shared.Security.Roles;
using Yarp.ReverseProxy.Transforms;

BuildApp(WebApplication.CreateBuilder(args)).Run();

public partial class Program
{
    public static WebApplication BuildApp(WebApplicationBuilder builder)
    {
        builder.Services.AddLangfensAuth(builder.Configuration);
        builder.Services.AddAuthorization(options =>
        {
            options.AddPolicy("generation-admin", policy => policy.RequireRole(Roles.Admin));
            options.AddPolicy("read-aloud-user", policy => policy.RequireRole(Roles.User, Roles.Admin));
            options.AddPolicy("authenticated-user", policy => policy.RequireAuthenticatedUser().RequireRole(Roles.User, Roles.Admin));
        });
        builder.Services.AddLangfensCors();
        builder.Services.AddLangfensSwagger("API Gateway");

        var internalSecret = builder.Configuration["Gateway:InternalAuthSecret"];
        if (string.IsNullOrEmpty(internalSecret))
            internalSecret = builder.Configuration["GATEWAY_INTERNAL_AUTH_SECRET"];

        builder.Services
            .AddReverseProxy()
            .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
            .AddTransforms(route =>
            {
                if (route.Route.RouteId is not ("ai-api" or "ai-health")) return;
                route.AddRequestTransform(context =>
                {
                    var headers = context.ProxyRequest.Headers;
                    headers.Remove("X-Authenticated-User-Id");
                    headers.Remove("X-Gateway-Auth-Verified");
                    headers.Remove("X-Gateway-Internal-Secret");

                    var user = context.HttpContext.User;
                    if (route.Route.RouteId == "ai-api" && user.Identity?.IsAuthenticated == true)
                    {
                        var id = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue(CustomClaims.Sub);
                        if (!string.IsNullOrWhiteSpace(id))
                        {
                            headers.TryAddWithoutValidation("X-Authenticated-User-Id", id);
                            if (!string.IsNullOrEmpty(internalSecret))
                                headers.TryAddWithoutValidation("X-Gateway-Internal-Secret", internalSecret);
                        }
                    }
                    return ValueTask.CompletedTask;
                });
            })
            .ConfigureHttpClient((context, handler) =>
            {
                // Refresh DNS after a container is recreated with a new IP.
                handler.PooledConnectionLifetime = TimeSpan.FromSeconds(30);
            });

        var app = builder.Build();
        app.UseCors("FE");
        app.UseWebSockets();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapReverseProxy();
        return app;
    }
}
