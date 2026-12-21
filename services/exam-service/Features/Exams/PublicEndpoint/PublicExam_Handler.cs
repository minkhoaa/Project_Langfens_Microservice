using Microsoft.AspNetCore.Mvc;

namespace exam_service.Features.Exams.PublicEndpoint;

public static class PublicExamHandler
{
    public static Task<IResult> GetBySlug(
        [FromRoute] string slug,
        CancellationToken token,
        [FromServices] IExamService service
    )
        => service.GetBySlugAsync(slug, token);

    public static Task<IResult> ListPublishedExam(
        string? category,
        string? level,
        string? questionTypes,
        int page = 1,
        int pageSize = 20,
        string? skill = null,
        string? examMode = null,
        int? partNumber = null,
        string? track = null,
        string? source = null,
        string? search = null,
        [FromServices] IExamService svc = default!,
        CancellationToken ct = default
    ) => svc.ListPublishedAsync(category, level, questionTypes, page, pageSize, ct, skill, examMode, partNumber, track, source, search);
}