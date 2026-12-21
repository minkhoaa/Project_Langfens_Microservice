namespace dictionary_service.Domains.Entities;

public sealed class DictionaryImportJob
{
    public Guid Id { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string Status { get; set; } = "COMPLETED"; // PENDING, RUNNING, COMPLETED, FAILED
    public long TotalRead { get; set; }
    public long ImportedCount { get; set; }
    public long SkippedCount { get; set; }
    public string? ErrorMessage { get; set; }
    public string? CreatedByUserId { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
}
