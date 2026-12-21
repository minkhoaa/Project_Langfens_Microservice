using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using attempt_service.Features.Helpers;
using attempt_service.Features.Helpers.Listening;
using attempt_service.Features.Helpers.RagExplainer;
using attempt_service.Features.Helpers.Reading;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace attempt_service.Tests.Helpers.RagExplainer;

public class SkillRagExplainerTests
{
    private static QMeta MakeMeta(string type, params (Guid id, string content)[] opts) =>
        new(Guid.NewGuid(), type, opts.ToHashSet());

    private static QuestionKey MakeKey(params (Guid id, string content)[] correct) =>
        new(Guid.NewGuid(), "MCQ_SINGLE", 1m, correct.ToHashSet());

    private static (string responseJson, MockHandler handler) BuildHandler(string domain)
    {
        var json = $$"""
        {
          "item_id": "test",
          "domain": "{{domain}}",
          "overall_band": 6.5,
          "criteria": [{"name":"comprehension","band":6.5,"comment":"x","evidence_ids":[]}],
          "evidence": [],
          "suggestions": [{"text":"tip","target":"comprehension"}]
        }
        """;
        return (json, new MockHandler(json));
    }

    [Fact]
    public async Task Reading_skill_calls_reading_endpoint_and_returns_envelope()
    {
        var (json, handler) = BuildHandler("reading");
        var http = new HttpClient(handler) { BaseAddress = new System.Uri("http://ai/") };
        var explainer = new SkillRagExplainer(
            new ReadingExplainerClient(http, NullLogger<ReadingExplainerClient>.Instance),
            new ListeningExplainerClient(http, NullLogger<ListeningExplainerClient>.Instance),
            NullLogger<SkillRagExplainer>.Instance);

        var meta = MakeMeta("MCQ_SINGLE",
            (Guid.NewGuid(), "A) 7am"),
            (Guid.NewGuid(), "B) 9am"));
        var key = MakeKey((meta.OptionIds.First().id, "B) 9am"));

        var env = await explainer.ExplainAsync(
            skill: "READING",
            sectionId: Guid.NewGuid(),
            questionId: Guid.NewGuid(),
            questionType: "MCQ_SINGLE",
            passageOrTranscript: "The library opens at nine.",
            options: meta.OptionIds.Select(x => x.content).ToList(),
            userAnswerText: "A) 7am",
            correctAnswerText: "B) 9am",
            section: 0,
            ct: CancellationToken.None);

        Assert.NotNull(env);
        Assert.Equal("reading", env!.Domain);
        Assert.Equal(6.5, env.OverallBand);
        Assert.Equal("/api/v1/reading/explain-item", handler.LastPath);
    }

    [Fact]
    public async Task Listening_skill_calls_listening_endpoint_with_section()
    {
        var (json, handler) = BuildHandler("listening");
        var http = new HttpClient(handler) { BaseAddress = new System.Uri("http://ai/") };
        var explainer = new SkillRagExplainer(
            new ReadingExplainerClient(http, NullLogger<ReadingExplainerClient>.Instance),
            new ListeningExplainerClient(http, NullLogger<ListeningExplainerClient>.Instance),
            NullLogger<SkillRagExplainer>.Instance);

        var env = await explainer.ExplainAsync(
            skill: "LISTENING",
            sectionId: Guid.NewGuid(),
            questionId: Guid.NewGuid(),
            questionType: "MCQ_SINGLE",
            passageOrTranscript: "Librarian: closes at six.",
            options: new System.Collections.Generic.List<string> { "A) 5pm", "B) 6pm" },
            userAnswerText: "A) 5pm",
            correctAnswerText: "B) 6pm",
            section: 1,
            ct: CancellationToken.None);

        Assert.NotNull(env);
        Assert.Equal("listening", env!.Domain);
        Assert.Equal("/api/v1/listening/explain-item", handler.LastPath);
    }

    [Fact]
    public async Task Non_reading_or_listening_skill_returns_null()
    {
        var (json, handler) = BuildHandler("writing");
        var http = new HttpClient(handler) { BaseAddress = new System.Uri("http://ai/") };
        var explainer = new SkillRagExplainer(
            new ReadingExplainerClient(http, NullLogger<ReadingExplainerClient>.Instance),
            new ListeningExplainerClient(http, NullLogger<ListeningExplainerClient>.Instance),
            NullLogger<SkillRagExplainer>.Instance);

        var env = await explainer.ExplainAsync(
            skill: "WRITING",
            sectionId: Guid.NewGuid(),
            questionId: Guid.NewGuid(),
            questionType: "TASK_2",
            passageOrTranscript: "...",
            options: new System.Collections.Generic.List<string>(),
            userAnswerText: "x",
            correctAnswerText: "y",
            section: 0,
            ct: CancellationToken.None);

        Assert.Null(env);
        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task Empty_passage_returns_null_without_calling_endpoint()
    {
        var (json, handler) = BuildHandler("reading");
        var http = new HttpClient(handler) { BaseAddress = new System.Uri("http://ai/") };
        var explainer = new SkillRagExplainer(
            new ReadingExplainerClient(http, NullLogger<ReadingExplainerClient>.Instance),
            new ListeningExplainerClient(http, NullLogger<ListeningExplainerClient>.Instance),
            NullLogger<SkillRagExplainer>.Instance);

        var env = await explainer.ExplainAsync(
            skill: "READING",
            sectionId: Guid.NewGuid(),
            questionId: Guid.NewGuid(),
            questionType: "MCQ_SINGLE",
            passageOrTranscript: "",
            options: new System.Collections.Generic.List<string> { "A", "B" },
            userAnswerText: "A",
            correctAnswerText: "B",
            section: 0,
            ct: CancellationToken.None);

        Assert.Null(env);
        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task Http_failure_returns_null_gracefully()
    {
        var handler = new MockHandler("") { ForceFail = true };
        var http = new HttpClient(handler) { BaseAddress = new System.Uri("http://ai/") };
        var explainer = new SkillRagExplainer(
            new ReadingExplainerClient(http, NullLogger<ReadingExplainerClient>.Instance),
            new ListeningExplainerClient(http, NullLogger<ListeningExplainerClient>.Instance),
            NullLogger<SkillRagExplainer>.Instance);

        var env = await explainer.ExplainAsync(
            skill: "READING",
            sectionId: Guid.NewGuid(),
            questionId: Guid.NewGuid(),
            questionType: "MCQ_SINGLE",
            passageOrTranscript: "passage",
            options: new System.Collections.Generic.List<string> { "A", "B" },
            userAnswerText: "A",
            correctAnswerText: "B",
            section: 0,
            ct: CancellationToken.None);

        Assert.Null(env);
    }

    [Theory]
    [InlineData("MULTIPLE_CHOICE_SINGLE", "MCQ")]
    [InlineData("MULTIPLE_CHOICE_MULTIPLE", "MCQ")]
    [InlineData("YES_NO_NOT_GIVEN", "TRUE_FALSE_NOT_GIVEN")]
    [InlineData("MATCHING_HEADING", "MATCHING")]
    [InlineData("CLASSIFICATION", "MATCHING")]
    [InlineData("SUMMARY_COMPLETION", "SUMMARY_COMPLETE")]
    [InlineData("SENTENCE_COMPLETION", "SUMMARY_COMPLETE")]
    [InlineData("SHORT_ANSWER", "SHORT_ANSWER")]
    public void Reading_question_types_map_to_ai_service_literals(string canonical, string expected)
    {
        Assert.Equal(expected, SkillRagExplainer.MapReadingQuestionType(canonical));
    }

    [Theory]
    [InlineData("MULTIPLE_CHOICE_SINGLE", "MCQ")]
    [InlineData("MULTIPLE_CHOICE_MULTIPLE", "MCQ")]
    [InlineData("MATCHING_FEATURES", "MATCHING")]
    [InlineData("FORM_COMPLETION", "FORM_COMPLETE")]
    [InlineData("NOTE_COMPLETION", "NOTE_COMPLETE")]
    [InlineData("TABLE_COMPLETION", "NOTE_COMPLETE")]
    [InlineData("SENTENCE_COMPLETION", "SENTENCE_COMPLETE")]
    [InlineData("MAP_LABEL", "MAP_PLAN_DIAGRAM")]
    [InlineData("DIAGRAM_LABEL", "MAP_PLAN_DIAGRAM")]
    [InlineData("FLOW_CHART", "MAP_PLAN_DIAGRAM")]
    [InlineData("SHORT_ANSWER", "SHORT_ANSWER")]
    public void Listening_question_types_map_to_ai_service_literals(string canonical, string expected)
    {
        Assert.Equal(expected, SkillRagExplainer.MapListeningQuestionType(canonical));
    }

    [Fact]
    public async Task Listening_explainer_clamps_section_zero_and_maps_question_type_on_wire()
    {
        var (_, handler) = BuildHandler("listening");
        var http = new HttpClient(handler) { BaseAddress = new System.Uri("http://ai/") };
        var explainer = new SkillRagExplainer(
            new ReadingExplainerClient(http, NullLogger<ReadingExplainerClient>.Instance),
            new ListeningExplainerClient(http, NullLogger<ListeningExplainerClient>.Instance),
            NullLogger<SkillRagExplainer>.Instance);

        var env = await explainer.ExplainAsync(
            skill: "LISTENING",
            sectionId: Guid.NewGuid(),
            questionId: Guid.NewGuid(),
            questionType: "FORM_COMPLETION",
            passageOrTranscript: "Clerk: Please write your surname on the form.",
            options: new System.Collections.Generic.List<string>(),
            userAnswerText: "Smith",
            correctAnswerText: "Smyth",
            section: 0,
            ct: CancellationToken.None);

        Assert.NotNull(env);
        using var payload = JsonDocument.Parse(handler.LastRequestBody!);
        Assert.Equal("FORM_COMPLETE", payload.RootElement.GetProperty("question_type").GetString());
        Assert.Equal(1, payload.RootElement.GetProperty("section").GetInt32());
    }

    [Theory]
    [InlineData("READING", "/api/v1/reading/explain-item")]
    [InlineData("LISTENING", "/api/v1/listening/explain-item")]
    public async Task ExplainAsync_sends_real_question_prompt_when_provided(string skill, string expectedPath)
    {
        var (_, handler) = BuildHandler(skill.ToLowerInvariant());
        var http = new HttpClient(handler) { BaseAddress = new System.Uri("http://ai/") };
        var explainer = new SkillRagExplainer(
            new ReadingExplainerClient(http, NullLogger<ReadingExplainerClient>.Instance),
            new ListeningExplainerClient(http, NullLogger<ListeningExplainerClient>.Instance),
            NullLogger<SkillRagExplainer>.Instance);

        var env = await explainer.ExplainAsync(
            skill: skill,
            sectionId: Guid.NewGuid(),
            questionId: Guid.NewGuid(),
            questionType: "MULTIPLE_CHOICE_SINGLE",
            passageOrTranscript: "The museum opens at 10 AM.",
            options: new System.Collections.Generic.List<string> { "9 AM", "10 AM" },
            userAnswerText: "9 AM",
            correctAnswerText: "10 AM",
            section: 2,
            ct: CancellationToken.None,
            questionPrompt: "What time does the museum open?");

        Assert.NotNull(env);
        Assert.Equal(expectedPath, handler.LastPath);
        using var payload = JsonDocument.Parse(handler.LastRequestBody!);
        Assert.Equal("What time does the museum open?", payload.RootElement.GetProperty("question").GetString());
    }

    [Fact]
    public async Task ExplainAsync_falls_back_when_question_prompt_missing()
    {
        var (_, handler) = BuildHandler("reading");
        var http = new HttpClient(handler) { BaseAddress = new System.Uri("http://ai/") };
        var explainer = new SkillRagExplainer(
            new ReadingExplainerClient(http, NullLogger<ReadingExplainerClient>.Instance),
            new ListeningExplainerClient(http, NullLogger<ListeningExplainerClient>.Instance),
            NullLogger<SkillRagExplainer>.Instance);

        var env = await explainer.ExplainAsync(
            skill: "READING",
            sectionId: Guid.NewGuid(),
            questionId: Guid.NewGuid(),
            questionType: "MULTIPLE_CHOICE_SINGLE",
            passageOrTranscript: "The museum opens at 10 AM.",
            options: new System.Collections.Generic.List<string> { "9 AM", "10 AM" },
            userAnswerText: "9 AM",
            correctAnswerText: "10 AM",
            section: 1,
            ct: CancellationToken.None);

        Assert.NotNull(env);
        using var payload = JsonDocument.Parse(handler.LastRequestBody!);
        Assert.Equal("9 AM | 10 AM", payload.RootElement.GetProperty("question").GetString());
    }

    private sealed class MockHandler : HttpMessageHandler
    {
        private readonly string _body;
        public bool ForceFail { get; init; }
        public string? LastPath { get; private set; }
        public string? LastRequestBody { get; private set; }
        public int CallCount { get; private set; }

        public MockHandler(string body) { _body = body; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct)
        {
            CallCount++;
            LastPath = request.RequestUri?.AbsolutePath;
            LastRequestBody = request.Content is not null
                ? await request.Content.ReadAsStringAsync(ct)
                : null;
            if (ForceFail)
            {
                throw new HttpRequestException("simulated network failure");
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_body, Encoding.UTF8, "application/json"),
            };
        }
    }
}
