using Shared.ExamDto.Contracts.Deck;
using Shared.ExamDto.Contracts.FlashCard;

namespace vocabulary_service.Contracts;

public class DeckDto
{
    public string Slug { get; set; } = null!; 
    public string Title { get; set; } = null!;
    public string? DescriptionMd { get; set; }
    public string? Category { get; set; } = DeckCategory.Ielts;
    public string? Status { get; set; } = FlashCardStatus.Draft;
    public DateTime CreatedAt { get; set; } 
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
 
}
public record DeckListItemDto(
    Guid Id,
    string Slug,
    string Title,
    string? Category,
    string Status,
    string? Description = null,
    int CardCount = 0
);
public record CardItemDto(Guid Id, int Idx, string FrontMd, string BackMd, string? HintMd);
public record DeckDetailDto(
    Guid Id,
    string Slug,
    string Title,
    string? DescriptionMd,
    string? Category,
    string Status
);