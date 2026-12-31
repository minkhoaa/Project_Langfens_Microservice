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
                                        new InternalDeliveryOption { Id = optionId.ToString(), Idx = 1, ContentMd = "10:15", IsCorrect = true },
                                        new InternalDeliveryOption { Id = wrongOptionId.ToString(), Idx = 2, ContentMd = "11:00", IsCorrect = false }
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
            new SubmitRequest([new AnswerItem(questionId, sectionId, [wrongOptionId], null)]),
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
    public async Task Submit_skips_rag_for_correct_answers()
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
                    Idx = 1,
                    TranscriptMd = "Speaker: Platform two.",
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
                                    PromptMd = "Which platform?",
                                    Options = { new InternalDeliveryOption { Id = optionId.ToString(), Idx = 1, ContentMd = "2", IsCorrect = true } }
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
        var rag = new Mock<ISkillRagExplainer>();
        var graderFactory = new QuestionGraderFactory([new SingleChoiceGraderRegistration(new SingleChoiceGrader())]);
        var service = new AttemptService(
            db, null!, user.Object, new AnswerKeyBuilder(new AnswerValidator()),
            new IndexBuilder(), new AnswerValidator(), null!, Mock.Of<IPublishEndpoint>(),
            graderFactory, rag.Object, new SectionContextLookup());

        var submitResult = await service.Submit(
            attemptId,
            new SubmitRequest([new AnswerItem(questionId, sectionId, [optionId], null)]),
            default);

        Assert.Equal(200, Assert.IsAssignableFrom<IStatusCodeHttpResult>(submitResult).StatusCode);
        rag.Verify(r => r.ExplainAsync(
            It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>(), It.IsAny<string?>()),
            Times.Never);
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

    [Fact]
    public async Task AnalyticsSummary_and_ScoreTrend_exclude_pronunciation_drills_and_compute_true_average_band()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        db.LearnerActivities.AddRange(
            new LearnerActivity
            {
                Id = Guid.NewGuid(),
                EventId = Guid.NewGuid(),
                UserId = userId,
                Skill = "WRITING",
                ActivityType = "TASK_2",
                SourceId = Guid.NewGuid(),
                Score = 4.5,
                MaxScore = 9.0,
                NormalizedScore = 0.5,
                EvidenceSource = "writing_rubric",
                EvidenceWeight = 0.85,
                OccurredAtUtc = now.AddMinutes(-20),
                CreatedAtUtc = now.AddMinutes(-20),
            },
            new LearnerActivity
            {
                Id = Guid.NewGuid(),
                EventId = Guid.NewGuid(),
                UserId = userId,
                Skill = "SPEAKING",
                ActivityType = "SPEAKING_EXAM_SUBMISSION",
                SourceId = Guid.NewGuid(),
                Score = 3.5,
                MaxScore = 9.0,
                NormalizedScore = 3.5 / 9.0,
                EvidenceSource = "speaking_rubric",
                EvidenceWeight = 0.85,
                OccurredAtUtc = now.AddMinutes(-10),
                CreatedAtUtc = now.AddMinutes(-10),
            },
            new LearnerActivity
            {
                Id = Guid.NewGuid(),
                EventId = Guid.NewGuid(),
                UserId = userId,
                Skill = "PRONUNCIATION",
                ActivityType = "READ_ALOUD",
                SourceId = Guid.NewGuid(),
                Score = 0.92,
                MaxScore = 1.0,
                NormalizedScore = 0.92,
                EvidenceSource = "ens3_acoustic",
                EvidenceWeight = 1.0,
                OccurredAtUtc = now.AddMinutes(-5),
                CreatedAtUtc = now.AddMinutes(-5),
            });
        await db.SaveChangesAsync();

        var analytics = new AnalyticsService(db);
        var summaryRes = Assert.IsType<ApiResultDto>(((IValueHttpResult)await analytics.GetSummary(userId, default)).Value);
        var summary = Assert.IsType<AnalyticsSummaryDto>(summaryRes.data);

        Assert.Equal(2, summary.TotalAttempts); // Excludes PRONUNCIATION drill
        Assert.Equal(4.0m, summary.AverageBand); // Mean of 4.5 and 3.5, NOT inflated by 92% drill
        Assert.Equal(4.5m, summary.BestBand);
        Assert.Equal("WRITING", summary.BestBandSkill);
        Assert.False(summary.TestsBySkill.ContainsKey("PRONUNCIATION"));

        var trendRes = Assert.IsType<ApiResultDto>(((IValueHttpResult)await analytics.GetScoreTrend(userId, 30, default)).Value);
        var trend = Assert.IsType<ScoreTrendDto>(trendRes.data);
        Assert.Equal(2, trend.Data.Sum(p => p.TestCount));
    }

    [Fact]
    public async Task AttemptList_populates_PlacementBand_and_PlacementLevel_even_when_zero()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        var placement1Id = Guid.NewGuid();
        var placementZeroId = Guid.NewGuid();
        var readingId = Guid.NewGuid();

        using var placementPaper = JsonDocument.Parse("""{"title":"English Placement Test","category":"PLACEMENT"}""");
        using var readingPaper = JsonDocument.Parse("""{"title":"Academic Reading 1","category":"IELTS","sections":[{"skill":"READING"}]}""");

        db.Attempts.AddRange(
            new Attempt
            {
                Id = placement1Id,
                UserId = userId,
                ExamId = Guid.NewGuid(),
                Status = AttemptStatus.Graded,
                StartedAt = DateTime.UtcNow.AddHours(-2),
                SubmittedAt = DateTime.UtcNow.AddHours(-1),
                ScaledScore = 8m, // Reading curve would say 2.0, PlacementResult says 1.5 / A1
                PaperJson = placementPaper,
            },
            new Attempt
            {
                Id = placementZeroId,
                UserId = userId,
                ExamId = Guid.NewGuid(),
                Status = AttemptStatus.Graded,
                StartedAt = DateTime.UtcNow.AddHours(-3),
                SubmittedAt = DateTime.UtcNow.AddHours(-2),
                ScaledScore = 0m,
                PaperJson = placementPaper,
            },
            new Attempt
            {
                Id = readingId,
                UserId = userId,
                ExamId = Guid.NewGuid(),
                Status = AttemptStatus.Graded,
                StartedAt = DateTime.UtcNow.AddHours(-4),
                SubmittedAt = DateTime.UtcNow.AddHours(-3),
                ScaledScore = 75m,
                PaperJson = readingPaper,
            });
        db.PlacementResults.AddRange(
            new PlacementResult
            {
                AttemptId = placement1Id,
                ExamId = Guid.NewGuid(),
                UserId = userId,
                Band = 1.5m,
                Level = "A1",
                CreatedAt = DateTime.UtcNow.AddHours(-1),
                UpdatedAt = DateTime.UtcNow.AddHours(-1),
            },
            new PlacementResult
            {
                AttemptId = placementZeroId,
                ExamId = Guid.NewGuid(),
                UserId = userId,
                Band = 0m,
                Level = "A1",
                CreatedAt = DateTime.UtcNow.AddHours(-2),
                UpdatedAt = DateTime.UtcNow.AddHours(-2),
            });
        await db.SaveChangesAsync();

        var user = new Mock<IUserContext>();
        user.SetupGet(u => u.UserId).Returns(userId);
        var service = new AttemptService(
            db, null!, user.Object, new AnswerKeyBuilder(new AnswerValidator()),
            new IndexBuilder(), new AnswerValidator(), null!, Mock.Of<IPublishEndpoint>(),
            new QuestionGraderFactory([]), Mock.Of<ISkillRagExplainer>(), new SectionContextLookup());

        var res = Assert.IsType<ApiResultDto>(((IValueHttpResult)await service.GetAttemptList(1, 10, null, null, default)).Value);
        var items = Assert.IsType<List<AttemptListItem>>(res.data);

        var p1 = items.Single(i => i.AttemptId == placement1Id);
        Assert.Equal("PLACEMENT", p1.Skill);
        Assert.Equal(1.5m, p1.PlacementBand);
        Assert.Equal("A1", p1.PlacementLevel);

        var p0 = items.Single(i => i.AttemptId == placementZeroId);
        Assert.Equal("PLACEMENT", p0.Skill);
        Assert.Equal(0m, p0.PlacementBand);
        Assert.Equal("A1", p0.PlacementLevel);

        var rd = items.Single(i => i.AttemptId == readingId);
        Assert.Equal("READING", rd.Skill);
        Assert.Null(rd.PlacementBand);
        Assert.Null(rd.PlacementLevel);
    }

    [Fact]
    public async Task BandPredictor_includes_zero_band_graded_placement_so_sampleSize_matches_totalAttempts()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        var pZeroId = Guid.NewGuid();
        var readingId = Guid.NewGuid();

        using var placementPaper = JsonDocument.Parse("""{"title":"English Placement","category":"PLACEMENT"}""");
        using var readingPaper = JsonDocument.Parse("""{"title":"Reading 1","category":"IELTS","sections":[{"skill":"READING"}]}""");

        db.Attempts.AddRange(
            new Attempt
            {
                Id = pZeroId,
                UserId = userId,
                ExamId = Guid.NewGuid(),
                Status = AttemptStatus.Graded,
                StartedAt = DateTime.UtcNow.AddHours(-3),
                SubmittedAt = DateTime.UtcNow.AddHours(-2),
                DurationSec = 600,
                ScaledScore = 0m,
                PaperJson = placementPaper,
            },
            new Attempt
            {
                Id = readingId,
                UserId = userId,
                ExamId = Guid.NewGuid(),
                Status = AttemptStatus.Graded,
                StartedAt = DateTime.UtcNow.AddHours(-2),
                SubmittedAt = DateTime.UtcNow.AddHours(-1),
                DurationSec = 1200,
                ScaledScore = 75m,
                PaperJson = readingPaper,
            });
        db.PlacementResults.Add(new PlacementResult
        {
            AttemptId = pZeroId,
            ExamId = Guid.NewGuid(),
            UserId = userId,
            Band = 0m,
            Level = "A1",
            ReadingCorrect = 0,
            ReadingTotal = 0,
            ListeningCorrect = 0,
            ListeningTotal = 0,
            CreatedAt = DateTime.UtcNow.AddHours(-2),
            UpdatedAt = DateTime.UtcNow.AddHours(-2),
        });
        await db.SaveChangesAsync();

        var analytics = new AnalyticsService(db);
        var summaryRes = Assert.IsType<ApiResultDto>(((IValueHttpResult)await analytics.GetSummary(userId, default)).Value);
        var summary = Assert.IsType<AnalyticsSummaryDto>(summaryRes.data);

        var predicted = await BandPredictorService.ComputePredictedBandAsync(db, userId, default);
        Assert.NotNull(predicted);
        Assert.Equal(2, summary.TotalAttempts);
        Assert.Equal(summary.TotalAttempts, predicted!.SampleSize);
    }

    [Fact]
    public async Task StrengthsWeaknesses_scopes_by_skill_skips_coarse_tags_and_maps_pronunciation_to_speaking()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        var rSecId = Guid.NewGuid();
        var lSecId = Guid.NewGuid();
        var rQId = Guid.NewGuid();
        var lQId = Guid.NewGuid();
        var rAttemptId = Guid.NewGuid();
        var lAttemptId = Guid.NewGuid();

        using var readingPaper = JsonDocument.Parse($$"""
        {
          "title": "Reading Pack",
          "sections": [{
            "id": "{{rSecId}}",
            "questionGroups": [{
              "questions": [{ "id": "{{rQId}}", "type": "MULTIPLE_CHOICE_SINGLE", "skill": "READING" }]
            }]
          }]
        }
        """);
        using var listeningPaper = JsonDocument.Parse($$"""
        {
          "title": "Listening Pack",
          "sections": [{
            "id": "{{lSecId}}",
            "questionGroups": [{
              "questions": [{ "id": "{{lQId}}", "type": "MULTIPLE_CHOICE_SINGLE", "skill": "LISTENING" }]
            }]
          }]
        }
        """);

        db.Attempts.AddRange(
            new Attempt
            {
                Id = rAttemptId,
                UserId = userId,
                ExamId = Guid.NewGuid(),
                Status = AttemptStatus.Graded,
                SubmittedAt = DateTime.UtcNow.AddMinutes(-30),
                PaperJson = readingPaper,
                Answers = [new AttemptAnswer { AttemptId = rAttemptId, SectionId = rSecId, QuestionId = rQId, IsCorrect = true }],
            },
            new Attempt
            {
                Id = lAttemptId,
                UserId = userId,
                ExamId = Guid.NewGuid(),
                Status = AttemptStatus.Graded,
                SubmittedAt = DateTime.UtcNow.AddMinutes(-20),
                PaperJson = listeningPaper,
                Answers = [new AttemptAnswer { AttemptId = lAttemptId, SectionId = lSecId, QuestionId = lQId, IsCorrect = false }],
            });

        db.LearnerDiagnosticProfiles.AddRange(
            new LearnerDiagnosticProfile { Id = Guid.NewGuid(), UserId = userId, Skill = "PLACEMENT", KcTag = "exam.placement", EwmaMastery = 0.2, SampleCount = 2, IsWeak = true },
            new LearnerDiagnosticProfile { Id = Guid.NewGuid(), UserId = userId, Skill = "SPEAKING", KcTag = "rubric.speaking", EwmaMastery = 0.4, SampleCount = 3, IsWeak = true },
            new LearnerDiagnosticProfile { Id = Guid.NewGuid(), UserId = userId, Skill = "WRITING", KcTag = "skill.writing", EwmaMastery = 0.5, SampleCount = 2, IsWeak = true },
            new LearnerDiagnosticProfile { Id = Guid.NewGuid(), UserId = userId, Skill = "PRONUNCIATION", KcTag = "phon.read_aloud", EwmaMastery = 0.88, SampleCount = 4, IsWeak = false,
                LastEvidenceSource = "ens3_acoustic", LastProvenanceJson = """{"scorer":"ens3_full_coverage_v1","status":"completed","coverage_verified":true,"phones_total":10,"phones_analyzed":10}""" },
            new LearnerDiagnosticProfile { Id = Guid.NewGuid(), UserId = userId, Skill = "WRITING", KcTag = "rubric.task_response", EwmaMastery = 0.45, SampleCount = 3, IsWeak = true });
        await db.SaveChangesAsync();

        var (strengths, weaknesses) = await AnalyticsService.ComputeStrengthsWeaknessesAsync(db, userId, default);
        var all = strengths.Concat(weaknesses).ToList();

        // Reading & Listening MCQ stay cleanly separated by Skill
        Assert.Contains(strengths, x => x.Skill == "READING" && x.Type == "Multiple Choice" && x.Accuracy == 100);
        Assert.Contains(weaknesses, x => x.Skill == "LISTENING" && x.Type == "Multiple Choice" && x.Accuracy == 0);

        // Coarse tags NEVER pollute Question Type Performance
        Assert.DoesNotContain(all, x => x.Type is "Placement" or "Speaking" or "Writing" or "Reading");

        // Meaningful sub-skills kept with canonical Skill mapping
        Assert.Contains(strengths, x => x.Skill == "SPEAKING" && x.Type == "Pronunciation: Read Aloud"
            && x.MeasurementKind == "diagnostic_mastery" && x.SampleCount == 4
            && x.CorrectAnswers is null && x.TotalQuestions is null);
        Assert.Contains(weaknesses, x => x.Skill == "WRITING" && x.Type == "Writing: Task Response");
    }

    [Fact]
    public async Task ScoreTrend_buckets_timestamps_by_clamped_local_tzOffsetMin()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        // Yesterday 18:30 UTC -> today 01:30 in UTC+7 (+420 min)
        var utcAnchor = DateTime.UtcNow.Date.AddDays(-1).AddHours(18).AddMinutes(30);

        db.Attempts.Add(new Attempt
        {
            UserId = userId,
            ExamId = Guid.NewGuid(),
            Status = AttemptStatus.Graded,
            StartedAt = utcAnchor.AddMinutes(-20),
            SubmittedAt = utcAnchor,
            ScaledScore = 80m,
        });
        await db.SaveChangesAsync();

        var analytics = new AnalyticsService(db);

        var utcRes = Assert.IsType<ApiResultDto>(((IValueHttpResult)await analytics.GetScoreTrend(userId, 30, default)).Value);
        var utcPoint = Assert.Single(Assert.IsType<ScoreTrendDto>(utcRes.data).Data);
        Assert.Equal(DateOnly.FromDateTime(utcAnchor), utcPoint.Date);

        var localRes = Assert.IsType<ApiResultDto>(((IValueHttpResult)await analytics.GetScoreTrend(userId, 30, default, tzOffsetMin: 420)).Value);
        var localPoint = Assert.Single(Assert.IsType<ScoreTrendDto>(localRes.data).Data);
        Assert.Equal(DateOnly.FromDateTime(utcAnchor.AddHours(7)), localPoint.Date);
    }

    [Fact]
    public async Task StudyPlan_CurrentBand_matches_BandPredictor_overall_band()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        using var readingPaper = JsonDocument.Parse("""{"title":"R1","category":"IELTS","sections":[{"skill":"READING"}]}""");
        db.Attempts.Add(new Attempt
        {
            UserId = userId,
            ExamId = Guid.NewGuid(),
            Status = AttemptStatus.Graded,
            StartedAt = now.AddDays(-10),
            SubmittedAt = now.AddDays(-10), // BEFORE goal created -> post-goal attempts empty, but predicted band exists!
            DurationSec = 1800,
            ScaledScore = 75m, // Reading 30/40 -> Band 7.0
            PaperJson = readingPaper,
        });
        db.StudyGoals.Add(new StudyGoal
        {
            UserId = userId,
            TargetBandScore = 8.0m,
            TargetDate = now.AddDays(30),
            StudyHoursPerDay = 2.0m,
            FocusSkills = ["READING"],
            IsActive = true,
            CreatedAt = now.AddDays(-2),
        });
        await db.SaveChangesAsync();

        var predicted = await BandPredictorService.ComputePredictedBandAsync(db, userId, default);
        var studyPlan = new StudyPlanService(db);
        var res = Assert.IsType<ApiResultDto>(((IValueHttpResult)await studyPlan.GetProgress(userId, default)).Value);
        var progress = Assert.IsType<GoalProgressDto>(res.data);

        Assert.NotNull(predicted);
        Assert.Equal(predicted!.OverallBand, progress.Current.AvgScore);
        Assert.Equal(0, progress.Current.TestsCompleted); // plan-window counter stays scoped to goal.CreatedAt
    }

    [Fact]
    public async Task AiInsights_computes_chronological_trends_excludes_placement_from_reading_and_grounds_prompt()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        using var placementPaper = JsonDocument.Parse("""{"title":"Placement","category":"PLACEMENT"}""");
        using var readingPaper = JsonDocument.Parse("""{"title":"Reading","category":"IELTS","sections":[{"skill":"READING"}]}""");

        db.Attempts.AddRange(
            new Attempt
            {
                UserId = userId,
                ExamId = Guid.NewGuid(),
                Status = AttemptStatus.Graded,
                SubmittedAt = now.AddDays(-5),
                ScaledScore = 10m, // Placement must NOT pollute Reading trend
                PaperJson = placementPaper,
            },
            new Attempt
            {
                UserId = userId,
                ExamId = Guid.NewGuid(),
                Status = AttemptStatus.Graded,
                SubmittedAt = now.AddDays(-3),
                ScaledScore = 50m, // Band 5.5
                PaperJson = readingPaper,
            },
            new Attempt
            {
                UserId = userId,
                ExamId = Guid.NewGuid(),
                Status = AttemptStatus.Graded,
                SubmittedAt = now.AddDays(-1),
                ScaledScore = 85m, // Band 7.5
                PaperJson = readingPaper,
            });
        db.LearnerActivities.AddRange(
            new LearnerActivity
            {
                Id = Guid.NewGuid(),
                EventId = Guid.NewGuid(),
                UserId = userId,
                Skill = "WRITING",
                ActivityType = "TASK_2",
                SourceId = Guid.NewGuid(),
                Score = 6.0,
                MaxScore = 9.0,
                NormalizedScore = 6.0 / 9.0,
                EvidenceSource = "writing_rubric",
                EvidenceWeight = 0.85,
                OccurredAtUtc = now.AddDays(-4),
                CreatedAtUtc = now.AddDays(-4),
            },
            new LearnerActivity
            {
                Id = Guid.NewGuid(),
                EventId = Guid.NewGuid(),
                UserId = userId,
                Skill = "WRITING",
                ActivityType = "TASK_2",
                SourceId = Guid.NewGuid(),
                Score = 4.5,
                MaxScore = 9.0,
                NormalizedScore = 4.5 / 9.0,
                EvidenceSource = "writing_rubric",
                EvidenceWeight = 0.85,
                OccurredAtUtc = now.AddDays(-1),
                CreatedAtUtc = now.AddDays(-1),
            });
        await db.SaveChangesAsync();

        var trends = await AiInsightsService.ComputeSkillTrendsAsync(db, userId, default);
        Assert.StartsWith("improving", trends["READING"]);
        Assert.Contains("across 2 attempts", trends["READING"]); // Placement excluded!
        Assert.StartsWith("declining", trends["WRITING"]);

        var prompt = AiInsightsPrompt.BuildUserPrompt(
            overallBand: 5.5m,
            readingBand: 6.5m,
            listeningBand: null,
            writingBand: 4.5m,
            speakingBand: 3.5m,
            confidence: "Low",
            sampleSize: 5,
            strengths: null,
            weaknesses: null,
            skillTrends: trends);

        Assert.Contains("Prediction Confidence: Low", prompt);
        Assert.Contains("prediction confidence", AiInsightsPrompt.SystemPrompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("NEVER write \"Your confidence is low\"", AiInsightsPrompt.SystemPrompt);
        Assert.Contains("NEVER classify Placement", AiInsightsPrompt.SystemPrompt);
        Assert.Contains("Reading: Band 6.5 (chronological trend: improving", prompt);
        Assert.Contains("Writing: Band 4.5 (chronological trend: declining", prompt);
        Assert.Contains("Speaking: Band 3.5", prompt);
    }
}
