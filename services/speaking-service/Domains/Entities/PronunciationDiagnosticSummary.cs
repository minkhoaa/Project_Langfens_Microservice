namespace speaking_service.Domains.Entities;

/// <summary>
/// Long-term anonymized/de-identified phoneme & acoustic fluency summary retained independently of the 24h WAV TTL.
/// </summary>
public sealed class PronunciationDiagnosticSummary
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid AnalysisId { get; set; }
    public Guid? SubmissionId { get; set; }
    public string Mode { get; set; } = "read_aloud";
    public string Accent { get; set; } = "us";
    public string Status { get; set; } = "completed";
    public int PhonesTotal { get; set; }
    public int PhonesAnalyzed { get; set; }
    public int SubstitutionsCount { get; set; }
    public int OmissionsCount { get; set; }
    public int InsertionsCount { get; set; }
    public double? WeightedErrorRate { get; set; }
    public double? Wpm { get; set; }
    public double? ArticulationRate { get; set; }
    public double? MidClausePauseRate { get; set; }
    public double? MeanLengthOfRun { get; set; }
    public double? FilledPauseDensity { get; set; }
    public string? FluencyMetricsJson { get; set; }
    public string TopIssuesJson { get; set; } = "[]";
    // Old rows without retained worker metadata remain explicitly unknown (null).
    public string? ReportSchemaVersion { get; set; }
    public string? VersionsJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
