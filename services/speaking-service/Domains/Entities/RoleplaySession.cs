namespace speaking_service.Domains.Entities;

public class RoleplaySession
{
    public Guid Id { get; set; }
    public string ExternalSessionId { get; set; } = null!;
    public Guid UserId { get; set; }
    public string ScenarioSlug { get; set; } = null!;
    public string ScenarioTitle { get; set; } = null!;
    public string Mode { get; set; } = "roleplay";
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public int TurnCount { get; set; }
    public double? AvgContentScore { get; set; }
    public double? AvgGrammarScore { get; set; }
    public double? AvgLexicalScore { get; set; }
    public double? AvgFluencyScore { get; set; }
    public string? Summary { get; set; }
    public string? SummaryJson { get; set; }
    public List<RoleplayTurn> Turns { get; set; } = [];
}
