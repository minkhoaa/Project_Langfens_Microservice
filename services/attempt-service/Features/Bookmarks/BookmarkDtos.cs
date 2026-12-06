namespace attempt_service.Features.Bookmarks;

public record BookmarkDto(
    Guid Id,
    Guid QuestionId,
    Guid? AttemptId,
    string? QuestionContent,
    string? QuestionType,
    string? Skill,
    string? Note,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    string? AttemptStatus = null,
    string? ExamTitle = null
);

public record CreateBookmarkRequest(
    Guid QuestionId,
    Guid? AttemptId,
    string? QuestionContent,
    string? Skill,
    string? QuestionType,
    string? Note
);

public record BookmarkListResponse(
    List<BookmarkDto> Items,
    int Total,
    int Page,
    int PageSize
);
