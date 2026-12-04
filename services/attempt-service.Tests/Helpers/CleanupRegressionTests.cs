using System.Text.Json;
using attempt_service.Contracts.Attempt;
using attempt_service.Domain.Entities;
using attempt_service.Domain.Enums;
using attempt_service.Features.Analytics;
using attempt_service.Features.Attempt.AttemptEndpoint;
using attempt_service.Features.Bookmarks;
using attempt_service.Features.Helpers;
using attempt_service.Features.Helpers.RagExplainer;
using attempt_service.Features.StudyPlan;
using Google.Protobuf;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Exam.Enums;
using Shared.ExamDto.Contracts.Speaking;
using Shared.ExamDto.Contracts.Writing;
using Shared.Grpc.ExamInternal;
using Shared.PublicContracts.Events;
using Xunit;

namespace attempt_service.Tests.Helpers;

public class CleanupRegressionTests
{
    [Fact]
    public async Task Submit_strips_raw_llm_json_and_publishes_real_listening_skill()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        var attemptId = Guid.NewGuid();
        var sectionId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var optionId = Guid.NewGuid();

        var snapshot = new InternalDeliveryExam
        {
            Id = Guid.NewGuid().ToString(),
            DurationMin = 30,
            Category = ExamCategory.IELTS,
            Sections =
            {
                new InternalDeliverySection
                {
                    Id = sectionId.ToString(),
                    Idx = 3,
                    TranscriptMd = "Speaker: The train departs at 10:15 from platform two.",
                    QuestionGroups =
                    {
                        new InternalDeliveryQuestionGroup
                        {
                            Id = Guid.NewGuid().ToString(),
                            Idx = 1,
                            StartIdx = 1,
                            EndIdx = 1,
                            Questions =
                            {
                                new InternalDeliveryQuestion
                                {
                                    Id = questionId.ToString(),
                                    Idx = 1,
                                    Type = QuestionType.MultipleChoiceSingle,
                                    Skill = QuestionSkill.Listening,
                                    PromptMd = "When does the train depart?",
                                    Options =
                                    {
                                        new InternalDeliveryOption { Id = optionId.ToString(), Idx = 1, ContentMd = "10:15", IsCorrect = true }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        };

        using var paper = JsonDocument.Parse(JsonFormatter.Default.Format(snapshot));
        db.Attempts.Add(new Attempt
        {
            Id = attemptId,
            UserId = userId,
            ExamId = Guid.Parse(snapshot.Id),
            StartedAt = DateTime.UtcNow.AddMinutes(-2),
            DurationSec = 1800,
            PaperJson = paper,
        });
        await db.SaveChangesAsync();

        var user = new Mock<IUserContext>();
        user.SetupGet(u => u.UserId).Returns(userId);
        var publisher = new Mock<IPublishEndpoint>();
        AttemptCompletedEvent? publishedEvent = null;
        publisher
            .Setup(p => p.Publish(It.IsAny<AttemptCompletedEvent>(), It.IsAny<CancellationToken>()))
            .Callback<AttemptCompletedEvent, CancellationToken>((ev, _) => publishedEvent = ev)
            .Returns(Task.CompletedTask);

        int capturedSection = -1;
        string? capturedPrompt = null;
        var rag = new Mock<ISkillRagExplainer>();
        rag.Setup(r => r.ExplainAsync(
                It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>(), It.IsAny<string?>()))
            .Callback<string, Guid, Guid, string, string, IReadOnlyList<string>, string, string, int, CancellationToken, string?>(
                (_, _, _, _, _, _, _, _, sec, _, prompt) =>
                {
                    capturedSection = sec;
                    capturedPrompt = prompt;
                })
            .ReturnsAsync(new RagFeedbackEnvelopeDto
            {
                ItemId = questionId.ToString(),
                Domain = "listening",
                OverallBand = null,
                RawLlmJson = "{\"secret_prompt\":\"MUST_NOT_PERSIST\"}",
            });

        var graderFactory = new QuestionGraderFactory([new SingleChoiceGraderRegistration(new SingleChoiceGrader())]);
        var service = new AttemptService(
            db, null!, user.Object, new AnswerKeyBuilder(new AnswerValidator()),
            new IndexBuilder(), new AnswerValidator(), null!, publisher.Object,
            graderFactory, rag.Object, new SectionContextLookup());

        var submitResult = await service.Submit(
            attemptId,
            new SubmitRequest([new AnswerItem(questionId, sectionId, [optionId], null)]),
            default);

        Assert.Equal(200, Assert.IsAssignableFrom<IStatusCodeHttpResult>(submitResult).StatusCode);
        Assert.Equal(3, capturedSection);
        Assert.Equal("When does the train depart?", capturedPrompt);
        Assert.NotNull(publishedEvent);
        Assert.Equal("LISTENING", publishedEvent!.Skill);

        var saved = await db.AttemptAnswers.AsNoTracking().SingleAsync();
        Assert.NotNull(saved.RagFeedbackJson);
        Assert.DoesNotContain("MUST_NOT_PERSIST", saved.RagFeedbackJson!.RootElement.GetRawText());
        Assert.Equal("", saved.RagFeedbackJson.RootElement.GetProperty("raw_llm_json").GetString());
    }

    [Fact]
    public async Task Analytics_parses_real_skills_and_resolves_wrong_answer_option_text()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        var sectionId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var correctOptionId = Guid.NewGuid();
        var wrongOptionId = Guid.NewGuid();
        var attemptId = Guid.NewGuid();

        using var paper = JsonDocument.Parse($$"""
        {
          "id": "{{Guid.NewGuid()}}",
          "title": "Listening Test 1",
          "sections": [{
            "id": "{{sectionId}}",
            "idx": 1,
            "title": "Section 1",
            "questionGroups": [{
              "id": "{{Guid.NewGuid()}}",
              "questions": [{
                "id": "{{questionId}}",
                "type": "MULTIPLE_CHOICE_SINGLE",
                "skill": "LISTENING",
                "promptMd": "What time does the bus leave?",
                "options": [
                  { "id": "{{correctOptionId}}", "contentMd": "9:00 AM", "isCorrect": true },
                  { "id": "{{wrongOptionId}}", "contentMd": "8:30 AM", "isCorrect": false }
                ]
              }]
            }]
          }]
        }
        """);

        db.Attempts.Add(new Attempt
        {
            Id = attemptId,
            UserId = userId,
            ExamId = Guid.NewGuid(),
            Status = AttemptStatus.Graded,
            StartedAt = DateTime.UtcNow.AddMinutes(-20),
            SubmittedAt = DateTime.UtcNow.AddMinutes(-1),
            DurationSec = 1200,
            ScaledScore = 60m,
            PaperJson = paper,
            Answers =
            [
                new AttemptAnswer
                {
                    AttemptId = attemptId,
                    SectionId = sectionId,
                    QuestionId = questionId,
                    SelectedOptionIds = [wrongOptionId],
                    IsCorrect = false,
                }
            ]
        });
        await db.SaveChangesAsync();

        var analytics = new AnalyticsService(db);

        var summaryRes = Assert.IsType<ApiResultDto>(((IValueHttpResult)await analytics.GetSummary(userId, default)).Value);
        var summary = Assert.IsType<AnalyticsSummaryDto>(summaryRes.data);
        Assert.Equal(1, summary.TestsBySkill["LISTENING"]);
        Assert.False(summary.TestsBySkill.ContainsKey("READING"));

        var wrongRes = Assert.IsType<ApiResultDto>(((IValueHttpResult)await analytics.GetWrongAnswers(userId, null, null, null, 1, 10, default)).Value);
        var wrong = Assert.IsType<WrongAnswersResultDto>(wrongRes.data);
        var item = Assert.Single(wrong.Items);
        Assert.Equal("8:30 AM", item.UserAnswer);
        Assert.DoesNotContain(wrongOptionId.ToString(), item.UserAnswer);
        Assert.Equal("LISTENING", item.Skill);
    }

    [Fact]
    public async Task StudyPlan_converts_scaled_score_percent_to_ielts_band_before_goal_comparison()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        var createdAt = DateTime.UtcNow.AddDays(-5);

        db.StudyGoals.Add(new StudyGoal
        {
            UserId = userId,
            TargetBandScore = 8.0m,
            TargetDate = DateTime.UtcNow.AddDays(25),
            StudyHoursPerDay = 2.0m,
            FocusSkills = ["READING"],
            IsActive = true,
            CreatedAt = createdAt,
        });
        db.Attempts.Add(new Attempt
        {
            UserId = userId,
            ExamId = Guid.NewGuid(),
            Status = AttemptStatus.Graded,
            StartedAt = createdAt.AddHours(1),
            SubmittedAt = createdAt.AddHours(2),
            DurationSec = 3600,
            ScaledScore = 50m, // 20/40 -> IELTS Band 5.5 (5.5 / 8.0 = 68%, NOT 50 / 8.0 = 625% clamped to 100%)
        });
        await db.SaveChangesAsync();

        var studyPlan = new StudyPlanService(db);
        var res = Assert.IsType<ApiResultDto>(((IValueHttpResult)await studyPlan.GetProgress(userId, default)).Value);
        var progress = Assert.IsType<GoalProgressDto>(res.data);

        Assert.Equal(5.5m, progress.Current.AvgScore);
        Assert.Equal(68, progress.Progress.ScoreProgress);
    }

    [Theory]
    [InlineData(9.0, "C2")]
    [InlineData(8.5, "C2")]
    [InlineData(8.0, "C1")]
    [InlineData(7.0, "C1")]
    [InlineData(6.5, "B2")]
    [InlineData(5.5, "B2")]
    [InlineData(5.0, "B1")]
    [InlineData(4.0, "B1")]
    [InlineData(3.5, "A2")]
    [InlineData(3.0, "A2")]
    [InlineData(2.5, "A1")]
    public void PlacementLevelMapper_uses_official_ielts_to_cefr_thresholds(double band, string expectedCefr)
    {
        var mapped = PlacementLevelMapper.Map(new PlacementLevelMapper.PlacementScore(
            (decimal)band, (decimal)band, null, null));
        Assert.Equal(expectedCefr, mapped.Level);
        Assert.Equal((decimal)band, mapped.Band);
    }

    [Theory]
    [InlineData(40, 40, 9.0)]
    [InlineData(39, 40, 9.0)]
    [InlineData(37, 40, 8.5)]
    [InlineData(35, 40, 8.0)]
    [InlineData(32, 40, 7.5)]
    [InlineData(30, 40, 7.0)]
    [InlineData(26, 40, 6.5)]
    [InlineData(23, 40, 6.0)]
    [InlineData(18, 40, 5.5)]
    [InlineData(16, 40, 5.0)]
    [InlineData(13, 40, 4.5)]
    [InlineData(11, 40, 4.0)]
    [InlineData(8, 40, 3.5)]
    [InlineData(6, 40, 3.0)]
    [InlineData(4, 40, 2.5)]
    [InlineData(1, 40, 2.0)]
    [InlineData(0, 40, 0.0)]
    public void IeltsBandConverter_listening_uses_official_40q_table(int correct, int total, double expectedBand)
    {
        Assert.Equal((decimal)expectedBand, IeltsBandConverter.FromAcademicListeningScaled(correct, total));
    }

    [Fact]
    public async Task GetResult_uses_regradeMap_and_resolves_legacy_guid_text_answer()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        var attemptId = Guid.NewGuid();
        var sectionId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var correctOptionId = Guid.NewGuid();
        var wrongOptionId = Guid.NewGuid();

        var snapshot = new InternalDeliveryExam
        {
            Id = Guid.NewGuid().ToString(),
            DurationMin = 30,
            Category = ExamCategory.IELTS,
            Sections =
            {
                new InternalDeliverySection
                {
                    Id = sectionId.ToString(),
                    Idx = 1,
                    QuestionGroups =
                    {
                        new InternalDeliveryQuestionGroup
                        {
                            Id = Guid.NewGuid().ToString(),
                            Idx = 1,
                            StartIdx = 1,
                            EndIdx = 1,
                            Questions =
                            {
                                new InternalDeliveryQuestion
                                {
                                    Id = questionId.ToString(),
                                    Idx = 1,
                                    Type = QuestionType.MultipleChoiceSingle,
                                    Skill = QuestionSkill.Reading,
                                    PromptMd = "Which option?",
                                    Options =
                                    {
                                        new InternalDeliveryOption { Id = correctOptionId.ToString(), Idx = 1, ContentMd = "Correct Choice", IsCorrect = true },
                                        new InternalDeliveryOption { Id = wrongOptionId.ToString(), Idx = 2, ContentMd = "Wrong Choice", IsCorrect = false }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        };

        using var paper = JsonDocument.Parse(JsonFormatter.Default.Format(snapshot));
        db.Attempts.Add(new Attempt
        {
            Id = attemptId,
            UserId = userId,
            ExamId = Guid.Parse(snapshot.Id),
            Status = AttemptStatus.Graded,
            StartedAt = DateTime.UtcNow.AddMinutes(-10),
            SubmittedAt = DateTime.UtcNow.AddMinutes(-1),
            DurationSec = 1800,
            // Stale persisted totals before regrade
            RawScore = 0m,
            ScaledScore = 0m,
            PaperJson = paper,
            Answers =
            [
                new AttemptAnswer
                {
                    AttemptId = attemptId,
                    SectionId = sectionId,
                    QuestionId = questionId,
                    TextAnswer = correctOptionId.ToString(),
                    IsCorrect = false,
                    AwardedPoints = 0m
                }
            ]
        });
        await db.SaveChangesAsync();

        var user = new Mock<IUserContext>();
        user.SetupGet(u => u.UserId).Returns(userId);
        var graderFactory = new QuestionGraderFactory([new SingleChoiceGraderRegistration(new SingleChoiceGrader())]);
        var service = new AttemptService(
            db, null!, user.Object, new AnswerKeyBuilder(new AnswerValidator()),
            new IndexBuilder(), new AnswerValidator(), null!, Mock.Of<IPublishEndpoint>(),
            graderFactory, Mock.Of<ISkillRagExplainer>(), new SectionContextLookup());

        var res = Assert.IsType<ApiResultDto>(((IValueHttpResult)await service.GetResult(attemptId, default)).Value);
        var result = Assert.IsType<AttemptResultResponse>(res.data);

        Assert.Equal(1m, result.ScoreRaw);
        Assert.Equal(100m, result.ScorePct);
        Assert.Equal(9.0m, result.IeltsBand);
        Assert.Equal("Correct Choice", Assert.Single(result.Answers).SelectedAnswerText);
    }

    [Fact]
    public async Task PlacementWorkflow_waits_for_submitted_speaking_before_marking_graded()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        var attemptId = Guid.NewGuid();
        var examId = Guid.NewGuid();
        var sectionId = Guid.NewGuid();
        var writingQid = Guid.NewGuid();
        var speakingQid = Guid.NewGuid();

        using var paper = JsonDocument.Parse($$"""
        {
          "id": "{{examId}}",
          "category": "PLACEMENT",
          "sections": [{
            "id": "{{sectionId}}",
            "idx": 1,
            "questionGroups": [{
              "id": "{{Guid.NewGuid()}}",
              "questions": [
                { "id": "{{writingQid}}", "skill": "WRITING", "type": "WRITING_TASK" },
                { "id": "{{speakingQid}}", "skill": "SPEAKING", "type": "AUDIO_RESPONSE" }
              ]
            }]
          }]
        }
        """);

        db.Attempts.Add(new Attempt
        {
            Id = attemptId,
            UserId = userId,
            ExamId = examId,
            Status = AttemptStatus.Submitted,
            StartedAt = DateTime.UtcNow.AddMinutes(-15),
            SubmittedAt = DateTime.UtcNow.AddMinutes(-1),
            DurationSec = 1800,
            PaperJson = paper,
            Answers =
            [
                new AttemptAnswer { AttemptId = attemptId, SectionId = sectionId, QuestionId = writingQid, TextAnswer = "My essay..." },
                new AttemptAnswer { AttemptId = attemptId, SectionId = sectionId, QuestionId = speakingQid, TextAnswer = JsonSerializer.Serialize(new SpeakingAudioMeta { AudioUrl = "https://cdn.example/a.webm", DurationSec = null }) }
            ]
        });
        db.PlacementResults.Add(new PlacementResult
        {
            AttemptId = attemptId,
            ExamId = examId,
            UserId = userId,
            ReadingCorrect = 10,
            ReadingTotal = 10,
            ListeningCorrect = 10,
            ListeningTotal = 10,
            Level = "C2",
            Band = 9.0m,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var workflow = new PlacementWorkflow(db, Mock.Of<IPublishEndpoint>(), NullLogger<PlacementWorkflow>.Instance);
        await workflow.OnWritingGradedAsync(new WritingGradeResponseMessage
        {
            AttemptId = attemptId,
            UserId = userId,
            QuestionId = writingQid,
            OverallBand = 6.5
        }, default);

        var afterWriting = await db.Attempts.AsNoTracking().SingleAsync(a => a.Id == attemptId);
        Assert.Equal(AttemptStatus.Submitted, afterWriting.Status);

        await workflow.OnSpeakingGradedAsync(new SpeakingGradingResponseMessage
        {
            AttemptId = attemptId,
            UserId = userId,
            QuestionId = speakingQid,
            OverallBand = 7.0
        }, default);

        var afterSpeaking = await db.Attempts.AsNoTracking().SingleAsync(a => a.Id == attemptId);
        Assert.Equal(AttemptStatus.Graded, afterSpeaking.Status);
    }

    [Fact]
    public async Task BookmarkService_filters_by_skill_and_questionType()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        var service = new BookmarkService(db);

        await service.CreateOrUpdateBookmark(userId, new CreateBookmarkRequest(Guid.NewGuid(), null, "Q1", "READING", "MCQ_SINGLE", "note"), default);
        await service.CreateOrUpdateBookmark(userId, new CreateBookmarkRequest(Guid.NewGuid(), null, "Q2", "LISTENING", "FORM_COMPLETION", null), default);

        var res = Assert.IsType<ApiResultDto>(((IValueHttpResult)await service.GetBookmarks(userId, "listening", "form_completion", null, 0, 0, default)).Value);
        var list = Assert.IsType<BookmarkListResponse>(res.data);

        Assert.Equal(1, list.Total);
        Assert.Equal(1, list.Page);
        Assert.Equal(1, list.PageSize);
        Assert.Equal("Q2", Assert.Single(list.Items).QuestionContent);
    }

    [Fact]
    public async Task BandPredictor_includes_graded_listening_attempts_with_ielts_half_band_conversion()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        var sectionId = Guid.NewGuid();

        using var paper = JsonDocument.Parse($$"""
        {
          "id": "{{Guid.NewGuid()}}",
          "sections": [{
            "id": "{{sectionId}}",
            "idx": 1,
            "questionGroups": [{
              "id": "{{Guid.NewGuid()}}",
              "questions": [
                { "id": "{{Guid.NewGuid()}}", "skill": "LISTENING", "type": "MULTIPLE_CHOICE_SINGLE" }
              ]
            }]
          }]
        }
        """);

        db.Attempts.Add(new Attempt
        {
            UserId = userId,
            ExamId = Guid.NewGuid(),
            Status = AttemptStatus.Graded,
            StartedAt = DateTime.UtcNow.AddMinutes(-30),
            SubmittedAt = DateTime.UtcNow.AddMinutes(-5),
            DurationSec = 1800,
            ScaledScore = 80m, // 32/40 Listening -> official IELTS Band 7.5 (Reading would be 7.0)
            PaperJson = paper
        });
        await db.SaveChangesAsync();

        var predictor = new BandPredictorService(db);
        var httpResult = Assert.IsAssignableFrom<IValueHttpResult>(await predictor.GetPredictedBand(userId, default));
        var json = JsonDocument.Parse(JsonSerializer.Serialize(httpResult.Value));

        Assert.True(json.RootElement.GetProperty("isSuccess").GetBoolean());
        var data = json.RootElement.GetProperty("data");
        Assert.Equal(7.5m, data.GetProperty("OverallBand").GetDecimal());
        Assert.Equal(7.5m, data.GetProperty("ListeningBand").GetDecimal());
    }
}
