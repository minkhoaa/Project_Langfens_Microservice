extern alias AuthSvc;
extern alias CourseSvc;
extern alias VocabSvc;
extern alias GamifSvc;

using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using MassTransit;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Moq;
using Shared.PublicContracts.Events;
using Shared.Security.Claims;
using Shared.Security.Roles;
using Xunit;

namespace platform_security.Tests;

public sealed class SecurityAndGamificationTests
{
    [Fact]
    public async Task CourseService_FailClosed_Returns403WhenUnauthenticatedOrMismatchedUser()
    {
        var dbOpts = new DbContextOptionsBuilder<CourseSvc::course_service.Infrastructure.CourseDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new CourseSvc::course_service.Infrastructure.CourseDbContext(dbOpts);

        var course = new CourseSvc::course_service.Domains.Entities.Course
        {
            Id = Guid.NewGuid(),
            Slug = "ielts-course",
            Title = "IELTS Course",
        };
        db.Courses.Add(course);
        await db.SaveChangesAsync();

        var victimId = Guid.NewGuid();
        var attackerId = Guid.NewGuid();
        var bus = new Mock<IPublishEndpoint>();

        // 1. Null HttpContext (no IHttpContextAccessor or no user) -> MUST fail closed with 403!
        var noHttpSvc = new CourseSvc::course_service.Features.UserEndpoint.UserEndpointService(db, bus.Object, null);
        AssertForbidden(await noHttpSvc.GetMyProgress(victimId, CancellationToken.None));
        AssertForbidden(await noHttpSvc.EnrollCourse(CancellationToken.None, course.Id, victimId));
        AssertForbidden(await noHttpSvc.CompleteCourse(CancellationToken.None, Guid.NewGuid(), victimId));

        // 2. Unauthenticated ClaimsPrincipal -> MUST fail closed with 403!
        var unauthAccessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        var unauthSvc = new CourseSvc::course_service.Features.UserEndpoint.UserEndpointService(db, bus.Object, unauthAccessor);
        AssertForbidden(await unauthSvc.GetMyProgress(victimId, CancellationToken.None));
        AssertForbidden(await unauthSvc.EnrollCourse(CancellationToken.None, course.Id, victimId));

        // 3. Different authenticated user attempting IDOR on victimId -> MUST fail closed with 403!
        var attackerAccessor = MakeAccessor(attackerId, Roles.User);
        var attackerSvc = new CourseSvc::course_service.Features.UserEndpoint.UserEndpointService(db, bus.Object, attackerAccessor);
        AssertForbidden(await attackerSvc.GetMyProgress(victimId, CancellationToken.None));
        AssertForbidden(await attackerSvc.EnrollCourse(CancellationToken.None, course.Id, victimId));
        AssertForbidden(await attackerSvc.CompleteCourse(CancellationToken.None, Guid.NewGuid(), victimId));
    }

    [Fact]
    public async Task VocabularyService_FailClosed_Returns403WhenUnauthenticatedOrMismatchedUser()
    {
        var dbOpts = new DbContextOptionsBuilder<VocabSvc::vocabulary_service.Infrastructure.Persistence.VocabularyDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new VocabSvc::vocabulary_service.Infrastructure.Persistence.VocabularyDbContext(dbOpts);

        var deck = new VocabSvc::vocabulary_service.Domains.Entities.Deck
        {
            Id = Guid.NewGuid(),
            Slug = "academic-words",
            Title = "Academic Words",
            UserId = Guid.NewGuid(),
        };
        db.Decks.Add(deck);
        await db.SaveChangesAsync();

        var victimId = Guid.NewGuid();
        var attackerId = Guid.NewGuid();
        var bus = new Mock<IPublishEndpoint>();

        // 1. Null HttpContextAccessor -> MUST fail closed with 403 on all user-scoped methods!
        var noHttpSvc = new VocabSvc::vocabulary_service.Features.User.UserService(
            db, bus.Object, NullLogger<VocabSvc::vocabulary_service.Features.User.UserService>.Instance, null);
        AssertForbidden(await noHttpSvc.SubscribeDecks(deck.Id, victimId, CancellationToken.None));
        AssertForbidden(await noHttpSvc.UnsubscribeDeck(deck.Id, victimId, CancellationToken.None));
        AssertForbidden(await noHttpSvc.GetSubscribedDeck(victimId, CancellationToken.None));
        AssertForbidden(await noHttpSvc.GetUserDeck(victimId, CancellationToken.None));
        AssertForbidden(await noHttpSvc.GetDueFlashcard(victimId, CancellationToken.None));
        AssertForbidden(await noHttpSvc.GetFlashcardProgress(victimId, CancellationToken.None));

        // 2. Different authenticated user attempting IDOR -> MUST fail closed with 403!
        var attackerSvc = new VocabSvc::vocabulary_service.Features.User.UserService(
            db, bus.Object, NullLogger<VocabSvc::vocabulary_service.Features.User.UserService>.Instance,
            MakeAccessor(attackerId, Roles.User));
        AssertForbidden(await attackerSvc.SubscribeDecks(deck.Id, victimId, CancellationToken.None));
        AssertForbidden(await attackerSvc.GetDueFlashcard(victimId, CancellationToken.None));
        AssertForbidden(await attackerSvc.GetFlashcardProgress(victimId, CancellationToken.None));
    }

    [Fact]
    public async Task JwtTokenFactory_SignsRs256AndPublishesValidJwks()
    {
        using var rsa = RSA.Create(2048);
        var privatePem = rsa.ExportPkcs8PrivateKeyPem();
        var settings = Options.Create(new AuthSvc::auth_service.Application.Common.JwtSettings
        {
            Issuer = "auth-rs256-issuer",
            Audience = "auth-rs256-audience",
            RsaPrivateKeyPem = privatePem,
            KeyId = "k1",
            AccessTokenLifetimeSeconds = 300,
        });

        using var factory = new AuthSvc::auth_service.Application.Common.JwtTokenFactory(settings);
        var user = new AuthSvc::auth_service.Infrastructure.Persistence.User { Id = Guid.NewGuid().ToString(), Email = "a@b.com" };
        var tokenStr = await factory.CreateTokenAsync(user, [Roles.User], ["exams.read"], "sid-1", CancellationToken.None);

        var jwksJson = JsonSerializer.SerializeToElement(factory.GetJwks());
        var jwkEl = jwksJson.GetProperty("keys").EnumerateArray().Single();
        Assert.Equal("RSA", jwkEl.GetProperty("kty").GetString());
        Assert.Equal("RS256", jwkEl.GetProperty("alg").GetString());
        Assert.Equal("k1", jwkEl.GetProperty("kid").GetString());

        var verifyRsa = RSA.Create(new RSAParameters
        {
            Modulus = Base64UrlEncoder.DecodeBytes(jwkEl.GetProperty("n").GetString()!),
            Exponent = Base64UrlEncoder.DecodeBytes(jwkEl.GetProperty("e").GetString()!),
        });

        var handler = new JwtSecurityTokenHandler();
        var principal = handler.ValidateToken(tokenStr, new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = "auth-rs256-issuer",
            ValidateAudience = true,
            ValidAudience = "auth-rs256-audience",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new RsaSecurityKey(verifyRsa) { KeyId = "k1" },
            ClockSkew = TimeSpan.Zero,
        }, out var validatedToken);

        Assert.Equal(SecurityAlgorithms.RsaSha256, ((JwtSecurityToken)validatedToken).Header.Alg);
        Assert.Equal(user.Id, principal.FindFirstValue(CustomClaims.Sub) ?? principal.FindFirstValue(ClaimTypes.NameIdentifier));
    }

    [Fact]
    public async Task AuthService_RefreshReplayDetectedViaPrevJti_RevokesEntireUserSessionFamily()
    {
        var dbOpts = new DbContextOptionsBuilder<AuthSvc::auth_service.Infrastructure.Persistence.AuthDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new AuthSvc::auth_service.Infrastructure.Persistence.AuthDbContext(dbOpts);

        var user = new AuthSvc::auth_service.Infrastructure.Persistence.User
        {
            Id = Guid.NewGuid().ToString(),
            UserName = "learner@test.com",
            Email = "learner@test.com",
        };
        var deviceId = "device-1";

        db.Sessions.AddRange(
            new AuthSvc::auth_service.Data.SessionEntity
            {
                UserId = user.Id,
                DeviceId = deviceId,
                PrevJti = "stolen-old-jti",
                Jti = "current-valid-jti",
                Exp = DateTime.UtcNow.AddDays(10),
                RevokedAt = null,
            },
            new AuthSvc::auth_service.Data.SessionEntity
            {
                UserId = user.Id,
                DeviceId = "device-2",
                Jti = "sibling-jti",
                Exp = DateTime.UtcNow.AddDays(10),
                RevokedAt = null,
            });
        await db.SaveChangesAsync();

        var userStoreMock = new Mock<IUserStore<AuthSvc::auth_service.Infrastructure.Persistence.User>>();
        var userManagerMock = new Mock<UserManager<AuthSvc::auth_service.Infrastructure.Persistence.User>>(
            userStoreMock.Object, null!, null!, null!, null!, null!, null!, null!, null!);
        userManagerMock.Setup(m => m.FindByIdAsync(user.Id)).ReturnsAsync(user);

        var roleStoreMock = new Mock<IRoleStore<AuthSvc::auth_service.Infrastructure.Persistence.Role>>();
        var roleManagerMock = new Mock<RoleManager<AuthSvc::auth_service.Infrastructure.Persistence.Role>>(
            roleStoreMock.Object, null!, null!, null!, null!);

        var signInManagerMock = new Mock<SignInManager<AuthSvc::auth_service.Infrastructure.Persistence.User>>(
            userManagerMock.Object,
            new HttpContextAccessor(),
            new Mock<IUserClaimsPrincipalFactory<AuthSvc::auth_service.Infrastructure.Persistence.User>>().Object,
            null!, null!, null!, null!);

        var sessionRepo = new AuthSvc::auth_service.Infrastructure.Persistence.SessionRepository(db);
        var sessionStoreMock = new Mock<AuthSvc::auth_service.Infrastructure.Redis.ISessionStore>();
        sessionStoreMock.Setup(s => s.GetSessionAsync("replayed-sid", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthSvc::auth_service.Infrastructure.Redis.SessionRecord(
                "replayed-sid", user.Id, "stolen-old-jti", DateTime.UtcNow.AddDays(10), deviceId, "ua", "1.2.3.4"));

        var authService = new AuthSvc::auth_service.Application.Auth.AuthService(
            userManagerMock.Object,
            roleManagerMock.Object,
            signInManagerMock.Object,
            new Mock<AuthSvc::auth_service.Application.Common.IJwtTokenFactory>().Object,
            new Mock<AuthSvc::auth_service.Application.Common.IEmailValidator>().Object,
            sessionRepo,
            sessionStoreMock.Object,
            new Mock<AuthSvc::auth_service.Application.Common.IGoogleTokenVerifier>().Object,
            new Mock<AuthSvc::auth_service.Infrastructure.Redis.IOtpStore>().Object,
            new Mock<IPublishEndpoint>().Object,
            NullLogger<string>.Instance,
            new Mock<AuthSvc::auth_service.Application.Common.IOtpGenerator>().Object,
            db);

        var res = await authService.RefreshAsync(
            new AuthSvc::auth_service.Application.Common.RequestContext(deviceId, "ua", "1.2.3.4", "replayed-sid"),
            CancellationToken.None);

        Assert.Equal(StatusCodes.Status401Unauthorized, res.StatusCode);
        Assert.True(res.ShouldClearSessionCookie);

        // Both active sessions for the user must now be revoked in DB and cleared from Redis store.
        sessionStoreMock.Verify(s => s.RemoveAllUserSessionsAsync(user.Id, It.IsAny<CancellationToken>()), Times.Once);
        var allSessions = await db.Sessions.AsNoTracking().Where(s => s.UserId == user.Id).ToListAsync();
        Assert.Equal(2, allSessions.Count);
        Assert.All(allSessions, s => Assert.NotNull(s.RevokedAt));
        Assert.Contains(await db.SecurityAuditLogs.AsNoTracking().ToListAsync(),
            log => log.Action == "REFRESH_TOKEN_REPLAY_DETECTED" && log.TargetUserId == user.Id);
    }

    [Fact]
    public async Task Gamification_AttemptCompletedConsumer_IsIdempotent_AndSetsDay1LongestStreakTo1()
    {
        var dbOpts = new DbContextOptionsBuilder<GamifSvc::gamification_service.Infrastructure.Persistence.GamificationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new GamifSvc::gamification_service.Infrastructure.Persistence.GamificationDbContext(dbOpts);

        // Verify unique composite index (UserId, Source, SourceId) is configured in EF model.
        var txEntity = db.Model.FindEntityType(typeof(GamifSvc::gamification_service.Domains.Entities.XpTransaction))!;
        var uniqueIdx = txEntity.GetIndexes().FirstOrDefault(i =>
            i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["UserId", "Source", "SourceId"]));
        Assert.NotNull(uniqueIdx);

        var notifMock = new Mock<GamifSvc::gamification_service.Features.INotificationService>();
        var consumer = new GamifSvc::gamification_service.Features.Consumers.AttemptCompletedConsumer(db, notifMock.Object);

        var userId = Guid.NewGuid();
        var attemptId = Guid.NewGuid();
        var msg = new AttemptCompletedEvent(userId, attemptId, "READING", 7.5);
        var consumeCtx = new Mock<ConsumeContext<AttemptCompletedEvent>>();
        consumeCtx.SetupGet(c => c.Message).Returns(msg);
        consumeCtx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        // First delivery -> creates Day-1 stats (LongestStreak == 1) and awards XP once.
        await consumer.Consume(consumeCtx.Object);

        var stats = await db.UserStats.AsNoTracking().SingleAsync(s => s.UserId == userId);
        Assert.Equal(1, stats.TotalTestsCompleted);
        Assert.Equal(1, stats.CurrentStreak);
        Assert.Equal(1, stats.LongestStreak);
        var xpAfterFirst = stats.TotalXp;
        Assert.True(xpAfterFirst > 0);
        Assert.Equal(1, await db.XpTransactions.CountAsync(t => t.UserId == userId));

        // Duplicate delivery of same AttemptId -> idempotent no-op!
        await consumer.Consume(consumeCtx.Object);

        var statsAfterDup = await db.UserStats.AsNoTracking().SingleAsync(s => s.UserId == userId);
        Assert.Equal(1, statsAfterDup.TotalTestsCompleted);
        Assert.Equal(xpAfterFirst, statsAfterDup.TotalXp);
        Assert.Equal(1, await db.XpTransactions.CountAsync(t => t.UserId == userId));
    }

    [Theory]
    [InlineData("PLACEMENT")]
    [InlineData("GRAMMAR")]
    public async Task Gamification_RevisionableScores_CompletionIsAwardedOnceWithoutAdvertisingFinalScore(string skill)
    {
        var dbOpts = new DbContextOptionsBuilder<GamifSvc::gamification_service.Infrastructure.Persistence.GamificationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new GamifSvc::gamification_service.Infrastructure.Persistence.GamificationDbContext(dbOpts);
        var notification = new Mock<GamifSvc::gamification_service.Features.INotificationService>();
        var consumer = new GamifSvc::gamification_service.Features.Consumers.AttemptCompletedConsumer(db, notification.Object);
        var userId = Guid.NewGuid();
        var attemptId = Guid.NewGuid();
        var msg = new AttemptCompletedEvent(userId, attemptId, skill, 15);
        var delivery = new Mock<ConsumeContext<AttemptCompletedEvent>>();
        delivery.SetupGet(c => c.Message).Returns(msg);
        await consumer.Consume(delivery.Object);
        await consumer.Consume(delivery.Object);
        var stats = await db.UserStats.AsNoTracking().SingleAsync(s => s.UserId == userId);
        Assert.Equal(1, stats.TotalTestsCompleted);
        Assert.Single(await db.XpTransactions.AsNoTracking().Where(t => t.UserId == userId).ToListAsync());
        notification.Verify(n => n.CreateNotification(userId, It.IsAny<string>(), "Test Completed!",
            It.Is<string>(m => m.Contains("Open your result for the latest score") && !m.Contains("Band 15") && !m.Contains("15 correct")),
            It.IsAny<string>()), Times.Once);
    }

    private static IHttpContextAccessor MakeAccessor(Guid userId, string role)
    {
        var identity = new ClaimsIdentity(
            [new Claim(CustomClaims.Sub, userId.ToString()), new Claim(CustomClaims.Roles, role)],
            authenticationType: "TestAuth");
        return new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) } };
    }

    private static void AssertForbidden(IResult result)
    {
        var status = Assert.IsAssignableFrom<IStatusCodeHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, status.StatusCode);
    }
}
