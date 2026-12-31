using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace writing_service.Domains.Entities;

public class WritingGradingJob
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public Guid? RequestId { get; set; }
    public Guid? ExamId { get; set; }
    public Guid? ParentSubmissionId { get; set; }
    public string TaskType { get; set; } = "TASK_2";
    public string Status { get; set; } = "PENDING";
    public string RequestJson { get; set; } = "{}";
    public Guid? SubmissionId { get; set; }
    public string? ResultJson { get; set; }
    public string? ErrorMessage { get; set; }
    public int AttemptCount { get; set; } = 0;
    public int MaxAttempts { get; set; } = 3;
    public DateTime? LeaseUntilUtc { get; set; }
    public DateTime? NextRetryAtUtc { get; set; }
    [ConcurrencyCheck]
    public Guid Version { get; set; } = Guid.NewGuid();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}
