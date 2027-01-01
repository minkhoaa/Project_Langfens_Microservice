using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Shared.Security.Claims;
using Shared.Security.Roles;
using Xunit;

namespace api_gateway.Tests;

public sealed class SecurityHardeningTests
{
    private const string HsKey = "unit-test-signing-key-at-least-32-bytes";

    [Fact]
    public async Task StripsSpoofedHeadersAcrossAllRoutes_AndBlocksExternalInternalExamCalls()
    {
        var examDownstreamHit = false;
        var examBuilder = WebApplication.CreateBuilder();
        examBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var examDownstream = examBuilder.Build();
        examDownstream.MapMethods("/{**path}", ["GET", "POST"], (HttpContext ctx) =>
        {
            if (ctx.Request.Path.StartsWithSegments("/api/internal", StringComparison.OrdinalIgnoreCase))
                examDownstreamHit = true;

            return Results.Json(new HeaderProbe(
                ctx.Request.Path.Value ?? "",
                ctx.Request.Headers["X-Internal-Key"].ToString(),
                ctx.Request.Headers["X-Pronunciation-Key"].ToString(),
                ctx.Request.Headers["X-Service-Bridge-Key"].ToString(),
                ctx.Request.Headers["X-Authenticated-User-Id"].ToString(),
                ctx.Request.Headers["X-Gateway-Internal-Secret"].ToString(),
                ctx.Request.Headers["X-Authenticated-User-Role"].ToString(),
                ctx.Request.Headers["X-Gateway-Auth-Verified"].ToString()));
        });
        await examDownstream.StartAsync();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.Sources.Clear();
        builder.Configuration.SetBasePath(AppContext.BaseDirectory).AddJsonFile("gateway-appsettings.json")
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:Issuer"] = "test-issuer",
                ["JwtSettings:Audience"] = "test-audience",
                ["JwtSettings:SignKey"] = HsKey,
                ["ReverseProxy:Clusters:exam-cluster:Destinations:d1:Address"] = examDownstream.Urls.Single(),
                ["Gateway:InternalAuthSecret"] = "real-gateway-secret",
                ["KB_ADMIN_KEY"] = "real-kb-key",
            });
        await using var gateway = Program.BuildApp(builder);
        await gateway.StartAsync();
        using var client = gateway.GetTestClient();

        // 1. /api-exams/internal/* must fail closed with 403 before reaching exam-service.
        var blocked = await client.GetAsync("/api-exams/internal/exams/11111111-1111-1111-1111-111111111111/delivery?showAnswers=true");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.False(examDownstreamHit);

        // 2. Non-AI routes (exams-api) must still strip all 7 spoofable inbound headers.
        using var spoofedReq = new HttpRequestMessage(HttpMethod.Get, "/api-exams/public/healthcheck");
        spoofedReq.Headers.Add("X-Internal-Key", "spoof-internal");
        spoofedReq.Headers.Add("X-Pronunciation-Key", "spoof-pron");
        spoofedReq.Headers.Add("X-Service-Bridge-Key", "spoof-bridge");
        spoofedReq.Headers.Add("X-Authenticated-User-Id", "spoof-user");
        spoofedReq.Headers.Add("X-Gateway-Internal-Secret", "spoof-secret");
        spoofedReq.Headers.Add("X-Authenticated-User-Role", "ADMIN");
        spoofedReq.Headers.Add("X-Gateway-Auth-Verified", "true");

        var examsResp = await client.SendAsync(spoofedReq);
        examsResp.EnsureSuccessStatusCode();
        var probe = await examsResp.Content.ReadFromJsonAsync<HeaderProbe>();
        Assert.NotNull(probe);
        Assert.Equal("", probe!.InternalKey);
        Assert.Equal("", probe.PronunciationKey);
        Assert.Equal("", probe.ServiceBridgeKey);
        Assert.Equal("", probe.AuthenticatedUserId);
        Assert.Equal("", probe.GatewayInternalSecret);
        Assert.Equal("", probe.AuthenticatedUserRole);
        Assert.Equal("", probe.GatewayAuthVerified);
    }

    [Fact]
    public async Task KbRoutes_RequireGenerationAdminRole_AndInjectConfiguredInternalKeyOnly()
    {
        var aiBuilder = WebApplication.CreateBuilder();
        aiBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var aiDownstream = aiBuilder.Build();
        aiDownstream.MapMethods("/{**path}", ["GET", "POST"], (HttpContext ctx) => Results.Json(new HeaderProbe(
            ctx.Request.Path.Value ?? "",
            ctx.Request.Headers["X-Internal-Key"].ToString(),
            ctx.Request.Headers["X-Pronunciation-Key"].ToString(),
            ctx.Request.Headers["X-Service-Bridge-Key"].ToString(),
            ctx.Request.Headers["X-Authenticated-User-Id"].ToString(),
            ctx.Request.Headers["X-Gateway-Internal-Secret"].ToString(),
            ctx.Request.Headers["X-Authenticated-User-Role"].ToString(),
            ctx.Request.Headers["X-Gateway-Auth-Verified"].ToString())));
        await aiDownstream.StartAsync();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.Sources.Clear();
        builder.Configuration.SetBasePath(AppContext.BaseDirectory).AddJsonFile("gateway-appsettings.json")
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:Issuer"] = "test-issuer",
                ["JwtSettings:Audience"] = "test-audience",
                ["JwtSettings:SignKey"] = HsKey,
                ["ReverseProxy:Clusters:ai-cluster:Destinations:d1:Address"] = aiDownstream.Urls.Single(),
                ["Gateway:InternalAuthSecret"] = "gateway-secret-123",
                ["KB_ADMIN_KEY"] = "kb-secret-xyz",
            });
        await using var gateway = Program.BuildApp(builder);
        await gateway.StartAsync();
        using var client = gateway.GetTestClient();

        // Anonymous -> 401
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api-ai/v1/kb/status")).StatusCode);

        // Normal USER -> 403
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MakeHsJwt("u-1", Roles.User));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api-ai/v1/kb/status")).StatusCode);

        // CONTENT_REVIEWER -> 200, spoofed X-Internal-Key/X-Pronunciation-Key stripped, configured KB key injected
        using var reviewerReq = new HttpRequestMessage(HttpMethod.Get, "/api-ai/v1/kb/status");
        reviewerReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", MakeHsJwt("rev-1", Roles.ContentReviewer));
        reviewerReq.Headers.Add("X-Internal-Key", "forged-kb-key");
        reviewerReq.Headers.Add("X-Pronunciation-Key", "forged-pron-key");
        reviewerReq.Headers.Add("X-Gateway-Auth-Verified", "true");

        var reviewerResp = await client.SendAsync(reviewerReq);
        reviewerResp.EnsureSuccessStatusCode();
        var probe = await reviewerResp.Content.ReadFromJsonAsync<HeaderProbe>();
        Assert.NotNull(probe);
        Assert.Equal("/api/v1/kb/status", probe!.Path);
        Assert.Equal("kb-secret-xyz", probe.InternalKey);
        Assert.Equal("", probe.PronunciationKey);
        Assert.Equal("rev-1", probe.AuthenticatedUserId);
        Assert.Equal("gateway-secret-123", probe.GatewayInternalSecret);
        Assert.Equal(Roles.ContentReviewer, probe.AuthenticatedUserRole);
        Assert.Equal("", probe.GatewayAuthVerified);
    }

    [Fact]
    public async Task ValidatesRs256TokensViaJwksEndpoint_AndRejectsTokensSignedByWrongRsaKey()
    {
        using var rsa = RSA.Create(2048);
        using var rogueRsa = RSA.Create(2048);
        var pubParams = rsa.ExportParameters(includePrivateParameters: false);
        const string kid = "test-rsa-key-1";

        var jwksServerBuilder = WebApplication.CreateBuilder();
        jwksServerBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var jwksServer = jwksServerBuilder.Build();
        jwksServer.MapGet("/.well-known/jwks.json", () => Results.Json(new
        {
            keys = new[]
            {
                new
                {
                    kty = "RSA",
                    use = "sig",
                    alg = "RS256",
                    kid,
                    n = Base64UrlEncoder.Encode(pubParams.Modulus!),
                    e = Base64UrlEncoder.Encode(pubParams.Exponent!),
                }
            }
        }));
        await jwksServer.StartAsync();

        var aiBuilder = WebApplication.CreateBuilder();
        aiBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var aiDownstream = aiBuilder.Build();
        aiDownstream.MapPost("/{**path}", (HttpContext ctx) =>
            Results.Ok(new { userId = ctx.Request.Headers["X-Authenticated-User-Id"].ToString() }));
        await aiDownstream.StartAsync();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.Sources.Clear();
        builder.Configuration.SetBasePath(AppContext.BaseDirectory).AddJsonFile("gateway-appsettings.json")
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:Issuer"] = "rs256-issuer",
                ["JwtSettings:Audience"] = "rs256-audience",
                ["JwtSettings:JwksUrl"] = $"{jwksServer.Urls.Single()}/.well-known/jwks.json",
                ["ReverseProxy:Clusters:ai-cluster:Destinations:d1:Address"] = aiDownstream.Urls.Single(),
            });
        await using var gateway = Program.BuildApp(builder);
        await gateway.StartAsync();
        using var client = gateway.GetTestClient();

        var validKey = new RsaSecurityKey(rsa) { KeyId = kid };
        var validJwt = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            "rs256-issuer",
            "rs256-audience",
            [new Claim(CustomClaims.Sub, "rsa-user-1"), new Claim(CustomClaims.Roles, Roles.User)],
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(validKey, SecurityAlgorithms.RsaSha256)));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", validJwt);
        var okResp = await client.PostAsync("/api-ai/v1/speaking/roleplay/start", null);
        Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);
        var okBody = await okResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("rsa-user-1", okBody.GetProperty("userId").GetString());

        // Rogue RSA key (even with matching kid) must be rejected.
        var rogueKey = new RsaSecurityKey(rogueRsa) { KeyId = kid };
        var rogueJwt = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            "rs256-issuer",
            "rs256-audience",
            [new Claim(CustomClaims.Sub, "attacker"), new Claim(CustomClaims.Roles, Roles.Admin)],
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(rogueKey, SecurityAlgorithms.RsaSha256)));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", rogueJwt);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api-ai/v1/speaking/roleplay/start", null)).StatusCode);
    }

    [Fact]
    public async Task BlocksAssistantInsightsAndInternalAiRoutes_ForUserAndAdmin()
    {
        var aiDownstreamHit = false;
        var aiBuilder = WebApplication.CreateBuilder();
        aiBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var aiDownstream = aiBuilder.Build();
        aiDownstream.MapMethods("/{**path}", ["GET", "POST"], () =>
        {
            aiDownstreamHit = true;
            return Results.Ok(new { ok = true });
        });
        await aiDownstream.StartAsync();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.Sources.Clear();
        builder.Configuration.SetBasePath(AppContext.BaseDirectory).AddJsonFile("gateway-appsettings.json")
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:Issuer"] = "test-issuer",
                ["JwtSettings:Audience"] = "test-audience",
                ["JwtSettings:SignKey"] = HsKey,
                ["ReverseProxy:Clusters:ai-cluster:Destinations:d1:Address"] = aiDownstream.Urls.Single(),
                ["Gateway:InternalAuthSecret"] = "gateway-secret-123",
                ["KB_ADMIN_KEY"] = "kb-secret-xyz",
            });
        await using var gateway = Program.BuildApp(builder);
        await gateway.StartAsync();
        using var client = gateway.GetTestClient();

        // Both USER and ADMIN must get 403 on /api-ai/v1/assistant/insights and /api-ai/internal/*
        foreach (var role in new[] { Roles.User, Roles.ContentReviewer, Roles.Admin })
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MakeHsJwt("u-test", role));
            var insightsResp = await client.PostAsJsonAsync("/api-ai/v1/assistant/insights", new
            {
                system_prompt = "override",
                user_prompt = "arbitrary groq proxy attempt"
            });
            Assert.Equal(HttpStatusCode.Forbidden, insightsResp.StatusCode);

            var internalResp = await client.PostAsJsonAsync("/api-ai/internal/v1/assistant/insights", new
            {
                system_prompt = "override",
                user_prompt = "arbitrary groq proxy attempt"
            });
            Assert.Equal(HttpStatusCode.Forbidden, internalResp.StatusCode);
        }

        Assert.False(aiDownstreamHit);
    }

    [Fact]
    public async Task KbRoutes_DoNotFallBackToPronunciationInternalKey_WhenKbAdminKeyUnset()
    {
        var aiBuilder = WebApplication.CreateBuilder();
        aiBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var aiDownstream = aiBuilder.Build();
        aiDownstream.MapMethods("/{**path}", ["GET", "POST"], (HttpContext ctx) => Results.Json(new HeaderProbe(
            ctx.Request.Path.Value ?? "",
            ctx.Request.Headers["X-Internal-Key"].ToString(),
            ctx.Request.Headers["X-Pronunciation-Key"].ToString(),
            ctx.Request.Headers["X-Service-Bridge-Key"].ToString(),
            ctx.Request.Headers["X-Authenticated-User-Id"].ToString(),
            ctx.Request.Headers["X-Gateway-Internal-Secret"].ToString(),
            ctx.Request.Headers["X-Authenticated-User-Role"].ToString(),
            ctx.Request.Headers["X-Gateway-Auth-Verified"].ToString())));
        await aiDownstream.StartAsync();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.Sources.Clear();
        builder.Configuration.SetBasePath(AppContext.BaseDirectory).AddJsonFile("gateway-appsettings.json")
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:Issuer"] = "test-issuer",
                ["JwtSettings:Audience"] = "test-audience",
                ["JwtSettings:SignKey"] = HsKey,
                ["ReverseProxy:Clusters:ai-cluster:Destinations:d1:Address"] = aiDownstream.Urls.Single(),
                ["Gateway:InternalAuthSecret"] = "gateway-secret-123",
                ["PRONUNCIATION_INTERNAL_KEY"] = "pron-key-must-never-leak-to-kb-channel",
            });
        await using var gateway = Program.BuildApp(builder);
        await gateway.StartAsync();
        using var client = gateway.GetTestClient();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MakeHsJwt("admin-1", Roles.Admin));
        var resp = await client.GetAsync("/api-ai/v1/kb/status");
        resp.EnsureSuccessStatusCode();
        var probe = await resp.Content.ReadFromJsonAsync<HeaderProbe>();
        Assert.NotNull(probe);
        Assert.Equal("", probe!.InternalKey);
        Assert.Equal("gateway-secret-123", probe.GatewayInternalSecret);
    }

    private static string MakeHsJwt(string sub, string role) => new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
        "test-issuer",
        "test-audience",
        [new Claim(CustomClaims.Sub, sub), new Claim(CustomClaims.Roles, role)],
        expires: DateTime.UtcNow.AddMinutes(5),
        signingCredentials: new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(HsKey)),
            SecurityAlgorithms.HmacSha256)));

    private sealed record HeaderProbe(
        string Path,
        string InternalKey,
        string PronunciationKey,
        string ServiceBridgeKey,
        string AuthenticatedUserId,
        string GatewayInternalSecret,
        string AuthenticatedUserRole,
        string GatewayAuthVerified);
}
