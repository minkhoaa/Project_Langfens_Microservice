using Microsoft.AspNetCore.Mvc;
using Shared.Security.Roles;

namespace exam_service.Features.Exams.InternalEndpoint;

public static class InternalExamHandler
{
    public static Task<IResult> GetByExamIdHandler(
        [FromRoute] Guid id,
        [FromQuery(Name = "showAnswers")] bool showAnswer,
        [FromQuery(Name = "requesterUserId")] Guid? requesterUserId,
        HttpContext http,
        CancellationToken token,
        [FromServices] IInternalExamService service
    )
    {
        var isAdmin = http.User.IsInRole(Roles.Admin);
        return service.GetByExamIdAsync(
            id,
            token,
            showAnswer,
            allowDraft: showAnswer && isAdmin,
            requesterUserId: requesterUserId,
            isAdmin: isAdmin);
    }
}