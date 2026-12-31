using System.Text.Json;
using attempt_service.Contracts.Attempt;
using attempt_service.Domain.Entities;
using attempt_service.Domain.Enums;
using attempt_service.Features.Attempt.AttemptEndpoint;
using attempt_service.Features.Analytics;
using attempt_service.Features.Helpers;
using attempt_service.Features.Helpers.RagExplainer;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Moq;
using Shared.ExamDto.Contracts.Exam.Enums;
using Shared.ExamDto.Contracts.Exam.InternalExamDto;
using Xunit;

namespace attempt_service.Tests.Helpers;

public sealed class GrammarShortAnswerD04Tests
{
    private readonly ShortAnswerGrader _grader = new();

    [Fact]
    public void Grammar_ErrorCorrection_ArrowFormat_AcceptsBothArrowAndCorrectedRightSide()
    {
        var key = new QuestionKey(
            Guid.NewGuid(),
            QuestionType.ShortAnswer,
            QuestionPoints: 1m,
            ShortAnswerAcceptTexts: ["go -> went"],
            Skill: QuestionSkill.Grammar);

        var arrowResult = _grader.Grade(new AttemptAnswer { TextAnswer = "go → went" }, key);
        var rightOnlyResult = _grader.Grade(new AttemptAnswer { TextAnswer = "went" }, key);
        var wrongResult = _grader.Grade(new AttemptAnswer { TextAnswer = "gone" }, key);

        Assert.True(arrowResult.IsCorrect);
        Assert.Equal(1m, arrowResult.AwardedPoints);
        Assert.True(rightOnlyResult.IsCorrect);
        Assert.Equal(1m, rightOnlyResult.AwardedPoints);
        Assert.False(wrongResult.IsCorrect);
        Assert.False(wrongResult.NeedsManualReview);
    }

    [Fact]
    public void Grammar_SentenceTransformation_SafeUkUsOrthography_AutoPasses()
    {
        var key = new QuestionKey(
            Guid.NewGuid(),
            QuestionType.ShortAnswer,
            QuestionPoints: 1m,
            ShortAnswerAcceptTexts: ["The organisation analysed the colour of the programme."],
            Skill: QuestionSkill.Grammar);

        var res = _grader.Grade(
            new AttemptAnswer { TextAnswer = "The organization analyzed the color of the program." },
            key);

        Assert.True(res.IsCorrect);
        Assert.Equal(1m, res.AwardedPoints);
        Assert.False(res.NeedsManualReview);
    }

    [Fact]
    public void Grammar_SentenceTransformation_ContractionOrInternalPunctuation_FlagsReviewConservatively()
    {
        var key = new QuestionKey(
            Guid.NewGuid(),
            QuestionType.ShortAnswer,
            QuestionPoints: 1m,
            ShortAnswerAcceptTexts: ["If he had studied harder, he would not have failed."],
            Skill: QuestionSkill.Grammar);

        var contractionVariant = _grader.Grade(
            new AttemptAnswer { TextAnswer = "If he had studied harder, he wouldn't have failed." },
            key);
        var commaVariant = _grader.Grade(
            new AttemptAnswer { TextAnswer = "If he had studied harder he would not have failed." },
            key);

        // Must NEVER blindly auto-pass contractions or internal punctuation on grammar items!
        Assert.False(contractionVariant.IsCorrect);
        Assert.Equal(0m, contractionVariant.AwardedPoints);
        Assert.True(contractionVariant.NeedsManualReview);

        Assert.False(commaVariant.IsCorrect);
        Assert.Equal(0m, commaVariant.AwardedPoints);
        Assert.True(commaVariant.NeedsManualReview);
    }

    [Theory]
    [InlineData(QuestionSkill.Reading)]
    [InlineData(QuestionSkill.Listening)]
    [InlineData(null)]
    public void ReadingListeningAndNullSkill_ShortAnswer_NeverAppliesGrammarNormalizationOrManualReview(string? skill)
    {
        // Even on long multi-word sentences, contractions, commas, UK/US spelling, or arrow keys,
        // non-Grammar SHORT_ANSWER items MUST remain strictly binary (TextNorm + acceptRegex only).
        var longKey = new QuestionKey(
            Guid.NewGuid(),
            QuestionType.ShortAnswer,
            QuestionPoints: 1m,
            ShortAnswerAcceptTexts: ["If he had studied harder, he would not have failed."],
            Skill: skill);

        var contractionRes = _grader.Grade(
            new AttemptAnswer { TextAnswer = "If he had studied harder, he wouldn't have failed." },
            longKey);
        Assert.False(contractionRes.IsCorrect);
        Assert.Equal(0m, contractionRes.AwardedPoints);
        Assert.False(contractionRes.NeedsManualReview);

        var commaRes = _grader.Grade(
            new AttemptAnswer { TextAnswer = "If he had studied harder he would not have failed." },
            longKey);
        Assert.False(commaRes.IsCorrect);
        Assert.Equal(0m, commaRes.AwardedPoints);
        Assert.False(commaRes.NeedsManualReview);

        var ukUsKey = new QuestionKey(
            Guid.NewGuid(),
            QuestionType.ShortAnswer,
            QuestionPoints: 1m,
            ShortAnswerAcceptTexts: ["The organisation analysed the colour."],
            Skill: skill);
        var ukUsRes = _grader.Grade(
            new AttemptAnswer { TextAnswer = "The organization analyzed the color." },
            ukUsKey);
        Assert.False(ukUsRes.IsCorrect);
        Assert.False(ukUsRes.NeedsManualReview);

        var arrowKey = new QuestionKey(
            Guid.NewGuid(),
            QuestionType.ShortAnswer,
            QuestionPoints: 1m,
            ShortAnswerAcceptTexts: ["go -> went"],
            Skill: skill);
        var arrowRes = _grader.Grade(new AttemptAnswer { TextAnswer = "went" }, arrowKey);
        Assert.False(arrowRes.IsCorrect);
        Assert.False(arrowRes.NeedsManualReview);
    }

    [Fact]
    public async Task GrammarNearMiss_DoesNotHangAttemptInSubmitted_AndSupportsReviewerOverridePreservedInGetResult()
    {
        var userId = Guid.NewGuid();
        var examId = Guid.NewGuid();
        var sectionId = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        var qid = Guid.NewGuid();
        var attemptId = Guid.NewGuid();

        var snapshotDto = new InternalExamDto.InternalDeliveryExam
        {
            Id = examId,
            Slug = "grammar-d04-review",
            Title = "Grammar Review Test",
            Category = ExamCategory.GRAMMAR,
            Level = "B2",
            DurationMin = 15,
            Sections =
            [
                new InternalExamDto.InternalDeliverySection
                {
                    Id = sectionId,
                    Idx = 1,
                    Title = "Sentence Transformation",
                    InstructionsMd = "Rewrite the sentence.",
                    QuestionGroups =
                    [
                        new InternalExamDto.InternalDeliveryQuestionGroup
                        {
                            Id = groupId,
                            Idx = 1,
                            StartIdx = 1,
                            EndIdx = 1,
                            Questions =
                            [
                                new InternalExamDto.InternalDeliveryQuestion
                                {
                                    Id = qid,
                                    Idx = 1,
                                    Type = QuestionType.ShortAnswer,
                                    Skill = QuestionSkill.Grammar,
                                    Difficulty = 2,
                                    PromptMd = "Rewrite using third conditional.",
                                    Options = [],
                                    ShortAnswerAcceptTexts = ["If he had studied harder, he would not have failed."],
                                }
                            ]
                        }
                    ]
                }
            ]
        };

        await using var attempts = new OfflineAttemptDbContext();
        attempts.Attempts.Add(new Attempt
        {
            Id = attemptId,
            UserId = userId,
            ExamId = examId,
            Status = AttemptStatus.Started,
            StartedAt = DateTime.UtcNow.AddMinutes(-2),
            DurationSec = 900,
            PaperJson = JsonDocument.Parse(JsonSerializer.Serialize(snapshotDto)),
        });
        await attempts.SaveChangesAsync();

        var userMock = new Mock<IUserContext>();
        userMock.SetupGet(u => u.UserId).Returns(userId);
        var graders = new QuestionGraderFactory([new ShortAnswerGraderRegistration(new ShortAnswerGrader())]);
        var svc = new AttemptService(
            attempts,
            Mock.Of<IExamGateway>(),
            userMock.Object,
            new AnswerKeyBuilder(new AnswerValidator()),
            new IndexBuilder(),
            new AnswerValidator(),
            Mock.Of<IPlacementWorkflow>(),
            Mock.Of<IPublishEndpoint>(),
            graders,
            Mock.Of<ISkillRagExplainer>(),
            new SectionContextLookup(),
            diagnosticProfileService: new DiagnosticProfileService(attempts));

        // 1. Submit contraction near-miss: attempt MUST finish as Graded (NOT stuck in Submitted!),
        //    score conservatively 0m, and store manualReview.status = "pending_review".
        var submitResult = await svc.Submit(
            attemptId,
            new SubmitRequest([new AnswerItem(qid, sectionId, null, "If he had studied harder, he wouldn't have failed.")]),
            CancellationToken.None);
        Assert.Equal(200, Assert.IsAssignableFrom<IStatusCodeHttpResult>(submitResult).StatusCode);

        var afterSubmit = await attempts.Attempts.AsNoTracking().Include(a => a.Answers).SingleAsync(a => a.Id == attemptId);
        Assert.Equal(AttemptStatus.Graded, afterSubmit.Status);
        Assert.Equal(0m, afterSubmit.RawScore);
        var ans = Assert.Single(afterSubmit.Answers);
        Assert.False(ans.IsCorrect);
        Assert.Equal(0m, ans.AwardedPoints);
        Assert.NotNull(ans.RagFeedbackJson);
        Assert.Equal("pending_review", ans.RagFeedbackJson!.RootElement.GetProperty("manualReview").GetProperty("status").GetString());

        // 2. Reviewer approves via ReviewAnswer -> score updates to 1/1 (100%) and persists!
        var reviewResult = await svc.ReviewAnswer(
            attemptId,
            qid,
            new ManualReviewDecisionRequest(Approved: true, Note: "Equivalent contraction accepted"),
            CancellationToken.None);
        Assert.Equal(200, Assert.IsAssignableFrom<IStatusCodeHttpResult>(reviewResult).StatusCode);

        var afterReview = await attempts.Attempts.AsNoTracking().Include(a => a.Answers).SingleAsync(a => a.Id == attemptId);
        Assert.Equal(AttemptStatus.Graded, afterReview.Status);
        Assert.Equal(1m, afterReview.RawScore);
        Assert.Equal(100m, afterReview.ScaledScore);
        var reviewedAns = Assert.Single(afterReview.Answers);
        Assert.True(reviewedAns.IsCorrect);
        Assert.Equal(1m, reviewedAns.AwardedPoints);
        Assert.Equal("approved", reviewedAns.RagFeedbackJson!.RootElement.GetProperty("manualReview").GetProperty("status").GetString());
        Assert.Equal(ans.RagFeedbackJson!.RootElement.GetProperty("manualReview").GetProperty("flaggedAtUtc").GetString(),
            reviewedAns.RagFeedbackJson.RootElement.GetProperty("manualReview").GetProperty("flaggedAtUtc").GetString());
        var corrected = Assert.Single(await attempts.LearnerActivities.AsNoTracking().ToListAsync());
        Assert.Equal(1.0, corrected.NormalizedScore);
        Assert.Equal(1, (await attempts.LearnerSkillSnapshots.AsNoTracking().SingleAsync()).ActivityCount);
        Assert.Equal(1.0, (await attempts.LearnerSkillSnapshots.AsNoTracking().SingleAsync()).EwmaMastery);
        Assert.Equal(1, (await attempts.LearnerDiagnosticProfiles.AsNoTracking().SingleAsync()).SampleCount);
        Assert.Equal(1.0, (await attempts.LearnerDiagnosticProfiles.AsNoTracking().SingleAsync()).EwmaMastery);
        var duplicate = await svc.ReviewAnswer(attemptId, qid, new ManualReviewDecisionRequest(false, "Duplicate"), default);
        Assert.Equal(409, Assert.IsAssignableFrom<IStatusCodeHttpResult>(duplicate).StatusCode);
        Assert.Single(await attempts.LearnerActivities.AsNoTracking().ToListAsync());


        // 3. Subsequent GetResult MUST preserve the approved reviewer override instead of regrading back to 0!
        var getResult = await svc.GetResult(attemptId, CancellationToken.None);
        Assert.Equal(200, Assert.IsAssignableFrom<IStatusCodeHttpResult>(getResult).StatusCode);
        var dto = Assert.IsType<Shared.ExamDto.Contracts.ApiResultDto>(Assert.IsAssignableFrom<IValueHttpResult>(getResult).Value);
        var resultPayload = Assert.IsAssignableFrom<AttemptResultResponse>(dto.data);
        Assert.Equal(1, resultPayload.Correct);
        Assert.Equal(1m, resultPayload.ScoreRaw);
        Assert.Equal(100m, resultPayload.ScorePct);
    }
}
