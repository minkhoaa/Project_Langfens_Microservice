using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace exam_service.Domains.Entities;

public class EditorialAuditLog
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public Guid Id { get; set; }

    public Guid? ExamId { get; set; }

    public Guid? ActorUserId { get; set; }

    [MaxLength(64)]
    public string ActorRole { get; set; } = "SYSTEM";

    [Required]
    [MaxLength(64)]
    public string Action { get; set; } = default!;

    [Required]
    [MaxLength(64)]
    public string TargetType { get; set; } = "EXAM";

    [MaxLength(128)]
    public string? TargetId { get; set; }

    [MaxLength(64)]
    public string? RevisionSha256 { get; set; }

    [Column(TypeName = "jsonb")]
    public string? DetailsJson { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
