namespace writing_service.Contracts;


public record WritingSubmissionRequest(
    Guid ExamId,
    string Answer,
    int? TimeSpentSeconds,
    string? TaskType = null,
    Guid? ParentSubmissionId = null,
    Guid? RequestId = null
);
public record CreateExamRequest(
    string Title, 
    string TaskText, 
    string Slug, 
    WritingCategory ExamType, 
    string? Level, 
    string? Tag, 
    List<string>? ModelAnswers, 
    string ImageUrl, 
    DateTime CreatedAt,
    Guid? SourceExamId = null,      // Reference to exam-service exam (for full test mode)
    Guid? SourceSectionId = null,   // Reference to exam-service section (for full test mode)
    string? ChartDescription = null, // Human-written chart description for Task 1 grading
    string? ChartDataSpecJson = null // Structured Task 1 data spec for deterministic arithmetic check
);
public record UpdateExamRequest(
    string Title, 
    string TaskText, 
    string Slug, 
    WritingCategory ExamType, 
    string? Level, 
    string? Tag, 
    List<string>? ModelAnswers, 
    string ImageUrl,
    Guid? SourceExamId = null,
    Guid? SourceSectionId = null,
    string? ChartDescription = null,
    string? ChartDataSpecJson = null
);
public record WritingExamResponse(
    Guid Id, 
    string Title, 
    string Slug, 
    string TaskText, 
    WritingCategory ExamType, 
    string? Level, 
    string? Tag, 
    List<string>? ModelAnswers, 
    string ImageUrl, 
    DateTime CreatedAt, 
    Guid CreatedBy,
    Guid? SourceExamId = null,
    Guid? SourceSectionId = null,
    int AttemptCount = 0,
    int DurationMin = 40,
    int MinWords = 250,
    int PartNumber = 2,
    string UnitLabel = "Task 2",
    string Track = "ACADEMIC",
    string SourceName = "Langfens Original",
    string CategoryLabel = "Academic Essay",
    List<string>? TagsList = null,
    string? ChartDescription = null,
    string? ChartDataSpecJson = null
);
public record ListWritingExamResponse(
    Guid Id, 
    string Title, 
    string TaskText, 
    string Slug, 
    WritingCategory ExamType, 
    string? Level, 
    string? Tag, 
    string ImageUrl, 
    DateTime CreatedAt, 
    Guid CreatedBy,
    Guid? SourceExamId = null,
    int AttemptCount = 0,
    int DurationMin = 40,
    int MinWords = 250,
    int PartNumber = 2,
    string UnitLabel = "Task 2",
    string Track = "ACADEMIC",
    string SourceName = "Langfens Original",
    string CategoryLabel = "Academic Essay",
    List<string>? TagsList = null
);

public record WritingHistoryItem(
    Guid SubmissionId,
    Guid? ExamId,
    string Title,
    string TaskText,
    WritingCategory ExamType,
    string? Level,
    string? Tag,
    int? TimeSpentSeconds,
    DateTime SubmittedAt,
    double OverallBand
);
public record StartWritingExamResponse(
    Guid Id,
    string Title,
    string Slug,
    string TaskText,
    string? Tag,
    List<string>? ModelAnswers,
    string ImageUrl,
    DateTime CreatedAt,
    Guid CreatedBy,
    Guid StartedBy,
    WritingCategory ExamType = WritingCategory.WRITING_TASK2,
    int DurationMin = 40,
    int MinWords = 250,
    int PartNumber = 2,
    string UnitLabel = "Task 2"
);

public record WritingGradingJobAcceptedDto(
    Guid JobId,
    string Status,
    string PollUrl,
    DateTime CreatedAt
);

public record WritingGradingJobStatusDto(
    Guid JobId,
    string Status,
    Guid? ExamId,
    Guid? ParentSubmissionId,
    Guid? SubmissionId,
    string TaskType,
    string? Error,
    DateTime CreatedAt,
    DateTime? StartedAt,
    DateTime? CompletedAt,
    WritingGradeResponse? Result,
    int AttemptCount = 0,
    int MaxAttempts = 3
);

public record WritingRevisionDiffDto(
    Guid ParentSubmissionId,
    int PreviousRevisionNumber,
    int CurrentRevisionNumber,
    int WordCountDelta,
    double? OverallBandDelta,
    double? TaskResponseDelta,
    double? CoherenceDelta,
    double? LexicalDelta,
    double? GrammarDelta,
    int AddedWordsCount,
    int RemovedWordsCount,
    List<string> SummaryNotes
);

public record WritingRevisionChainItemDto(
    Guid SubmissionId,
    Guid? ParentSubmissionId,
    int RevisionNumber,
    int WordCount,
    double? OverallBand,
    DateTime SubmittedAt,
    WritingRevisionDiffDto? DiffFromPrevious
);

public record Task1ArithmeticMismatchDto(
    double ClaimedValue,
    string Context,
    string Reason
);

public record Task1ArithmeticCheckDto(
    bool Checked,
    int ClaimedNumbersCount,
    int MatchedNumbersCount,
    bool Passed,
    List<Task1ArithmeticMismatchDto> Mismatches,
    string Summary
);

public record ImportWritingExamItem(
    string Title,
    string TaskText,
    string? Slug = null,
    WritingCategory ExamType = WritingCategory.WRITING_TASK2,
    string? TaskType = null,
    string? Level = null,
    string? Tag = null,
    List<string>? ModelAnswers = null,
    string? ImageUrl = null,
    string? ChartDescription = null,
    string? ChartDataSpecJson = null,
    Guid? SourceExamId = null,
    Guid? SourceSectionId = null,
    string? ProvenanceJson = null
);

public record ImportWritingExamsRequest(
    List<ImportWritingExamItem> Exams
);

