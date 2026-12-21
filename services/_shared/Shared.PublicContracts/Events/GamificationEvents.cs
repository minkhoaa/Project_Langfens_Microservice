namespace Shared.PublicContracts.Events;

/// <summary>
/// Published by attempt-service when a test is submitted
/// </summary>
public record AttemptCompletedEvent(Guid UserId, Guid AttemptId, string? Skill, double Score);

/// <summary>
/// Published by writing, speaking, pronunciation, or roleplay services upon activity completion
/// </summary>
public record LearningActivityCompletedEvent(
    Guid EventId,
    Guid UserId,
    string Skill,
    string ActivityType,
    Guid SourceId,
    double? Score,
    double? MaxScore,
    string EvidenceSource,
    string? KcTag,
    string? ProvenanceJson,
    DateTime OccurredAtUtc);

/// <summary>
/// Published by vocabulary-service when a flashcard transitions to active mastery
/// </summary>
public record VocabularyActivatedEvent(
    Guid EventId,
    Guid UserId,
    string Word,
    Guid? SourceErrorId,
    string? KcCode,
    DateTime OccurredAtUtc);

/// <summary>
/// Published by vocabulary-service when a flashcard is reviewed
/// </summary>
public record CardReviewedEvent(Guid UserId, Guid CardId, int Grade, bool IsCorrect, Guid? ReviewId = null);

/// <summary>
/// Published by course-service when a lesson is completed
/// </summary>
public record LessonCompletedEvent(Guid UserId, Guid LessonId, Guid CourseId);
