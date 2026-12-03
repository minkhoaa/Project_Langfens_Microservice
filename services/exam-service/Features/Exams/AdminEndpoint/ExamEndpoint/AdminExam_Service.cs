using exam_service.Application.Common;
using exam_service.Contracts.Exams;
using exam_service.Domains.Entities;
using exam_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Exam.Enums;

namespace exam_service.Features.Exams.AdminEndpoint.ExamEndpoint;

public interface IAdminExamService
{
    public Task<IResult> AddAsync(DtoAdmin.AdminExamCreate dto, CancellationToken ct = default);
    public Task<IResult> UpdateAsync(Guid id, DtoAdmin.AdminExamUpdate dto, CancellationToken ct = default);
    public Task<IResult> DeleteAsync(Guid id, CancellationToken ct = default);
    public Task<IResult> ListAllAsync(CancellationToken ct = default);
}

public sealed class AdminExamService(ExamDbContext db) : IAdminExamService
{
    public async Task<IResult> AddAsync(DtoAdmin.AdminExamCreate dto, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(dto.Title))
            return Results.BadRequest(new ApiResultDto(false, "Title is required", null!));

        var baseSlug = string.IsNullOrWhiteSpace(dto.Slug) ? SlugHelper.ToSlug(dto.Title) : SlugHelper.ToSlug(dto.Slug);
        if (string.IsNullOrWhiteSpace(baseSlug))
            return Results.BadRequest(new ApiResultDto(false, "Cannot generate slug", null!));

        var slug = await SlugHelper.MakeUniqueSlugAsync(db, baseSlug, ct);
        var now = DateTime.UtcNow;

        var exam = new Exam
        {
            Slug = slug,
            Title = dto.Title,
            DescriptionMd = dto.DescriptionMd,
            Category = dto.Category,
            Level = dto.Level,
            Status = ExamStatus.Draft,
            DurationMin = dto.DurationMin,
            CreatedAt = now,
            UpdatedAt = now,
            ImageUrl = dto.ImageUrl
        };

        db.Exams.Add(exam);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new ApiResultDto(true, "Create successfully", exam));
    }

    public Task<IResult> UpdateAsync(Guid id, DtoAdmin.AdminExamUpdate dto, CancellationToken ct = default) =>
        ExamRevision.WriteAsync(db, async () =>
        {
            var exam = await db.Exams.SingleOrDefaultAsync(e => e.Id == id, ct);
            if (exam == null) return Results.Ok(new ApiResultDto(true, "Affected 0 rows", null!));

            var contentChanged = exam.Title != dto.Title || exam.DescriptionMd != dto.DescriptionMd
                || exam.Category != dto.Category || exam.Level != dto.Level
                || exam.DurationMin != dto.DurationMin || exam.ImageUrl != dto.ImageUrl;
            if (dto.Status == ExamStatus.Published && ExamRevision.IsImported(exam))
            {
                if (contentChanged || exam.ApprovedRevisionSha256 == null
                    || exam.ApprovedRevisionSha256 != await ExamRevision.ComputeExamRevisionHashAsync(db, id, ct))
                    return AdminExamReview.ApprovalRequired();
            }

            exam.Title = dto.Title;
            exam.DescriptionMd = dto.DescriptionMd;
            exam.Category = dto.Category;
            exam.Level = dto.Level;
            exam.DurationMin = dto.DurationMin;
            exam.Status = dto.Status;
            exam.ImageUrl = dto.ImageUrl;
            exam.UpdatedAt = DateTime.UtcNow;
            if (contentChanged) exam.ApprovedRevisionSha256 = null;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new ApiResultDto(true, "Affected 1 rows", null!));
        }, ct);

    public async Task<IResult> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var affected = await db.Exams.Where(e => e.Id == id).ExecuteDeleteAsync(ct);
        return Results.Ok(new ApiResultDto(true, $"Deleted {affected}", null!));
    }

    public async Task<IResult> ListAllAsync(CancellationToken ct = default)
    {
        var exams = await db.Exams.AsNoTracking()
            .OrderByDescending(x => x.UpdatedAt ?? x.CreatedAt)
            .Select(x => new
            {
                x.Id,
                x.Slug,
                x.Title,
                x.Category,
                x.Level,
                x.Status,
                x.DurationMin,
                x.CreatedAt,
                x.UpdatedAt
            })
            .ToListAsync(ct);

        return Results.Ok(new ApiResultDto(true, "Fetched all exams", exams));
    }
}
