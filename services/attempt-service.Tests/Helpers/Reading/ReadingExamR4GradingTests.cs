using System.Net;
using System.Text.Json;
using attempt_service.Contracts.Attempt;
using attempt_service.Domain.Entities;
using attempt_service.Domain.Enums;
using attempt_service.Features.Helpers;
using exam_service.Application.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;
using Xunit;

namespace attempt_service.Tests.Helpers.Reading;

public class ReadingExamR4GradingTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Phase2_Backend_Identity_Mapping_Derives_From_Persisted_Entities()
    {
        await using var fixture = await ReadingExamR4Fixture.CreateAsync();
        var map = fixture.IdentityMap;

        // Verify section mapping
        Assert.NotEqual(Guid.Empty, map.SectionId);

        // Verify all 5 question groups mapped to valid non-empty GUIDs
        Assert.Equal(5, map.GroupIdMap.Count);
        Assert.True(map.GroupIdMap.ContainsKey("g-tfng"));
        Assert.True(map.GroupIdMap.ContainsKey("g-mc"));
        Assert.True(map.GroupIdMap.ContainsKey("g-sa"));
        Assert.True(map.GroupIdMap.ContainsKey("g-sum"));
        Assert.True(map.GroupIdMap.ContainsKey("g-note"));
        Assert.All(map.GroupIdMap.Values, gId => Assert.NotEqual(Guid.Empty, gId));

        // Verify all 13 questions mapped to valid non-empty GUIDs
        Assert.Equal(13, map.QuestionIdMap.Count);
        for (int i = 1; i <= 13; i++)
        {
            var localQId = $"q{i:D2}";
            Assert.True(map.QuestionIdMap.ContainsKey(localQId), $"Missing question mapping for {localQId}");
            Assert.NotEqual(Guid.Empty, map.QuestionIdMap[localQId]);
        }

        // Verify option mappings for TFNG (4 * 3 = 12 options) and MC (3 * 4 = 12 options) = 24 options
        Assert.Equal(24, map.OptionIdMap.Count);
        Assert.All(map.OptionIdMap.Values, oId => Assert.NotEqual(Guid.Empty, oId));

        // Verify bi-directional consistency
        Assert.Equal(13, map.PersistedToAuthoringQuestionMap.Count);
        Assert.Equal(24, map.PersistedToAuthoringOptionMap.Count);
        foreach (var (localQ, guid) in map.QuestionIdMap)
        {
            Assert.Equal(localQ, map.PersistedToAuthoringQuestionMap[guid]);
        }

        // Verify real database entities exist in the persisted exam store
        var persistedQuestions = await fixture.ExamDb.ExamQuestions
            .Where(q => q.SectionId == map.SectionId)
            .ToListAsync();
        Assert.Equal(13, persistedQuestions.Count);

        var persistedOptions = await fixture.ExamDb.ExamOptions
            .Where(o => map.QuestionIdMap.Values.Contains(o.QuestionId))
            .ToListAsync();
        Assert.Equal(24, persistedOptions.Count);
    }

    [Fact]
    public async Task Test01_All_13_Correct_Answers_Award_Exactly_13_Points()
    {
        await using var fixture = await ReadingExamR4Fixture.CreateAsync();
        var request = fixture.CreateAllCorrectSubmitRequest();

        var submitResult = await fixture.Service.Submit(fixture.AttemptId, request, default);
        var statusCode = Assert.IsAssignableFrom<IStatusCodeHttpResult>(submitResult).StatusCode;
        Assert.Equal(200, statusCode);

        var attempt = await fixture.AttemptDb.Attempts
            .Include(a => a.Answers)
            .SingleAsync(a => a.Id == fixture.AttemptId);

        Assert.Equal(AttemptStatus.Graded, attempt.Status);
        Assert.Equal(13m, attempt.RawScore);
        Assert.Equal(100m, attempt.ScaledScore);
        Assert.Equal(13, attempt.Answers.Count);
        Assert.All(attempt.Answers, ans =>
        {
            Assert.True(ans.IsCorrect, $"Question {ans.QuestionId} was expected to be correct");
            Assert.Equal(1m, ans.AwardedPoints);
        });

        // Verify GetResult HTTP endpoint agrees
        var getResultResult = await fixture.Service.GetResult(fixture.AttemptId, default);
        var getResultValue = Assert.IsAssignableFrom<IValueHttpResult>(getResultResult).Value;
        var apiResult = Assert.IsType<ApiResultDto>(getResultValue);
        Assert.True(apiResult.isSuccess);
        var response = Assert.IsType<AttemptResultResponse>(apiResult.data);
        Assert.Equal(13m, response.ScoreRaw);
        Assert.Equal(100m, response.ScorePct);
        Assert.Equal(13, response.Correct);
        Assert.Equal(13, response.Total);
    }

    [Fact]
    public async Task Test02_Incorrect_And_Partially_Correct_Responses_Award_Independent_Scores()
    {
        await using var fixture = await ReadingExamR4Fixture.CreateAsync();
        var allCorrect = fixture.CreateAllCorrectSubmitRequest().Answers!;

        // Intentionally corrupt 5 specific questions:
        // q01: select wrong option (q01:option:2 = False instead of True)
        // q03: select wrong option (q03:option:1 = True instead of False)
        // q05: select wrong option (q05:option:2 instead of option:1)
        // q09: wrong word ("binary" instead of "vivipary")
        // q12: wrong word ("sedimentation" instead of "squeeze")
        var answers = new List<AnswerItem>();
        foreach (var ans in allCorrect)
        {
            var localQId = fixture.IdentityMap.PersistedToAuthoringQuestionMap[ans.QuestionId];
            switch (localQId)
            {
                case "q01":
                    answers.Add(new(ans.QuestionId, ans.SectionId, [fixture.GetOptionGuid("q01:option:2")], null));
                    break;
                case "q03":
                    answers.Add(new(ans.QuestionId, ans.SectionId, [fixture.GetOptionGuid("q03:option:1")], null));
                    break;
                case "q05":
                    answers.Add(new(ans.QuestionId, ans.SectionId, [fixture.GetOptionGuid("q05:option:2")], null));
                    break;
                case "q09":
                    answers.Add(new(ans.QuestionId, ans.SectionId, [], "binary"));
                    break;
                case "q12":
                    answers.Add(new(ans.QuestionId, ans.SectionId, [], JsonSerializer.Serialize(new Dictionary<string, string> { ["1"] = "sedimentation" })));
                    break;
                default:
                    answers.Add(ans);
                    break;
            }
        }

        var result = await fixture.Service.Submit(fixture.AttemptId, new SubmitRequest(answers), default);
        Assert.Equal(200, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);

        var attempt = await fixture.AttemptDb.Attempts.Include(a => a.Answers).SingleAsync(a => a.Id == fixture.AttemptId);
        // 13 - 5 = 8 correct
        Assert.Equal(8m, attempt.RawScore);
        Assert.Equal(Math.Round(8m / 13m * 100m, 2), attempt.ScaledScore);

        var answerMap = attempt.Answers.ToDictionary(a => fixture.IdentityMap.PersistedToAuthoringQuestionMap[a.QuestionId]);
        Assert.False(answerMap["q01"].IsCorrect);
        Assert.Equal(0m, answerMap["q01"].AwardedPoints);

        Assert.True(answerMap["q02"].IsCorrect);
        Assert.Equal(1m, answerMap["q02"].AwardedPoints);

        Assert.False(answerMap["q03"].IsCorrect);
        Assert.Equal(0m, answerMap["q03"].AwardedPoints);

        Assert.True(answerMap["q04"].IsCorrect);
        Assert.Equal(1m, answerMap["q04"].AwardedPoints);

        Assert.False(answerMap["q05"].IsCorrect);
        Assert.Equal(0m, answerMap["q05"].AwardedPoints);

        Assert.True(answerMap["q06"].IsCorrect);
        Assert.Equal(1m, answerMap["q06"].AwardedPoints);

        Assert.True(answerMap["q07"].IsCorrect);
        Assert.Equal(1m, answerMap["q07"].AwardedPoints);

        Assert.True(answerMap["q08"].IsCorrect);
        Assert.Equal(1m, answerMap["q08"].AwardedPoints);

        Assert.False(answerMap["q09"].IsCorrect);
        Assert.Equal(0m, answerMap["q09"].AwardedPoints);

        Assert.True(answerMap["q10"].IsCorrect);
        Assert.Equal(1m, answerMap["q10"].AwardedPoints);

        Assert.True(answerMap["q11"].IsCorrect);
        Assert.Equal(1m, answerMap["q11"].AwardedPoints);

        Assert.False(answerMap["q12"].IsCorrect);
        Assert.Equal(0m, answerMap["q12"].AwardedPoints);

        Assert.True(answerMap["q13"].IsCorrect);
        Assert.Equal(1m, answerMap["q13"].AwardedPoints);
    }

    [Fact]
    public async Task Test03_Case_Variants_And_Accepted_Text_Normalization_Via_TextNorm()
    {
        await using var fixture = await ReadingExamR4Fixture.CreateAsync();

        // Direct TextNorm verification on key tokens
        Assert.Equal("2020", TextNorm.Normalize(" 2020 "));
        Assert.Equal("vivipary", TextNorm.Normalize("Vivipary"));
        Assert.Equal("vivipary", TextNorm.Normalize("VIVIPARY"));
        Assert.Equal("miocene", TextNorm.Normalize("Miocene"));
        Assert.Equal("miocene", TextNorm.Normalize("MIOCENE"));
        Assert.Equal("leaves", TextNorm.Normalize("Leaves"));
        Assert.Equal("leaves", TextNorm.Normalize("LEAVES"));
        Assert.Equal("squeeze", TextNorm.Normalize("Squeeze"));
        Assert.Equal("squeeze", TextNorm.Normalize("SQUEEZE"));
        Assert.Equal("blue carbon", TextNorm.Normalize("Blue Carbon"));
        Assert.Equal("blue carbon", TextNorm.Normalize("  blue   CARBON  "));

        // Build submission with uppercase and mixed-case answers
        var answers = new List<AnswerItem>
        {
            new(fixture.GetQuestionGuid("q01"), fixture.IdentityMap.SectionId, [fixture.GetOptionGuid("q01:option:1")], null),
            new(fixture.GetQuestionGuid("q02"), fixture.IdentityMap.SectionId, [fixture.GetOptionGuid("q02:option:1")], null),
            new(fixture.GetQuestionGuid("q03"), fixture.IdentityMap.SectionId, [fixture.GetOptionGuid("q03:option:2")], null),
            new(fixture.GetQuestionGuid("q04"), fixture.IdentityMap.SectionId, [fixture.GetOptionGuid("q04:option:3")], null),
            new(fixture.GetQuestionGuid("q05"), fixture.IdentityMap.SectionId, [fixture.GetOptionGuid("q05:option:1")], null),
            new(fixture.GetQuestionGuid("q06"), fixture.IdentityMap.SectionId, [fixture.GetOptionGuid("q06:option:1")], null),
            new(fixture.GetQuestionGuid("q07"), fixture.IdentityMap.SectionId, [fixture.GetOptionGuid("q07:option:1")], null),

            // Short answer case variants
            new(fixture.GetQuestionGuid("q08"), fixture.IdentityMap.SectionId, [], " 2020 "),
            new(fixture.GetQuestionGuid("q09"), fixture.IdentityMap.SectionId, [], "VIVIPARY"),
            new(fixture.GetQuestionGuid("q10"), fixture.IdentityMap.SectionId, [], "miocene"),

            // Completion case variants (plain text fallback supported for single-blank items)
            new(fixture.GetQuestionGuid("q11"), fixture.IdentityMap.SectionId, [], "Leaves"),
            new(fixture.GetQuestionGuid("q12"), fixture.IdentityMap.SectionId, [], "SQUEEZE"),
            new(fixture.GetQuestionGuid("q13"), fixture.IdentityMap.SectionId, [], "Blue Carbon")
        };

        var submitResult = await fixture.Service.Submit(fixture.AttemptId, new SubmitRequest(answers), default);
        Assert.Equal(200, Assert.IsAssignableFrom<IStatusCodeHttpResult>(submitResult).StatusCode);

        var attempt = await fixture.AttemptDb.Attempts.Include(a => a.Answers).SingleAsync(a => a.Id == fixture.AttemptId);
        Assert.Equal(13m, attempt.RawScore);
        Assert.All(attempt.Answers, a => Assert.True(a.IsCorrect));
    }

    [Fact]
    public async Task Test04_Multiple_Choice_Answers_Grade_Correctly_With_Persisted_Option_UUIDs()
    {
        await using var fixture = await ReadingExamR4Fixture.CreateAsync();

        // Direct test of SingleChoiceGrader for q05, q06, q07
        var grader = new SingleChoiceGrader();
        var q05Key = new QuestionKey(
            fixture.GetQuestionGuid("q05"),
            "MULTIPLE_CHOICE_SINGLE",
            1m,
            CorrectOptionIds: new HashSet<(Guid id, string content)>
            {
                (fixture.GetOptionGuid("q05:option:1"), "Conversion to shrimp and prawn ponds")
            }
        );

        // Correct option UUID selected
        var correctAns = new AttemptAnswer
        {
            QuestionId = fixture.GetQuestionGuid("q05"),
            SelectedOptionIds = [fixture.GetOptionGuid("q05:option:1")]
        };
        var r1 = grader.Grade(correctAns, q05Key);
        Assert.True(r1.IsCorrect);
        Assert.Equal(1m, r1.AwardedPoints);

        // Distractor option UUID selected
        var wrongAns = new AttemptAnswer
        {
            QuestionId = fixture.GetQuestionGuid("q05"),
            SelectedOptionIds = [fixture.GetOptionGuid("q05:option:2")]
        };
        var r2 = grader.Grade(wrongAns, q05Key);
        Assert.False(r2.IsCorrect);
        Assert.Equal(0m, r2.AwardedPoints);

        // Foreign UUID selected
        var foreignAns = new AttemptAnswer
        {
            QuestionId = fixture.GetQuestionGuid("q05"),
            SelectedOptionIds = [Guid.NewGuid()]
        };
        var r3 = grader.Grade(foreignAns, q05Key);
        Assert.False(r3.IsCorrect);
        Assert.Equal(0m, r3.AwardedPoints);
    }

    [Fact]
    public async Task Test05_True_False_Not_Given_Handling_Grades_All_Three_States()
    {
        await using var fixture = await ReadingExamR4Fixture.CreateAsync();
        var grader = new SingleChoiceGrader();

        // q01 key = True (option 1)
        var q01Key = new QuestionKey(
            fixture.GetQuestionGuid("q01"), "TRUE_FALSE_NOT_GIVEN", 1m,
            CorrectOptionIds: [(fixture.GetOptionGuid("q01:option:1"), "True")]);

        // q03 key = False (option 2)
        var q03Key = new QuestionKey(
            fixture.GetQuestionGuid("q03"), "TRUE_FALSE_NOT_GIVEN", 1m,
            CorrectOptionIds: [(fixture.GetOptionGuid("q03:option:2"), "False")]);

        // q04 key = Not Given (option 3)
        var q04Key = new QuestionKey(
            fixture.GetQuestionGuid("q04"), "TRUE_FALSE_NOT_GIVEN", 1m,
            CorrectOptionIds: [(fixture.GetOptionGuid("q04:option:3"), "Not Given")]);

        // Test True item
        Assert.True(grader.Grade(new() { SelectedOptionIds = [fixture.GetOptionGuid("q01:option:1")] }, q01Key).IsCorrect);
        Assert.False(grader.Grade(new() { SelectedOptionIds = [fixture.GetOptionGuid("q01:option:2")] }, q01Key).IsCorrect);
        Assert.False(grader.Grade(new() { SelectedOptionIds = [fixture.GetOptionGuid("q01:option:3")] }, q01Key).IsCorrect);

        // Test False item
        Assert.False(grader.Grade(new() { SelectedOptionIds = [fixture.GetOptionGuid("q03:option:1")] }, q03Key).IsCorrect);
        Assert.True(grader.Grade(new() { SelectedOptionIds = [fixture.GetOptionGuid("q03:option:2")] }, q03Key).IsCorrect);
        Assert.False(grader.Grade(new() { SelectedOptionIds = [fixture.GetOptionGuid("q03:option:3")] }, q03Key).IsCorrect);

        // Test Not Given item
        Assert.False(grader.Grade(new() { SelectedOptionIds = [fixture.GetOptionGuid("q04:option:1")] }, q04Key).IsCorrect);
        Assert.False(grader.Grade(new() { SelectedOptionIds = [fixture.GetOptionGuid("q04:option:2")] }, q04Key).IsCorrect);
        Assert.True(grader.Grade(new() { SelectedOptionIds = [fixture.GetOptionGuid("q04:option:3")] }, q04Key).IsCorrect);

        // Test defensive text fallback: "Not Given" text also accepted
        Assert.True(grader.Grade(new() { TextAnswer = "Not Given" }, q04Key).IsCorrect);
        Assert.True(grader.Grade(new() { TextAnswer = "not given" }, q04Key).IsCorrect);
    }

    [Fact]
    public async Task Test06_Missing_Cleared_And_Invalid_Answers_Score_Zero()
    {
        await using var fixture = await ReadingExamR4Fixture.CreateAsync();

        // Submit empty answer list (all 13 questions missing)
        var result = await fixture.Service.Submit(fixture.AttemptId, new SubmitRequest([]), default);
        Assert.Equal(200, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);

        var attempt = await fixture.AttemptDb.Attempts.Include(a => a.Answers).SingleAsync(a => a.Id == fixture.AttemptId);
        Assert.Equal(AttemptStatus.Graded, attempt.Status);
        Assert.Equal(0m, attempt.RawScore);
        Assert.Equal(0m, attempt.ScaledScore);
        Assert.Equal(13, attempt.Answers.Count);
        Assert.All(attempt.Answers, a =>
        {
            Assert.False(a.IsCorrect);
            Assert.Equal(0m, a.AwardedPoints);
        });

        // Test cleared and invalid answers directly on completion and short answer graders
        var compGrader = new CompletionGrader();
        var key = new QuestionKey(
            fixture.GetQuestionGuid("q11"),
            "SENTENCE_COMPLETION",
            1m,
            BlankAcceptTexts: new Dictionary<string, string[]?> { ["1"] = ["leaves", "Leaves"] }
        );

        // Cleared / empty text
        Assert.False(compGrader.Grade(new AttemptAnswer { TextAnswer = "" }, key).IsCorrect);
        Assert.False(compGrader.Grade(new AttemptAnswer { TextAnswer = "   " }, key).IsCorrect);
        Assert.False(compGrader.Grade(new AttemptAnswer { TextAnswer = null }, key).IsCorrect);

        // Invalid JSON
        Assert.False(compGrader.Grade(new AttemptAnswer { TextAnswer = "{malformed" }, key).IsCorrect);

        // Wrong value
        Assert.False(compGrader.Grade(new AttemptAnswer { TextAnswer = "roots" }, key).IsCorrect);
        Assert.False(compGrader.Grade(new AttemptAnswer { TextAnswer = "{\"1\": \"roots\"}" }, key).IsCorrect);
    }

    [Fact]
    public async Task Test07_Unknown_Question_And_Foreign_Option_Are_Rejected_With_422()
    {
        await using var fixture = await ReadingExamR4Fixture.CreateAsync();

        // Unknown Question ID
        var unknownQId = Guid.NewGuid();
        var req1 = new SubmitRequest([
            new(unknownQId, fixture.IdentityMap.SectionId, [fixture.GetOptionGuid("q01:option:1")], null)
        ]);
        var res1 = await fixture.Service.Submit(fixture.AttemptId, req1, default);
        Assert.Equal(422, Assert.IsAssignableFrom<IStatusCodeHttpResult>(res1).StatusCode);

        // Foreign Option ID not belonging to q01
        var foreignOptId = Guid.NewGuid();
        var req2 = new SubmitRequest([
            new(fixture.GetQuestionGuid("q01"), fixture.IdentityMap.SectionId, [foreignOptId], null)
        ]);
        var res2 = await fixture.Service.Submit(fixture.AttemptId, req2, default);
        Assert.Equal(422, Assert.IsAssignableFrom<IStatusCodeHttpResult>(res2).StatusCode);

        // Cross-question Option ID (using q05 option on q01)
        var crossOptId = fixture.GetOptionGuid("q05:option:1");
        var req3 = new SubmitRequest([
            new(fixture.GetQuestionGuid("q01"), fixture.IdentityMap.SectionId, [crossOptId], null)
        ]);
        var res3 = await fixture.Service.Submit(fixture.AttemptId, req3, default);
        Assert.Equal(422, Assert.IsAssignableFrom<IStatusCodeHttpResult>(res3).StatusCode);

        // Single choice question with multiple options selected
        var req4 = new SubmitRequest([
            new(fixture.GetQuestionGuid("q01"), fixture.IdentityMap.SectionId,
                [fixture.GetOptionGuid("q01:option:1"), fixture.GetOptionGuid("q01:option:2")], null)
        ]);
        var res4 = await fixture.Service.Submit(fixture.AttemptId, req4, default);
        Assert.Equal(422, Assert.IsAssignableFrom<IStatusCodeHttpResult>(res4).StatusCode);

        // Ensure zero answers persisted after rejections
        Assert.Empty(await fixture.AttemptDb.AttemptAnswers.ToListAsync());
    }

    [Fact]
    public async Task Test08_Submission_Shape_And_Duplicate_Rejection_Are_Enforced()
    {
        await using var fixture = await ReadingExamR4Fixture.CreateAsync();

        // Duplicate question in batch
        var dupQ = new AnswerItem(fixture.GetQuestionGuid("q01"), fixture.IdentityMap.SectionId, [fixture.GetOptionGuid("q01:option:1")], null);
        var reqDup = new SubmitRequest([dupQ, dupQ]);
        var resDup = await fixture.Service.Submit(fixture.AttemptId, reqDup, default);
        Assert.Equal(422, Assert.IsAssignableFrom<IStatusCodeHttpResult>(resDup).StatusCode);

        // Null answer item in batch
        var jsonNull = "{\"answers\":[null]}";
        var reqNull = JsonSerializer.Deserialize<SubmitRequest>(jsonNull, JsonOptions)!;
        var resNull = await fixture.Service.Submit(fixture.AttemptId, reqNull, default);
        Assert.Equal(422, Assert.IsAssignableFrom<IStatusCodeHttpResult>(resNull).StatusCode);

        // Ensure status remains STARTED and no rows were written
        var attempt = await fixture.AttemptDb.Attempts.SingleAsync(a => a.Id == fixture.AttemptId);
        Assert.Equal(AttemptStatus.Started, attempt.Status);
        Assert.Empty(await fixture.AttemptDb.AttemptAnswers.ToListAsync());
    }

    [Fact]
    public async Task Test09_Student_Facing_Delivery_Has_Zero_Answer_Key_Or_Explanation_Leakage()
    {
        await using var fixture = await ReadingExamR4Fixture.CreateAsync();

        // 1. Inspect StudentProtoSnapshot generated with showAnswers = false
        var studentProto = fixture.StudentProtoSnapshot;
        Assert.Single(studentProto.Sections);
        var section = studentProto.Sections[0];
        Assert.NotEmpty(section.PassageMd); // Passage is delivered

        var allQuestions = section.QuestionGroups.SelectMany(g => g.Questions).ToList();
        Assert.Equal(13, allQuestions.Count);

        foreach (var q in allQuestions)
        {
            Assert.Empty(q.ExplanationMd);
            Assert.Empty(q.ShortAnswerAcceptTexts);
            Assert.Empty(q.ShortAnswerAcceptRegex);
            Assert.Empty(q.CompletionAccepts);
            Assert.Empty(q.MatchPairs);
            Assert.Empty(q.OrderCorrects);

            foreach (var opt in q.Options)
            {
                Assert.False(opt.HasIsCorrect, $"Question {q.Id} option {opt.Id} must not have HasIsCorrect set");
            }
        }

        // 2. Inspect GrpcSnapshotSanitizer output when sanitizing the private snapshot
        var sanitized = GrpcSnapshotSanitizer.Sanitize(fixture.PrivateProtoSnapshot);
        var sanitizedQuestions = sanitized.Sections[0].QuestionGroups.SelectMany(g => g.Questions).ToList();
        Assert.Equal(13, sanitizedQuestions.Count);
        foreach (var q in sanitizedQuestions)
        {
            Assert.Empty(q.ExplanationMd);
            Assert.Empty(q.ShortAnswerAcceptTexts);
            Assert.Empty(q.ShortAnswerAcceptRegex);
            Assert.Empty(q.MatchPairs);
            Assert.Empty(q.OrderCorrects);
            foreach (var opt in q.Options)
            {
                Assert.False(opt.HasIsCorrect);
            }
            // Blank completion slot IDs are preserved for input rendering, but accepted texts/regex are stripped
            foreach (var blank in q.CompletionAccepts)
            {
                Assert.NotEmpty(blank.BlankId);
                Assert.Empty(blank.AcceptedTexts);
                Assert.Empty(blank.AcceptedRegex);
            }
        }
    }

    [Fact]
    public async Task Test10_ShowAnswers_Semantics_In_Code_Show_Answers_When_True_And_Hide_When_False()
    {
        await using var fixture = await ReadingExamR4Fixture.CreateAsync();
        var exam = fixture.PersistedExam;

        // When showAnswers = true: answers and explanations ARE POPULATED
        var withAnswers = ProtoHelper.MapToProto(exam, showAnswers: true);
        var qWithAnswers = withAnswers.Sections[0].QuestionGroups.SelectMany(g => g.Questions).ToList();
        Assert.Equal(13, qWithAnswers.Count);

        // Explanations present
        Assert.All(qWithAnswers, q => Assert.NotEmpty(q.ExplanationMd));

        // Options have HasIsCorrect = true, and correct options have IsCorrect = true
        var choiceQuestions = qWithAnswers.Where(q => q.Options.Count > 0).ToList();
        Assert.Equal(7, choiceQuestions.Count); // 4 TFNG + 3 MC
        foreach (var q in choiceQuestions)
        {
            Assert.All(q.Options, opt => Assert.True(opt.HasIsCorrect));
            Assert.Single(q.Options, opt => opt.IsCorrect);
        }

        // ShortAnswer items have ShortAnswerAcceptTexts populated
        var saQuestions = qWithAnswers.Where(q => q.Type == "SHORT_ANSWER").ToList();
        Assert.Equal(3, saQuestions.Count);
        Assert.All(saQuestions, q => Assert.NotEmpty(q.ShortAnswerAcceptTexts));

        // Completion items have CompletionAccepts with AcceptedTexts populated
        var compQuestions = qWithAnswers.Where(q => q.Type is "SENTENCE_COMPLETION" or "NOTE_COMPLETION").ToList();
        Assert.Equal(3, compQuestions.Count);
        Assert.All(compQuestions, q =>
        {
            var blank = Assert.Single(q.CompletionAccepts);
            Assert.NotEmpty(blank.AcceptedTexts);
        });

        // When showAnswers = false: answers and explanations ARE REDACTED / STRIPPED
        var withoutAnswers = ProtoHelper.MapToProto(exam, showAnswers: false);
        var qWithoutAnswers = withoutAnswers.Sections[0].QuestionGroups.SelectMany(g => g.Questions).ToList();
        Assert.Equal(13, qWithoutAnswers.Count);

        Assert.All(qWithoutAnswers, q =>
        {
            Assert.Empty(q.ExplanationMd);
            Assert.Empty(q.ShortAnswerAcceptTexts);
            Assert.Empty(q.ShortAnswerAcceptRegex);
            Assert.Empty(q.CompletionAccepts);
            Assert.Empty(q.MatchPairs);
            Assert.Empty(q.OrderCorrects);
            Assert.All(q.Options, opt => Assert.False(opt.HasIsCorrect));
        });

        // Note on the comment in exam_internal.proto:
        // The proto file contains: "bool showAnswers = 2; // true = ẩn đáp án (unset is_correct)"
        // This test proves that the proto comment is backwards.
        // In the actual C# code (ProtoHelper.MapToProto), showAnswers=true INCLUDES answers,
        // and showAnswers=false HIDES/REDACTS answers.
    }
}
