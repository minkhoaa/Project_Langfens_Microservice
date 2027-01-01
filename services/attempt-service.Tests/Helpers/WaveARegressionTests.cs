using System.Net;
using System.Text;
using System.Text.Json;
using attempt_service.Domain.Entities;
using attempt_service.Domain.Enums;
using attempt_service.Features.Analytics;
using attempt_service.Features.Helpers;
using exam_service.Domains.Entities;
using exam_service.Features.RabbitMq;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shared.ExamDto.Contracts.Exam.Enums;
using Shared.ExamDto.Contracts.Speaking;
using Shared.ExamDto.Contracts.Writing;
using Shared.PublicContracts.Events;
using Shared.Security.Roles;
using Shared.Security.Scopes;
using Xunit;

namespace attempt_service.Tests.Helpers;

public sealed class WaveARegressionTests
{
    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(responder(request));
    }

    // -----------------------------------------------------------------------
    // A1: AiInsightsService calls /internal/v1/assistant/insights with X-Internal-Key
    // -----------------------------------------------------------------------

    [Fact]
    public async Task AiInsightsService_CallsInternalEndpoint_WithInternalKeyHeader()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        db.Attempts.Add(new Attempt
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            ExamId = Guid.NewGuid(),
            Status = AttemptStatus.Graded,
            ScaledScore = 75m,
            CreatedAt = DateTime.UtcNow.AddDays(-1),
            SubmittedAt = DateTime.UtcNow.AddDays(-1),
            PaperJson = JsonDocument.Parse("""{"category":"IELTS","sections":[{"questions":[{"skill":"READING"}]}]}""")
        });
        await db.SaveChangesAsync();

        HttpRequestMessage? captured = null;
        using var http = new HttpClient(new StubHttpHandler(req =>
        {
            captured = req;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"summary":"Solid Reading.","trendAnalysis":"Stable.","recommendations":["Keep practicing."],"focusAreas":[]}""",
                    Encoding.UTF8,
                    "application/json")
            };
        }))
        {
            BaseAddress = new Uri("http://ai-service:8080")
        };

        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AI_INTERNAL_KEY"] = "wave-a-internal-key-secret-value-1234",
            ["GATEWAY_INTERNAL_AUTH_SECRET"] = "gw-secret",
        }).Build();

        var service = new AiInsightsService(db, http, NullLogger<AiInsightsService>.Instance, cfg);
        var result = await service.GetAiInsights(userId, CancellationToken.None);

        Assert.NotNull(captured);
        Assert.Equal("/internal/v1/assistant/insights", captured!.RequestUri!.AbsolutePath);
        Assert.Equal("wave-a-internal-key-secret-value-1234", captured.Headers.GetValues("X-Internal-Key").Single());
        Assert.False(captured.Headers.Contains("X-Gateway-Internal-Secret"));
        Assert.NotNull(result);
    }

    [Fact]
    public async Task AiInsightsService_DoesNotFallBackToKbOrPronunciationKeys_WhenAiInternalKeyMissing()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        db.Attempts.Add(new Attempt
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            ExamId = Guid.NewGuid(),
            Status = AttemptStatus.Graded,
            ScaledScore = 70m,
            CreatedAt = DateTime.UtcNow.AddDays(-1),
            SubmittedAt = DateTime.UtcNow.AddDays(-1),
            PaperJson = JsonDocument.Parse("""{"category":"IELTS","sections":[{"questions":[{"skill":"READING"}]}]}""")
        });
        await db.SaveChangesAsync();

        HttpRequestMessage? captured = null;
        using var http = new HttpClient(new StubHttpHandler(req =>
        {
            captured = req;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"summary":"Ok.","trendAnalysis":"Stable.","recommendations":[],"focusAreas":[]}""",
                    Encoding.UTF8,
                    "application/json")
            };
        }))
        {
            BaseAddress = new Uri("http://ai-service:8080")
        };

        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AI_INTERNAL_KEY"] = "",
            ["KB_ADMIN_KEY"] = "kb-admin-must-not-leak",
            ["PRONUNCIATION_INTERNAL_KEY"] = "fallback-pronunciation-key-32-chars",
            ["GATEWAY_INTERNAL_AUTH_SECRET"] = "gw-secret-must-not-leak",
        }).Build();

        var service = new AiInsightsService(db, http, NullLogger<AiInsightsService>.Instance, cfg);
        await service.GetAiInsights(userId, CancellationToken.None);

        Assert.NotNull(captured);
        Assert.False(captured!.Headers.Contains("X-Internal-Key"));
        Assert.False(captured.Headers.Contains("X-Gateway-Internal-Secret"));
    }

    // -----------------------------------------------------------------------
    // A4: PlacementWorkflow emits AttemptCompletedEvent ONLY when all pending
    // async skills finalize (or on timeout fallback)
    // -----------------------------------------------------------------------

    [Fact]
    public async Task PlacementWorkflow_EmitsAttemptCompletedEvent_OnlyWhenFinalAsyncSkillCompletes()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        var attemptId = Guid.NewGuid();
        var writingQId = Guid.NewGuid();
        var speakingQId = Guid.NewGuid();

        var paperJson = JsonDocument.Parse($$"""
        {
          "category": "PLACEMENT",
          "sections": [
            {
              "questions": [
                { "id": "{{writingQId}}", "skill": "WRITING" },
                { "id": "{{speakingQId}}", "skill": "SPEAKING" }
              ]
            }
          ]
        }
        """);

        var attempt = new Attempt
        {
            Id = attemptId,
            UserId = userId,
            ExamId = Guid.NewGuid(),
            Status = AttemptStatus.Submitted,
            CreatedAt = DateTime.UtcNow,
            SubmittedAt = DateTime.UtcNow,
            PaperJson = paperJson,
            Answers =
            [
                new AttemptAnswer { Id = Guid.NewGuid(), AttemptId = attemptId, QuestionId = writingQId, TextAnswer = "My essay text." },
                new AttemptAnswer { Id = Guid.NewGuid(), AttemptId = attemptId, QuestionId = speakingQId, TextAnswer = """{"audioUrl":"speaking/u/a.wav","publicId":"speaking/u/a.wav"}""" },
            ]
        };
        db.Attempts.Add(attempt);
        db.PlacementResults.Add(new PlacementResult
        {
            Id = Guid.NewGuid(),
            AttemptId = attemptId,
            ExamId = attempt.ExamId,
            UserId = userId,
            Level = "B1",
            ReadingCorrect = 8,
            ReadingTotal = 10,
            ListeningCorrect = 7,
            ListeningTotal = 10,
            TotalCorrect = 15,
            CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        var published = new List<AttemptCompletedEvent>();
        var bus = new Mock<IPublishEndpoint>();
        bus.Setup(b => b.Publish(It.IsAny<AttemptCompletedEvent>(), It.IsAny<CancellationToken>()))
            .Callback<AttemptCompletedEvent, CancellationToken>((ev, _) => published.Add(ev))
            .Returns(Task.CompletedTask);

        var workflow = new PlacementWorkflow(db, bus.Object, NullLogger<PlacementWorkflow>.Instance);

        // 1. Writing finishes first -> Speaking still pending -> NO AttemptCompletedEvent yet!
        await workflow.OnWritingGradedAsync(new WritingGradeResponseMessage
        {
            AttemptId = attemptId,
            UserId = userId,
            QuestionId = writingQId,
            OverallBand = 6.5,
        }, CancellationToken.None);

        Assert.Empty(published);
        Assert.Equal(AttemptStatus.Submitted, (await db.Attempts.FindAsync(attemptId))!.Status);

        // 2. Speaking finishes -> all pending skills graded -> AttemptCompletedEvent published ONCE!
        await workflow.OnSpeakingGradedAsync(new SpeakingGradingResponseMessage
        {
            AttemptId = attemptId,
            UserId = userId,
            QuestionId = speakingQId,
            OverallBand = 6.0,
        }, CancellationToken.None);

        var ev = Assert.Single(published);
        Assert.Equal(userId, ev.UserId);
        Assert.Equal(attemptId, ev.AttemptId);
        Assert.Equal(ExamCategory.PLACEMENT, ev.Skill);
        Assert.Equal(15, ev.Score);
        Assert.Equal(AttemptStatus.Graded, (await db.Attempts.FindAsync(attemptId))!.Status);
    }

    [Fact]
    public async Task PlacementWorkflow_TimeoutFallback_EmitsAttemptCompletedEvent_WhenTransitioningToGraded()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        var attemptId = Guid.NewGuid();
        var examId = Guid.NewGuid();

        db.Attempts.Add(new Attempt
        {
            Id = attemptId,
            UserId = userId,
            ExamId = examId,
            Status = AttemptStatus.Submitted,
            CreatedAt = DateTime.UtcNow.AddMinutes(-10),
            SubmittedAt = DateTime.UtcNow.AddMinutes(-10),
        });
        db.PlacementResults.Add(new PlacementResult
        {
            Id = Guid.NewGuid(),
            AttemptId = attemptId,
            ExamId = examId,
            UserId = userId,
            Level = "B1",
            ReadingCorrect = 6,
            ReadingTotal = 10,
            ListeningCorrect = 6,
            ListeningTotal = 10,
            TotalCorrect = 12,
            CreatedAt = DateTime.UtcNow.AddMinutes(-10),
        });
        await db.SaveChangesAsync();

        var published = new List<AttemptCompletedEvent>();
        var bus = new Mock<IPublishEndpoint>();
        bus.Setup(b => b.Publish(It.IsAny<AttemptCompletedEvent>(), It.IsAny<CancellationToken>()))
            .Callback<AttemptCompletedEvent, CancellationToken>((ev, _) => published.Add(ev))
            .Returns(Task.CompletedTask);

        var workflow = new PlacementWorkflow(db, bus.Object, NullLogger<PlacementWorkflow>.Instance);
        var applied = await workflow.TryApplyTimeoutFallbackAsync(attemptId, CancellationToken.None);

        Assert.True(applied);
        var ev = Assert.Single(published);
        Assert.Equal(userId, ev.UserId);
        Assert.Equal(attemptId, ev.AttemptId);
        Assert.Equal(ExamCategory.PLACEMENT, ev.Skill);
        Assert.Equal(12, ev.Score);
        Assert.Equal(AttemptStatus.Graded, (await db.Attempts.FindAsync(attemptId))!.Status);
    }

    [Fact]
    public async Task PlacementWorkflow_AcceptsStorageObjectKey_InSpeakingAudioMeta()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        var attemptId = Guid.NewGuid();
        var speakingQId = Guid.NewGuid();
        var key = $"speaking/{userId:N}/20261207/clip.wav";

        db.Attempts.Add(new Attempt
        {
            Id = attemptId,
            UserId = userId,
            ExamId = Guid.NewGuid(),
            Status = AttemptStatus.InProgress,
            CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        SpeakingGradingRequestMessage? publishedReq = null;
        var bus = new Mock<IPublishEndpoint>();
        bus.Setup(b => b.Publish(It.IsAny<SpeakingGradingRequestMessage>(), It.IsAny<CancellationToken>()))
            .Callback<SpeakingGradingRequestMessage, CancellationToken>((m, _) => publishedReq = m)
            .Returns(Task.CompletedTask);

        var workflow = new PlacementWorkflow(db, bus.Object, NullLogger<PlacementWorkflow>.Instance);
        await workflow.OnPlacementSubmittedAsync(
            attemptId, null, null, null,
            speakingQId, "Describe your hometown.",
            $$"""{"storageObjectKey":"{{key}}","format":"wav","durationSec":15,"bytes":2048}""",
            5, 10, 5, 10, CancellationToken.None);

        Assert.NotNull(publishedReq);
        Assert.Equal(key, publishedReq!.PublicId);
        Assert.Equal(key, publishedReq.AudioUrl);
        Assert.Equal(AttemptStatus.Submitted, (await db.Attempts.FindAsync(attemptId))!.Status);
    }

    // -----------------------------------------------------------------------
    // A8: RoleBasedScopeProvider grants ADMIN AttemptReadOwn + learner scopes
    // -----------------------------------------------------------------------

    [Fact]
    public void RoleBasedScopeProvider_GrantsAdminAndReviewerLearnerScopes()
    {
        var adminScopes = RoleBasedScopeProvider.CustomRoleOptions[Roles.Admin];
        Assert.Contains(AttemptScope.AttemptReadOwn, adminScopes);
        Assert.Contains(WritingScope.WritingViewOwn, adminScopes);
        Assert.Contains(SpeakingScope.SpeakingViewOwn, adminScopes);

        var reviewerScopes = RoleBasedScopeProvider.CustomRoleOptions[Roles.ContentReviewer];
        Assert.Contains(AttemptScope.AttemptStart, reviewerScopes);
        Assert.Contains(AttemptScope.AttemptReadOwn, reviewerScopes);
        Assert.Contains(VocabScope.VocabRead, reviewerScopes);
    }

    // -----------------------------------------------------------------------
    // A10: exam-service UserErasureRequestedConsumer deletes PRIVATE_LEARNER
    // exams and anonymizes other owned exams & audit logs
    // -----------------------------------------------------------------------

    [Fact]
    public async Task ExamUserErasureConsumer_DeletesPrivateLearnerExams_AndAnonymizesRemainingRefs()
    {
        await using var db = new OfflineExamDbContext(OfflineExamDbContext.Options(Guid.NewGuid().ToString()));
        var victimId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();

        var privateVictimExam = new Exam
        {
            Id = Guid.NewGuid(),
            Slug = "private-remedial-1",
            Title = "Private Remedial",
            VisibilityScope = "PRIVATE_LEARNER",
            OwnerUserId = victimId,
        };
        var publicOwnedByVictim = new Exam
        {
            Id = Guid.NewGuid(),
            Slug = "public-exam-1",
            Title = "Public Exam",
            VisibilityScope = "PUBLIC",
            OwnerUserId = victimId,
        };
        var privateOtherExam = new Exam
        {
            Id = Guid.NewGuid(),
            Slug = "private-other-1",
            Title = "Other Learner Private",
            VisibilityScope = "PRIVATE_LEARNER",
            OwnerUserId = otherUserId,
        };
        var auditLog = new EditorialAuditLog
        {
            Id = Guid.NewGuid(),
            ExamId = publicOwnedByVictim.Id,
            ActorUserId = victimId,
            ActorRole = Roles.Admin,
            Action = "PUBLISH",
            TargetType = "EXAM",
        };
        db.Exams.AddRange(privateVictimExam, publicOwnedByVictim, privateOtherExam);
        db.EditorialAuditLogs.Add(auditLog);
        await db.SaveChangesAsync();

        var ctx = new Mock<ConsumeContext<UserErasureRequestedEvent>>();
        ctx.SetupGet(c => c.Message).Returns(new UserErasureRequestedEvent(Guid.NewGuid(), victimId, DateTime.UtcNow));
        ctx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        var consumer = new UserErasureRequestedConsumer(db, NullLogger<UserErasureRequestedConsumer>.Instance);
        await consumer.Consume(ctx.Object);

        Assert.Null(await db.Exams.FindAsync(privateVictimExam.Id));

        var keptPublic = await db.Exams.FindAsync(publicOwnedByVictim.Id);
        Assert.NotNull(keptPublic);
        Assert.Null(keptPublic!.OwnerUserId);

        var keptOther = await db.Exams.FindAsync(privateOtherExam.Id);
        Assert.NotNull(keptOther);
        Assert.Equal(otherUserId, keptOther!.OwnerUserId);

        var updatedLog = await db.EditorialAuditLogs.FindAsync(auditLog.Id);
        Assert.NotNull(updatedLog);
        Assert.Null(updatedLog!.ActorUserId);
    }
}
