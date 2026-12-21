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

public class ReadingExam40QGradingTests
{
    [Fact]
    public async Task Phase1_StudentDeliveryProjection_ContainsNoKeysOrExplanations()
    {
        await using var fixture = await ReadingExam40QFixture.CreateAsync();
        var studentProto = fixture.StudentProtoSnapshot;

        // Verify sections
        Assert.Equal(3, studentProto.Sections.Count);

        var totalQuestions = 0;
        foreach (var sec in studentProto.Sections)
        {
            Assert.False(string.IsNullOrWhiteSpace(sec.Title));
            Assert.False(string.IsNullOrWhiteSpace(sec.PassageMd));

            foreach (var grp in sec.QuestionGroups)
            {
                Assert.False(string.IsNullOrWhiteSpace(grp.InstructionMd));

                foreach (var q in grp.Questions)
                {
                    totalQuestions++;

                    // No answer keys or explanations leaked to candidate
                    Assert.True(string.IsNullOrEmpty(q.ExplanationMd),
                        $"Question {q.Idx} leaked ExplanationMd in student delivery view");
                    Assert.Empty(q.CompletionAccepts);
                    Assert.Empty(q.ShortAnswerAcceptTexts);
                    Assert.Empty(q.ShortAnswerAcceptRegex);
                    Assert.Empty(q.MatchPairs);

                    // No option should be flagged as correct in student projection
                    foreach (var opt in q.Options)
                    {
                        Assert.False(opt.IsCorrect,
                            $"Question {q.Idx} leaked IsCorrect flag on option {opt.Id}");
                    }
                }
            }
        }

        Assert.Equal(40, totalQuestions);
    }

    [Fact]
    public async Task Phase2_EntityMapping_All40Questions_Persisted_Without_Conflict()
    {
        await using var fixture = await ReadingExam40QFixture.CreateAsync();

        // Verify database persistence
        var sections = await fixture.ExamDb.ExamSections
            .Where(s => s.ExamId == fixture.PersistedExam.Id)
            .OrderBy(s => s.Idx)
            .ToListAsync();
        Assert.Equal(3, sections.Count);

        var groups = await fixture.ExamDb.ExamQuestionGroups
            .Where(g => sections.Select(s => s.Id).Contains(g.SectionId))
            .OrderBy(g => g.Idx)
            .ToListAsync();
        Assert.Equal(9, groups.Count);

        var questions = await fixture.ExamDb.ExamQuestions
            .Where(q => sections.Select(s => s.Id).Contains(q.SectionId))
            .OrderBy(q => q.Idx)
            .ToListAsync();
        Assert.Equal(40, questions.Count);

        // Verify contiguous indices 1..40
        for (int i = 0; i < 40; i++)
        {
            Assert.Equal(i + 1, questions[i].Idx);
        }

        var options = await fixture.ExamDb.ExamOptions
            .Where(o => questions.Select(q => q.Id).Contains(o.QuestionId))
            .ToListAsync();
        Assert.Equal(99, options.Count);

        // Verify cross-entity ID reuse does not cause lookup collisions
        Assert.Equal(40, fixture.QuestionIndexToGuidMap.Count);
        for (int i = 1; i <= 40; i++)
        {
            var qId = fixture.GetQuestionGuid(i);
            Assert.NotEqual(Guid.Empty, qId);
            var secId = fixture.GetSectionGuidForQuestion(qId);
            Assert.NotEqual(Guid.Empty, secId);
        }
    }

    [Fact]
    public async Task Phase3_FullExamGrading_All40Correct_AwardsExactly40Points()
    {
        await using var fixture = await ReadingExam40QFixture.CreateAsync();
        var submitRequest = fixture.CreateAllCorrectSubmitRequest();

        Assert.Equal(40, submitRequest.Answers.Count);

        // Submit complete examination
        var submitResult = await fixture.Service.Submit(fixture.AttemptId, submitRequest, default);
        var statusCode = Assert.IsAssignableFrom<IStatusCodeHttpResult>(submitResult).StatusCode;
        Assert.Equal(200, statusCode);

        // Verify graded attempt in database
        var attempt = await fixture.AttemptDb.Attempts
            .Include(a => a.Answers)
            .SingleAsync(a => a.Id == fixture.AttemptId);

        Assert.Equal(AttemptStatus.Graded, attempt.Status);
        Assert.Equal(40m, attempt.RawScore);
        Assert.Equal(100m, attempt.ScaledScore);
        Assert.Equal(40, attempt.Answers.Count);

        // Every question must receive exactly 1.0 point
        foreach (var answer in attempt.Answers)
        {
            Assert.True(answer.IsCorrect, $"Question {answer.QuestionId} was expected to be correct");
            Assert.Equal(1m, answer.AwardedPoints);
        }

        // Verify GetResult HTTP endpoint agrees
        var getResultResult = await fixture.Service.GetResult(fixture.AttemptId, default);
        var getResultValue = Assert.IsAssignableFrom<IValueHttpResult>(getResultResult).Value;
        var apiResult = Assert.IsType<ApiResultDto>(getResultValue);
        Assert.True(apiResult.isSuccess);

        var response = Assert.IsType<AttemptResultResponse>(apiResult.data);
        Assert.Equal(40m, response.ScoreRaw);
        Assert.Equal(100m, response.ScorePct);
        Assert.Equal(40, response.Total);
        Assert.Equal(40, response.Correct);
    }

    [Fact]
    public async Task Phase4_QuestionFamilies_DetailedGradingVerification()
    {
        await using var fixture = await ReadingExam40QFixture.CreateAsync();
        var scGrader = new SingleChoiceGrader();
        var saGrader = new ShortAnswerGrader();
        var compGrader = new CompletionGrader();

        // 1. TRUE_FALSE_NOT_GIVEN: Q1 (True)
        var q1Key = new QuestionKey(
            fixture.GetQuestionGuid(1),
            "TRUE_FALSE_NOT_GIVEN",
            1m,
            CorrectOptionIds: [(Guid.Parse("01928000-0000-7000-8000-000000000001"), "True")]
        );
        var q1Correct = new AttemptAnswer { QuestionId = fixture.GetQuestionGuid(1), SelectedOptionIds = [Guid.Parse("01928000-0000-7000-8000-000000000001")] };
        var q1Wrong = new AttemptAnswer { QuestionId = fixture.GetQuestionGuid(1), SelectedOptionIds = [Guid.Parse("01928000-0000-7000-8000-000000000002")] };
        Assert.True(scGrader.Grade(q1Correct, q1Key).IsCorrect);
        Assert.False(scGrader.Grade(q1Wrong, q1Key).IsCorrect);

        // 2. TABLE_COMPLETION: Q7 (barrier)
        var q7Key = new QuestionKey(
            fixture.GetQuestionGuid(7),
            "TABLE_COMPLETION",
            1m,
            BlankAcceptTexts: new Dictionary<string, string[]?> { ["1"] = ["barrier"] }
        );
        var q7Correct = new AttemptAnswer { QuestionId = fixture.GetQuestionGuid(7), TextAnswer = "{\"1\":\"barrier\"}" };
        var q7Wrong = new AttemptAnswer { QuestionId = fixture.GetQuestionGuid(7), TextAnswer = "{\"1\":\"wall\"}" };
        Assert.True(compGrader.Grade(q7Correct, q7Key).IsCorrect);
        Assert.False(compGrader.Grade(q7Wrong, q7Key).IsCorrect);

        // 3. SHORT_ANSWER: Q11 (faludeh), Q13 (refrigeration units)
        var q11Key = new QuestionKey(
            fixture.GetQuestionGuid(11),
            "SHORT_ANSWER",
            1m,
            ShortAnswerAcceptTexts: ["faludeh"]
        );
        var q11Correct = new AttemptAnswer { QuestionId = fixture.GetQuestionGuid(11), TextAnswer = "  FALUDEH  " };
        var q11Wrong = new AttemptAnswer { QuestionId = fixture.GetQuestionGuid(11), TextAnswer = "ice cream" };
        Assert.True(saGrader.Grade(q11Correct, q11Key).IsCorrect);
        Assert.False(saGrader.Grade(q11Wrong, q11Key).IsCorrect);

        // 4. MULTIPLE_CHOICE_SINGLE (Matching Info projection): Q14 (E)
        var q14Key = new QuestionKey(
            fixture.GetQuestionGuid(14),
            "MULTIPLE_CHOICE_SINGLE",
            1m,
            CorrectOptionIds: [(Guid.Parse("01928000-0000-7000-8000-000000000023"), "E. Paragraph E")]
        );
        var q14Correct = new AttemptAnswer { QuestionId = fixture.GetQuestionGuid(14), SelectedOptionIds = [Guid.Parse("01928000-0000-7000-8000-000000000023")] };
        Assert.True(scGrader.Grade(q14Correct, q14Key).IsCorrect);

        // 5. SENTENCE_COMPLETION: Q20 (baleen)
        var q20Key = new QuestionKey(
            fixture.GetQuestionGuid(20),
            "SENTENCE_COMPLETION",
            1m,
            BlankAcceptTexts: new Dictionary<string, string[]?> { ["1"] = ["baleen"] }
        );
        var q20Correct = new AttemptAnswer { QuestionId = fixture.GetQuestionGuid(20), TextAnswer = "{\"1\":\"Baleen\"}" };
        Assert.True(compGrader.Grade(q20Correct, q20Key).IsCorrect);

        // 6. SUMMARY_COMPLETION: Q23 (ascent)
        var q23Key = new QuestionKey(
            fixture.GetQuestionGuid(23),
            "SUMMARY_COMPLETION",
            1m,
            BlankAcceptTexts: new Dictionary<string, string[]?> { ["1"] = ["ascent"] }
        );
        var q23Correct = new AttemptAnswer { QuestionId = fixture.GetQuestionGuid(23), TextAnswer = "{\"1\":\"ascent\"}" };
        Assert.True(compGrader.Grade(q23Correct, q23Key).IsCorrect);

        // 7. MULTIPLE_CHOICE_SINGLE: Q27 (B)
        var q27Key = new QuestionKey(
            fixture.GetQuestionGuid(27),
            "MULTIPLE_CHOICE_SINGLE",
            1m,
            CorrectOptionIds: [(Guid.Parse("01928000-0000-7000-8000-000000000050"), "B. improves general executive function by exercising inhibitory control.")]
        );
        var q27Correct = new AttemptAnswer { QuestionId = fixture.GetQuestionGuid(27), SelectedOptionIds = [Guid.Parse("01928000-0000-7000-8000-000000000050")] };
        Assert.True(scGrader.Grade(q27Correct, q27Key).IsCorrect);

        // 8. YES_NO_NOT_GIVEN: Q32 (No), Q33 (Not Given), Q34 (Yes)
        var q32Key = new QuestionKey(
            fixture.GetQuestionGuid(32),
            "YES_NO_NOT_GIVEN",
            1m,
            CorrectOptionIds: [(Guid.Parse("01928000-0000-7000-8000-000000000070"), "No")]
        );
        var q32Correct = new AttemptAnswer { QuestionId = fixture.GetQuestionGuid(32), SelectedOptionIds = [Guid.Parse("01928000-0000-7000-8000-000000000070")] };
        Assert.True(scGrader.Grade(q32Correct, q32Key).IsCorrect);

        // 9. MULTIPLE_CHOICE_SINGLE (Matching Features projection): Q37 (C)
        var q37Key = new QuestionKey(
            fixture.GetQuestionGuid(37),
            "MULTIPLE_CHOICE_SINGLE",
            1m,
            CorrectOptionIds: [(Guid.Parse("01928000-0000-7000-8000-000000000086"), "C. Angela de Bruin")]
        );
        var q37Correct = new AttemptAnswer { QuestionId = fixture.GetQuestionGuid(37), SelectedOptionIds = [Guid.Parse("01928000-0000-7000-8000-000000000086")] };
        Assert.True(scGrader.Grade(q37Correct, q37Key).IsCorrect);
    }

    [Fact]
    public async Task Phase5_EmptyAndWrongSubmissions_ZeroPoints()
    {
        await using var fixture = await ReadingExam40QFixture.CreateAsync();

        // Submit 40 empty/incorrect answers
        var answers = new List<AnswerItem>();
        for (int i = 1; i <= 40; i++)
        {
            var qId = fixture.GetQuestionGuid(i);
            var secId = fixture.GetSectionGuidForQuestion(qId);
            answers.Add(new AnswerItem(qId, secId, [], ""));
        }

        var submitResult = await fixture.Service.Submit(fixture.AttemptId, new SubmitRequest(answers), default);
        Assert.Equal(200, Assert.IsAssignableFrom<IStatusCodeHttpResult>(submitResult).StatusCode);

        var attempt = await fixture.AttemptDb.Attempts
            .Include(a => a.Answers)
            .SingleAsync(a => a.Id == fixture.AttemptId);

        Assert.Equal(AttemptStatus.Graded, attempt.Status);
        Assert.Equal(0m, attempt.RawScore);
        Assert.Equal(0m, attempt.ScaledScore);
        Assert.Equal(40, attempt.Answers.Count);
        Assert.All(attempt.Answers, a =>
        {
            Assert.False(a.IsCorrect);
            Assert.Equal(0m, a.AwardedPoints);
        });
    }
}
