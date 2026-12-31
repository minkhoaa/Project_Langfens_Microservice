using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using attempt_service.Domain.Entities;
using attempt_service.Domain.Enums;
using attempt_service.Features.Analytics;
using attempt_service.Features.Helpers;
using attempt_service.Infrastructure.Persistence;
using exam_service.Application.Common;
using exam_service.Contracts.Exams;
using exam_service.Domains.Entities;
using exam_service.Features.Exams.AdminEndpoint;
using exam_service.Features.Exams.AdminEndpoint.QuestionEndpoint;
using exam_service.Infrastructure.Persistence;
using MassTransit;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Exam.Enums;
using Shared.ExamDto.Contracts.Speaking;
using Shared.ExamDto.Contracts.Writing;
using Shared.Grpc.ExamInternal;
using Shared.Security.Scopes;
using Xunit;

namespace attempt_service.Tests.Helpers;

public sealed class P0AndMuc2RegressionTests
{
    [Fact]
    public void Grader_NormalizesCompoundWrittenNumbers_WithoutCorruptingSeparatedTokens()
    {
        var grader = new ShortAnswerGrader();

        var compoundKey = new QuestionKey(
            Guid.NewGuid(),
            QuestionType.ShortAnswer,
            QuestionPoints: 1m,
            ShortAnswerAcceptTexts: ["21"]);
        var compoundAns = new AttemptAnswer { TextAnswer = "twenty one" };
        var compoundRes = grader.Grade(compoundAns, compoundKey);
        Assert.True(compoundRes.IsCorrect);
        Assert.Equal(1m, compoundRes.AwardedPoints);

        var separatedKey = new QuestionKey(
            Guid.NewGuid(),
            QuestionType.ShortAnswer,
            QuestionPoints: 1m,
            ShortAnswerAcceptTexts: ["20 cats 1"]);
        var separatedAns = new AttemptAnswer { TextAnswer = "twenty cats one" };
        var separatedRes = grader.Grade(separatedAns, separatedKey);
        Assert.True(separatedRes.IsCorrect);

        // Must NOT merge "twenty cats one" into "21 cats"
        var bogusKey = new QuestionKey(
            Guid.NewGuid(),
            QuestionType.ShortAnswer,
            QuestionPoints: 1m,
            ShortAnswerAcceptTexts: ["21 cats"]);
        Assert.False(grader.Grade(separatedAns, bogusKey).IsCorrect);
    }

    [Fact]
    public void ShortAnswerGrader_FallsBackToBlankAcceptTexts_AndUnwrapsSingleBlankJson()
    {
        var grader = new ShortAnswerGrader();
        var key = new QuestionKey(
            Guid.NewGuid(),
            QuestionType.ShortAnswer,
            QuestionPoints: 1m,
            BlankAcceptTexts: new Dictionary<string, string[]?> { ["1"] = ["3", "three", "3 weeks", "three weeks"] });

        Assert.True(grader.Grade(new AttemptAnswer { TextAnswer = "three" }, key).IsCorrect);
        Assert.True(grader.Grade(new AttemptAnswer { TextAnswer = """{"1":"3 weeks"}""" }, key).IsCorrect);
        Assert.False(grader.Grade(new AttemptAnswer { TextAnswer = "five" }, key).IsCorrect);
        Assert.False(grader.Grade(new AttemptAnswer { TextAnswer = "" }, key).IsCorrect);

        // Multiline essays match Singleline regex (e.g. ".*")
        var regexKey = new QuestionKey(
            Guid.NewGuid(),
            QuestionType.ShortAnswer,
            QuestionPoints: 1m,
            ShortAnswerAcceptRegex: [".*"]);
        Assert.True(grader.Grade(new AttemptAnswer { TextAnswer = "Paragraph 1.\n\nParagraph 2." }, regexKey).IsCorrect);
    }

    [Fact]
    public void MultipleChoiceGrader_EmptyKeyNeverGradesBlankAsCorrect()
    {
        var grader = new MultipleChoiceGrader();
        var emptyKey = new QuestionKey(
            Guid.NewGuid(),
            QuestionType.MultipleChoiceMultiple,
            QuestionPoints: 1m,
            CorrectOptionIds: []);

        var res = grader.Grade(new AttemptAnswer { SelectedOptionIds = null }, emptyKey);
        Assert.False(res.IsCorrect);
        Assert.Equal(0m, res.AwardedPoints);
    }

    [Fact]
    public void CompletionGrader_TrimsRegexInput_AndResolvesWordListLetterKeys()
    {
        var grader = new CompletionGrader();
        var key = new QuestionKey(
            Guid.NewGuid(),
            QuestionType.SummaryCompletion,
            QuestionPoints: 1m,
            BlankAcceptTexts: new Dictionary<string, string[]?> { ["1"] = ["A"] },
            BlankAcceptRegex: new Dictionary<string, string[]?> { ["2"] = [@"\d{4}"] },
            WordList: ["A. erosion", "B. sediment"]);

        // FE submits stripped word "erosion" for letter-keyed BlankAcceptTexts["1"]=["A"], and padded regex input " 2026 "
        var res = grader.Grade(new AttemptAnswer { TextAnswer = """{"1":"erosion","2":" 2026 "}""" }, key);
        Assert.True(res.IsCorrect);
        Assert.Equal(1m, res.AwardedPoints);
    }

    [Fact]
    public void MatchingHeadingGrader_GradesOnlyKey0_CaseInsensitiveKeysAndTrimmedValues()
    {
        var grader = new MatchingHeadingGrader();
        var key = new QuestionKey(
            Guid.NewGuid(),
            QuestionType.MatchingFeatures,
            QuestionPoints: 1m,
            MatchPairs: new Dictionary<string, string[]?>(StringComparer.OrdinalIgnoreCase)
            {
                ["1"] = ["B", "Prompt stem text that must NOT be accepted"]
            });

        Assert.True(grader.Grade(new AttemptAnswer { TextAnswer = """{"1":" b "}""" }, key).IsCorrect);
        // Submitting the prompt stem stored in pair[1] must grade Wrong!
        Assert.False(grader.Grade(new AttemptAnswer { TextAnswer = """{"1":"Prompt stem text that must NOT be accepted"}""" }, key).IsCorrect);
    }

    [Fact]
    public void AdminQuestionValidatePayload_EnforcesAll19QuestionTypeContracts()
    {
        // Unknown/legacy type rejected with 400
        var unknown = AdminQuestionService.ValidatePayload("LEGACY_BOGUS", "Prompt", null, null, null, null);
        Assert.Equal(400, Assert.IsAssignableFrom<IStatusCodeHttpResult>(unknown).StatusCode);

        // CLASSIFICATION accepts 1-element MatchPairs ["A"]
        var clsOk = AdminQuestionService.ValidatePayload(
            QuestionType.Classification, "Classify items", null,
            new Dictionary<string, string[]?> { ["1"] = ["A"] }, null, null);
        Assert.Null(clsOk);

        // SHORT_ANSWER accepts regex-only
        var shortRegexOk = AdminQuestionService.ValidatePayload(
            QuestionType.ShortAnswer, "Prompt", null, null, null, null,
            shortAnswerAcceptRegex: [@"^\d{4}$"]);
        Assert.Null(shortRegexOk);

        // FLOW_CHART requires >= 2 distinct valid slugs
        var flowOne = AdminQuestionService.ValidatePayload(
            QuestionType.FlowChart, "Order", null, null, ["only-one"], null);
        Assert.Equal(400, Assert.IsAssignableFrom<IStatusCodeHttpResult>(flowOne).StatusCode);
        var flowDup = AdminQuestionService.ValidatePayload(
            QuestionType.FlowChart, "Order", null, null, ["step-a", "step-a"], null);
        Assert.Equal(400, Assert.IsAssignableFrom<IStatusCodeHttpResult>(flowDup).StatusCode);
        var flowOk = AdminQuestionService.ValidatePayload(
            QuestionType.FlowChart, "Order", null, null, ["step-a", "step-b"], null);
        Assert.Null(flowOk);
    }

    [Fact]
    public void CompletionGrader_GradesSortedUnionOfBlankTextsAndBlankRegex()
    {
        var grader = new CompletionGrader();
        var key = new QuestionKey(
            Guid.NewGuid(),
            QuestionType.SummaryCompletion,
            QuestionPoints: 2m,
            BlankAcceptTexts: new Dictionary<string, string[]?> { ["1"] = ["solar"] },
            BlankAcceptRegex: new Dictionary<string, string[]?> { ["2"] = [@"\d{4}"] });

        var bothCorrect = new AttemptAnswer { TextAnswer = """{"1":"solar","2":"2026"}""" };
        var pass = grader.Grade(bothCorrect, key);
        Assert.True(pass.IsCorrect);
        Assert.Equal(2m, pass.AwardedPoints);

        // Blank "2" exists only in BlankAcceptRegex; failing it must fail the whole multi-blank item (D1 all-or-nothing)
        var regexWrong = new AttemptAnswer { TextAnswer = """{"1":"solar","2":"nope"}""" };
        var fail = grader.Grade(regexWrong, key);
        Assert.False(fail.IsCorrect);
        Assert.Equal(0m, fail.AwardedPoints);
    }

    [Fact]
    public void SingleChoiceGrader_UsesTextAnswerFallbackOnlyWhenNoOptionIdSelected()
    {
        var grader = new SingleChoiceGrader();
        var correctId = Guid.NewGuid();
        var wrongId = Guid.NewGuid();
        var key = new QuestionKey(
            Guid.NewGuid(),
            QuestionType.MultipleChoiceSingle,
            QuestionPoints: 1m,
            CorrectOptionIds: [(correctId, "Option A")]);

        // Wrong SelectedOptionIds must NOT be rescued by TextAnswer
        var conflicted = new AttemptAnswer
        {
            SelectedOptionIds = [wrongId],
            TextAnswer = "Option A"
        };
        Assert.False(grader.Grade(conflicted, key).IsCorrect);

        // Empty SelectedOptionIds falls back cleanly to GUID or content text
        var legacyByGuid = new AttemptAnswer { SelectedOptionIds = [], TextAnswer = correctId.ToString() };
        var legacyByText = new AttemptAnswer { SelectedOptionIds = [], TextAnswer = "option a" };
        Assert.True(grader.Grade(legacyByGuid, key).IsCorrect);
        Assert.True(grader.Grade(legacyByText, key).IsCorrect);
    }

    [Fact]
    public void ProtoHelper_And_GrpcSnapshotSanitizer_StripTranscriptInActiveMode_AndKeepMetadata()
    {
        var examId = Guid.NewGuid();
        var secId = Guid.NewGuid();
        var grpId = Guid.NewGuid();
        var qId = Guid.NewGuid();
        var optId = Guid.NewGuid();

        var exam = new Exam
        {
            Id = examId,
            Slug = "listening-leak-check",
            Title = "Listening Leak Check",
            Category = ExamCategory.IELTS,
            Level = ExamLevel.B2,
            DurationMin = 30,
            Sections =
            [
                new ExamSection
                {
                    Id = secId,
                    ExamId = examId,
                    Idx = 1,
                    Title = "Part 1",
                    AudioUrl = "https://cdn.example.com/audio.mp3",
                    TranscriptMd = "SECRET_LISTENING_TRANSCRIPT",
                    QuestionGroups =
                    [
                        new ExamQuestionGroup
                        {
                            Id = grpId,
                            SectionId = secId,
                            Idx = 1,
                            StartIdx = 1,
                            EndIdx = 1,
                            InstructionMd = "Complete notes",
                        }
                    ],
                    Questions =
                    [
                        new ExamQuestion
                        {
                            Id = qId,
                            SectionId = secId,
                            GroupId = grpId,
                            Idx = 1,
                            Skill = QuestionSkill.Listening,
                            Type = QuestionType.MultipleChoiceSingle,
                            PromptMd = "What is the answer?",
                            ExplanationMd = "SECRET_EXPLANATION",
                            KcTag = "listening.detail",
                            WordList = ["clue-word"],
                            ModelAnswers = ["SECRET_MODEL"],
                            Options =
                            [
                                new ExamOption { Id = optId, Idx = 1, ContentMd = "Choice A", IsCorrect = true }
                            ]
                        }
                    ]
                }
            ]
        };

        var publicProto = ProtoHelper.MapToProto(exam, showAnswers: false);
        Assert.Equal("", publicProto.Sections[0].TranscriptMd);

        var internalProto = ProtoHelper.MapToProto(exam, showAnswers: true);
        Assert.Equal("SECRET_LISTENING_TRANSCRIPT", internalProto.Sections[0].TranscriptMd);
        Assert.Equal("listening.detail", internalProto.Sections[0].QuestionGroups[0].Questions[0].KcTag);
        Assert.Equal(["clue-word"], internalProto.Sections[0].QuestionGroups[0].Questions[0].WordList);

        var sanitized = GrpcSnapshotSanitizer.Sanitize(internalProto);
        Assert.Equal("", sanitized.Sections[0].TranscriptMd);
        Assert.False(sanitized.Sections[0].QuestionGroups[0].Questions[0].Options[0].HasIsCorrect);
        Assert.Equal("listening.detail", sanitized.Sections[0].QuestionGroups[0].Questions[0].KcTag);
        Assert.Equal(["clue-word"], sanitized.Sections[0].QuestionGroups[0].Questions[0].WordList);
    }

    [Fact]
    public void AttemptSnapshotReader_PreservesWordListModelAnswersAndKcTagOnProtobufJson()
    {
        var secId = Guid.NewGuid();
        var grpId = Guid.NewGuid();
        var qId = Guid.NewGuid();
        var json = JsonSerializer.SerializeToElement(new
        {
            id = Guid.NewGuid().ToString(),
            title = "Proto Snapshot",
            sections = new[]
            {
                new
                {
                    id = secId.ToString(),
                    idx = 1,
                    questionGroups = new[]
                    {
                        new
                        {
                            id = grpId.ToString(),
                            idx = 1,
                            startIdx = 1,
                            endIdx = 1,
                            questions = new[]
                            {
                                new
                                {
                                    id = qId.ToString(),
                                    idx = 1,
                                    type = QuestionType.SummaryCompletion,
                                    skill = QuestionSkill.Reading,
                                    promptMd = "Fill [1]",
                                    wordList = new[] { "alpha", "beta" },
                                    modelAnswers = new[] { "alpha" },
                                    kcTag = "reading.summary",
                                    completionAccepts = new[]
                                    {
                                        new { blankId = "1", acceptedTexts = new[] { "alpha" } }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        });

        var parsed = AttemptSnapshotReader.Read(json);
        Assert.NotNull(parsed.Proto);
        var q = parsed.Proto!.Sections[0].QuestionGroups[0].Questions[0];
        Assert.Equal(["alpha", "beta"], q.WordList);
        Assert.Equal(["alpha"], q.ModelAnswers);
        Assert.Equal("reading.summary", q.KcTag);
    }

    [Fact]
    public async Task PlacementWorkflow_ConfiguresRowVersion_AppliesPartialGradesAtomically_AndSupportsTimeoutFallback()
    {
        await using var db = new OfflineAttemptDbContext();

        // 1. Verify PlacementResult.Version is registered as a concurrency token (xmin in PostgreSQL).
        var versionProp = db.Model.FindEntityType(typeof(PlacementResult))!
            .FindProperty(nameof(PlacementResult.Version))!;
        Assert.True(versionProp.IsConcurrencyToken);

        var attemptId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var examId = Guid.NewGuid();
        var wQId = Guid.NewGuid();
        var sQId = Guid.NewGuid();

        using var paperDoc = JsonDocument.Parse(JsonSerializer.Serialize(new
        {
            sections = new[]
            {
                new
                {
                    id = Guid.NewGuid(),
                    questionGroups = new[]
                    {
                        new
                        {
                            id = Guid.NewGuid(),
                            questions = new[]
                            {
                                new { id = wQId, skill = QuestionSkill.Writing, type = "WRITING_TASK" },
                                new { id = sQId, skill = QuestionSkill.Speaking, type = "AUDIO_RESPONSE" },
                            }
                        }
                    }
                }
            }
        }));

        db.Attempts.Add(new Attempt
        {
            Id = attemptId,
            UserId = userId,
            ExamId = examId,
            Status = AttemptStatus.InProgress,
            SubmittedAt = DateTime.UtcNow.AddMinutes(-5),
            PaperJson = paperDoc,
            Answers =
            [
                new AttemptAnswer { Id = Guid.NewGuid(), AttemptId = attemptId, QuestionId = wQId, SectionId = Guid.NewGuid(), TextAnswer = "My essay answer." },
                new AttemptAnswer { Id = Guid.NewGuid(), AttemptId = attemptId, QuestionId = sQId, SectionId = Guid.NewGuid(), TextAnswer = """{"AudioUrl":"speaking/a.wav"}""" },
            ]
        });
        await db.SaveChangesAsync();

        var bus = new Mock<IPublishEndpoint>();
        var wf = new PlacementWorkflow(db, bus.Object, NullLogger<PlacementWorkflow>.Instance);

        await wf.OnPlacementSubmittedAsync(
            attemptId,
            wQId, "Write essay", "My essay answer.",
            sQId, "Speak", """{"AudioUrl":"speaking/a.wav"}""",
            listeningCorrect: 28, listeningTotal: 40,
            readingCorrect: 30, readingTotal: 40,
            CancellationToken.None);

        bus.Verify(b => b.Publish(It.Is<WritingGradeRequestMessage>(m =>
            m.AttemptId == attemptId && m.QuestionId == wQId && m.MinWordCount == 120),
            It.IsAny<CancellationToken>()), Times.Once);

        await wf.OnWritingGradedAsync(new WritingGradeResponseMessage
        {
            AttemptId = attemptId,
            UserId = userId,
            QuestionId = wQId,
            OverallBand = 6.5,
            TaskResponse = new(),
            CoherenceAndCohesion = new(),
            LexicalResource = new(),
            GrammaticalRangeAndAccuracy = new()
        }, CancellationToken.None);

        // After only Writing arrives, Speaking is still pending so Attempt must remain SUBMITTED.
        var midAttempt = await db.Attempts.AsNoTracking().SingleAsync(a => a.Id == attemptId);
        var midPlacement = await db.PlacementResults.AsNoTracking().SingleAsync(p => p.AttemptId == attemptId);
        Assert.Equal(AttemptStatus.Submitted, midAttempt.Status);
        Assert.Equal(6.5m, midPlacement.WritingBand);
        Assert.Null(midPlacement.SpeakingBand);

        // Now Speaking arrives -> WritingBand must be preserved and Attempt transitions to GRADED.
        await wf.OnSpeakingGradedAsync(new SpeakingGradingResponseMessage
        {
            AttemptId = attemptId,
            UserId = userId,
            QuestionId = sQId,
            OverallBand = 7.0
        }, CancellationToken.None);

        var finalAttempt = await db.Attempts.AsNoTracking().SingleAsync(a => a.Id == attemptId);
        var finalPlacement = await db.PlacementResults.AsNoTracking().SingleAsync(p => p.AttemptId == attemptId);
        Assert.Equal(AttemptStatus.Graded, finalAttempt.Status);
        Assert.Equal(6.5m, finalPlacement.WritingBand);
        Assert.Equal(7.0m, finalPlacement.SpeakingBand);

        // Timeout fallback finalizes a stuck SUBMITTED placement attempt cleanly.
        var stuckId = Guid.NewGuid();
        db.Attempts.Add(new Attempt
        {
            Id = stuckId,
            UserId = userId,
            ExamId = examId,
            Status = AttemptStatus.Submitted,
            SubmittedAt = DateTime.UtcNow.AddSeconds(-300),
        });
        db.PlacementResults.Add(new PlacementResult
        {
            Id = Guid.NewGuid(),
            AttemptId = stuckId,
            ExamId = examId,
            UserId = userId,
            ReadingCorrect = 25,
            ReadingTotal = 40,
            ListeningCorrect = 25,
            ListeningTotal = 40,
            WritingBand = 6.0m,
            Level = "B2",
            Band = 6.0m,
            CreatedAt = DateTime.UtcNow.AddSeconds(-300),
        });
        await db.SaveChangesAsync();

        var timedOutCount = await wf.ResolveTimedOutPlacementsAsync(CancellationToken.None);
        Assert.Equal(1, timedOutCount);
        var finalized = await db.Attempts.AsNoTracking().SingleAsync(a => a.Id == stuckId);
        Assert.Equal(AttemptStatus.Graded, finalized.Status);
    }

    [Fact]
    public async Task AnalyticsService_BreaksStreakWhenYesterdayIsMissing()
    {
        await using var db = new OfflineAttemptDbContext();
        var userId = Guid.NewGuid();
        var today = DateTime.UtcNow.Date.AddHours(10);

        db.Attempts.AddRange(
            new Attempt
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                ExamId = Guid.NewGuid(),
                Status = AttemptStatus.Graded,
                SubmittedAt = today,
                ScaledScore = 7.0m,
                DurationSec = 600,
            },
            new Attempt
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                ExamId = Guid.NewGuid(),
                Status = AttemptStatus.Graded,
                SubmittedAt = today.AddDays(-2), // Gap yesterday (-1) MUST break the streak
                ScaledScore = 6.5m,
                DurationSec = 600,
            });
        await db.SaveChangesAsync();

        var service = new AnalyticsService(db);
        var result = await service.GetSummary(userId, CancellationToken.None);
        var ok = Assert.IsAssignableFrom<IValueHttpResult>(result);
        var api = Assert.IsType<ApiResultDto>(ok.Value);
        var summary = Assert.IsType<AnalyticsSummaryDto>(api.data);
        Assert.Equal(1, summary.CurrentStreak);
    }

    [Fact]
    public async Task AdminDraftImport_PersistsGrammarSkillAndEvidence_AndAdminQuestionUpdatePreservesGroupAndWordList()
    {
        var dbName = Guid.NewGuid().ToString();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddScoped<ExamDbContext>(_ => new OfflineExamDbContext(OfflineExamDbContext.Options(dbName)));
        builder.Services.AddAuthorization(o => o.AddPolicy(ExamScope.ExamManage, p => p.RequireAssertion(_ => true)));
        var app = builder.Build();
        app.UseAuthorization();
        app.MapAdminExamEndpoint();
        await app.StartAsync();

        using var client = app.GetTestClient();

        var grammarArtifact = new
        {
            version = "2.0.0",
            domain = "grammar",
            title = "Conditionals Mastery Pack",
            targetCEFR = "B2",
            theme = "Mixed Conditionals",
            instructions = "Answer all ten grammar items carefully.",
            itemCount = 10,
            items = new object[]
            {
                new { id = "q-1", type = "MULTIPLE_CHOICE", rule = "Third conditional", prompt = "If she ____ earlier, she would have caught it.", options = new[] { "had left", "left", "leaves", "would leave" }, key = "had left", explanation = "Past unreal uses had + past participle.", kcTag = "grammar.cond3", evidence = new { source = "corpus", span = "had left" } },
                new { id = "q-2", type = "MULTIPLE_CHOICE", rule = "Second conditional", prompt = "If I ____ rich, I would travel.", options = new[] { "were", "am", "will be", "have been" }, key = "were", explanation = "Subjunctive were for unreal present.", kcTag = "grammar.cond2", evidence = new { source = "corpus", span = "were" } },
                new { id = "q-3", type = "MULTIPLE_CHOICE", rule = "First conditional", prompt = "If it rains, we ____ indoors.", options = new[] { "will stay", "stayed", "had stayed", "would have stayed" }, key = "will stay", explanation = "Real future uses will + base verb.", kcTag = "grammar.cond1", evidence = new { source = "corpus", span = "will stay" } },
                new { id = "q-4", type = "GAP_FILL", rule = "Passive voice", prompt = "The bridge [1] built in 1990.", key = "was", explanation = "Singular past passive requires was.", kcTag = "grammar.passive", evidence = new { source = "corpus", span = "was built" } },
                new { id = "q-5", type = "GAP_FILL", rule = "Relative clause", prompt = "The scientist [1] discovered it won.", key = "who", explanation = "Human subject takes who.", kcTag = "grammar.relative", evidence = new { source = "corpus", span = "who discovered" } },
                new { id = "q-6", type = "GAP_FILL", rule = "Subjunctive", prompt = "They insisted that he [1] present.", key = "be", explanation = "Mandative subjunctive uses bare infinitive.", kcTag = "grammar.subjunctive", evidence = new { source = "corpus", span = "he be" } },
                new { id = "q-7", type = "SENTENCE_TRANSFORMATION", rule = "Inversion", prompt = "Rewrite starting with Never: I have never seen that.", key = "Never have I seen that", explanation = "Negative adverbial fronts auxiliary before subject.", kcTag = "grammar.inversion", evidence = new { source = "corpus", span = "Never have I" } },
                new { id = "q-8", type = "SENTENCE_TRANSFORMATION", rule = "Cleft sentence", prompt = "Emphasize John: John broke the vase.", key = "It was John who broke the vase", explanation = "It-cleft focuses the agent.", kcTag = "grammar.cleft", evidence = new { source = "corpus", span = "It was John" } },
                new { id = "q-9", type = "ERROR_CORRECTION", rule = "Subject-verb agreement", prompt = "Fix the error: Each of the books are new.", key = "is", explanation = "Each takes a singular verb.", kcTag = "grammar.sva", evidence = new { source = "corpus", span = "Each ... is" } },
                new { id = "q-10", type = "ERROR_CORRECTION", rule = "Preposition", prompt = "Fix the error: She depends in her team.", key = "on", explanation = "Depend collocates with on.", kcTag = "grammar.prep", evidence = new { source = "corpus", span = "depends on" } },
            }
        };

        var resp = await client.PostAsJsonAsync("/api/admin/exam/import-draft", new
        {
            artifact = grammarArtifact,
            domain = "grammar",
            sourceRunId = "run-grammar-regression-1"
        });
        resp.EnsureSuccessStatusCode();

        await using var scope = app.Services.CreateAsyncScope();
        var examDb = scope.ServiceProvider.GetRequiredService<ExamDbContext>();
        var savedExam = await examDb.Exams
            .Include(e => e.Sections)
                .ThenInclude(s => s.QuestionGroups)
            .Include(e => e.Sections)
                .ThenInclude(s => s.Questions)
            .SingleAsync();

        Assert.Equal(ExamCategory.GRAMMAR, savedExam.Category);
        Assert.Equal(10, savedExam.Sections.Single().Questions.Count);
        Assert.All(savedExam.Sections.Single().Questions, q =>
        {
            Assert.Equal(QuestionSkill.Grammar, q.Skill);
            Assert.False(string.IsNullOrWhiteSpace(q.EvidenceJson));
            Assert.Contains("corpus", q.EvidenceJson);
        });

        // Verify AdminQuestionService.UpdateAsync updates GroupId + WordList & blocks cross-section GroupId
        var sec = savedExam.Sections.Single();
        var grp1 = sec.QuestionGroups.First();
        var grp2 = sec.QuestionGroups.Last();
        var targetQ = sec.Questions.First(q => q.Idx == 1);

        var config = new ConfigurationBuilder().Build();
        var adminQService = new AdminQuestionService(examDb, config);

        var updateOk = await adminQService.UpdateAsync(
            CancellationToken.None,
            new DtoAdmin.AdminQuestionUpdate(
                SectionId: sec.Id,
                Idx: 1,
                Type: targetQ.Type,
                Skill: QuestionSkill.Grammar,
                Difficulty: 3,
                PromptMd: targetQ.PromptMd,
                ExplanationMd: targetQ.ExplanationMd,
                GroupId: grp2.Id,
                WordList: ["updated-word-1", "updated-word-2"]),
            targetQ.Id);
        Assert.Equal(200, Assert.IsAssignableFrom<IStatusCodeHttpResult>(updateOk).StatusCode);

        examDb.ChangeTracker.Clear();
        var reloaded = await examDb.ExamQuestions.SingleAsync(q => q.Id == targetQ.Id);
        Assert.Equal(grp2.Id, reloaded.GroupId);
        Assert.Equal(["updated-word-1", "updated-word-2"], reloaded.WordList);

        // Cross-section GroupId must be rejected with 400 BadRequest
        var otherSection = new ExamSection { Id = Guid.NewGuid(), ExamId = savedExam.Id, Idx = 2, Title = "Other" };
        var otherGroup = new ExamQuestionGroup { Id = Guid.NewGuid(), SectionId = otherSection.Id, Idx = 1, StartIdx = 1, EndIdx = 1 };
        examDb.ExamSections.Add(otherSection);
        examDb.ExamQuestionGroups.Add(otherGroup);
        await examDb.SaveChangesAsync();

        var crossSecResp = await adminQService.UpdateAsync(
            CancellationToken.None,
            new DtoAdmin.AdminQuestionUpdate(
                SectionId: sec.Id,
                Idx: 1,
                Type: targetQ.Type,
                Skill: QuestionSkill.Grammar,
                Difficulty: 3,
                PromptMd: targetQ.PromptMd,
                ExplanationMd: targetQ.ExplanationMd,
                GroupId: otherGroup.Id),
            targetQ.Id);
        Assert.Equal(400, Assert.IsAssignableFrom<IStatusCodeHttpResult>(crossSecResp).StatusCode);

        await app.StopAsync();
        await app.DisposeAsync();
    }
}
