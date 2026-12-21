using System.Text.Json;
using attempt_service.Features.Helpers.Listening;
using attempt_service.Features.Helpers.Reading;
using Microsoft.Extensions.Logging;

namespace attempt_service.Features.Helpers.RagExplainer;

public interface ISkillRagExplainer
{
    /// <summary>
    /// Returns a parsed envelope for a reading/listening question, or null if
    /// the skill is unsupported, the passage/transcript is missing, or the
    /// HTTP call fails. Never throws.
    /// </summary>
    Task<RagFeedbackEnvelopeDto?> ExplainAsync(
        string skill,
        Guid sectionId,
        Guid questionId,
        string questionType,
        string passageOrTranscript,
        IReadOnlyList<string> options,
        string userAnswerText,
        string correctAnswerText,
        int section,
        CancellationToken ct,
        string? questionPrompt = null);
}

public sealed class SkillRagExplainer : ISkillRagExplainer
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    private readonly IReadingExplainerClient _reading;
    private readonly IListeningExplainerClient _listening;
    private readonly ILogger<SkillRagExplainer> _logger;

    public SkillRagExplainer(
        IReadingExplainerClient reading,
        IListeningExplainerClient listening,
        ILogger<SkillRagExplainer> logger)
    {
        _reading = reading;
        _listening = listening;
        _logger = logger;
    }

    public async Task<RagFeedbackEnvelopeDto?> ExplainAsync(
        string skill,
        Guid sectionId,
        Guid questionId,
        string questionType,
        string passageOrTranscript,
        IReadOnlyList<string> options,
        string userAnswerText,
        string correctAnswerText,
        int section,
        CancellationToken ct,
        string? questionPrompt = null)
    {
        if (string.IsNullOrWhiteSpace(passageOrTranscript))
        {
            _logger.LogDebug("RAG: no passage/transcript for question {QuestionId}; skipping", questionId);
            return null;
        }

        var skillUpper = (skill ?? string.Empty).Trim().ToUpperInvariant();
        var questionText = !string.IsNullOrWhiteSpace(questionPrompt)
            ? questionPrompt
            : $"{userAnswerText} | {correctAnswerText}";
        string? envelopeJson = skillUpper switch
        {
            "READING" => await SafeCallAsync(() => _reading.ExplainAsync(
                itemId: questionId.ToString(),
                passageText: passageOrTranscript,
                question: questionText,
                questionType: MapReadingQuestionType(questionType),
                options: options,
                userAnswer: userAnswerText,
                correctAnswer: correctAnswerText,
                ct: ct), questionId),
            "LISTENING" => await SafeCallAsync(() => _listening.ExplainAsync(
                itemId: questionId.ToString(),
                transcript: passageOrTranscript,
                question: questionText,
                questionType: MapListeningQuestionType(questionType),
                options: options,
                userAnswer: userAnswerText,
                correctAnswer: correctAnswerText,
                section: Math.Clamp(section, 1, 4),
                ct: ct), questionId),
            _ => null,
        };

        if (string.IsNullOrEmpty(envelopeJson)) return null;
        try
        {
            return JsonSerializer.Deserialize<RagFeedbackEnvelopeDto>(envelopeJson, JsonOpts);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "RAG: bad envelope JSON for question {QuestionId}", questionId);
            return null;
        }
    }

    internal static string MapReadingQuestionType(string? questionType) =>
        (questionType ?? string.Empty).Trim().ToUpperInvariant() switch
        {
            "MULTIPLE_CHOICE_SINGLE" or "MULTIPLE_CHOICE_MULTIPLE" or "MULTIPLE_CHOICE_SINGLE_IMAGE"
                or "MCQ_SINGLE" or "MCQ_MULTIPLE" or "MCQ" => "MCQ",
            "MATCHING_HEADING" or "MATCHING_INFORMATION" or "MATCHING_FEATURES"
                or "MATCHING_ENDINGS" or "CLASSIFICATION" or "MATCHING" => "MATCHING",
            "TRUE_FALSE_NOT_GIVEN" or "YES_NO_NOT_GIVEN" => "TRUE_FALSE_NOT_GIVEN",
            "SUMMARY_COMPLETION" or "SUMMARY_COMPLETE"
                or "SENTENCE_COMPLETION" or "SENTENCE_COMPLETE"
                or "NOTE_COMPLETION" or "NOTE_COMPLETE"
                or "TABLE_COMPLETION" or "FORM_COMPLETION" or "FORM_COMPLETE"
                or "MAP_LABEL" or "DIAGRAM_LABEL" or "FLOW_CHART" => "SUMMARY_COMPLETE",
            "SHORT_ANSWER" => "SHORT_ANSWER",
            _ => "MCQ",
        };

    internal static string MapListeningQuestionType(string? questionType) =>
        (questionType ?? string.Empty).Trim().ToUpperInvariant() switch
        {
            "MULTIPLE_CHOICE_SINGLE" or "MULTIPLE_CHOICE_MULTIPLE" or "MULTIPLE_CHOICE_SINGLE_IMAGE"
                or "MCQ_SINGLE" or "MCQ_MULTIPLE" or "MCQ" => "MCQ",
            "MATCHING_HEADING" or "MATCHING_INFORMATION" or "MATCHING_FEATURES"
                or "MATCHING_ENDINGS" or "CLASSIFICATION" or "MATCHING" => "MATCHING",
            "MAP_LABEL" or "DIAGRAM_LABEL" or "FLOW_CHART" or "MAP_PLAN_DIAGRAM" => "MAP_PLAN_DIAGRAM",
            "FORM_COMPLETION" or "FORM_COMPLETE" => "FORM_COMPLETE",
            "NOTE_COMPLETION" or "TABLE_COMPLETION" or "SUMMARY_COMPLETION"
                or "NOTE_COMPLETE" or "SUMMARY_COMPLETE" => "NOTE_COMPLETE",
            "SENTENCE_COMPLETION" or "SENTENCE_COMPLETE" => "SENTENCE_COMPLETE",
            "SHORT_ANSWER" => "SHORT_ANSWER",
            _ => "MCQ",
        };

    private async Task<string?> SafeCallAsync(Func<Task<string?>> call, Guid questionId)
    {
        try
        {
            return await call();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "RAG: explainer call failed for question {QuestionId}", questionId);
            return null;
        }
    }
}
