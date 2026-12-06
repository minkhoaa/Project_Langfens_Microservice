using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace attempt_service.Domain.Entities;

public class LearnerDiagnosticProfile
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public string Skill { get; set; } = string.Empty;
    public string KcTag { get; set; } = string.Empty;
    public double EwmaMastery { get; set; }
    public double TotalWeight { get; set; }
    public int SampleCount { get; set; }
    public bool IsWeak { get; set; }
    public int ConsecutiveMasterySessions { get; set; }
    public DateTime? LastMasterySessionAtUtc { get; set; }
    public DateTime? WeaknessEnteredAtUtc { get; set; }
    public DateTime? WeaknessExitedAtUtc { get; set; }
    public string? LastEvidenceSource { get; set; }

    [Column(TypeName = "jsonb")]
    public string? LastProvenanceJson { get; set; }

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
