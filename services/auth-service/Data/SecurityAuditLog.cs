namespace auth_service.Data;

public class SecurityAuditLog
{
    public Guid Id { get; set; }
    public string? ActorUserId { get; set; }
    public string? TargetUserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? Detail { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
