namespace speaking_service.Domains.Entities;

public class LearnerMemoryFact
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Skill { get; set; } = "speaking";
    public string Topic { get; set; } = null!;
    public string FactType { get; set; } = "weakness";
    public string CanonicalKey { get; set; } = null!;
    public string Summary { get; set; } = null!;
    public string Status { get; set; } = "OBSERVED";
    public int ObservationCount { get; set; } = 1;
    public string SourceSessionIdsJson { get; set; } = "[]";
    public DateTimeOffset LastSeenAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
