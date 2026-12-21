using System.Text.Json;
using System.Text.Json.Serialization;
using Shared.PublicContracts.Contracts.Ai;
using writing_service.Domains.Entities;

namespace writing_service.Contracts;

public class WritingGradeResult
{
    [JsonPropertyName("response")]
    public WritingGradeResponseDto Response { get; set; } = new();

    [JsonPropertyName("compact")]
    public LlmWritingScoreCompact Compact { get; set; } = new();
}

public class WritingGradeResponseDto
{
    [JsonPropertyName("ob")]
    public double OverallBand { get; set; }

    [JsonPropertyName("ta")]
    public CriterionDto TaskResponse { get; set; } = new();

    [JsonPropertyName("cc")]
    public CriterionDto CoherenceAndCohesion { get; set; } = new();

    [JsonPropertyName("lr")]
    public CriterionDto LexicalResource { get; set; } = new();

    [JsonPropertyName("gr")]
    public CriterionDto GrammaticalRangeAndAccuracy { get; set; } = new();

    [JsonPropertyName("s")]
    public List<string> Suggestions { get; set; } = new();

    [JsonPropertyName("p")]
    public string ImprovedParagraph { get; set; } = string.Empty;

    [JsonPropertyName("raw_llm_json")]
    public string? RawLlmJson { get; set; }

    [JsonPropertyName("grammar_rules")]
    public List<GrammarRuleDto> GrammarRules { get; set; } = new();

    [JsonPropertyName("grammar_errors")]
    public List<GrammarErrorDto> GrammarErrors { get; set; } = new();

    [JsonPropertyName("envelope")]
    public AiRagFeedbackEnvelopeDto? Envelope { get; set; }

    // Essay data (populated from submission, not from LLM response)
    public Guid SubmissionId { get; set; }
    public Guid? ParentSubmissionId { get; set; }
    public int RevisionNumber { get; set; } = 1;
    public string EssayRaw { get; set; } = string.Empty;
    public string EssayNormalized { get; set; } = string.Empty;
    public int WordCount { get; set; }
    public string? TaskText { get; set; }
    public RagFeedbackEnvelope? EnvelopeContract { get; set; }

    [JsonPropertyName("revisionDiff")]
    public WritingRevisionDiffDto? RevisionDiff { get; set; }

    [JsonPropertyName("task1ArithmeticCheck")]
    public Task1ArithmeticCheckDto? Task1ArithmeticCheck { get; set; }

    public static WritingGradeResponseDto BuildResponseDtoFromEvaluation(WritingEvaluation eval)
    {
        var suggestions = new List<string>();
        if (!string.IsNullOrWhiteSpace(eval.SuggestionsJson))
        {
            try
            {
                suggestions = JsonSerializer.Deserialize<List<string>>(eval.SuggestionsJson)
                    ?? new List<string>();
            }
            catch (JsonException) { /* keep empty */ }
        }
        RagFeedbackEnvelope? envelopeContract = null;
        if (!string.IsNullOrWhiteSpace(eval.RagFeedbackJson))
        {
            try
            {
                envelopeContract = JsonSerializer.Deserialize<RagFeedbackEnvelope>(eval.RagFeedbackJson);
            }
            catch (JsonException) { /* keep null */ }
        }
        return new WritingGradeResponseDto
        {
            SubmissionId = eval.SubmissionId,
            EssayRaw = eval.WritingSubmission?.EssayRaw ?? string.Empty,
            EssayNormalized = eval.WritingSubmission?.EssayNormalized ?? string.Empty,
            WordCount = eval.WritingSubmission?.WordCount ?? 0,
            TaskText = eval.WritingSubmission?.TaskTextSnapshot,
            OverallBand = eval.OverallBand,
            TaskResponse = new CriterionDto { Band = eval.TaskResponseBand, Comment = eval.TaskResponseComment },
            CoherenceAndCohesion = new CriterionDto { Band = eval.CoherenceAndCohesionBand, Comment = eval.CoherenceAndCohesionComment },
            LexicalResource = new CriterionDto { Band = eval.LexicalResourceBand, Comment = eval.LexicalResourceComment },
            GrammaticalRangeAndAccuracy = new CriterionDto { Band = eval.GrammaticalRangeAndAccuracyBand, Comment = eval.GrammaticalRangeAndAccuracyComment },
            Suggestions = suggestions,
            ImprovedParagraph = eval.ImprovedParagraph ?? string.Empty,
            RawLlmJson = null,
            GrammarRules = ParseGrammarRules(eval.GrammarRulesJson),
            GrammarErrors = ParseGrammarErrors(eval.GrammarErrorsJson),
            EnvelopeContract = envelopeContract
        };
    }

    private static List<GrammarErrorDto> ParseGrammarErrors(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<List<GrammarErrorDto>>(json) ?? new();
        }
        catch (System.Text.Json.JsonException) { return new(); }
    }

    private static List<GrammarRuleDto> ParseGrammarRules(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<List<GrammarRuleDto>>(json) ?? new();
        }
        catch (System.Text.Json.JsonException) { return new(); }
    }
}

public class GrammarRuleDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; set; } = string.Empty;
}

public class GrammarErrorDto
{
    [JsonPropertyName("quote")]
    public string Quote { get; set; } = string.Empty;

    [JsonPropertyName("fix")]
    public string Fix { get; set; } = string.Empty;

    [JsonPropertyName("reason")]
    public string Reason { get; set; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; set; } = string.Empty;
}

public class CriterionDto
{
    [JsonPropertyName("b")]
    public double Band { get; set; }

    [JsonPropertyName("c")]
    public string Comment { get; set; } = string.Empty;

    public Shared.ExamDto.Contracts.Writing.CriterionScore ToCriterionScore()
    {
        return new Shared.ExamDto.Contracts.Writing.CriterionScore { Band = Band, Comment = Comment };
    }
}

public class AiRagFeedbackEvidenceDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;

    [JsonPropertyName("source")]
    public string Source { get; set; } = string.Empty;

    [JsonPropertyName("relevance")]
    public double Relevance { get; set; }
}

public class AiRagFeedbackCriterionDto
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("band")]
    public double Band { get; set; }

    [JsonPropertyName("comment")]
    public string Comment { get; set; } = string.Empty;

    [JsonPropertyName("evidence_ids")]
    public List<string> EvidenceIds { get; set; } = new();
}

public class AiRagFeedbackSuggestionDto
{
    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;

    [JsonPropertyName("target")]
    public string Target { get; set; } = string.Empty;
}

public class AiRagFeedbackEnvelopeDto
{
    [JsonPropertyName("item_id")]
    public string ItemId { get; set; } = string.Empty;

    [JsonPropertyName("domain")]
    public string Domain { get; set; } = "writing";

    [JsonPropertyName("overall_band")]
    public double? OverallBand { get; set; }

    [JsonPropertyName("criteria")]
    public List<AiRagFeedbackCriterionDto> Criteria { get; set; } = new();

    [JsonPropertyName("evidence")]
    public List<AiRagFeedbackEvidenceDto> Evidence { get; set; } = new();

    [JsonPropertyName("suggestions")]
    public List<AiRagFeedbackSuggestionDto> Suggestions { get; set; } = new();

    [JsonPropertyName("raw_llm_json")]
    public string? RawLlmJson { get; set; }

    public RagFeedbackEnvelope ToContract() => new(
        ItemId: ItemId,
        Domain: Domain,
        OverallBand: OverallBand,
        Criteria: Criteria.Select(c => new Shared.PublicContracts.Contracts.Ai.CriterionScore(
            c.Name, c.Band, c.Comment, c.EvidenceIds)).ToList(),
        Evidence: Evidence.Select(e => new Shared.PublicContracts.Contracts.Ai.Evidence(
            e.Id, e.Text, e.Source, e.Relevance)).ToList(),
        Suggestions: Suggestions.Select(s => new Shared.PublicContracts.Contracts.Ai.Suggestion(
            s.Text, s.Target)).ToList(),
        RawLlmJson: string.IsNullOrEmpty(RawLlmJson) ? null : RawLlmJson
    );
}