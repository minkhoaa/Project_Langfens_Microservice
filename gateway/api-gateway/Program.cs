using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Shared.Security.Claims;
using Shared.Security.Roles;
using Yarp.ReverseProxy.Transforms;

BuildApp(WebApplication.CreateBuilder(args)).Run();

public partial class Program
{
    private static readonly string[] StrippedInboundHeaders =
    [
        "X-Internal-Key",
        "X-Pronunciation-Key",
        "X-Authenticated-User-Id",
        "X-Gateway-Internal-Secret",
        "X-Authenticated-User-Role",
        "X-Gateway-Auth-Verified"
    ];

    public static WebApplication BuildApp(WebApplicationBuilder builder)
    {
        builder.AddServiceDefaults();
        builder.Services.AddLangfensAuth(builder.Configuration);
        builder.Services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            var prev = options.Events?.OnMessageReceived;
            options.Events ??= new JwtBearerEvents();
            options.Events.OnMessageReceived = async context =>
            {
                if (prev is not null)
                    await prev(context);

                if (string.IsNullOrEmpty(context.Token)
                    && context.HttpContext.Request.Path.StartsWithSegments("/ws/assistant", StringComparison.OrdinalIgnoreCase))
                {
                    var accessToken = context.Request.Query["access_token"].FirstOrDefault();
                    if (!string.IsNullOrWhiteSpace(accessToken))
                        context.Token = accessToken.Trim();
                }
            };
        });
        builder.Services.AddAuthorization(options =>
        {
            options.AddPolicy("generation-admin", policy =>
                policy.RequireRole(Roles.Admin, Roles.ContentReviewer));
            options.AddPolicy("read-aloud-user", policy =>
                policy.RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin));
            options.AddPolicy("authenticated-user", policy =>
                policy.RequireAuthenticatedUser().RequireRole(Roles.User, Roles.ContentReviewer, Roles.Admin));
        });
        builder.Services.AddLangfensCors();

        var internalSecret = builder.Configuration["Gateway:InternalAuthSecret"];
        if (string.IsNullOrEmpty(internalSecret))
            internalSecret = builder.Configuration["GATEWAY_INTERNAL_AUTH_SECRET"];

        var kbInternalKey = builder.Configuration["KB_ADMIN_KEY"];
        if (string.IsNullOrEmpty(kbInternalKey))
            kbInternalKey = builder.Configuration["Gateway:KbInternalKey"];
        if (string.IsNullOrEmpty(kbInternalKey))
            kbInternalKey = builder.Configuration["PRONUNCIATION_INTERNAL_KEY"];

        builder.Services
            .AddReverseProxy()
            .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
            .AddTransforms(route =>
            {
                route.AddRequestTransform(context =>
                {
                    var headers = context.ProxyRequest.Headers;
                    // Strip client-spoofable internal/auth headers on ALL routes
                    foreach (var header in StrippedInboundHeaders)
                    {
                        headers.Remove(header);
                    }

                    // B03: Propagate end-to-end correlation ID to every downstream service.
                    var corrId = context.HttpContext.Items[Extensions.CorrelationIdHeader]?.ToString()
                        ?? context.HttpContext.Request.Headers[Extensions.CorrelationIdHeader].FirstOrDefault();
                    if (!string.IsNullOrWhiteSpace(corrId))
                    {
                        headers.Remove(Extensions.CorrelationIdHeader);
                        headers.TryAddWithoutValidation(Extensions.CorrelationIdHeader, corrId);
                    }

                    var routeId = route.Route.RouteId;
                    if (routeId is not ("ai-api" or "ai-kb-api" or "assistant-websocket"))
                        return ValueTask.CompletedTask;

                    var user = context.HttpContext.User;
                    if (user.Identity?.IsAuthenticated != true)
                        return ValueTask.CompletedTask;

                    var id = user.FindFirstValue(CustomClaims.Sub)
                        ?? user.FindFirstValue(ClaimTypes.NameIdentifier);
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        headers.TryAddWithoutValidation("X-Authenticated-User-Id", id);
                        if (!string.IsNullOrEmpty(internalSecret))
                            headers.TryAddWithoutValidation("X-Gateway-Internal-Secret", internalSecret);
                    }

                    var roles = user.FindAll(CustomClaims.Roles)
                        .Concat(user.FindAll(ClaimTypes.Role))
                        .Select(c => c.Value)
                        .Where(v => !string.IsNullOrWhiteSpace(v))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToArray();
                    if (roles.Length > 0)
                    {
                        headers.TryAddWithoutValidation("X-Authenticated-User-Role", string.Join(",", roles));
                    }

                    if (routeId == "assistant-websocket")
                    {
                        var queryAccessToken = context.HttpContext.Request.Query["access_token"].FirstOrDefault();
                        if (!string.IsNullOrWhiteSpace(queryAccessToken))
                        {
                            if (!headers.Contains("Authorization"))
                                headers.TryAddWithoutValidation("Authorization", $"Bearer {queryAccessToken.Trim()}");

                            // Strip access_token from upstream query string to avoid leaking JWT in logs.
                            context.Query.Collection.Remove("access_token");
                        }
                    }

                    if (routeId == "ai-kb-api" && !string.IsNullOrEmpty(kbInternalKey))
                    {
                        headers.TryAddWithoutValidation("X-Internal-Key", kbInternalKey);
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
        app.MapDefaultEndpoints();
        app.UseCors("FE");
        app.UseWebSockets();
        app.UseAuthentication();
        app.UseAuthorization();

        // Block internal exam and internal AI endpoints from external gateway callers
        app.Use(async (context, next) =>
        {
            var path = context.Request.Path;
            if (path.StartsWithSegments("/api-exams/internal", StringComparison.OrdinalIgnoreCase)
                || path.StartsWithSegments("/api-ai/v1/assistant/insights", StringComparison.OrdinalIgnoreCase)
                || path.StartsWithSegments("/api-ai/internal", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            await next();
        });

        app.MapReverseProxy();
        return app;
    }
}
