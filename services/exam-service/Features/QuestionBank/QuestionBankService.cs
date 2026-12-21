using exam_service.Application.Common;
using exam_service.Contracts.Exams;
using exam_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts.Exam.Enums;
using Shared.ExamDto.Contracts;

namespace exam_service.Features.QuestionBank;

public record QuestionTypeDto(string Type, int Count, string Label = "", int ExamCount = 0);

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
    Task<IResult> GetExamByQuestionTypes(string? type, int page, int pageSize, CancellationToken token, string? skill = null);
}

public class QuestionBankService(ExamDbContext context) : IQuestionBankService
{
    public async Task<IResult> GetQuestionTypes(string? skill, CancellationToken token)
    {
        var query = context.ExamQuestions.AsNoTracking()
            .Where(q => q.Section.Exam.Status == ExamStatus.Published && q.Section.Exam.VisibilityScope != "PRIVATE_LEARNER");

        if (!string.IsNullOrEmpty(skill))
            query = query.Where(q => q.Skill.ToUpper() == skill.ToUpper());

        var perExamType = await query
            .GroupBy(q => new { q.Type, q.Section.ExamId })
            .Select(g => new { g.Key.Type, g.Key.ExamId, Count = g.Count() })
            .ToListAsync(token);

        var types = perExamType
            .GroupBy(x => x.Type, StringComparer.OrdinalIgnoreCase)
            .Select(g => new QuestionTypeDto(
                g.First().Type,
                g.Sum(x => x.Count),
                ExamCatalogMapper.FormatQuestionTypeLabel(g.First().Type),
                g.Select(x => x.ExamId).Distinct().Count()))
            .OrderByDescending(x => x.Count)
            .ToList();

        return Results.Ok(new ApiResultDto(true, "Question types fetched", types));
    }

    public async Task<IResult> GetExamByQuestionTypes(string? type, int page, int pageSize, CancellationToken token, string? skill = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = context.Exams.AsNoTracking()
            .Where(e => e.Status == ExamStatus.Published && e.VisibilityScope != "PRIVATE_LEARNER");

        if (!string.IsNullOrWhiteSpace(type))
        {
            var typeList = type.Split(',')
                .Select(t => t.Trim().ToUpper())
                .Where(t => !string.IsNullOrEmpty(t))
                .ToList();

            if (typeList.Count > 0)
            {
                query = query.Where(e =>
                    e.Sections.Any(s => s.Questions.Any(q => typeList.Contains(q.Type.ToUpper()))));
            }
        }

        var hasSkillFilter = !string.IsNullOrWhiteSpace(skill);
        var ordered = query.OrderByDescending(e => e.UpdatedAt ?? e.CreatedAt);
        var pagedQuery = hasSkillFilter
            ? ordered
            : ordered.Skip((page - 1) * pageSize).Take(pageSize);

        var rows = await ExamCatalogMapper.LoadCatalogRowsAsync(context, pagedQuery, token);
        IEnumerable<Dto_Public.PublicExamRecord> mapped = rows.Select(ExamCatalogMapper.ToPublicExamRecord);
        if (hasSkillFilter)
        {
            var targetSkill = skill!.Trim();
            mapped = mapped
                .Where(r => string.Equals(r.Skill, targetSkill, StringComparison.OrdinalIgnoreCase))
                .Skip((page - 1) * pageSize)
                .Take(pageSize);
        }

        return Results.Ok(new ApiResultDto(true, "Fetched successfully", mapped.ToList()));
    }

    public async Task<IResult> GetQuestionsByType(string type, string? skill, int page, int pageSize, CancellationToken token)
    {
        pageSize = Math.Clamp(pageSize, 1, 50);
        page = Math.Max(1, page);
        
        var query = context.ExamQuestions.AsNoTracking()
            .Include(q => q.Options)
            .Include(q => q.Section)
            .ThenInclude(s => s.Exam)
            .Where(q => q.Section.Exam.Status == ExamStatus.Published && q.Section.Exam.VisibilityScope != "PRIVATE_LEARNER")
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

