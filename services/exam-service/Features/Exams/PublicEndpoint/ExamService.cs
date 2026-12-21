using exam_service.Application.Common;
using exam_service.Contracts.Exams;
using exam_service.Infrastructure.Persistence;
using exam_service.Domains.Entities;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Exam.Enums;

namespace exam_service.Features.Exams.PublicEndpoint;

public interface IExamService
{
    // public
    Task<IResult> ListPublishedAsync(
        string? category,
        string? level,
        string? questionTypes,
        int page,
        int pageSize,
        CancellationToken cancellationToken,
        string? skill = null,
        string? examMode = null,
        int? partNumber = null,
        string? track = null,
        string? source = null,
        string? search = null);

    Task<IResult> GetBySlugAsync(string slug, CancellationToken cancellationToken);
}

public class ExamService : IExamService
{
    private readonly ExamDbContext _context;
    private readonly ILogger<ExamService> _logger;

    public ExamService(ExamDbContext context, ILogger<ExamService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<IResult> ListPublishedAsync(
        string? category,
        string? level,
        string? questionTypes,
        int page,
        int pageSize,
        CancellationToken cancellationToken,
        string? skill = null,
        string? examMode = null,
        int? partNumber = null,
        string? track = null,
        string? source = null,
        string? search = null)
    {
        try
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 100);

            var exams = _context.Exams.AsNoTracking()
                .Where(x => x.Status == ExamStatus.Published && x.VisibilityScope != "PRIVATE_LEARNER");

            if (!string.IsNullOrWhiteSpace(category))
                exams = exams.Where(x => x.Category == category);
            if (!string.IsNullOrWhiteSpace(level))
                exams = exams.Where(x => x.Level == level);

            // Filter by question types if provided (comma-separated)
            if (!string.IsNullOrWhiteSpace(questionTypes))
            {
                var typeList = questionTypes.Split(',')
                    .Select(t => t.Trim().ToUpper())
                    .Where(t => !string.IsNullOrEmpty(t))
                    .ToList();

                if (typeList.Count > 0)
                {
                    exams = exams.Where(e =>
                        e.Sections.Any(s => s.Questions.Any(q => typeList.Contains(q.Type.ToUpper()))));
                }
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var needle = search.Trim().ToLower();
                exams = exams.Where(e =>
                    e.Title.ToLower().Contains(needle) ||
                    (e.DescriptionMd != null && e.DescriptionMd.ToLower().Contains(needle)));
            }

            var hasComputedFilters =
                !string.IsNullOrWhiteSpace(skill) ||
                !string.IsNullOrWhiteSpace(examMode) ||
                partNumber.HasValue ||
                !string.IsNullOrWhiteSpace(track) ||
                !string.IsNullOrWhiteSpace(source);

            var ordered = exams.OrderByDescending(x => x.UpdatedAt ?? x.CreatedAt);
            var pagedQuery = hasComputedFilters
                ? ordered
                : ordered.Skip((page - 1) * pageSize).Take(pageSize);

            var rows = await ExamCatalogMapper.LoadCatalogRowsAsync(_context, pagedQuery, cancellationToken);
            IEnumerable<Dto_Public.PublicExamRecord> mapped = rows.Select(ExamCatalogMapper.ToPublicExamRecord);

            if (!string.IsNullOrWhiteSpace(skill))
            {
                var targetSkill = skill.Trim();
                mapped = mapped.Where(r => string.Equals(r.Skill, targetSkill, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(examMode))
            {
                var targetMode = examMode.Trim();
                mapped = mapped.Where(r => string.Equals(r.ExamMode, targetMode, StringComparison.OrdinalIgnoreCase));
            }
            if (partNumber.HasValue)
            {
                mapped = mapped.Where(r => r.PartNumber == partNumber.Value);
            }
            if (!string.IsNullOrWhiteSpace(track))
            {
                var targetTrack = track.Trim();
                mapped = mapped.Where(r => string.Equals(r.Track, targetTrack, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(source))
            {
                mapped = mapped.Where(r => ExamCatalogMapper.MatchesSource(r.SourceName, source));
            }

            var items = hasComputedFilters
                ? mapped.Skip((page - 1) * pageSize).Take(pageSize).ToList()
                : mapped.ToList();

            return Results.Ok(new ApiResultDto(true, "Success", items));
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to list published exams");
            return Results.Json(
                new ApiResultDto(false, "An unexpected error occurred.", null!),
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    public async Task<IResult> GetBySlugAsync(string slug, CancellationToken cancellationToken)
    {
        try
        {
            var exam = await _context.Exams.AsNoTracking()
                .Include(e => e.Sections).ThenInclude(s => s.Questions).ThenInclude(q => q.Options)
                .Include(e => e.Sections).ThenInclude(s => s.QuestionGroups)
                .FirstOrDefaultAsync(x => x.Slug == slug && x.Status == ExamStatus.Published && x.VisibilityScope != "PRIVATE_LEARNER", cancellationToken);
            if (exam == null) return Results.NotFound(new ApiResultDto(false, "Not found", null!));

            var resolvedSkill = ExamCatalogMapper.ResolveSkill(new ExamCatalogRow(
                exam.Id, exam.Slug, exam.Title, exam.DescriptionMd, exam.Category, exam.Level,
                exam.DurationMin, exam.UpdatedAt ?? exam.CreatedAt, exam.ImageUrl, exam.SourceRunId,
                exam.Sections.Select(s => new SectionCatalogRow(s.Idx, s.Title, !string.IsNullOrWhiteSpace(s.AudioUrl))).ToList(),
                exam.Sections.SelectMany(s => s.Questions.Select(q => new QuestionCatalogRow(q.Type, q.Skill, q.Difficulty))).ToList()));
            var resolvedImageUrl = !string.IsNullOrWhiteSpace(exam.ImageUrl)
                ? exam.ImageUrl.Trim()
                : ExamCatalogMapper.ResolveCoverImageUrl(exam.Title, exam.Slug, exam.DescriptionMd, resolvedSkill);

            var delivery = new Dto_Public.PubLicExamDetailRecord(
                exam.Id, exam.Slug, exam.Title, exam.DescriptionMd, exam.Category, exam.Level,
                exam.DurationMin, resolvedImageUrl,
                exam.Sections.OrderBy(s => s.Idx).Select(section => new Dto_Public.PublicSectionRecord(
                    section.Idx, section.Title, section.InstructionsMd, section.PassageMd,
                    section.AudioUrl, null, [],
                    ExamDeliveryLayout.Groups(section).Select(group => new Dto_Public.PublicQuestionGroupRecord(
                        group.Id, group.Idx, group.StartIdx, group.EndIdx, group.InstructionMd,
                        group.Questions.Select(MapQuestion).ToList())).ToList())).ToList());
            return Results.Ok(new ApiResultDto(true, "Success", PaperWideNormalizer.Normalize(delivery)));
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to load exam {Slug}", slug);
            return Results.Json(
                new ApiResultDto(false, "An unexpected error occurred.", null!),
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    private static Dto_Public.PublicQuestionRecord MapQuestion(ExamQuestion question) => new(
        question.Id, question.Idx, question.Type, question.Skill, question.Difficulty,
        question.PromptMd, question.ImageUrl,
        question.Options.OrderBy(o => o.Idx).Select(o => new Dto_Public.PublicOptionRecord(
            o.Idx, o.ContentMd, o.ImageUrl, o.AltText)).ToList(),
        question.WordList,
        ExamDeliveryLayout.FlowKeys(question.OrderCorrects).Select(key =>
            new Dto_Public.PublicFlowChartNode(key, key.Replace("-", " ").Trim())).ToList());
}
