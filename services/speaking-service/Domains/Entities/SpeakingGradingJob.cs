namespace speaking_service.Domains.Entities;

public sealed class SpeakingGradingJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid? ExamId { get; set; }
    public Guid? SubmissionId { get; set; }
    public Guid? PronunciationAnalysisId { get; set; }
    public string Mode { get; set; } = "free_speech";
    public string Accent { get; set; } = "us";
    public string? Reference { get; set; }
    public int? TimeSpentSeconds { get; set; }
    public string? AudioObjectKey { get; set; }
    public string Status { get; set; } = "queued";
    public string? Error { get; set; }
    public string? ResultJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
}
