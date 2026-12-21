using Microsoft.AspNetCore.Mvc;

namespace speaking_service.Contracts;

public record SpeakingSubmissionRequest(Guid ExamId, int? TimeSpentSeconds);
public record CreateSpeakingExamRequest(string Title, string TaskText, SpeakingCategory ExamType, string? Level, string? Tag, string ImageUrl, DateTime CreatedAt, Guid CreatedBy);
public record UpdateSpeakingExamRequest(string Title, string TaskText, SpeakingCategory ExamType, string? Level, string? Tag, string? ImageUrl);
public record SpeakingExamResponse(
    Guid Id,
    string Title,
    string TaskText,
    SpeakingCategory ExamType,
    string? Level,
    string? Tag,
    string ImageUrl,
    DateTime CreatedAt,
    Guid CreatedBy,
    string Slug = "",
    int AttemptCount = 0,
    int DurationMin = 5,
    int PartNumber = 1,
    string UnitLabel = "Part 1",
    string SourceName = "Langfens Original",
    string CategoryLabel = "Personal Interview",
    List<string>? TagsList = null);
public record StartSpeakingExamResponse(Guid Id, string Title, string TaskText, string? Tag, string ImageUrl, DateTime CreatedAt, Guid CreatedBy, Guid StartedBy);
public record SpeakingHistoryItem(
    Guid SubmissionId,
    Guid? ExamId,
    string Title,
    string TaskText,
    SpeakingCategory ExamType,
    string? Level,
    string? Tag,
    int? TimeSpentSeconds,
    DateTime SubmittedAt,
    double OverallBand
);
public class SpeakingSubmitForm
{
    [FromForm] public Guid ExamId { get; set; }
    [FromForm] public int TimeSpentSeconds { get; set; }
    [FromForm] public IFormFile Speech { get; set; } = null!;
    [FromForm] public string? Accent { get; set; }
}

public record ImportSpeakingExamItem(
    string Title,
    string TaskText,
    SpeakingCategory ExamType = SpeakingCategory.SPEAKING_PART1,
    string? Level = "B1",
    string? Tag = null,
    string? ImageUrl = null,
    string? SourceArtifactSha256 = null);

public record ImportSpeakingExamsRequest(
    List<ImportSpeakingExamItem>? Exams = null,
    string? Title = null,
    string? TaskText = null,
    SpeakingCategory? ExamType = null,
    string? Level = null,
    string? Tag = null,
    string? ImageUrl = null,
    string? SourceArtifactSha256 = null);
