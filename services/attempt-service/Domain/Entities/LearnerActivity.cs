using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace attempt_service.Domain.Entities;

public class LearnerActivity
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public Guid Id { get; set; }

    public Guid EventId { get; set; }
    public Guid UserId { get; set; }
    public string Skill { get; set; } = string.Empty;
    public string ActivityType { get; set; } = string.Empty;
    public Guid SourceId { get; set; }
    public double? Score { get; set; }
    public double? MaxScore { get; set; }
    public double? NormalizedScore { get; set; }
    public string EvidenceSource { get; set; } = string.Empty;
    public double EvidenceWeight { get; set; }
    public string? KcTag { get; set; }

    [Column(TypeName = "jsonb")]
    public string? ProvenanceJson { get; set; }

    public DateTime OccurredAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
