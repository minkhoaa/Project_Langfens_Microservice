using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Moq;
using Shared.Security.Roles;
using speaking_service.Features.Roleplay;
using speaking_service.Infrastructure.Persistence;
using Xunit;

namespace SpeakingPronunciation.Tests;

public sealed class RoleplayHistoryTests : IAsyncLifetime
{
    private const string Path = "/api/speaking/roleplay/sessions";
    private const string Key = "roleplay-test-signing-key-at-least-32-bytes";
    private WebApplication app = null!;
    private HttpClient client = null!;
    private readonly Mock<IAiMemoryClient> aiMemory = new();
    private readonly Guid owner = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        aiMemory.Setup(x => x.DeleteSessionMemoryAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        aiMemory.Setup(x => x.DeleteAllUserMemoryAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        // Share one in-memory database between request scopes, never use production startup.
        var name = Guid.NewGuid().ToString();
        builder.Services.AddDbContext<SpeakingDbContext>(opt => opt.UseInMemoryDatabase(name));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(aiMemory.Object);
        builder.Services.AddLangfensAuth(key => key switch
        {
            "JwtSettings__Issuer" => "issuer",
            "JwtSettings__Audience" => "audience",
            "JwtSettings__SignKey" => Key,
            _ => null
        });
        builder.Services.AddAuthorization();
        app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapRoleplayHistory();
        await app.StartAsync();
        client = app.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
    }

    [Fact]
    public async Task AllEndpointsRequireJwtAndEvenAdminCannotAccessAnotherOwnersHistory()
    {
        var missing = $"{Path}/{Guid.NewGuid()}";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Path, Payload())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(missing)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"{missing}/complete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync(missing)).StatusCode);
        SignIn(owner, "OTHER");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Path)).StatusCode);
        SignIn(Guid.Empty);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Path)).StatusCode);

        SignIn(owner);
        var id = await Sync(Payload(Turn(1, "agent", "Hello!")));
        var other = Guid.NewGuid();
        SignIn(other, Roles.Admin);
        Assert.Empty((await client.GetFromJsonAsync<JsonElement>(Path)).EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Path}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"{Path}/{id}/complete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"{Path}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Path, new
        {
            expectedUserId = owner, externalSessionId = "external-id", scenarioSlug = "cafe", scenarioTitle = "Café", turns = Array.Empty<object>()
        })).StatusCode);
        Assert.NotEqual(id, await Sync(Payload()));
        SignIn(owner);
        Assert.Single((await client.GetFromJsonAsync<JsonElement>(Path)).EnumerateArray());
    }

    [Fact]
    public async Task ResyncUpdatesByIndexAndPreservesOtherTurns()
    {
        SignIn(owner);
        var id = await Sync(Payload(Turn(2, "user", "Old text", .2), Turn(1, "agent", "Hello!")));
        Assert.Equal(id, await Sync(Payload(Turn(2, "user", "New text", .8))));
        var detail = await client.GetFromJsonAsync<JsonElement>($"{Path}/{id}");
        Assert.Equal(new[] { "Hello!", "New text" }, detail.GetProperty("turns").EnumerateArray().Select(t => t.GetProperty("text").GetString()));
        Assert.Equal(.8, detail.GetProperty("avgContentScore").GetDouble());
        Assert.Equal(1, detail.GetProperty("turnCount").GetInt32());
        Assert.Equal("active", detail.GetProperty("report").GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Path,
            Payload(Turn(2, "user", "One"), Turn(2, "user", "Duplicate")))).StatusCode);
    }

    [Fact]
    public async Task CompleteStoresNullAwareReportAndDeleteRemovesTurns()
    {
        SignIn(owner);
        var id = await Sync(Payload(Turn(1, "agent", "Hello!", 1, 1), Turn(2, "user", "Tea", .5, null, "Use full sentences", true),
            Turn(3, "agent", "What size?"), Turn(4, "user", "A small tea", null, 0, "Use full sentences"),
            Turn(5, "user", "Thanks", 1, .8)));
        using var completed = await client.PostAsync($"{Path}/{id}/complete", null);
        completed.EnsureSuccessStatusCode();
        var detail = await completed.Content.ReadFromJsonAsync<JsonElement>();
        var report = detail.GetProperty("report");
        Assert.Equal("completed", report.GetProperty("status").GetString());
        Assert.Equal(.75, report.GetProperty("avgContentScore").GetDouble());
        Assert.Equal(.4, report.GetProperty("avgGrammarScore").GetDouble());
        Assert.Equal(JsonValueKind.Null, report.GetProperty("avgLexicalScore").ValueKind);
        Assert.Equal(JsonValueKind.Null, report.GetProperty("avgFluencyScore").ValueKind);
        Assert.Equal(3, report.GetProperty("userTurnCount").GetInt32());
        Assert.Equal(2, report.GetProperty("agentTurnCount").GetInt32());
        Assert.Equal(1, report.GetProperty("offTopicCount").GetInt32());
        Assert.Equal(2, report.GetProperty("focusAreas")[0].GetProperty("count").GetInt32());
        Assert.Contains("not calibrated IELTS exam bands or acoustic phoneme scores", report.GetProperty("scoreNote").GetString());
        Assert.Equal("Use full sentences", detail.GetProperty("turns")[1].GetProperty("feedback").GetProperty("grammar").GetString());

        using var retry = await client.PostAsync($"{Path}/{id}/complete", null);
        var retried = await retry.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(detail.GetProperty("completedAt").GetDateTimeOffset(), retried.GetProperty("completedAt").GetDateTimeOffset());
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
            var row = await db.RoleplaySessions.SingleAsync();
            Assert.NotNull(row.CompletedAt);
            Assert.Equal(report.GetRawText(), row.SummaryJson);
            Assert.Equal(5, await db.RoleplayTurns.CountAsync());
        }

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"{Path}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Path}/{id}")).StatusCode);
        await using var deletedScope = app.Services.CreateAsyncScope();
        var deleted = deletedScope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
        Assert.Empty(await deleted.RoleplaySessions.ToListAsync());
        Assert.Empty(await deleted.RoleplayTurns.ToListAsync());
    }

    [Fact]
    public async Task DeleteReturns503AndPreservesSessionWhenAiMemoryCleanupFails()
    {
        SignIn(owner);
        var id = await Sync(Payload(Turn(1, "agent", "Hello!"), Turn(2, "user", "A green tea please.")));
        aiMemory.Setup(x => x.DeleteSessionMemoryAsync(owner, "external-id", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        using var response = await client.DeleteAsync($"{Path}/{id}");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
        Assert.Single(await db.RoleplaySessions.ToListAsync());
        Assert.Equal(2, await db.RoleplayTurns.CountAsync());
    }

    [Fact]
    public void PostgreSqlMigrationDeclaresUniquenessAndCascadeWithoutCreatingSystemColumn()
    {
        using var db = new SpeakingDbContext(new DbContextOptionsBuilder<SpeakingDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=model_only;Username=unused;Password=unused").Options);
        var sql = db.GetService<IMigrator>().GenerateScript("20261130173316_LinkSpeakingSubmissionToPronunciation");
        Assert.Contains("CREATE UNIQUE INDEX \"IX_roleplay_sessions_UserId_ExternalSessionId\"", sql);
        Assert.Contains("CREATE UNIQUE INDEX \"IX_roleplay_turns_RoleplaySessionId_TurnIndex\"", sql);
        Assert.Contains("REFERENCES roleplay_sessions (\"Id\") ON DELETE CASCADE", sql);
        Assert.DoesNotContain("xmin xid", sql);
    }

    private void SignIn(Guid user, string role = Roles.User)
    {
        var token = new JwtSecurityToken("issuer", "audience", [new Claim("sub", user.ToString()), new Claim("roles", role)],
            expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Key)), SecurityAlgorithms.HmacSha256));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
    }

    private async Task<Guid> Sync(object payload)
    {
        using var response = await client.PostAsJsonAsync(Path, payload);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static object Payload(params object[] turns) => new
    {
        userId = Guid.NewGuid(), externalSessionId = "external-id", scenarioSlug = "cafe", scenarioTitle = "Café", turns
    };

    private static object Turn(int turnIndex, string speaker, string text, double? contentScore = null,
        double? grammarScore = null, string? grammar = null, bool? offTopic = null) =>
        new { turnIndex, speaker, text, contentScore, grammarScore, feedback = grammar is null ? null : new { grammar }, offTopic };
}
