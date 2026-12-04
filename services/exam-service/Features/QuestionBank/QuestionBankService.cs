using exam_service.Contracts.Exams;
using exam_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts.Exam.Enums;
using Shared.ExamDto.Contracts;

namespace exam_service.Features.QuestionBank;

public record QuestionTypeDto(string Type, int Count);

public record QuestionBankItemDto(
    Guid Id,
    int Idx,
    string Type,
    string Skill,
    int Difficulty,
    string? PromptMd,
    string? ExplanationMd,
    Guid SectionId,
    string SectionTitle,
    Guid ExamId,
    string ExamTitle,
    List<OptionDto> Options,
    Dictionary<string, string[]?>? MatchPairs,
    Dictionary<string, string[]?>? BlankAcceptTexts,
    Dictionary<string, string[]?>? BlankAcceptRegex,
    List<string>? OrderCorrects,
    List<string>? ShortAnswerAcceptTexts,
    List<string>? ShortAnswerAcceptRegex
);

public record OptionDto(Guid Id, string Text, bool? IsCorrect, int Idx);

public record QuestionBankResponse(
    List<QuestionBankItemDto> Items,
    int TotalCount,
    int Page,
    int PageSize
);

public interface IQuestionBankService
{
    Task<IResult> GetQuestionTypes(string? skill, CancellationToken token);
    Task<IResult> GetQuestionsByType(string type, string? skill, int page, int pageSize, CancellationToken token);
    Task<IResult> GetExamByQuestionTypes(string? type, int page, int pageSize, CancellationToken token);
}

public class QuestionBankService(ExamDbContext context) : IQuestionBankService
{
    public async Task<IResult> GetQuestionTypes(string? skill, CancellationToken token)
    {
        var query = context.ExamQuestions.AsNoTracking()
            .Where(q => q.Section.Exam.Status == ExamStatus.Published);

        if (!string.IsNullOrEmpty(skill))
            query = query.Where(q => q.Skill.ToUpper() == skill.ToUpper());
        
        var types = await query
            .GroupBy(q => q.Type)
            .Select(g => new { Type = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .Select(x => new QuestionTypeDto(x.Type, x.Count))
            .ToListAsync(token);

        return Results.Ok(new ApiResultDto(true, "Question types fetched", types));
    }
    public async Task<IResult> GetExamByQuestionTypes(string? type, int page, int pageSize, CancellationToken token)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var exams = await context.Exams.AsNoTracking()
            .Where(e => e.Status == ExamStatus.Published)
            .Where(e => context.ExamQuestions.Any(q => q.Section.ExamId == e.Id && q.Type == type))
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(k => new Dto_Public.PublicExamRecord(
                k.Id, k.Slug, k.Title, k.Category, k.Level, k.DurationMin,
                k.UpdatedAt, k.ImageUrl!,
                k.Sections.SelectMany(s => s.Questions.Select(q => q.Type))
                    .Distinct().ToList()
            )).ToListAsync(token);
        return Results.Ok(new ApiResultDto(true, "Fetched successfully", exams));
    }

    public async Task<IResult> GetQuestionsByType(string type, string? skill, int page, int pageSize, CancellationToken token)
    {
        pageSize = Math.Clamp(pageSize, 1, 50);
        page = Math.Max(1, page);
        
        var query = context.ExamQuestions.AsNoTracking()
            .Include(q => q.Options)
            .Include(q => q.Section)
            .ThenInclude(s => s.Exam)
            .Where(q => q.Section.Exam.Status == ExamStatus.Published)
            .Where(q => q.Type.ToUpper() == type.ToUpper());
        
        if (!string.IsNullOrEmpty(skill))
            query = query.Where(q => q.Skill.ToUpper() == skill.ToUpper());
        
        var totalCount = await query.CountAsync(token);
        
        var items = await query
            .OrderBy(q => q.Section.Exam.Title)
            .ThenBy(q => q.Idx)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(q => new QuestionBankItemDto(
                q.Id,
                q.Idx,
                q.Type,
                q.Skill,
                q.Difficulty,
                q.PromptMd,
                null,
                q.SectionId,
                q.Section.Title ?? "",
                q.Section.ExamId,
                q.Section.Exam.Title,
                q.Options.OrderBy(o => o.Idx).Select(o => new OptionDto(o.Id, o.ContentMd, null, o.Idx)).ToList(),
                null,
                null,
                null,
                null,
                null,
                null
            ))
            .ToListAsync(token);
        
        return Results.Ok(new ApiResultDto(true, "Questions fetched", new QuestionBankResponse(items, totalCount, page, pageSize)));
    }
}

