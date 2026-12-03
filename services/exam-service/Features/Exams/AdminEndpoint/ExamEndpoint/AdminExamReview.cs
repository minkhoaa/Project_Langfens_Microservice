using exam_service.Domains.Entities;
using exam_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;

namespace exam_service.Features.Exams.AdminEndpoint.ExamEndpoint;

internal static class AdminExamReview
{
    public static Task<IResult> ApproveAsync(Guid id, ExamDbContext db, CancellationToken ct) =>
        ExamRevision.WriteAsync(db, async () =>
        {
            var exam = await db.Exams.SingleOrDefaultAsync(e => e.Id == id, ct);
            if (exam == null) return Results.NotFound();
            var revision = await ExamRevision.ComputeExamRevisionHashAsync(db, id, ct);
            exam.ApprovedRevisionSha256 = revision;
            await db.SaveChangesAsync(ct);
            return Results.Ok(Status(exam, revision));
        }, ct);

    public static Task<IResult> ReviewStatusAsync(Guid id, ExamDbContext db, CancellationToken ct) =>
        ExamRevision.WriteAsync(db, async () =>
        {
            var exam = await db.Exams.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, ct);
            if (exam == null) return Results.NotFound();
            var revision = await ExamRevision.ComputeExamRevisionHashAsync(db, id, ct);
            return Results.Ok(Status(exam, revision));
        }, ct);

    public static IResult ApprovalRequired() =>
        Results.Conflict(new ApiResultDto(false, "Save changes and approve the current revision before publishing.", null!));

    public static object Summary(Exam exam) => new
    {
        exam.Id, exam.Slug, exam.Title, exam.DescriptionMd, exam.Category,
        exam.Level, exam.Status, exam.DurationMin, exam.ImageUrl, exam.ArtifactSha256
    };

    private static object Status(Exam exam, string? revision) => new
    {
        Exam = Summary(exam),
        ExamId = exam.Id,
        exam.Status,
        exam.SourceRunId,
        exam.ArtifactSha256,
        exam.ApprovedRevisionSha256,
        CurrentRevisionSha256 = revision,
        IsApproved = revision != null && exam.ApprovedRevisionSha256 == revision
    };
}
