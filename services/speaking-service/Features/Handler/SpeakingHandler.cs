using MassTransit;
using Microsoft.AspNetCore.Mvc;
using speaking_service.Contracts;
using speaking_service.Features.RabbitMq;
using speaking_service.Features.Services.Admin;
using speaking_service.Features.Services.Helper;
using speaking_service.Features.Services.User;
using speaking_service.Features.Storage;
using speaking_service.Infrastructure.Persistence;

namespace speaking_service.Features.Handler;

public class SpeakingHandler
{
    public static Task<IResult> SubmitHandler(
        [FromForm] SpeakingSubmitForm submitForm,
        HttpContext httpContext,
        [FromServices] IUserContext user,
        [FromServices] SpeakingDbContext db,
        [FromServices] ISpeakingObjectStorage storage,
        [FromServices] IPublishEndpoint bus,
        [FromServices] TimeProvider clock,
        CancellationToken token,
        [FromServices] ISpeakingService service)
    {
        if (string.Equals(httpContext.Request.Query["async"], "true", StringComparison.OrdinalIgnoreCase))
            return SpeakingGradingJobFeature.SubmitAsyncHandler(submitForm, user, db, storage, bus, clock, httpContext, token);

        return service.SpeakingSubmit(submitForm, token);
    }

    public static Task<IResult> StartSpeakingExamHandler(Guid examId, CancellationToken token, ISpeakingService service)
        => service.StartSpeakingExam(examId, token);

    public static Task<IResult> GetExamHandler(Guid examId, CancellationToken token, ISpeakingService service) =>
        service.GetExam(examId, token);

    public static Task<IResult> GetExamListHandler(CancellationToken token, ISpeakingService service) =>
        service.GetExams(token);

    public static Task<IResult> GetHistoryHandler(CancellationToken token, ISpeakingService service) =>
        service.GetHistory(token);

    public static Task<IResult> GetHistoryDetailHandler(Guid submissionId, Guid? evaluationId, CancellationToken token,
        ISpeakingService service) =>
        service.GetHistoryInDetail(submissionId, evaluationId, token);

    public static Task<IResult> CreateExamHandler(CreateSpeakingExamRequest request,
        CancellationToken token,
        IAdminService service) => service.CreateExam(request, token);

    public static Task<IResult> UpdateExamHandler(Guid examId, UpdateSpeakingExamRequest request,
        CancellationToken token,
        IAdminService service) => service.UpdateExam(examId, request, token);

    public static Task<IResult> GetAdminExamsHandler(CancellationToken token, IAdminService service) =>
        service.GetAllExams(token);

    public static Task<IResult> DeleteExamHandler(Guid examId, CancellationToken token, IAdminService service) =>
        service.DeleteExam(examId, token);

    public static Task<IResult> ImportExamsHandler(ImportSpeakingExamsRequest request,
        CancellationToken token,
        IAdminService service) => service.ImportExams(request, token);
}
