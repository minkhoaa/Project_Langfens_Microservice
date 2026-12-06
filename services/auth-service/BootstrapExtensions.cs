using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Shared.Bootstrap;
using Shared.Security.Claims;

namespace Microsoft.Extensions.DependencyInjection;

// Bootstrap extensions (auth-service specific)

public static class AuthBootstrapExtensions
{
    public static IServiceCollection AddLangfensAuthEnv(
        this IServiceCollection services,
        Func<string, string?> getEnv)
    {
        var issuer = getEnv("JwtSettings__Issuer")
                     ?? throw new InvalidOperationException("JwtSettings__Issuer is required");
        var aud = getEnv("JwtSettings__Audience")
                  ?? throw new InvalidOperationException("JwtSettings__Audience is required");
        var signKey = getEnv("JwtSettings__SignKey") ?? string.Empty;
        var rsaPrivatePem = getEnv("JwtSettings__RsaPrivateKeyPem");
        var rsaPublicPem = getEnv("JwtSettings__PublicKeyPem");
        var keyId = getEnv("JwtSettings__KeyId");

        if (string.IsNullOrWhiteSpace(signKey)
            && string.IsNullOrWhiteSpace(rsaPrivatePem)
            && string.IsNullOrWhiteSpace(rsaPublicPem))
        {
            throw new InvalidOperationException("JwtSettings:SignKey or RSA key is not configured.");
        }

        var keys = new List<SecurityKey>();
        if (!string.IsNullOrWhiteSpace(rsaPublicPem))
        {
            var rsa = RSA.Create();
            rsa.ImportFromPem(rsaPublicPem.Replace("\\n", "\n").Trim());
            keys.Add(new RsaSecurityKey(rsa) { KeyId = string.IsNullOrWhiteSpace(keyId) ? null : keyId });
        }
        else if (!string.IsNullOrWhiteSpace(rsaPrivatePem))
        {
            var rsa = RSA.Create();
            rsa.ImportFromPem(rsaPrivatePem.Replace("\\n", "\n").Trim());
            var pubOnly = RSA.Create(rsa.ExportParameters(includePrivateParameters: false));
            keys.Add(new RsaSecurityKey(pubOnly) { KeyId = string.IsNullOrWhiteSpace(keyId) ? null : keyId });
        }

        if (!string.IsNullOrWhiteSpace(signKey))
        {
            keys.Add(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signKey)));
        }

        var jwt = new JwtSettings
        {
            Issuer = issuer,
            Audience = aud,
            SignKey = signKey,
            PublicKeyPem = rsaPublicPem,
        };
        services.AddSingleton(jwt);

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKeys = keys,
                    ClockSkew = TimeSpan.Zero,
                    NameClaimType = CustomClaims.Sub,
                    RoleClaimType = CustomClaims.Roles,
                };
            });

        JwtSecurityTokenHandler.DefaultMapInboundClaims = false;
        return services;
    }
}
