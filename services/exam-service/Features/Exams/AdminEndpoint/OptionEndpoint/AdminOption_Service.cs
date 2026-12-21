using exam_service.Features.Exams.AdminEndpoint.ExamEndpoint;
using exam_service.Contracts.Exams;
using exam_service.Domains.Entities;
using exam_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;

namespace exam_service.Features.Exams.AdminEndpoint.OptionEndpoint;

public interface IAdminOptionService
{
    public Task<IResult> AddAsync(DtoAdmin.AdminOptionUpsert dto, CancellationToken token);
    public Task<IResult> UpdateAsync(Guid id, DtoAdmin.AdminOptionUpdate dto, CancellationToken token);
    public Task<IResult> DeleteAsync(Guid id, CancellationToken token);

    Task<IResult> GetByQuestionIdAsync(Guid questionId, CancellationToken token);
}

public class AdminOptionService(ExamDbContext db) : IAdminOptionService
{
    public Task<IResult> AddAsync(DtoAdmin.AdminOptionUpsert dto, CancellationToken token) =>
        ExamRevision.WriteAsync(db, async () =>
        {
            var examId = await Owner(dto.QuestionId, token);
            if (examId == null) return Results.NotFound(new ApiResultDto(false, "Question not found", null!));

            var maxIdx = await db.ExamOptions.AsNoTracking().Where(x => x.QuestionId == dto.QuestionId)
                .Select(x => (int?)x.Idx).MaxAsync(token) ?? 0;
            var desired = Math.Clamp(dto.Idx ?? maxIdx + 1, 1, maxIdx + 1);
            if (desired <= maxIdx)
            {
                var shifted = await db.ExamOptions.Where(x => x.QuestionId == dto.QuestionId && x.Idx >= desired).ToListAsync(token);
                foreach (var option in shifted) option.Idx++;
            }

            var newOption = new ExamOption
            {
                QuestionId = dto.QuestionId, Idx = desired, IsCorrect = dto.IsCorrect,
                ContentMd = dto.ContentMd, ImageUrl = dto.ImageUrl, AltText = dto.AltText
            };
            db.ExamOptions.Add(newOption);
            await ExamRevision.InvalidateAsync(db, token, examId.Value);
            await db.SaveChangesAsync(token);
            return Results.Ok(new ApiResultDto(true, "Added option successfully", newOption));
        }, token);

    public Task<IResult> UpdateAsync(Guid id, DtoAdmin.AdminOptionUpdate dto, CancellationToken token) =>
        ExamRevision.WriteAsync(db, async () =>
        {
            var option = await db.ExamOptions.SingleOrDefaultAsync(x => x.Id == id, token);
            if (option == null) return Results.Ok(new ApiResultDto(true, "Updated 0 row", null!));
            var previousExam = await Owner(option.QuestionId, token);
            var examId = dto.QuestionId == option.QuestionId ? previousExam : await Owner(dto.QuestionId, token);
            if (previousExam == null || examId == null)
                return Results.BadRequest(new ApiResultDto(false, "Question not found", null!));

            option.QuestionId = dto.QuestionId;
            option.Idx = dto.Idx ?? option.Idx;
            option.ContentMd = dto.ContentMd;
            option.IsCorrect = dto.IsCorrect;
            option.ImageUrl = dto.ImageUrl;
            option.AltText = dto.AltText;
            await ExamRevision.InvalidateAsync(db, token, previousExam.Value, examId.Value);
            await db.SaveChangesAsync(token);
            return Results.Ok(new ApiResultDto(true, "Updated 1 row", null!));
        }, token);

    public Task<IResult> DeleteAsync(Guid id, CancellationToken token) =>
        ExamRevision.WriteAsync(db, async () =>
        {
            var option = await db.ExamOptions.SingleOrDefaultAsync(x => x.Id == id, token);
            if (option == null) return Results.Ok(new ApiResultDto(true, "Deleted 0 row", null!));
            var examId = await Owner(option.QuestionId, token);
            db.ExamOptions.Remove(option);
            if (examId.HasValue) await ExamRevision.InvalidateAsync(db, token, examId.Value);
            await db.SaveChangesAsync(token);
            return Results.Ok(new ApiResultDto(true, "Deleted 1 row", null!));
        }, token);

    private Task<Guid?> Owner(Guid questionId, CancellationToken token) =>
        db.ExamQuestions.Where(q => q.Id == questionId).Select(q => (Guid?)q.Section.ExamId).SingleOrDefaultAsync(token);

    public async Task<IResult> GetByQuestionIdAsync(Guid questionId, CancellationToken token)
    {
        var options = await db.ExamOptions.AsNoTracking()
            .Where(o => o.QuestionId == questionId)
            .OrderBy(o => o.Idx)
            .Select(o => new
            {
                o.Id,
                o.QuestionId,
                o.Idx,
                o.ContentMd,
                o.IsCorrect,
                o.ImageUrl,
                o.AltText
            })
            .ToListAsync(token);

        return Results.Ok(new ApiResultDto(true, "Success", options));
    }
}
