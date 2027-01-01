extern alias AuthSvc;

using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Security.Claims;
using Xunit;
using Xunit.Abstractions;

namespace platform_security.Tests;

public sealed class MemoryConsentDefaultsTests(ITestOutputHelper output)
{
    [Fact]
    public async Task InternalMemoryConsentEndpoint_RequiresServiceBridgeKey_AndRejectsGatewaySecret()
    {
        var userId = Guid.NewGuid().ToString();
        var authSvc = new Mock<AuthSvc::auth_service.Application.Auth.IAuthService>();
        authSvc.Setup(s => s.GetAiMemoryConsentAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["InternalAuth:ServiceBridgeKey"] = "bridge-only-secret-32-chars",
            ["Gateway:InternalAuthSecret"] = "gateway-secret-must-fail-here",
        });
        builder.Services.AddSingleton(authSvc.Object);
        builder.Services.AddAuthentication();
        builder.Services.AddAuthorization();

        await using var app = builder.Build();
        var group = app.MapGroup("/api/auth");
        AuthSvc::auth_service.Features.Auth.MeEndpoint.MapMeEndpoint(group);
        await app.StartAsync();

        using var client = app.GetTestClient();

        using (var gwReq = new HttpRequestMessage(HttpMethod.Get, $"/api/auth/internal/users/{userId}/memory-consent"))
        {
            gwReq.Headers.Add("X-Gateway-Internal-Secret", "gateway-secret-must-fail-here");
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(gwReq)).StatusCode);
        }

        using (var bridgeReq = new HttpRequestMessage(HttpMethod.Get, $"/api/auth/internal/users/{userId}/memory-consent"))
        {
            bridgeReq.Headers.Add("X-Service-Bridge-Key", "bridge-only-secret-32-chars");
            var okResp = await client.SendAsync(bridgeReq);
            Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);
            var body = await okResp.Content.ReadAsStringAsync();
            Assert.Contains("\"consentAiMemory\":true", body);
        }
    }

    [Fact]
    public async Task C06_ProfileAndInternalConsentDefaultToOptOut_ExplicitPreferencePreserved()
    {
        var options = new DbContextOptionsBuilder<AuthSvc::auth_service.Infrastructure.Persistence.AuthDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new AuthSvc::auth_service.Infrastructure.Persistence.AuthDbContext(options);
        var learner = new AuthSvc::auth_service.Infrastructure.Persistence.User
        {
            Id = Guid.NewGuid().ToString(),
            UserName = "synthetic-learner",
            Email = "synthetic@example.invalid",
        };
        var store = new Mock<IUserStore<AuthSvc::auth_service.Infrastructure.Persistence.User>>();
        var manager = new Mock<UserManager<AuthSvc::auth_service.Infrastructure.Persistence.User>>(
            store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
        manager.Setup(x => x.FindByIdAsync(learner.Id)).ReturnsAsync(learner);
        manager.Setup(x => x.GetRolesAsync(learner)).ReturnsAsync(new List<string>());
        manager.Setup(x => x.UpdateAsync(learner)).ReturnsAsync(IdentityResult.Success);

        // Only profile-related methods are called; all other dependencies are
        // deliberately absent, so the test cannot send external messages.
        var service = new AuthSvc::auth_service.Application.Auth.AuthService(
            manager.Object, null!, null!, null!, null!, null!, null!, null!,
            null!, null!, null!, null!, db);
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(CustomClaims.Sub, learner.Id)], "synthetic"));

        static bool Consent(AuthSvc::auth_service.Application.Auth.AuthOperationResult result)
        {
            Assert.Equal(200, result.StatusCode);
            return JsonSerializer.SerializeToElement(result.Response.data)
                .GetProperty("consentAiMemory").GetBoolean();
        }

        Assert.False(new AuthSvc::auth_service.Data.UserProfile().ConsentAiMemory);
        Assert.False(await service.GetAiMemoryConsentAsync(learner.Id, CancellationToken.None));
        Assert.False(Consent(await service.GetCurrentUserAsync(principal)));

        // Saving unrelated profile details must not silently opt in.
        Assert.False(Consent(await service.UpdateCurrentUserAsync(principal,
            new AuthSvc::auth_service.Application.Auth.UpdateProfileDto(DisplayName: "Synthetic"),
            CancellationToken.None)));
        Assert.False(await service.GetAiMemoryConsentAsync(learner.Id, CancellationToken.None));
        output.WriteLine("C06: no profile, new profile, unrelated profile update -> consent=false");

        Assert.True(Consent(await service.UpdateCurrentUserAsync(principal,
            new AuthSvc::auth_service.Application.Auth.UpdateProfileDto(ConsentAiMemory: true),
            CancellationToken.None)));
        Assert.True(await service.GetAiMemoryConsentAsync(learner.Id, CancellationToken.None));
        Assert.True(Consent(await service.UpdateCurrentUserAsync(principal,
            new AuthSvc::auth_service.Application.Auth.UpdateProfileDto(DisplayName: "Renamed"),
            CancellationToken.None)));

        Assert.False(Consent(await service.UpdateCurrentUserAsync(principal,
            new AuthSvc::auth_service.Application.Auth.UpdateProfileDto(ConsentAiMemory: false),
            CancellationToken.None)));
        Assert.False(await service.GetAiMemoryConsentAsync(learner.Id, CancellationToken.None));
        output.WriteLine("C06: explicit true -> true, unrelated update preserves true, explicit false -> false");
    }
}
