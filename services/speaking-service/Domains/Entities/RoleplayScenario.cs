namespace speaking_service.Domains.Entities;

public class RoleplayScenario
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Slug { get; set; } = null!;
    public string Title { get; set; } = null!;
    public string Difficulty { get; set; } = "INTERMEDIATE";
    public string IeltsPart { get; set; } = "SITUATIONAL";
    public string Context { get; set; } = null!;
    public string UserRole { get; set; } = null!;
    public string AgentRole { get; set; } = null!;
    public string OpeningPrompt { get; set; } = null!;
    public string TargetVocabularyJson { get; set; } = "[]";
    public string TargetGrammarJson { get; set; } = "[]";
    public string SuggestedTopicsJson { get; set; } = "[]";
    public int DurationMin { get; set; } = 6;
    public int TurnCountTarget { get; set; } = 8;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
