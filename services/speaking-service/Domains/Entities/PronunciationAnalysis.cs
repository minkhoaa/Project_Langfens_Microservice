namespace speaking_service.Domains.Entities;

public sealed class PronunciationAnalysis
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid RequestId { get; set; }
    public string Mode { get; set; } = "";
    public string Reference { get; set; } = "";
    public string Status { get; set; } = "queued";
    public string AudioSha256 { get; set; } = "";
    public string OriginalSha256 { get; set; } = "";
    public string? ResultJson { get; set; }
    public string? Error { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset Deadline { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}
