using System.Text.Json;

namespace speaking_service.Contracts;

public class ContentSubmission
{
    public string Task { get; set; } = string.Empty;
    public JsonElement? PronunciationAnalysis { get; set; }
    public string Transcript { get; set; } = string.Empty;
}
