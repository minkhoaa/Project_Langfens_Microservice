namespace writing_service.Contracts;

public class ContentSubmission
{
    public string Task { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
    public string? ChartDescription { get; set; }
    public string? TaskType { get; set; }
    public int? MinWordCount { get; set; }
}