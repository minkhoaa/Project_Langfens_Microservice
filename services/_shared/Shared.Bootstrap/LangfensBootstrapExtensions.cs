using System.Collections.Concurrent;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using MassTransit;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Shared.Bootstrap;
using Shared.Security.Claims;

namespace Microsoft.Extensions.DependencyInjection;

public static class LangfensBootstrapExtensions
{
    private static readonly HttpClient JwksHttpClient = new() { Timeout = TimeSpan.FromSeconds(5) };
    private static readonly ConcurrentDictionary<string, (IReadOnlyList<SecurityKey> Keys, DateTime FetchedAtUtc)> JwksCache = new();
    private static readonly TimeSpan JwksTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan JwksMinRefreshInterval = TimeSpan.FromSeconds(30);

    public static IServiceCollection AddLangfensAuth(
        this IServiceCollection services,
        Func<string, string?> getEnv,
        bool saveToken = true,
        bool mapInboundClaims = false)
    {
        var issuer       = getEnv("JwtSettings__Issuer")
                           ?? throw new InvalidOperationException("JwtSettings__Issuer is required");
        var aud          = getEnv("JwtSettings__Audience")
                           ?? throw new InvalidOperationException("JwtSettings__Audience is required");
        var signKey      = getEnv("JwtSettings__SignKey") ?? string.Empty;
        var jwksUrl      = getEnv("JwtSettings__JwksUrl");
        var publicKeyPem = getEnv("JwtSettings__PublicKeyPem");

        if (string.IsNullOrWhiteSpace(signKey)
            && string.IsNullOrWhiteSpace(jwksUrl)
            && string.IsNullOrWhiteSpace(publicKeyPem))
        {
            throw new InvalidOperationException(
                "One of JwtSettings__SignKey, JwtSettings__JwksUrl, or JwtSettings__PublicKeyPem is required");
        }

        var jwt = new JwtSettings
        {
            Issuer = issuer,
            Audience = aud,
            SignKey = signKey,
            JwksUrl = string.IsNullOrWhiteSpace(jwksUrl) ? null : jwksUrl.Trim(),
            PublicKeyPem = string.IsNullOrWhiteSpace(publicKeyPem) ? null : publicKeyPem,
            AccessTokenLifetimeSeconds = int.TryParse(
                getEnv("JwtSettings__AccessTokenLifetimeSeconds"), out var ttl) ? ttl : 15,
        };
        services.AddSingleton(jwt);

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.SaveToken = saveToken;
                options.MapInboundClaims = mapInboundClaims;
                options.TokenValidationParameters = BuildTokenValidationParameters(jwt);
            });

        return services;
    }

    public static TokenValidationParameters BuildTokenValidationParameters(JwtSettings jwt)
    {
        var staticKeys = new List<SecurityKey>();
        if (!string.IsNullOrWhiteSpace(jwt.SignKey))
        {
            staticKeys.Add(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SignKey)));
        }

        if (!string.IsNullOrWhiteSpace(jwt.PublicKeyPem))
        {
            var rsa = RSA.Create();
            rsa.ImportFromPem(jwt.PublicKeyPem);
            staticKeys.Add(new RsaSecurityKey(rsa));
        }

        var validation = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateIssuerSigningKey = true,
            ValidateLifetime = true,
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKeys = staticKeys,
            ClockSkew = TimeSpan.Zero,
            NameClaimType = CustomClaims.Sub,
            RoleClaimType = CustomClaims.Roles,
        };

        if (!string.IsNullOrWhiteSpace(jwt.JwksUrl))
        {
            var jwksUrl = jwt.JwksUrl;
            validation.IssuerSigningKeyResolver = (_, _, kid, _) =>
            {
                var jwksKeys = ResolveJwksKeys(jwksUrl, kid);
                if (staticKeys.Count == 0)
                    return jwksKeys;

                var combined = new List<SecurityKey>(jwksKeys.Count + staticKeys.Count);
                combined.AddRange(jwksKeys);
                combined.AddRange(staticKeys);
                return combined;
            };
        }

        return validation;
    }

    private static IReadOnlyList<SecurityKey> ResolveJwksKeys(string jwksUrl, string? kid)
    {
        var now = DateTime.UtcNow;
        if (JwksCache.TryGetValue(jwksUrl, out var cached))
        {
            var age = now - cached.FetchedAtUtc;
            var hasMatchingKid = string.IsNullOrEmpty(kid)
                || cached.Keys.Any(k => string.Equals(k.KeyId, kid, StringComparison.Ordinal));
            if (age < JwksTtl && (hasMatchingKid || age < JwksMinRefreshInterval))
                return cached.Keys;
        }

        try
        {
            var json = JwksHttpClient.GetStringAsync(jwksUrl).GetAwaiter().GetResult();
            var jwks = new JsonWebKeySet(json);
            var keys = jwks.GetSigningKeys().ToList();
            JwksCache[jwksUrl] = (keys, now);
            return keys;
        }
        catch
        {
            return JwksCache.TryGetValue(jwksUrl, out var stale) ? stale.Keys : Array.Empty<SecurityKey>();
        }
    }

    public static IServiceCollection AddLangfensCors(
        this IServiceCollection services,
        string[]? defaultOrigins = null)
    {
        var defaults = defaultOrigins != null
            ? string.Join(",", defaultOrigins)
            : "http://localhost:3000,http://127.0.0.1:3000";
        var origins = (Environment.GetEnvironmentVariable("CORS_ALLOWED_ORIGINS") ?? defaults)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        services.AddCors(options =>
        {
            options.AddPolicy("FE", policy => policy
                .WithOrigins(origins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials());
        });
        return services;
    }

    public static IServiceCollection AddLangfensSwagger(
        this IServiceCollection services,
        string title)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo { Title = title, Version = "v1" });
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                In = ParameterLocation.Header,
                Type = SecuritySchemeType.Http,
                Scheme = "Bearer",
                BearerFormat = "JWT",
                Description = "Enter token",
            });
            options.AddSecurityRequirement(_ => new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecuritySchemeReference("Bearer"),
                    new List<string>()
                },
            });
        });
        return services;
    }

    public static WebApplication UseLangfensSwagger(this WebApplication app)
    {
        if (!app.Environment.IsProduction())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }
        return app;
    }

    public static RabbitMqConfig BuildRabbitMqConfig(Func<string, string?> getEnv)
    {
        return new RabbitMqConfig
        {
            Host        = getEnv("RABBITMQ__HOST") ?? "localhost",
            Username    = getEnv("RABBITMQ__USERNAME")
                          ?? throw new InvalidOperationException("RABBITMQ__USERNAME is required"),
            Password    = getEnv("RABBITMQ__PASSWORD")
                          ?? throw new InvalidOperationException("RABBITMQ__PASSWORD is required"),
            VirtualHost = getEnv("RABBITMQ__VHOST") ?? "/",
            Port        = ushort.TryParse(getEnv("RABBITMQ__PORT"), out var p) ? p : (ushort)5672,
            UseSsl      = bool.TryParse(getEnv("RABBITMQ__USESSL"), out var s) && s,
        };
    }

    public static void ConfigureRabbitMqHost(
        this IRabbitMqBusFactoryConfigurator configurator,
        RabbitMqConfig config)
    {
        configurator.Host(config.Host, config.Port, config.VirtualHost, h =>
        {
            h.Username(config.Username);
            h.Password(config.Password);
            if (config.UseSsl)
                h.UseSsl(k => k.Protocol = SslProtocols.Tls12);
        });
    }
}
