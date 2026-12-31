extern alias AuthSvc;

using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Moq;
using Shared.Security.Claims;
using Xunit;
using Xunit.Abstractions;

namespace platform_security.Tests;

public sealed class MemoryConsentDefaultsTests(ITestOutputHelper output)
{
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
