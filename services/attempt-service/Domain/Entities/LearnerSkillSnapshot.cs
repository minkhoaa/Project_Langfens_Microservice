using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace attempt_service.Domain.Entities;

public class LearnerSkillSnapshot
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public string Skill { get; set; } = string.Empty;
    public decimal? EstimatedBand { get; set; }
    public double EwmaMastery { get; set; }
    public int ActivityCount { get; set; }
    public double WeightedSampleCount { get; set; }
    public string? ScorerProvenance { get; set; }
    public DateTime? LastActivityAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
