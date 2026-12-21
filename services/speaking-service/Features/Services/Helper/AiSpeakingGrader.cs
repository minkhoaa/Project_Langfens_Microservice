using System.Net.Http.Json;
using Shared.ExamDto.Contracts.Speaking;
using speaking_service.Contracts;
using speaking_service.Domains.Entities;

namespace speaking_service.Features.Services.Helper;

public class AiSpeakingGrader(HttpClient http, IConfiguration configuration) : ISpeakingGrader
{
    public async Task<SpeakingGradeResult> GradeAsync(ContentSubmission submission, CancellationToken ct)
    {
        var wordCount = submission.Transcript.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/speaking/grade")
        {
            Content = JsonContent.Create(new
            {
                task = submission.Task,
                transcript = submission.Transcript,
                word_count = wordCount,
                pronunciation_analysis = submission.PronunciationAnalysis,
            }),
        };
        request.Headers.Add("X-Pronunciation-Key", configuration["Pronunciation:ApiKey"]);
        using var httpResponse = await http.SendAsync(request, ct);
        httpResponse.EnsureSuccessStatusCode();

        // ai-service returns SpeakingGradeResponse with compact JSON field names (ob, fc, lr, gr, pr, s, p)
        // We must use a DTO that matches those names exactly for correct deserialization
        var aiResponse = await httpResponse.Content.ReadFromJsonAsync<AiSpeakingApiResponse>(ct)
            ?? throw new InvalidOperationException("Null response from ai-service speaking grade");

        // Map ai-service response → LlmSpeakingScoreCompact
        var compact = new LlmSpeakingScoreCompact
        {
            OverallBand = aiResponse.ob,
            FluencyAndCoherence = new CriterionArray { Band = aiResponse.fc.b, Comment = aiResponse.fc.c },
            LexicalResource = new CriterionArray { Band = aiResponse.lr.b, Comment = aiResponse.lr.c },
            GrammaticalRangeAndAccuracy = new CriterionArray { Band = aiResponse.gr.b, Comment = aiResponse.gr.c },
            Pronunciation = new CriterionArray { Band = aiResponse.pr.b, Comment = aiResponse.pr.c },
            Suggestions = aiResponse.s,
            ImprovedAnswer = aiResponse.p,
        };

        // Build SpeakingGradeResponseDto for JSON compat
        var responseDto = new SpeakingGradeResponseDto
        {
            OverallBand = aiResponse.ob,
            FluencyAndCoherence = new CriterionScore { Band = aiResponse.fc.b, Comment = aiResponse.fc.c },
            LexicalResource = new CriterionScore { Band = aiResponse.lr.b, Comment = aiResponse.lr.c },
            GrammaticalRangeAndAccuracy = new CriterionScore { Band = aiResponse.gr.b, Comment = aiResponse.gr.c },
            Pronunciation = new CriterionScore { Band = aiResponse.pr.b, Comment = aiResponse.pr.c },
            Suggestions = aiResponse.s,
            ImprovedAnswer = aiResponse.p,
            RawLlmJson = aiResponse.raw_llm_json,
            WordCount = wordCount,
        };

        return new SpeakingGradeResult
        {
            Response = responseDto, Compact = compact, Model = aiResponse.Model, ModelProvider = aiResponse.ModelProvider,
        };
    }

    public SpeakingEvaluation MapToEvaluation(SpeakingGradeResponse response, LlmSpeakingScoreCompact raw)
    {
        var evaluation = new SpeakingEvaluation
        {
            SubmissionId = response.SubmissionId,
            OverallBand = response.OverallBand,
            FluencyAndCoherenceBand = response.FluencyAndCoherence.Band,
            FluencyAndCoherenceComment = response.FluencyAndCoherence.Comment,
            GrammaticalRangeAndAccuracyBand = response.GrammaticalRangeAndAccuracy.Band,
            GrammaticalRangeAndAccuracyComment = response.GrammaticalRangeAndAccuracy.Comment,
            CreatedAt = DateTime.UtcNow,
            LexicalResourceBand = response.LexicalResource.Band,
            LexicalResourceComment = response.LexicalResource.Comment,
            ImprovedAnswer = response.ImprovedAnswer,
            Model = response.Model,
            PronunciationBand = response.Pronunciation.Band,
            PronunciationComment = response.Pronunciation.Comment,
            Provider = response.ModelProvider ?? "unknown",
            SuggestionsJson = System.Text.Json.JsonSerializer.Serialize(response.Suggestions),
            RawLlmJson = System.Text.Json.JsonSerializer.Serialize(raw),
            PromptSchemaVersion = "v2"
        };
        return evaluation;
    }
}
