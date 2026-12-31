using Shared.Security.Roles;
using writing_service.Features.Handler;

namespace writing_service.Features;

public static class WritingEndpoint
{
    public static void MapWritingEndpoint(this IEndpointRouteBuilder route)
    {
        var app = route.MapGroup("/api/writing");
        app.MapPost("/grade", WritingHandler.SubmitHandler).RequireAuthorization("LearnerAccess");
        app.MapPost("/grade/async", WritingHandler.SubmitAsyncHandler).RequireAuthorization("LearnerAccess");
        app.MapPost("/jobs", WritingHandler.SubmitAsyncHandler).RequireAuthorization("LearnerAccess");
        app.MapGet("/jobs/{jobId:guid}", WritingHandler.GetJobHandler).RequireAuthorization("LearnerAccess");
        app.MapPost("/jobs/{jobId:guid}/cancel", WritingHandler.CancelJobHandler).RequireAuthorization("LearnerAccess");
        app.MapGet("/submissions/{submissionId:guid}/revisions", WritingHandler.GetRevisionsHandler).RequireAuthorization("LearnerAccess");
        app.MapGet("/exams", WritingHandler.GetExamListHandler);
        app.MapPost("/start/{examId}", WritingHandler.StartWritingExamHandler).RequireAuthorization("LearnerAccess");
        app.MapGet("/exams/{examId:guid}", WritingHandler.GetExamHandler).RequireAuthorization("LearnerAccess");
        app.MapGet("/history", WritingHandler.GetHistoryHandler).RequireAuthorization("LearnerAccess");
        app.MapGet("/history/{submissionId:guid}", WritingHandler.GetHistoryDetailHandler)
            .RequireAuthorization("LearnerAccess");
        app.MapGet("/{submissionId:guid}/comparison", WritingHandler.GetComparisonHandler)
            .RequireAuthorization("LearnerAccess");
        app.MapPost("/admin/exams/import", WritingHandler.ImportExamsHandler).RequireAuthorization("WritingEditorial");
    }
    public static void MapWritingAdminEndpoint(this IEndpointRouteBuilder route)
    {
        var app = route.MapGroup("/api/admin/writing");
        app.MapGet("/exams", WritingHandler.GetAdminExamsHandler).RequireAuthorization("WritingEditorial");
        app.MapPost("/create", WritingHandler.CreateExamHandler).RequireAuthorization("WritingEditorial");
        app.MapPost("/exams", WritingHandler.CreateExamHandler).RequireAuthorization("WritingEditorial");
        app.MapPost("/exams/import", WritingHandler.ImportExamsHandler).RequireAuthorization("WritingEditorial");
        app.MapPut("/exams/{examId:guid}", WritingHandler.UpdateExamHandler).RequireAuthorization("WritingEditorial");
        app.MapDelete("/exams/{examId:guid}", WritingHandler.DeleteExamHandler).RequireAuthorization(Roles.Admin);
    }
}
