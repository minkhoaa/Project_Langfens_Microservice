using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Shared.Security.Roles;
using writing_service.Contracts;
using writing_service.Features.Service.Admin;
using writing_service.Features.Service.User;
using writing_service.Features.Helper;
using writing_service.Infrastructure.Persistence;

namespace writing_service.Features.Handler;

public static class WritingHandler
{
    private static WritingSubmissionRequest WithIdempotencyKey(HttpContext httpContext, WritingSubmissionRequest request)
    {
        if (request.RequestId is { } existing && existing != Guid.Empty)
            return request;
        var raw = httpContext.Request.Headers["Idempotency-Key"].FirstOrDefault();
        return Guid.TryParse(raw, out var parsed) && parsed != Guid.Empty
            ? request with { RequestId = parsed }
            : request;
    }

    public static Task<IResult> SubmitHandler(
        HttpContext httpContext,
        WritingSubmissionRequest request,
        CancellationToken token,
        IWritingService service)
    {
        var asyncQuery = httpContext.Request.Query["async"].ToString();
        var preferHeader = httpContext.Request.Headers["Prefer"].ToString();
        var isAsync = string.Equals(asyncQuery, "true", StringComparison.OrdinalIgnoreCase)
            || preferHeader.Contains("respond-async", StringComparison.OrdinalIgnoreCase);
        return isAsync
            ? service.EnqueueAsyncGrade(WithIdempotencyKey(httpContext, request), token)
            : service.WritingSubmit(request, token);
    }

    public static Task<IResult> SubmitAsyncHandler(
        HttpContext httpContext,
        WritingSubmissionRequest request,
        CancellationToken token,
        IWritingService service) => service.EnqueueAsyncGrade(WithIdempotencyKey(httpContext, request), token);

    public static Task<IResult> GetJobHandler(
        Guid jobId,
        CancellationToken token,
        IWritingService service) => service.GetGradingJob(jobId, token);

    public static Task<IResult> CancelJobHandler(
        Guid jobId,
        CancellationToken token,
        IWritingService service) => service.CancelGradingJob(jobId, token);

    public static Task<IResult> GetRevisionsHandler(
        Guid submissionId,
        CancellationToken token,
        IWritingService service) => service.GetRevisions(submissionId, token);

    public static Task<IResult> StartWritingExamHandler(Guid examId, CancellationToken token,
        IWritingService service
    ) => service.StartWritingExam(examId, token);


    public static Task<IResult> GetExamHandler(Guid examId, CancellationToken token, IWritingService service) =>
        service.GetExam(examId, token);

    public static Task<IResult> GetExamListHandler(CancellationToken token, IWritingService service) =>
        service.GetExams(token);

    public static Task<IResult> GetHistoryHandler(CancellationToken token, IWritingService service) =>
        service.GetHistory(token);

    public static Task<IResult> GetHistoryDetailHandler(Guid submissionId, Guid? evaluationId, CancellationToken token,
        IWritingService service) =>
        service.GetHistoryInDetail(submissionId, evaluationId, token);

    public static Task<IResult> CreateExamHandler(CreateExamRequest request,
        CancellationToken token,
        IAdminService service
    ) => service.CreateExam(request, token);

    public static Task<IResult> UpdateExamHandler(Guid examId, UpdateExamRequest request,
        CancellationToken token,
        IAdminService service
    ) => service.UpdateExam(examId, request, token);

    public static Task<IResult> GetAdminExamsHandler(CancellationToken token, IAdminService service) =>
        service.GetAllExams(token);

    public static Task<IResult> DeleteExamHandler(Guid examId, CancellationToken token, IAdminService service) =>
        service.DeleteExam(examId, token);

    public static Task<IResult> ImportExamsHandler(ImportWritingExamsRequest request, CancellationToken token, IAdminService service) =>
        service.ImportExams(request, token);

    public static async Task<IResult> GetComparisonHandler(
        Guid submissionId, WritingDbContext db, IUserContext user, CancellationToken token)
    {
        var submission = await db.WritingSubmissions
            .Where(s => s.Id == submissionId)
            .Select(s => new { s.UserId })
            .FirstOrDefaultAsync(token);

        if (submission is null)
            return Results.NotFound();

        if (submission.UserId != user.UserId && !user.User.IsInRole(Roles.Admin))
            return Results.Forbid();

        var evaluation = await db.WritingEvaluations
            .Where(e => e.SubmissionId == submissionId)
            .OrderByDescending(e => e.CreatedAt)
            .FirstOrDefaultAsync(token);

        if (evaluation?.ComparativeAnalysisJson == null)
            return Results.NoContent();

        var comparison = JsonSerializer.Deserialize<AiCompareResponseDto>(evaluation.ComparativeAnalysisJson);
        return Results.Ok(comparison);
    }
}
