using System.Data;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;
using speaking_service.Contracts;
using speaking_service.Domains.Entities;
using speaking_service.Features.Services.Helper;
using speaking_service.Infrastructure.Persistence;

namespace speaking_service.Features.Services.Admin;


public interface IAdminService
{
    Task<IResult> CreateExam(CreateSpeakingExamRequest request, CancellationToken token);
    Task<IResult> UpdateExam(Guid examId, UpdateSpeakingExamRequest request, CancellationToken token);
    Task<IResult> DeleteExam(Guid examId, CancellationToken token);
    Task<IResult> GetAllExams(CancellationToken token);
    Task<IResult> ImportExams(ImportSpeakingExamsRequest request, CancellationToken token);
}

public class AdminService : IAdminService
{
    private readonly IUserContext _user;
    private readonly SpeakingDbContext _context;

    public AdminService(
        IUserContext user,
        SpeakingDbContext context
    )
    {
        _user = user;
        _context = context;
    }

    public async Task<IResult> CreateExam(CreateSpeakingExamRequest request, CancellationToken token)
    {
        ValidateExamType(request.ExamType);
        var newExam = new SpeakingExam
        {
            Title = request.Title,
            TaskText = request.TaskText,
            ExamType = request.ExamType,
            Level = request.Level,
            CreatedAt = DateTime.UtcNow,
            Tags = request.Tag,
            ImageUrl = request.ImageUrl ?? string.Empty,
            CreatedBy = _user.UserId,
        };
        _context.SpeakingExams.Add(newExam);
        await _context.SaveChangesAsync(token);
        return Results.Ok(new ApiResultDto(true, "Created exam successfully",
            new { newExam.Id, newExam.Title, newExam.CreatedBy }));
    }

    public async Task<IResult> UpdateExam(Guid examId, UpdateSpeakingExamRequest request, CancellationToken token)
    {
        ValidateExamType(request.ExamType);
        var exam = await _context.SpeakingExams.FirstOrDefaultAsync(x => x.Id == examId, token);
        if (exam is null)
            return Results.NotFound(new ApiResultDto(false, "Exam not found", new { examId }));

        exam.Title = request.Title;
        exam.TaskText = request.TaskText;
        exam.ExamType = request.ExamType;
        exam.Level = request.Level;
        exam.Tags = request.Tag;
        if (request.ImageUrl is not null)
            exam.ImageUrl = request.ImageUrl;

        await _context.SaveChangesAsync(token);
        return Results.Ok(new ApiResultDto(true, "Updated exam successfully", new { exam.Id, exam.Title }));
    }

    public async Task<IResult> GetAllExams(CancellationToken token)
    {
        var rows = await _context.SpeakingExams.AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new
            {
                x.Id, x.Title, x.TaskText, x.ExamType, x.Level, x.Tags, x.ImageUrl,
                x.CreatedAt, x.CreatedBy,
                AttemptCount = x.SpeakingSubmissions.Count()
            })
            .ToListAsync(token);

        var exams = rows.Select(x => SpeakingCatalogMapper.ToResponse(
            x.Id, x.Title, x.TaskText, x.ExamType, x.Level, x.Tags,
            x.ImageUrl, x.CreatedAt, x.CreatedBy, x.AttemptCount)).ToList();

        return Results.Ok(new ApiResultDto(true, "Fetched all speaking exams", exams));
    }

    public async Task<IResult> DeleteExam(Guid examId, CancellationToken token)
    {
        var exam = await _context.SpeakingExams.FirstOrDefaultAsync(x => x.Id == examId, token);
        if (exam is null)
            return Results.NotFound(new ApiResultDto(false, "Exam not found", new { examId }));

        var hasSubmission = await _context.SpeakingSubmissions.AnyAsync(x => x.ExamId == examId, token);
        if (hasSubmission)
            return Results.BadRequest(new ApiResultDto(false, "Cannot delete exam with existing submissions",
                new { examId }));

        _context.SpeakingExams.Remove(exam);
        await _context.SaveChangesAsync(token);

        return Results.Ok(new ApiResultDto(true, "Deleted exam successfully", new { exam.Id }));
    }

    public async Task<IResult> ImportExams(ImportSpeakingExamsRequest request, CancellationToken token)
    {
        var items = request.Exams is { Count: > 0 }
            ? request.Exams
            : (!string.IsNullOrWhiteSpace(request.Title) && !string.IsNullOrWhiteSpace(request.TaskText)
                ? [new ImportSpeakingExamItem(
                    request.Title!,
                    request.TaskText!,
                    request.ExamType ?? SpeakingCategory.SPEAKING_PART1,
                    request.Level ?? "B1",
                    request.Tag,
                    request.ImageUrl,
                    request.SourceArtifactSha256)]
                : []);

        if (items.Count == 0)
            return Results.BadRequest(new ApiResultDto(false, "Provide at least one speaking exam item to import.", new { }));

        var imported = new List<object>();
        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Title) || string.IsNullOrWhiteSpace(item.TaskText))
                return Results.BadRequest(new ApiResultDto(false, "Each speaking exam requires Title and TaskText.", new { }));

            ValidateExamType(item.ExamType);

            SpeakingExam? existing = null;
            if (!string.IsNullOrWhiteSpace(item.SourceArtifactSha256))
            {
                existing = await _context.SpeakingExams
                    .FirstOrDefaultAsync(x => x.SourceArtifactSha256 == item.SourceArtifactSha256, token);
            }

            if (existing is not null)
            {
                existing.Title = item.Title.Trim();
                existing.TaskText = item.TaskText.Trim();
                existing.ExamType = item.ExamType;
                existing.Level = item.Level ?? existing.Level;
                existing.Tags = item.Tag ?? existing.Tags;
                if (!string.IsNullOrWhiteSpace(item.ImageUrl))
                    existing.ImageUrl = item.ImageUrl;
                imported.Add(new { existing.Id, existing.Title, action = "updated", existing.SourceArtifactSha256 });
            }
            else
            {
                var created = new SpeakingExam
                {
                    Title = item.Title.Trim(),
                    TaskText = item.TaskText.Trim(),
                    ExamType = item.ExamType,
                    Level = item.Level ?? "B1",
                    Tags = item.Tag,
                    ImageUrl = item.ImageUrl ?? string.Empty,
                    SourceArtifactSha256 = item.SourceArtifactSha256,
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = _user.UserId,
                };
                _context.SpeakingExams.Add(created);
                imported.Add(new { created.Id, created.Title, action = "created", created.SourceArtifactSha256 });
            }
        }

        await _context.SaveChangesAsync(token);
        return Results.Ok(new ApiResultDto(true, $"Imported {imported.Count} speaking exam(s).", new { count = imported.Count, items = imported }));
    }

    private static void ValidateExamType(SpeakingCategory examType)
    {
        if (!(examType == SpeakingCategory.TOEIC
              || examType == SpeakingCategory.SPEAKING_PART1
              || examType == SpeakingCategory.SPEAKING_PART3
              || examType == SpeakingCategory.SPEAKING_PART2))
            throw new InvalidExpressionException("Exam type must be TOEIC(0), SPEAKING_PART1(1), SPEAKING_PART2(2), or SPEAKING_PART3(3)");
    }
}
