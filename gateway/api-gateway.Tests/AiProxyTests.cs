using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Shared.Security.Roles;
using Xunit;

public sealed class AiProxyTests
{
    private const string Key = "unit-test-signing-key-at-least-32-bytes";
    private const string Start = "/api-ai/v1/speaking/roleplay/start";

    [Theory]
    [InlineData(null)]
    [InlineData("test-internal-secret")]
    public async Task RequiresJwtAndForwardsOnlyGatewayIdentity(string? secret)
    {
        var downstreamBuilder = WebApplication.CreateBuilder();
        downstreamBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var downstream = downstreamBuilder.Build();
        downstream.MapMethods("/{**path}", ["GET", "POST"], (HttpContext ctx) => new ProxyResult(
            ctx.Request.Path, ctx.Request.Headers["X-Authenticated-User-Id"].ToString(),
            ctx.Request.Headers["X-Gateway-Auth-Verified"].ToString(),
            ctx.Request.Headers["X-Gateway-Internal-Secret"].ToString()));
        await downstream.StartAsync();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.Sources.Clear();
        builder.Configuration.SetBasePath(AppContext.BaseDirectory).AddJsonFile("gateway-appsettings.json")
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:Issuer"] = "test-issuer", ["JwtSettings:Audience"] = "test-audience", ["JwtSettings:SignKey"] = Key,
                ["ReverseProxy:Clusters:ai-cluster:Destinations:d1:Address"] = downstream.Urls.Single(),
                ["Gateway:InternalAuthSecret"] = secret
            });
        await using var gateway = Program.BuildApp(builder);
        await gateway.StartAsync();
        using var client = gateway.GetTestClient();
        client.DefaultRequestHeaders.Add("X-Authenticated-User-Id", "forged-user");
        client.DefaultRequestHeaders.Add("X-Gateway-Auth-Verified", "true");
        client.DefaultRequestHeaders.Add("X-Gateway-Internal-Secret", "forged-secret");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync(Start, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api-ai/healthz")).StatusCode);
        Assert.Equal(new ProxyResult("/api/health", "", "", ""), await client.GetFromJsonAsync<ProxyResult>("/api-ai/health"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api-ai/health", null)).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt("OTHER"));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync(Start, null)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Jwt(Roles.User));
        var response = await client.PostAsync(Start, null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new ProxyResult("/api/v1/speaking/roleplay/start", "jwt-user", "", secret ?? ""),
            await response.Content.ReadFromJsonAsync<ProxyResult>());
    }

    [Fact]
    public void RejectsUnexpandedJwtSignKeyPlaceholder()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.Sources.Clear();
        builder.Configuration.SetBasePath(AppContext.BaseDirectory).AddJsonFile("gateway-appsettings.json");
        Assert.Throws<InvalidOperationException>(() => Program.BuildApp(builder));
    }

    [Fact]
    public async Task DoesNotExposeInternalExamRoute()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.Sources.Clear();
        builder.Configuration.SetBasePath(AppContext.BaseDirectory).AddJsonFile("gateway-appsettings.json")
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:Issuer"] = "test-issuer",
                ["JwtSettings:Audience"] = "test-audience",
                ["JwtSettings:SignKey"] = Key,
            });
        await using var gateway = Program.BuildApp(builder);
        await gateway.StartAsync();
        using var client = gateway.GetTestClient();

        var response = await client.GetAsync("/api/internal/exams/00000000-0000-0000-0000-000000000001/delivery?showAnswers=true");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static string Jwt(string role) => new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
        "test-issuer", "test-audience", [new Claim("sub", "jwt-user"), new Claim("roles", role)],
        expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Key)), SecurityAlgorithms.HmacSha256)));

    private sealed record ProxyResult(string Path, string UserId, string Verified, string Secret);
}
