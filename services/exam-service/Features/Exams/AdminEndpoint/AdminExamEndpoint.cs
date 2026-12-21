using exam_service.Features.Exams.AdminEndpoint.ExamEndpoint;
using exam_service.Features.Exams.AdminEndpoint.OptionEndpoint;
using exam_service.Features.Exams.AdminEndpoint.QuestionEndpoint;
using exam_service.Features.Exams.AdminEndpoint.SectionEndpoint;
using Shared.Security.Roles;
using Shared.Security.Scopes;

namespace exam_service.Features.Exams.AdminEndpoint;

public static class AdminExamEndpoint
{
    //exam
    public static void MapAdminExamEndpoint(this IEndpointRouteBuilder app)
    {
        var adminGroup = app.MapGroup("/api/admin/exam/");
        adminGroup.MapPost("/import-draft", AdminDraftImport.ImportDraftAsync).RequireAuthorization(ExamScope.ExamManage);
        adminGroup.MapPost("/{id:guid}/approve", AdminExamReview.ApproveAsync).RequireAuthorization(ExamScope.ExamManage);
        adminGroup.MapGet("/{id:guid}/review-status", AdminExamReview.ReviewStatusAsync).RequireAuthorization(ExamScope.ExamManage);
        adminGroup.MapPost("/micro-bank/batch-approve", AdminExamReview.BatchApproveMicroBankAsync).RequireAuthorization(ExamScope.ExamManage);
        adminGroup.MapGet("/audit-logs", AdminExamReview.GetAuditLogsAsync).RequireAuthorization(ExamScope.ExamManage);
        adminGroup.MapPost("/addexam", AdminExamHandler.AddExamHandler).RequireAuthorization(Roles.Admin)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status200OK);
        adminGroup.MapGet("/all", AdminExamHandler.GetAllExamHandler).RequireAuthorization(ExamScope.ExamManage)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status200OK);
        adminGroup.MapPut("/update/{id}", AdminExamHandler.UpdateExamHandler).RequireAuthorization(Roles.Admin)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status200OK);
        adminGroup.MapDelete("/delete/{id}", AdminExamHandler.DeleteExamHandler).RequireAuthorization(Roles.Admin)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status200OK);
    }

    //section
    public static void MapAdminSectionEndpoint(this IEndpointRouteBuilder app)
    {
        var adminSection = app.MapGroup("/api/admin/section").RequireAuthorization(ExamScope.ExamManage);
        adminSection.MapPost("/add", AdminSectionHandler.AddSectionHandler)
            .Produces(StatusCodes.Status200OK).Produces(StatusCodes.Status400BadRequest);

        adminSection.MapPut("/update/{id}", AdminSectionHandler.UpdateSectionHandler);
        adminSection.MapDelete("/delete/{id}", AdminSectionHandler.DeleteSectionHandler)
         
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest);
        adminSection.MapGet("/by-exam/{examId:guid}", AdminSectionHandler.GetSectionsByExamHandler)
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest);
    }

    //question
    public static void MapAdminQuestionEndpoint(this IEndpointRouteBuilder app)
    {
        var adminQuestion = app.MapGroup("/api/admin/question/").RequireAuthorization(ExamScope.ExamManage);
        adminQuestion.MapPost("/add", AdminQuestionHandler.AddQuestionHandler);
        adminQuestion.MapPut("/update/{id}", AdminQuestionHandler.UpdateQuestionHandler);
        adminQuestion.MapDelete("/delete/{id}", AdminQuestionHandler.DeleteQuestionHandler)
            .RequireAuthorization(Roles.Admin);
        adminQuestion.MapGet("/by-section/{sectionId:guid}", AdminQuestionHandler.GetQuestionsBySectionHandler)
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest);
    }

    //option
    public static void MapAdminOptionEndpoint(this IEndpointRouteBuilder app)
    {
        var adminOption = app.MapGroup("/api/admin/option/").RequireAuthorization(ExamScope.ExamManage);
        adminOption.MapPost("/add", AdminOptionHandler.AddOptionHandler);
        adminOption.MapPut("/update/{id}", AdminOptionHandler.UpdateOptionHandler);
        adminOption.MapDelete("/delete/{id}", AdminOptionHandler.DeleteOptionHandler)
            .RequireAuthorization(Roles.Admin);
        adminOption.MapGet("/by-question/{questionId:guid}", AdminOptionHandler.GetOptionsByQuestionHandler)
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest);
    }
}
