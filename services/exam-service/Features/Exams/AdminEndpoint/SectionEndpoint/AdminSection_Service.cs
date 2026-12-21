using exam_service.Features.Exams.AdminEndpoint.ExamEndpoint;
using exam_service.Contracts.Exams;
using exam_service.Domains.Entities;
using exam_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;

namespace exam_service.Features.Exams.AdminEndpoint.SectionEndpoint;

public interface IAdminSectionService
{
    public Task<IResult> AddAsync(
        DtoAdmin.AdminSectionUpsert dto,
        CancellationToken token);

    public Task<IResult> UpdateAync(
        DtoAdmin.AdminSectionUpdate dto, Guid id,
        CancellationToken token);

    public Task<IResult> DeleteAsync(Guid id, CancellationToken token);

    Task<IResult> GetByExamIdAsync(Guid examId, CancellationToken token);
}

public class AdminSectionService(ExamDbContext context) : IAdminSectionService
{
    public Task<IResult> AddAsync(DtoAdmin.AdminSectionUpsert dto, CancellationToken token) =>
        ExamRevision.WriteAsync(context, async () =>
        {
            if (!await context.Exams.AnyAsync(exam => exam.Id == dto.ExamId, token))
                return Results.NotFound(new ApiResultDto(false, "Not found", null!));

            var maxIdx = await context.ExamSections.AsNoTracking().Where(x => x.ExamId == dto.ExamId)
                .Select(x => (int?)x.Idx).MaxAsync(token) ?? 0;
            var desired = Math.Clamp(dto.Idx ?? maxIdx + 1, 1, maxIdx + 1);
            if (desired <= maxIdx)
            {
                var shifted = await context.ExamSections.Where(x => x.ExamId == dto.ExamId && x.Idx >= desired).ToListAsync(token);
                foreach (var section in shifted) section.Idx++;
            }

            var sec = new ExamSection
            {
                ExamId = dto.ExamId, Idx = desired, Title = dto.Title, InstructionsMd = dto.InstructionsMd,
                PassageMd = dto.PassageMd, AudioUrl = dto.AudioUrl, TranscriptMd = dto.TranscriptMd
            };
            context.ExamSections.Add(sec);
            await ExamRevision.InvalidateAsync(context, token, dto.ExamId);
            sec.Exam.UpdatedAt = DateTime.UtcNow;
            await context.SaveChangesAsync(token);
            return Results.Ok(new ApiResultDto(true, "Added successfully", new
            {
                sec.Id, sec.ExamId, sec.Idx, sec.Title, sec.InstructionsMd, sec.PassageMd, sec.AudioUrl, sec.TranscriptMd
            }));
        }, token);

    public Task<IResult> UpdateAync(DtoAdmin.AdminSectionUpdate dto, Guid id, CancellationToken token) =>
        ExamRevision.WriteAsync(context, async () =>
        {
            var section = await context.ExamSections.SingleOrDefaultAsync(x => x.Id == id, token);
            if (section == null) return Results.Ok(new ApiResultDto(true, "Update 0", null!));
            var previousExam = section.ExamId;
            if (previousExam != dto.ExamId && !await context.Exams.AnyAsync(e => e.Id == dto.ExamId, token))
                return Results.BadRequest(new ApiResultDto(false, "Exam not found", null!));

            section.ExamId = dto.ExamId;
            section.Idx = dto.Idx ?? section.Idx;
            section.Title = dto.Title;
            section.InstructionsMd = dto.InstructionsMd;
            section.PassageMd = dto.PassageMd;
            section.AudioUrl = dto.AudioUrl;
            section.TranscriptMd = dto.TranscriptMd;
            await ExamRevision.InvalidateAsync(context, token, previousExam, dto.ExamId);
            await context.SaveChangesAsync(token);
            return Results.Ok(new ApiResultDto(true, "Update 1", null!));
        }, token);

    public Task<IResult> DeleteAsync(Guid id, CancellationToken token) =>
        ExamRevision.WriteAsync(context, async () =>
        {
            var section = await context.ExamSections.SingleOrDefaultAsync(x => x.Id == id, token);
            if (section == null) return Results.Ok(new ApiResultDto(true, "Deleted 0", null!));
            context.ExamSections.Remove(section);
            await ExamRevision.InvalidateAsync(context, token, section.ExamId);
            await context.SaveChangesAsync(token);
            return Results.Ok(new ApiResultDto(true, "Deleted 1", null!));
        }, token);

    public async Task<IResult> GetByExamIdAsync(Guid examId, CancellationToken token)
    {
        var sections = await context.ExamSections.AsNoTracking()
            .Where(s => s.ExamId == examId)
            .OrderBy(s => s.Idx)
            .Select(s => new
            {
                s.Id,
                s.ExamId,
                s.Idx,
                s.Title,
                s.InstructionsMd,
                s.PassageMd,
                s.AudioUrl,
                s.TranscriptMd
            })
            .ToListAsync(token);

        return Results.Ok(new ApiResultDto(true, "Success", sections));
    }
}
