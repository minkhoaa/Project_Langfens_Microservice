using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace writing_service.Domains.Entities;

public class WritingEvaluation
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public Guid Id { get; set; } 

    public Guid SubmissionId { get; set; }

    public double OverallBand { get; set; }

    public double TaskResponseBand { get; set; }
    public string TaskResponseComment { get; set; } = string.Empty;

    public double CoherenceAndCohesionBand { get; set; }
    public string CoherenceAndCohesionComment { get; set; } = string.Empty;

    public double LexicalResourceBand { get; set; }
    public string LexicalResourceComment { get; set; } = string.Empty;

    public double GrammaticalRangeAndAccuracyBand { get; set; }
    public string GrammaticalRangeAndAccuracyComment { get; set; } = string.Empty;

    public string SuggestionsJson { get; set; } = "[]"; // List<string>
    public string ImprovedParagraph { get; set; } = string.Empty;
    public string GrammarRulesJson { get; set; } = "[]"; // List<{id,text,category}> grounded on the gr criterion
    public string GrammarErrorsJson { get; set; } = "[]"; // List<{quote,fix,reason,category}> LLM-detected user-essay issues

    // Model metadata
    public string Model { get; set; } = string.Empty;
    public string Provider { get; set; } = "openrouter";    // or "ollama", "local"
    public string PromptSchemaVersion { get; set; } = "v1"; // schema version for future migrations

    public string RawLlmJson { get; set; } = string.Empty;  // raw JSON returned by the model

    public string? ComparativeAnalysisJson { get; set; }  // Progressive band comparison result (nullable, populated async)

    public string? RagFeedbackJson { get; set; }          // Serialized Shared.PublicContracts.Contracts.Ai.RagFeedbackEnvelope
    public string? ProvenanceJson { get; set; }           // Scoring provenance & deterministic Task 1 arithmetic check

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [JsonIgnore]
    public WritingSubmission WritingSubmission { get; set; } = null!;
}
