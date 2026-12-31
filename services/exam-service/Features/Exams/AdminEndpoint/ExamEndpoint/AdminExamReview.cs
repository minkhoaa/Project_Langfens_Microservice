using System.Security.Claims;
using System.Text.Json;
using exam_service.Contracts.Exams;
using exam_service.Domains.Entities;
using exam_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Exam.Enums;

namespace exam_service.Features.Exams.AdminEndpoint.ExamEndpoint;

internal static class AdminExamReview
{
    private static readonly HashSet<string> AllowedVisibilityScopes = new(StringComparer.Ordinal)
    {
        "PUBLIC",
        "PRIVATE_LEARNER",
        "PRE_APPROVED_MICRO_BANK"
    };

    public static void AddAuditLog(
        ExamDbContext db,
        HttpContext? httpContext,
        string action,
        Guid? examId,
        string targetType,
        string? targetId,
        string? revisionSha256,
        object? details = null)
    {
        var user = httpContext?.User;
        Guid? actorId = null;
        var sub = user?.FindFirst("sub")?.Value ?? user?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (Guid.TryParse(sub, out var parsed)) actorId = parsed;

        var roles = user?.FindAll("roles").Select(c => c.Value)
            .Concat(user?.FindAll("role").Select(c => c.Value) ?? [])
            .Concat(user?.FindAll(ClaimTypes.Role).Select(c => c.Value) ?? [])
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        db.EditorialAuditLogs.Add(new EditorialAuditLog
        {
            ExamId = examId,
            ActorUserId = actorId,
            ActorRole = roles is { Length: > 0 } ? string.Join(",", roles) : "SYSTEM",
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            RevisionSha256 = revisionSha256,
            DetailsJson = details is null ? null : JsonSerializer.Serialize(details),
            CreatedAtUtc = DateTime.UtcNow
        });
    }

    public static Task<IResult> ApproveAsync(Guid id, DtoAdmin.ApproveExamRevisionRequest request, ExamDbContext db, HttpContext? httpContext, CancellationToken ct) =>
        ExamRevision.WriteAsync(db, async () =>
        {
            var exam = await db.Exams.SingleOrDefaultAsync(e => e.Id == id, ct);
            if (exam == null) return Results.NotFound();
            var revision = await ExamRevision.ComputeExamRevisionHashAsync(db, id, ct);
            if (string.IsNullOrWhiteSpace(request.ExpectedRevisionSha256))
                return Results.BadRequest(new ApiResultDto(false, "ExpectedRevisionSha256 is required.", null!));
            if (!string.Equals(revision, request.ExpectedRevisionSha256, StringComparison.OrdinalIgnoreCase))
                return Results.Conflict(new ApiResultDto(false, "The reviewed revision has changed. Reload and review before approval.", Status(exam, revision)));

            exam.ApprovedRevisionSha256 = revision;
            AddAuditLog(db, httpContext, "APPROVE", exam.Id, "EXAM", exam.Id.ToString(), revision, new { exam.Status });
            await db.SaveChangesAsync(ct);
            return Results.Ok(Status(exam, revision));
        }, ct);

    public static Task<IResult> BatchApproveMicroBankAsync(
        DtoAdmin.BatchApproveMicroBankRequest request,
        ExamDbContext db,
        HttpContext? httpContext,
        CancellationToken ct) =>
        ExamRevision.WriteAsync(db, async () =>
        {
            if (request.ExamIds is null || request.ExamIds.Count == 0)
                return Results.BadRequest(new ApiResultDto(false, "ExamIds must not be empty.", null!));

            var scope = string.IsNullOrWhiteSpace(request.VisibilityScope)
                ? "PRE_APPROVED_MICRO_BANK"
                : request.VisibilityScope.Trim();
            if (!AllowedVisibilityScopes.Contains(scope))
                return Results.BadRequest(new ApiResultDto(false, "Invalid visibilityScope.", null!));

            var ids = request.ExamIds.Distinct().ToList();
            var exams = await db.Exams.Where(e => ids.Contains(e.Id)).ToListAsync(ct);
            if (ids.Contains(Guid.Empty) || exams.Count != ids.Count)
                return Results.BadRequest(new ApiResultDto(false, "Every requested exam must exist.", null!));

            if (string.Equals(scope, "PRIVATE_LEARNER", StringComparison.Ordinal)
                && exams.Any(e => !e.OwnerUserId.HasValue || e.OwnerUserId.Value == Guid.Empty))
            {
                return Results.BadRequest(new ApiResultDto(
                    false,
                    "PRIVATE_LEARNER visibilityScope requires an explicit OwnerUserId on every target exam.",
                    null!));
            }

            // Publication is a separate, administrative action. Validate the *entire* batch
            // against individually reviewed current revisions before changing any rows.
            var revisions = new Dictionary<Guid, string>();
            foreach (var exam in exams)
            {
                var revision = await ExamRevision.ComputeExamRevisionHashAsync(db, exam.Id, ct);
                if (exam.Status == ExamStatus.Archived || revision is null || exam.ApprovedRevisionSha256 != revision)
                    return ApprovalRequired();
                revisions[exam.Id] = revision;
            }

            var approved = new List<object>();
            foreach (var exam in exams)
            {
                var revision = revisions[exam.Id];
                exam.VisibilityScope = scope;
                exam.Status = ExamStatus.Published;
                if (!string.IsNullOrWhiteSpace(request.RemedialBlueprintJson))
                    exam.RemedialBlueprintJson = request.RemedialBlueprintJson;
                exam.UpdatedAt = DateTime.UtcNow;

                AddAuditLog(db, httpContext, "BATCH_APPROVE_MICRO", exam.Id, "EXAM", exam.Id.ToString(), revision,
                    new { VisibilityScope = scope, exam.Status });
                approved.Add(Status(exam, revision));
            }

            await db.SaveChangesAsync(ct);
            return Results.Ok(new ApiResultDto(true, $"Approved {approved.Count} micro-bank item(s)", approved));
        }, ct);

    public static async Task<IResult> GetAuditLogsAsync(
        ExamDbContext db,
        Guid? examId,
        string? action,
        int page = 1,
        int pageSize = 50,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = db.EditorialAuditLogs.AsNoTracking().AsQueryable();
        if (examId.HasValue)
            query = query.Where(x => x.ExamId == examId.Value);
        if (!string.IsNullOrWhiteSpace(action))
        {
            var act = action.Trim();
            query = query.Where(x => x.Action == act);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return Results.Ok(new ApiResultDto(true, "Editorial audit logs fetched", new
        {
            Items = items,
            TotalCount = total,
            Page = page,
            PageSize = pageSize
        }));
    }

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
        exam.Level, exam.Status, exam.DurationMin, exam.ImageUrl, exam.ArtifactSha256,
        exam.VisibilityScope, exam.OwnerUserId, exam.RemedialBlueprintJson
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
