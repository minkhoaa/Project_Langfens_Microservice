namespace speaking_service.Domains.Entities;

public class RoleplayTurn
{
    public Guid Id { get; set; }
    public Guid RoleplaySessionId { get; set; }
    public int TurnIndex { get; set; }
    public string Speaker { get; set; } = null!;
    public string Text { get; set; } = null!;
    public string? FeedbackJson { get; set; }
    public double? ContentScore { get; set; }
    public double? GrammarScore { get; set; }
    public double? LexicalScore { get; set; }
    public double? FluencyScore { get; set; }
    public bool? OffTopic { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
