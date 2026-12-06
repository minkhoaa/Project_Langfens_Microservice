using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using auth_service.Infrastructure.Persistence;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Shared.Security.Claims;

namespace auth_service.Application.Common;

public interface IJwtTokenFactory
{
    Task<string> CreateTokenAsync(User user, IEnumerable<string> roles,
        IEnumerable<string> scopes,
        string sid,
        CancellationToken ct);

    object GetJwks();
}

public class JwtTokenFactory : IJwtTokenFactory, IDisposable
{
    private readonly JwtSettings _settings;
    private readonly RSA? _rsa;
    private readonly RsaSecurityKey? _rsaKey;
    private readonly RSAParameters? _publicParams;

    public JwtTokenFactory(IOptions<JwtSettings> jwt)
    {
        _settings = jwt.Value;

        if (_settings.AccessTokenLifetimeSeconds <= 0)
            throw new InvalidOperationException("AccessTokenLifetimeSeconds must be a positive value");

        if (!string.IsNullOrWhiteSpace(_settings.RsaPrivateKeyPem))
        {
            var normalizedPem = _settings.RsaPrivateKeyPem.Replace("\\n", "\n").Trim();
            _rsa = RSA.Create();
            _rsa.ImportFromPem(normalizedPem);
            _rsaKey = new RsaSecurityKey(_rsa)
            {
                KeyId = string.IsNullOrWhiteSpace(_settings.KeyId) ? null : _settings.KeyId
            };
            _publicParams = _rsa.ExportParameters(includePrivateParameters: false);
        }
    }

    public Task<string> CreateTokenAsync(User user, IEnumerable<string> roles, IEnumerable<string> scopes,
        string sid, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;

        var claims = new List<Claim>
        {
            new (CustomClaims.Sub, user.Id),
            new (CustomClaims.Scope, string.Join(' ', scopes)),
            new ("sid", sid)
        };
        foreach (var role in roles)
        {
            claims.Add(new Claim(CustomClaims.Roles, role));
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        claims.Add(new Claim(JwtRegisteredClaimNames.Iat, now.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64));
        claims.Add(new Claim(JwtRegisteredClaimNames.Nbf, now.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64));
        claims.Add(new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")));

        SigningCredentials creds;
        if (_rsaKey is not null)
        {
            creds = new SigningCredentials(_rsaKey, SecurityAlgorithms.RsaSha256);
        }
        else if (!string.IsNullOrWhiteSpace(_settings.SignKey))
        {
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_settings.SignKey));
            creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        }
        else
        {
            throw new InvalidOperationException("Either RsaPrivateKeyPem or SignKey must be configured");
        }

        var token = new JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.Audience,
            claims: claims,
            expires: DateTime.UtcNow.AddSeconds(_settings.AccessTokenLifetimeSeconds),
            signingCredentials: creds
        );
        var handler = new JwtSecurityTokenHandler();
        var accessToken = handler.WriteToken(token);
        return Task.FromResult(accessToken);
    }

    public object GetJwks()
    {
        if (_publicParams is not { Modulus: not null, Exponent: not null } p)
        {
            return new { keys = Array.Empty<object>() };
        }

        return new
        {
            keys = new[]
            {
                new
                {
                    kty = "RSA",
                    use = "sig",
                    alg = "RS256",
                    kid = string.IsNullOrWhiteSpace(_settings.KeyId) ? "default" : _settings.KeyId,
                    n = Base64UrlEncoder.Encode(p.Modulus),
                    e = Base64UrlEncoder.Encode(p.Exponent)
                }
            }
        };
    }

    public void Dispose()
    {
        _rsa?.Dispose();
    }
}
