using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Shared.Bootstrap;

namespace Microsoft.Extensions.DependencyInjection;

// Bootstrap extensions (api-gateway specific)

public static class GatewayBootstrapExtensions
{
    // Config-driven auth (gateway pattern: supports HS256 SignKey + RS256 JWKS/PublicKeyPem + WS query token)

    public static IServiceCollection AddLangfensAuth(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var section = configuration.GetSection("JwtSettings");
        var jwt = section.Get<JwtSettings>() ?? new JwtSettings();

        if (string.IsNullOrWhiteSpace(jwt.SignKey) || jwt.SignKey.StartsWith("${", StringComparison.Ordinal))
            jwt.SignKey = configuration["JwtSettings__SignKey"] ?? string.Empty;
        if (string.IsNullOrWhiteSpace(jwt.JwksUrl))
            jwt.JwksUrl = configuration["JwtSettings__JwksUrl"];
        if (string.IsNullOrWhiteSpace(jwt.PublicKeyPem))
            jwt.PublicKeyPem = configuration["JwtSettings__PublicKeyPem"];

        if (string.IsNullOrWhiteSpace(jwt.SignKey)
            && string.IsNullOrWhiteSpace(jwt.JwksUrl)
            && string.IsNullOrWhiteSpace(jwt.PublicKeyPem))
        {
            throw new InvalidOperationException(
                "One of JwtSettings__SignKey, JwtSettings__JwksUrl, or JwtSettings__PublicKeyPem is required");
        }

        services.Configure<JwtSettings>(options =>
        {
            options.Issuer = jwt.Issuer;
            options.Audience = jwt.Audience;
            options.SignKey = jwt.SignKey;
            options.JwksUrl = jwt.JwksUrl;
            options.PublicKeyPem = jwt.PublicKeyPem;
            options.AccessTokenLifetimeSeconds = jwt.AccessTokenLifetimeSeconds;
        });

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = LangfensBootstrapExtensions.BuildTokenValidationParameters(jwt);
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var accessToken = context.Request.Query["access_token"];
                        var path = context.HttpContext.Request.Path;
                        if (!string.IsNullOrWhiteSpace(accessToken)
                            && (path.StartsWithSegments("/ws/assistant", StringComparison.OrdinalIgnoreCase)
                                || path.StartsWithSegments("/ws/speaking", StringComparison.OrdinalIgnoreCase)))
                        {
                            context.Token = accessToken;
                        }
                        return Task.CompletedTask;
                    }
                };
            });

        JwtSecurityTokenHandler.DefaultMapInboundClaims = false;
        return services;
    }
}
