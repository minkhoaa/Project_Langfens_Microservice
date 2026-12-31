using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using attempt_service.Contracts.Attempt;
using attempt_service.Domain.Entities;
using attempt_service.Domain.Enums;
using attempt_service.Features.Analytics;
using attempt_service.Features.Attempt;
using attempt_service.Features.Attempt.AttemptEndpoint;
using attempt_service.Features.Helpers;
using attempt_service.Features.Helpers.RagExplainer;
using attempt_service.Features.StudyPlan;
using attempt_service.Infrastructure.Persistence;
using Google.Protobuf;
using MassTransit;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Exam.Enums;
using Shared.ExamDto.Contracts.Writing;
using Shared.Grpc.ExamInternal;
using Shared.PublicContracts.Events;
using Shared.PublicContracts.Contracts.Taxonomy;
using Shared.Security.Claims;
using Shared.Security.Scopes;
using Xunit;

namespace attempt_service.Tests.Helpers;

public sealed class AttemptRevisionRegressionTests
{
    private static AttemptService Service(OfflineAttemptDbContext db, IUserContext user, IPlacementWorkflow? placement = null, IPublishEndpoint? bus = null)
        => new(db, Mock.Of<IExamGateway>(), user, new AnswerKeyBuilder(new AnswerValidator()), new IndexBuilder(),
            new AnswerValidator(), placement ?? Mock.Of<IPlacementWorkflow>(), bus ?? Mock.Of<IPublishEndpoint>(),
            new QuestionGraderFactory([new ShortAnswerGraderRegistration(new ShortAnswerGrader())]),
            Mock.Of<ISkillRagExplainer>(), new SectionContextLookup());

    private static IUserContext User(Guid id)
    {
        var mock = new Mock<IUserContext>();
        mock.SetupGet(u => u.UserId).Returns(id);
        return mock.Object;
    }
    private static T Payload<T>(IResult result) =>
        Assert.IsType<T>(Assert.IsType<ApiResultDto>(Assert.IsAssignableFrom<IValueHttpResult>(result).Value).data);

    // C05 producer: real query and routing, disposable in-memory attempts only.
    [Fact]
    public async Task ActiveStatus_IsScopedToAuthenticatedLearnerAndExcludesExpiredOrSubmitted()
    {
        await using var db = new OfflineAttemptDbContext();
        var user = Guid.NewGuid();
        var other = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var activeOther = new Attempt { Id = Guid.NewGuid(), UserId = other, ExamId = Guid.NewGuid(),
            Status = AttemptStatus.InProgress, StartedAt = now.AddMinutes(-1), DurationSec = 300 };
        var expired = new Attempt { Id = Guid.NewGuid(), UserId = user, ExamId = Guid.NewGuid(),
            Status = AttemptStatus.Started, StartedAt = now.AddMinutes(-10), DurationSec = 60 };
        var submitted = new Attempt { Id = Guid.NewGuid(), UserId = user, ExamId = Guid.NewGuid(),
            Status = AttemptStatus.Submitted, StartedAt = now.AddMinutes(-1), DurationSec = 300 };
        db.Attempts.AddRange(activeOther, expired, submitted);
        await db.SaveChangesAsync();
        using var server = new TestServer(new WebHostBuilder()
            .ConfigureServices(s => s.AddRouting().AddAttemptAuthorization()
                .AddAuthentication("Fixture").AddScheme<AuthenticationSchemeOptions, FixtureAuthHandler>("Fixture", _ => { })
                .Services.AddHttpContextAccessor().AddScoped<IUserContext, UserContext>()
                .AddScoped<IAttemptService>(sp => Service(db, sp.GetRequiredService<IUserContext>())))
            .Configure(app => app.UseRouting().UseAuthentication().UseAuthorization()
                .UseEndpoints(e => e.MapAttemptEndpoint())));
        using var client = server.CreateClient();
        var path = "/api/attempt/active-status";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
        async Task<bool> Read(Guid id)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Add("X-Fixture-User", id.ToString());
            request.Headers.Add("X-Fixture-Scope", AttemptScope.AttemptReadOwn);
            using var response = await client.SendAsync(request);
            response.EnsureSuccessStatusCode();
            var json = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
            Assert.Single(json.EnumerateObject());
            return json.GetProperty("hasActiveAttempt").GetBoolean();
        }
        Assert.False(await Read(user));
        Assert.True(await Read(other));
        var active = new Attempt { Id = Guid.NewGuid(), UserId = user, ExamId = Guid.NewGuid(),
            Status = AttemptStatus.Started, StartedAt = now.AddMinutes(-1), DurationSec = 300 };
        db.Attempts.Add(active);
        await db.SaveChangesAsync();
        Assert.True(await Read(user));
        active.Status = AttemptStatus.InProgress;
        await db.SaveChangesAsync();
        Assert.True(await Read(user));
        active.Status = AttemptStatus.Graded;
        await db.SaveChangesAsync();
        Assert.False(await Read(user));
        Assert.True(await Read(other));
    }

    [Fact]
    public async Task C11_TimeoutResultRemainsProvisionalAndLateGradeUpdatesApiAnalyticsAndStudyPlanOnce()
    {
        await using var db = new OfflineAttemptDbContext();
        var user = Guid.NewGuid();
        var attemptId = Guid.NewGuid();
        var examId = Guid.NewGuid();
        var sectionId = Guid.NewGuid();
        var qId = Guid.NewGuid();
        var paper = new InternalDeliveryExam { Id = examId.ToString(), Category = ExamCategory.PLACEMENT,
            Title = "Synthetic placement", DurationMin = 10, Sections = { new InternalDeliverySection
            { Id = sectionId.ToString(), Idx = 1, Title = "Writing",
                QuestionGroups = { new InternalDeliveryQuestionGroup
                { Id = Guid.NewGuid().ToString(), Idx = 1, StartIdx = 1, EndIdx = 1,
                    Questions = { new InternalDeliveryQuestion { Id = qId.ToString(), Idx = 1, Type = QuestionType.ShortAnswer, Skill = QuestionSkill.Writing } }
                } }
            } }
        };
        var now = DateTime.UtcNow;
        var attempt = new Attempt { Id = attemptId, UserId = user, ExamId = examId,
            Status = AttemptStatus.Submitted, StartedAt = now.AddMinutes(-20), SubmittedAt = now.AddMinutes(-10),
            CreatedAt = now.AddMinutes(-20), DurationSec = 600, RawScore = 8m, ScaledScore = 40m,
            PaperJson = JsonDocument.Parse(JsonFormatter.Default.Format(paper)), Answers =
                [new AttemptAnswer { QuestionId = qId, SectionId = sectionId, TextAnswer = "Synthetic writing response." }] };
        db.Attempts.Add(attempt);
        db.PlacementResults.Add(new PlacementResult { AttemptId = attemptId, ExamId = examId, UserId = user, Level = "B1",
            ReadingCorrect = 4, ReadingTotal = 10, ListeningCorrect = 4, ListeningTotal = 10, TotalCorrect = 8,
            CreatedAt = now.AddMinutes(-10) });
        db.StudyGoals.Add(new StudyGoal { UserId = user, TargetBandScore = 8m, TargetDate = now.AddDays(30),
            CreatedAt = now.AddDays(-1) });
        await db.SaveChangesAsync();

        var bus = new Mock<IPublishEndpoint>();
        var completed = new List<AttemptCompletedEvent>();
        bus.Setup(b => b.Publish(It.IsAny<AttemptCompletedEvent>(), It.IsAny<CancellationToken>()))
            .Callback<AttemptCompletedEvent, CancellationToken>((e, _) => completed.Add(e)).Returns(Task.CompletedTask);
        var workflow = new PlacementWorkflow(db, bus.Object, NullLogger<PlacementWorkflow>.Instance);
        var service = Service(db, User(user), workflow, bus.Object);
        var before = Payload<AttemptResultResponse>(await service.GetResult(attemptId, default));
        Assert.Equal(AttemptStatus.Graded, before.Status);
        Assert.Equal(new[] { QuestionSkill.Writing }, before.PlacementPendingSkills);
        Assert.Equal(5m, before.PlacementBand);
        Assert.Single(completed);
        var completionStatus = Payload<PlacementCompletionResponse>(await service.GetPlacementCompletionStatus(default));
        Assert.Equal(before.PlacementPendingSkills, completionStatus.PendingSkills);
        var initialPrediction = await BandPredictorService.ComputePredictedBandAsync(db, user, default);
        Assert.Equal(5m, initialPrediction!.OverallBand);
        var recommendationsBefore = JsonSerializer.Serialize(Payload<RecommendationsDto>(
            await new RecommendationService(db, Mock.Of<IExamGateway>()).GetRecommendations(user, 5, default)));

        var message = new WritingGradeResponseMessage { UserId = user, AttemptId = attemptId, QuestionId = qId, OverallBand = 9 };
        await workflow.OnWritingGradedAsync(message, default);
        var after = Payload<AttemptResultResponse>(await service.GetResult(attemptId, default));
        Assert.Equal(6.5m, after.PlacementBand);
        Assert.NotNull(after.PlacementPendingSkills);
        Assert.Empty(after.PlacementPendingSkills!);
        Assert.Equal(before.GradedAt, after.GradedAt);
        Assert.True(after.PlacementResultUpdatedAt > before.PlacementResultUpdatedAt);
        Assert.Equal(9m, after.WritingBand);
        Assert.Empty(Payload<PlacementResultResponse>(await service.GetLatestPlacement(default)).PendingSkills!);
        Assert.Empty(Payload<PlacementCompletionResponse>(await service.GetPlacementCompletionStatus(default)).PendingSkills!);
        var summary = Payload<AnalyticsSummaryDto>(await new AnalyticsService(db).GetSummary(user, default));
        Assert.Equal(6.5m, summary.BestBand);
        Assert.Equal(1, summary.TotalAttempts);
        var predicted = await BandPredictorService.ComputePredictedBandAsync(db, user, default);
        Assert.Equal(6.5m, predicted!.OverallBand);
        Assert.Equal(1, predicted.SampleSize);
        var plan = Payload<GoalProgressDto>(await new StudyPlanService(db).GetProgress(user, default));
        Assert.Equal(predicted.OverallBand, plan.Current.AvgScore);
        Assert.Equal(1, plan.Current.TestsCompleted);
        // Exam recommendations use objective answer weaknesses, not cached placement bands.
        var recommendationsAfter = JsonSerializer.Serialize(Payload<RecommendationsDto>(
            await new RecommendationService(db, Mock.Of<IExamGateway>()).GetRecommendations(user, 5, default)));
        Assert.Equal(recommendationsBefore, recommendationsAfter);
        // AI coach receives the current predictor data. Capture only an in-process HTTP fixture,
        // never invoke any LLM service.
        var handler = new InsightFixtureHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };
        var insight = await new AiInsightsService(db, http, NullLogger<AiInsightsService>.Instance)
            .GetAiInsights(user, default);
        Assert.Equal(200, Assert.IsAssignableFrom<IStatusCodeHttpResult>(insight).StatusCode);
        Assert.Contains("Overall Predicted Band: 6.5", handler.UserPrompt);
        Assert.Contains("Writing: Band 9.0", handler.UserPrompt);

        await workflow.OnWritingGradedAsync(message, default);
        var repeated = Payload<AttemptResultResponse>(await service.GetResult(attemptId, default));
        Assert.Equal(after.PlacementResultUpdatedAt, repeated.PlacementResultUpdatedAt);
        Assert.Equal(after.PlacementBand, repeated.PlacementBand);
        Assert.Single(completed); // No XP/reward duplication or extra completion.
    }

    [Fact]
    public async Task C12_ReadingAnswerWithoutPendingReviewCannotChangeAsyncPlacement()
    {
        await using var db = new OfflineAttemptDbContext();
        var user = Guid.NewGuid();
        var q = Guid.NewGuid();
        var attempt = new Attempt { Id = Guid.NewGuid(), UserId = user, ExamId = Guid.NewGuid(),
            Status = AttemptStatus.Submitted, RawScore = 0, ScaledScore = 0,
            PaperJson = JsonDocument.Parse("""{"category":"PLACEMENT","sections":[]}"""),
            Answers = [new AttemptAnswer { QuestionId = q, TextAnswer = "wrong", IsCorrect = false, AwardedPoints = 0 }] };
        db.Attempts.Add(attempt);
        await db.SaveChangesAsync();
        var service = Service(db, User(Guid.NewGuid()));
        var result = await service.ReviewAnswer(attempt.Id, q, new ManualReviewDecisionRequest(true), default);
        Assert.Equal(409, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        var current = await db.Attempts.AsNoTracking().Include(a => a.Answers).SingleAsync();
        Assert.Equal(AttemptStatus.Submitted, current.Status);
        Assert.Equal(0, current.RawScore);
        Assert.False(current.Answers.Single().IsCorrect);
        Assert.Equal(0, current.Answers.Single().AwardedPoints);
    }

    [Theory]
    [InlineData("READING", true)]
    [InlineData("GRAMMAR", false)]
    public async Task C12_GradedAnswersRequireBothGrammarQuestionAndPendingFlag(string skill, bool flagged)
    {
        await using var db = new OfflineAttemptDbContext();
        var q = Guid.NewGuid();
        var section = Guid.NewGuid();
        var exam = Guid.NewGuid();
        var paper = new InternalDeliveryExam { Id = exam.ToString(), Category = ExamCategory.GRAMMAR,
            Sections = { new InternalDeliverySection { Id = section.ToString(), Idx = 1,
                QuestionGroups = { new InternalDeliveryQuestionGroup { Id = Guid.NewGuid().ToString(), Idx = 1, StartIdx = 1, EndIdx = 1,
                    Questions = { new InternalDeliveryQuestion { Id = q.ToString(), Idx = 1, Skill = skill, Type = QuestionType.ShortAnswer,
                        ShortAnswerAcceptTexts = { "right answer" } } }
                } }
            } }
        };
        var answer = new AttemptAnswer { QuestionId = q, SectionId = section, TextAnswer = "wrong", IsCorrect = false, AwardedPoints = 0,
            RagFeedbackJson = flagged ? JsonDocument.Parse("""{"manualReview":{"status":"pending_review","skill":"GRAMMAR"}}""") : null };
        var attempt = new Attempt { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), ExamId = exam, Status = AttemptStatus.Graded,
            PaperJson = JsonDocument.Parse(JsonFormatter.Default.Format(paper)), RawScore = 0m, ScaledScore = 0m, Answers = [answer] };
        db.Attempts.Add(attempt);
        await db.SaveChangesAsync();

        var result = await Service(db, User(Guid.NewGuid())).ReviewAnswer(attempt.Id, q, new ManualReviewDecisionRequest(true), default);
        Assert.Equal(409, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        Assert.Equal(0m, (await db.Attempts.AsNoTracking().SingleAsync()).RawScore);
        Assert.False((await db.AttemptAnswers.AsNoTracking().SingleAsync()).IsCorrect);
    }

    [Fact]
    public async Task C12_ReviewReplacesOneDiagnosticObservationPreservingOtherSkillsAndSampleCount()
    {
        await using var db = new OfflineAttemptDbContext();
        var diagnostics = new DiagnosticProfileService(db);
        var user = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var read = Guid.NewGuid();
        var now = DateTime.UtcNow;
        async Task Record(Guid id, string skill, string kc, double score, DateTime time)
            => await diagnostics.RecordActivityAsync(id, user, skill, "EXAM_ATTEMPT", id, score, 1.0,
                EvidenceSource.ObjectiveGrader, kc, null, time, default);
        await Record(first, QuestionSkill.Grammar, "exam.grammar", 0.0, now.AddDays(-2));
        await Record(second, QuestionSkill.Grammar, "exam.grammar", 0.5, now.AddDays(-1));
        await Record(read, QuestionSkill.Reading, "exam.reading", 0.7, now);
        var readingBefore = await db.LearnerSkillSnapshots.AsNoTracking().SingleAsync(s => s.Skill == QuestionSkill.Reading);
        await diagnostics.CorrectReviewedGrammarAttemptAsync(first, user, 1.0, 1.0, now.AddDays(-2), now, default);
        var grammar = await db.LearnerSkillSnapshots.AsNoTracking().SingleAsync(s => s.Skill == QuestionSkill.Grammar);
        var readingAfter = await db.LearnerSkillSnapshots.AsNoTracking().SingleAsync(s => s.Skill == QuestionSkill.Reading);
        Assert.Equal(3, await db.LearnerActivities.CountAsync());
        Assert.Equal(2, grammar.ActivityCount);
        Assert.Equal(0.825, grammar.EwmaMastery, 9);
        Assert.Equal(readingBefore.Id, readingAfter.Id);
        Assert.Equal(readingBefore.EwmaMastery, readingAfter.EwmaMastery);
        var profile = await db.LearnerDiagnosticProfiles.AsNoTracking().SingleAsync(p => p.KcTag == "exam.grammar");
        Assert.Equal(2, profile.SampleCount);
        Assert.Equal(0.825, profile.EwmaMastery, 9);
    }

    [Fact]
    public async Task C12_ReadAnyScopeAloneCannotWriteReview()
    {
        await using var db = new OfflineAttemptDbContext();
        var svc = new Mock<IAttemptService>();
        svc.Setup(s => s.ReviewAnswer(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<ManualReviewDecisionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Results.Ok());
        using var server = new TestServer(new WebHostBuilder()
            .ConfigureServices(s => s.AddRouting().AddAttemptAuthorization()
                .AddAuthentication("Fixture").AddScheme<AuthenticationSchemeOptions, FixtureAuthHandler>("Fixture", _ => { })
                .Services.AddSingleton(svc.Object))
            .Configure(app => app.UseRouting().UseAuthentication().UseAuthorization().UseEndpoints(e => e.MapAdminEndpoint())));
        using var client = server.CreateClient();
        var path = $"/api/admin/attempt/{Guid.NewGuid()}/answers/{Guid.NewGuid()}/review";
        client.DefaultRequestHeaders.Add("X-Fixture-User", Guid.NewGuid().ToString());
        client.DefaultRequestHeaders.Add("X-Fixture-Scope", AttemptScope.AttemptReadAny);
        using var denied = await client.PostAsJsonAsync(path, new { approved = true });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        svc.Verify(s => s.ReviewAnswer(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<ManualReviewDecisionRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        client.DefaultRequestHeaders.Remove("X-Fixture-Scope");
        client.DefaultRequestHeaders.Add("X-Fixture-Scope", $"{AttemptScope.AttemptReadAny} {AttemptScope.AttemptReview}");
        using var allowed = await client.PostAsJsonAsync(path, new { approved = true });
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        svc.Verify(s => s.ReviewAnswer(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<ManualReviewDecisionRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private sealed class InsightFixtureHandler : HttpMessageHandler
    {
        public string UserPrompt { get; private set; } = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var raw = await request.Content!.ReadAsStringAsync(cancellationToken);
            using var payload = JsonDocument.Parse(raw);
            UserPrompt = payload.RootElement.GetProperty("user_prompt").GetString() ?? "";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { summary = "Fixture only", trendAnalysis = "Fixture",
                    recommendations = Array.Empty<string>(), focusAreas = Array.Empty<object>() })
            };
        }
    }

    [Fact]
    public void ActiveStatusDeadlinePredicateTranslatesToPostgresSqlWithoutConnection()
    {
        var opts = new DbContextOptionsBuilder<AttemptDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=unused").Options;
        using var db = new AttemptDbContext(opts);
        var now = DateTime.UtcNow;
        var user = Guid.NewGuid();
        var query = db.Attempts.AsNoTracking().Where(a => a.UserId == user &&
            (a.Status == AttemptStatus.Started || a.Status == AttemptStatus.InProgress) &&
            a.StartedAt.AddSeconds(a.DurationSec) > now);
        var sql = query.ToQueryString(); // This translates only and does not establish a connection.
        Assert.Contains("interval", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("DurationSec", sql);
    }

    // Synthetic request authentication for policy wiring test (does not issue or access real JWTs).
    private sealed class FixtureAuthHandler(
        Microsoft.Extensions.Options.IOptionsMonitor<AuthenticationSchemeOptions> options,
        Microsoft.Extensions.Logging.ILoggerFactory logger, System.Text.Encodings.Web.UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Context.Request.Headers.TryGetValue("X-Fixture-User", out var id))
                return Task.FromResult(AuthenticateResult.NoResult());
            var claims = new[] { new Claim(CustomClaims.Sub, id.ToString()),
                new Claim(CustomClaims.Scope, Context.Request.Headers["X-Fixture-Scope"].ToString()) };
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name)), Scheme.Name)));
        }
    }
}
