extern alias VocabSvc;
extern alias GamifSvc;
extern alias WritingSvc;

using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using MassTransit;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using Moq;
using Shared.ExamDto.Contracts.Writing;
using Shared.PublicContracts.Events;
using Shared.Security.Claims;
using Shared.Security.Roles;
using Xunit;

namespace platform_security.Tests;

public sealed class WaveARegressionTests
{
    private const string SigningKey = "wave-a-platform-security-signing-key-at-least-32-bytes";

    private sealed class TrackingWritingDbContext(DbContextOptions<WritingSvc::writing_service.Infrastructure.Persistence.WritingDbContext> options)
        : WritingSvc::writing_service.Infrastructure.Persistence.WritingDbContext(options)
    {
        public int SaveChangesCalls { get; private set; }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveChangesCalls++;
            return base.SaveChangesAsync(cancellationToken);
        }
    }

    // -----------------------------------------------------------------------
    // A4: WritingSubmittedConsumer calls SaveChangesAsync AFTER _bus.Publish
    // so MassTransit's EF Core Bus Outbox commits both Placement messages
    // -----------------------------------------------------------------------

    [Fact]
    public async Task WritingSubmittedConsumer_CommitsOutboxAfterPublishingPlacementEvents()
    {
        var opts = new DbContextOptionsBuilder<WritingSvc::writing_service.Infrastructure.Persistence.WritingDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new TrackingWritingDbContext(opts);

        var grader = new Mock<WritingSvc::writing_service.Features.Helper.IWritingGrader>();
        grader.Setup(g => g.GradeAsync(It.IsAny<WritingSvc::writing_service.Contracts.ContentSubmission>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WritingSvc::writing_service.Contracts.WritingGradeResult
            {
                Response = new WritingSvc::writing_service.Contracts.WritingGradeResponseDto
                {
                    OverallBand = 7.0,
                    TaskResponse = new WritingSvc::writing_service.Contracts.CriterionDto { Band = 7.0 },
                    CoherenceAndCohesion = new WritingSvc::writing_service.Contracts.CriterionDto { Band = 7.0 },
                    LexicalResource = new WritingSvc::writing_service.Contracts.CriterionDto { Band = 7.0 },
                    GrammaticalRangeAndAccuracy = new WritingSvc::writing_service.Contracts.CriterionDto { Band = 7.0 },
                },
                Compact = new WritingSvc::writing_service.Contracts.LlmWritingScoreCompact(),
            });

        var compare = new Mock<WritingSvc::writing_service.Features.Helper.IAiCompareClient>();
        compare.Setup(c => c.CompareAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<float>()))
            .ReturnsAsync((WritingSvc::writing_service.Contracts.AiCompareResponseDto?)null!);

        int savesAtFirstPublish = -1;
        int savesAtSecondPublish = -1;
        var bus = new Mock<IPublishEndpoint>();
        bus.Setup(b => b.Publish(It.IsAny<WritingGradeResponseMessage>(), It.IsAny<CancellationToken>()))
            .Callback(() => savesAtFirstPublish = db.SaveChangesCalls)
            .Returns(Task.CompletedTask);
        bus.Setup(b => b.Publish(It.IsAny<LearningActivityCompletedEvent>(), It.IsAny<CancellationToken>()))
            .Callback(() => savesAtSecondPublish = db.SaveChangesCalls)
            .Returns(Task.CompletedTask);

        var consumer = new WritingSvc::writing_service.Features.RabbitMq.WritingSubmittedConsumer(
            NullLogger<WritingSvc::writing_service.Features.RabbitMq.WritingSubmittedConsumer>.Instance,
            grader.Object,
            bus.Object,
            compare.Object,
            db);

        var request = new WritingGradeRequestMessage(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "WRITING",
            "Discuss urban transport.", "Cities should invest in rail networks...", "TASK_2");
        var ctx = new Mock<ConsumeContext<WritingGradeRequestMessage>>();
        ctx.SetupGet(c => c.Message).Returns(request);
        ctx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        await consumer.Consume(ctx.Object);

        Assert.True(savesAtFirstPublish >= 1, "Initial submission/evaluation should have been saved before publish.");
        Assert.Equal(savesAtFirstPublish, savesAtSecondPublish);
        Assert.True(db.SaveChangesCalls > savesAtSecondPublish,
            "WritingSubmittedConsumer MUST call SaveChangesAsync AFTER _bus.Publish so EF Outbox dispatches messages.");
    }

    // -----------------------------------------------------------------------
    // A8: ADMIN-only JWT (without USER role) succeeds on /api/users/deck/*
    // (unblocking /admin/vocabulary CMS) while non-admin IDOR remains 403
    // -----------------------------------------------------------------------

    [Fact]
    public async Task VocabularyEndpoints_AllowAdminOnlyRoleForAdminCms_AndPreserveNonAdminIdorIsolation()
    {
        var dbName = Guid.NewGuid().ToString();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddDbContext<VocabSvc::vocabulary_service.Infrastructure.Persistence.VocabularyDbContext>(
            o => o.UseInMemoryDatabase(dbName));
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSingleton(new Mock<IPublishEndpoint>().Object);
        builder.Services.AddSingleton(new Mock<VocabSvc::vocabulary_service.Application.IAiEnrichmentService>().Object);
        builder.Services.AddSingleton(new Mock<VocabSvc::vocabulary_service.Application.IVocabularyExtractionService>().Object);
        builder.Services.AddScoped<VocabSvc::vocabulary_service.Features.Admin.IAdminService, VocabSvc::vocabulary_service.Features.Admin.AdminService>();
        builder.Services.AddScoped<VocabSvc::vocabulary_service.Features.User.IUserService, VocabSvc::vocabulary_service.Features.User.UserService>();
        builder.Services.AddScoped<VocabSvc::vocabulary_service.Features.Public.IPublicService, VocabSvc::vocabulary_service.Features.Public.PublicService>();
        builder.Services.AddLangfensAuth(key => key switch
        {
            "JwtSettings__Issuer" => "vocab-test-issuer",
            "JwtSettings__Audience" => "vocab-test-audience",
            "JwtSettings__SignKey" => SigningKey,
            _ => null
        });
        VocabSvc::Microsoft.Extensions.DependencyInjection.VocabularyBootstrapExtensions.AddVocabularyAuthorization(builder.Services);

        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        VocabSvc::vocabulary_service.Features.VocabularyEndpoint.MapPublicVocabularyEndpoints(app);
        VocabSvc::vocabulary_service.Features.VocabularyEndpoint.MapUserVocabularyEndpoints(app);
        await app.StartAsync();

        using var client = app.GetTestClient();
        var adminId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();

        // Single-role ADMIN token (NO USER role!) -> must NOT get 403 on /api/users/deck
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MakeJwt(adminId, Roles.Admin));
        var createResp = await client.PostAsJsonAsync("/api/users/deck", new
        {
            slug = "academic-ielts-core",
            title = "Academic IELTS Core",
            descriptionMd = "Core vocabulary",
            category = "ACADEMIC",
            userId = adminId
        });
        Assert.Equal(HttpStatusCode.OK, createResp.StatusCode);

        // Non-admin USER attempting to edit Admin's deck must STILL get 403
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VocabSvc::vocabulary_service.Infrastructure.Persistence.VocabularyDbContext>();
        var createdDeck = await db.Decks.SingleAsync();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MakeJwt(otherUserId, Roles.User));
        var idorResp = await client.PutAsJsonAsync($"/api/users/deck/{createdDeck.Id}", new
        {
            title = "Hijacked Deck"
        });
        Assert.Equal(HttpStatusCode.Forbidden, idorResp.StatusCode);

        // Admin can update any deck and add cards without needing the USER role
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MakeJwt(adminId, Roles.Admin));
        var updateResp = await client.PutAsJsonAsync($"/api/users/deck/{createdDeck.Id}", new
        {
            title = "Academic IELTS Core (Updated)",
            status = "PUBLISHED"
        });
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);

        var cardResp = await client.PostAsJsonAsync($"/api/users/deck/{createdDeck.Id}/card", new
        {
            frontMd = "ubiquitous",
            backMd = "present everywhere",
            hintMd = "Smartphones have become ubiquitous."
        });
        Assert.Equal(HttpStatusCode.OK, cardResp.StatusCode);

        // CONTENT_REVIEWER-only token can also create their own deck (no 403) but cannot edit Admin's deck (403)
        var reviewerId = Guid.NewGuid();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MakeJwt(reviewerId, Roles.ContentReviewer));
        var reviewerOwnResp = await client.PostAsJsonAsync("/api/users/deck", new
        {
            slug = "reviewer-notes-deck",
            title = "Reviewer Notes",
            descriptionMd = "Notes",
            category = "ACADEMIC",
            userId = reviewerId
        });
        Assert.Equal(HttpStatusCode.OK, reviewerOwnResp.StatusCode);
        var reviewerIdorResp = await client.PutAsJsonAsync($"/api/users/deck/{createdDeck.Id}", new { title = "Blocked" });
        Assert.Equal(HttpStatusCode.Forbidden, reviewerIdorResp.StatusCode);
    }

    // -----------------------------------------------------------------------
    // A9: SM-2 CardReviewedConsumer awards XP on 2nd review of same card via
    // ReviewId, deduplicates same ReviewId, and 2nd streak-7 cycle avoids collision
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Gamification_CardReviewedConsumer_AwardsXpOnSecondReview_AndDeduplicatesSameReviewId()
    {
        var dbOpts = new DbContextOptionsBuilder<GamifSvc::gamification_service.Infrastructure.Persistence.GamificationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new GamifSvc::gamification_service.Infrastructure.Persistence.GamificationDbContext(dbOpts);

        var notif = new Mock<GamifSvc::gamification_service.Features.INotificationService>();
        var consumer = new GamifSvc::gamification_service.Features.Consumers.CardReviewedConsumer(db, notif.Object);

        var userId = Guid.NewGuid();
        var cardId = Guid.NewGuid();
        var review1 = Guid.NewGuid();
        var review2 = Guid.NewGuid();

        static ConsumeContext<CardReviewedEvent> Ctx(CardReviewedEvent ev)
        {
            var m = new Mock<ConsumeContext<CardReviewedEvent>>();
            m.SetupGet(c => c.Message).Returns(ev);
            m.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
            return m.Object;
        }

        // 1st review
        await consumer.Consume(Ctx(new CardReviewedEvent(userId, cardId, 4, true, review1)));
        var stats1 = await db.UserStats.AsNoTracking().SingleAsync(s => s.UserId == userId);
        Assert.Equal(1, stats1.TotalCardsReviewed);
        var xp1 = stats1.TotalXp;
        Assert.True(xp1 > 0);

        // Redelivery of exact same review1 -> idempotent no-op!
        await consumer.Consume(Ctx(new CardReviewedEvent(userId, cardId, 4, true, review1)));
        var stats1Dup = await db.UserStats.AsNoTracking().SingleAsync(s => s.UserId == userId);
        Assert.Equal(1, stats1Dup.TotalCardsReviewed);
        Assert.Equal(xp1, stats1Dup.TotalXp);

        // 2nd review of the SAME CardId with a new review2 -> MUST award XP and increment counter!
        await consumer.Consume(Ctx(new CardReviewedEvent(userId, cardId, 5, true, review2)));
        var stats2 = await db.UserStats.AsNoTracking().SingleAsync(s => s.UserId == userId);
        Assert.Equal(2, stats2.TotalCardsReviewed);
        Assert.Equal(xp1 * 2, stats2.TotalXp);
        Assert.Equal(2, await db.XpTransactions.CountAsync(t => t.UserId == userId));
    }

    [Fact]
    public async Task Gamification_SecondStreak7Cycle_UsesDateScopedSourceIdWithoutCollision()
    {
        var dbOpts = new DbContextOptionsBuilder<GamifSvc::gamification_service.Infrastructure.Persistence.GamificationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new GamifSvc::gamification_service.Infrastructure.Persistence.GamificationDbContext(dbOpts);

        var userId = Guid.NewGuid();
        var today = DateTime.UtcNow.Date;
        var priorCycleDate = today.AddDays(-20);

        // Prior 7-day streak bonus from 20 days ago already recorded
        db.XpTransactions.Add(new GamifSvc::gamification_service.Domains.Entities.XpTransaction
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Amount = GamifSvc::gamification_service.Domains.Entities.XpRewards.Streak7Days,
            Source = GamifSvc::gamification_service.Domains.Entities.XpSource.StreakBonus,
            SourceId = $"streak-7:{priorCycleDate:yyyy-MM-dd}",
            CreatedAt = priorCycleDate,
        });
        db.UserStats.Add(new GamifSvc::gamification_service.Domains.Entities.UserStats
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            CurrentStreak = 6,
            LongestStreak = 7,
            LastActivityDate = today.AddDays(-1),
        });
        await db.SaveChangesAsync();

        var notif = new Mock<GamifSvc::gamification_service.Features.INotificationService>();
        var svc = new GamifSvc::gamification_service.Features.GamificationService(db, notif.Object);
        var resp = await svc.DailyCheckin(userId, CancellationToken.None);

        Assert.True(resp.Success);
        Assert.Equal(7, resp.NewStreak);

        var streakBonuses = await db.XpTransactions
            .Where(t => t.UserId == userId && t.Source == GamifSvc::gamification_service.Domains.Entities.XpSource.StreakBonus)
            .Select(t => t.SourceId)
            .ToListAsync();
        Assert.Equal(2, streakBonuses.Count);
        Assert.Contains($"streak-7:{priorCycleDate:yyyy-MM-dd}", streakBonuses);
        Assert.Contains($"streak-7:{today:yyyy-MM-dd}", streakBonuses);
        // Verify all (UserId, Source, SourceId) tuples remain unique
        Assert.Equal(streakBonuses.Count, streakBonuses.Distinct().Count());
    }

    private static string MakeJwt(Guid sub, string role) => new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
        "vocab-test-issuer",
        "vocab-test-audience",
        [new Claim(CustomClaims.Sub, sub.ToString()), new Claim(CustomClaims.Roles, role)],
        expires: DateTime.UtcNow.AddMinutes(5),
        signingCredentials: new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
            SecurityAlgorithms.HmacSha256)));
}
