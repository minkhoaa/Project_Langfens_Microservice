using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Shared.ExamDto.Contracts;
using writing_service.Contracts;
using writing_service.Domains.Entities;
using writing_service.Features.Helper;
using writing_service.Features.Service.User;
using writing_service.Infrastructure.Persistence;

namespace writing_service.Features.Service.Admin;

public interface IAdminService
{
    Task<IResult> CreateExam(CreateExamRequest request, CancellationToken token);
    Task<IResult> UpdateExam(Guid examId, UpdateExamRequest request, CancellationToken token);
    Task<IResult> DeleteExam(Guid examId, CancellationToken token);
    Task<IResult> GetAllExams(CancellationToken token);
    Task<IResult> ImportExams(ImportWritingExamsRequest request, CancellationToken token);
}

public class AdminService : IAdminService
{
    private readonly IUserContext _user;
    private readonly WritingDbContext _context;

    public AdminService(
        IUserContext user,
        WritingDbContext context
    )
    {

        _user = user;
        _context = context;
    }

    public async Task<IResult> CreateExam(CreateExamRequest request, CancellationToken token)
    {
        ValidateExamType(request.ExamType);
        var newExam = new WritingExam
        {
            Title = request.Title,
            TaskText = request.TaskText,
            Slug = request.Slug,
            ExamType = request.ExamType,
            Level = request.Level,
            CreatedAt = DateTime.UtcNow,
            Tags = request.Tag,
            ImageUrl = request.ImageUrl,
            ModelAnswers = request.ModelAnswers,
            CreatedBy = _user.UserId,
            SourceExamId = request.SourceExamId,
            SourceSectionId = request.SourceSectionId,
            ChartDescription = request.ChartDescription,
            ChartDataSpecJson = request.ChartDataSpecJson
        };
        _context.WritingExams.Add(newExam);
        await _context.SaveChangesAsync(token);
        return Results.Ok(new ApiResultDto(true, "Created exam successfully",
            new { newExam.Id, newExam.Title, newExam.CreatedBy, newExam.SourceExamId, newExam.SourceSectionId }));
    }

    public async Task<IResult> UpdateExam(Guid examId, UpdateExamRequest request, CancellationToken token)
    {
        ValidateExamType(request.ExamType);
        var exam = await _context.WritingExams.FirstOrDefaultAsync(x => x.Id == examId, token);
        if (exam is null)
            return Results.NotFound(new ApiResultDto(false, "Exam not found", new { examId }));

        exam.Title = request.Title;
        exam.Slug = request.Slug;
        exam.TaskText = request.TaskText;
        exam.ExamType = request.ExamType;
        exam.Level = request.Level;
        exam.Tags = request.Tag;
        exam.ModelAnswers = request.ModelAnswers;
        exam.ImageUrl = request.ImageUrl;
        exam.SourceExamId = request.SourceExamId;
        exam.SourceSectionId = request.SourceSectionId;
        exam.ChartDescription = request.ChartDescription;
        exam.ChartDataSpecJson = request.ChartDataSpecJson;
        await _context.SaveChangesAsync(token);
        return Results.Ok(new ApiResultDto(true, "Updated exam successfully", new { exam.Id, exam.Title, exam.SourceExamId }));
    }

    public async Task<IResult> GetAllExams(CancellationToken token)
    {
        var exams = await _context.WritingExams.AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new WritingExamResponse(x.Id, x.Title, x.Slug, x.TaskText, x.ExamType, x.Level, x.Tags,
                x.ModelAnswers, x.ImageUrl, x.CreatedAt, x.CreatedBy, x.SourceExamId, x.SourceSectionId,
                0, 40, 250, 2, "Task 2", "ACADEMIC", "Langfens Original", "Academic Essay", null,
                x.ChartDescription, x.ChartDataSpecJson))
            .ToListAsync(token);

        return Results.Ok(new ApiResultDto(true, "Fetched all writing exams", exams));
    }

    public async Task<IResult> ImportExams(ImportWritingExamsRequest request, CancellationToken token)
    {
        if (request.Exams is null || request.Exams.Count == 0)
            return Results.BadRequest(new ApiResultDto(false, "At least one exam item is required", null!));

        var imported = new List<object>();
        foreach (var item in request.Exams)
        {
            if (string.IsNullOrWhiteSpace(item.Title) || string.IsNullOrWhiteSpace(item.TaskText))
                return Results.BadRequest(new ApiResultDto(false, "Title and TaskText are required for every imported exam", null!));

            var examType = item.ExamType;
            if (!string.IsNullOrWhiteSpace(item.TaskType))
            {
                examType = item.TaskType.Trim().ToUpperInvariant() switch
                {
                    "TASK_1" or "WRITING_TASK1" => WritingCategory.WRITING_TASK1,
                    "TASK_2" or "WRITING_TASK2" => WritingCategory.WRITING_TASK2,
                    "TOEIC" => WritingCategory.TOEIC,
                    _ => item.ExamType
                };
            }
            ValidateExamType(examType);

            var slug = string.IsNullOrWhiteSpace(item.Slug)
                ? $"rq2-{Guid.NewGuid():N}"[..20]
                : item.Slug.Trim();

            var existing = await _context.WritingExams.FirstOrDefaultAsync(x => x.Slug == slug, token);
            if (existing is not null)
            {
                existing.Title = item.Title.Trim();
                existing.TaskText = item.TaskText.Trim();
                existing.ExamType = examType;
                existing.Level = item.Level ?? existing.Level;
                existing.Tags = item.Tag ?? existing.Tags;
                existing.ModelAnswers = item.ModelAnswers ?? existing.ModelAnswers;
                existing.ImageUrl = item.ImageUrl ?? existing.ImageUrl;
                existing.SourceExamId = item.SourceExamId ?? existing.SourceExamId;
                existing.SourceSectionId = item.SourceSectionId ?? existing.SourceSectionId;
                existing.ChartDescription = item.ChartDescription ?? existing.ChartDescription;
                existing.ChartDataSpecJson = item.ChartDataSpecJson ?? existing.ChartDataSpecJson;
                existing.ProvenanceJson = item.ProvenanceJson ?? existing.ProvenanceJson;
                imported.Add(new { existing.Id, existing.Slug, status = "updated" });
            }
            else
            {
                var created = new WritingExam
                {
                    Title = item.Title.Trim(),
                    Slug = slug,
                    TaskText = item.TaskText.Trim(),
                    ExamType = examType,
                    Level = item.Level ?? "B2",
                    Tags = item.Tag,
                    ModelAnswers = item.ModelAnswers,
                    ImageUrl = item.ImageUrl ?? string.Empty,
                    SourceExamId = item.SourceExamId,
                    SourceSectionId = item.SourceSectionId,
                    ChartDescription = item.ChartDescription,
                    ChartDataSpecJson = item.ChartDataSpecJson,
                    ProvenanceJson = item.ProvenanceJson,
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = _user.UserId,
                };
                _context.WritingExams.Add(created);
                imported.Add(new { created.Id, created.Slug, status = "created" });
            }
        }

        await _context.SaveChangesAsync(token);
        return Results.Ok(new ApiResultDto(true, $"Imported {imported.Count} writing exam(s)", new { count = imported.Count, items = imported }));
    }

    public async Task<IResult> DeleteExam(Guid examId, CancellationToken token)
    {
        var exam = await _context.WritingExams.FirstOrDefaultAsync(x => x.Id == examId, token);
        if (exam is null)
            return Results.NotFound(new ApiResultDto(false, "Exam not found", new { examId }));

        var hasSubmission = await _context.WritingSubmissions.AnyAsync(x => x.ExamId == examId, token);
        if (hasSubmission)
            return Results.BadRequest(new ApiResultDto(false, "Cannot delete exam with existing submissions",
                new { examId }));

        _context.WritingExams.Remove(exam);
        await _context.SaveChangesAsync(token);

        return Results.Ok(new ApiResultDto(true, "Deleted exam successfully", new { exam.Id }));
    }

    private static void ValidateExamType(WritingCategory examType)
    {
        if (!(examType == WritingCategory.TOEIC
              || examType == WritingCategory.WRITING_TASK1
              || examType == WritingCategory.WRITING_TASK2))
            throw new InvalidExpressionException("Exam type is 0, 1 ,2");
    }
}
