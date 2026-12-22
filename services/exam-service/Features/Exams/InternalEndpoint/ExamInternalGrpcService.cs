using exam_service.Application.Common;
using exam_service.Infrastructure.Persistence;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Shared.Grpc.ExamInternal;
using Shared.ExamDto.Contracts.Exam.Enums;
using Shared.Security.Roles;

namespace exam_service.Features.Exams.InternalEndpoint;

public class ExamInternalGrpcService : ExamInternal.ExamInternalBase
{
    private readonly ExamDbContext _context;

    public ExamInternalGrpcService(ExamDbContext context)
    {
        _context = context;
    }

    public override async Task<InternalDeliveryExam> GetInternalExam(GetInternalExamRequest request,
        ServerCallContext context)
    {
        var exam = await _context.Exams.AsNoTracking()
            .Where(x => x.Id.ToString() == request.ExamId && x.Status == ExamStatus.Published)
            .Include(x => x.Sections).ThenInclude(x => x.Questions).ThenInclude(x => x.Options)
            .Include(x => x.Sections).ThenInclude(x => x.QuestionGroups)
            .FirstOrDefaultAsync(context.CancellationToken);
        if (exam == null) throw new RpcException(new Status(StatusCode.NotFound, "Exam not found"));

        var isAdmin = context.GetHttpContext()?.User?.IsInRole(Roles.Admin) == true;
        if (string.Equals(exam.VisibilityScope, "PRIVATE_LEARNER", StringComparison.Ordinal) && !isAdmin)
        {
            var hasRequester = Guid.TryParse(request.RequesterUserId, out var requesterId) && requesterId != Guid.Empty;
            if (!exam.OwnerUserId.HasValue || !hasRequester || exam.OwnerUserId.Value != requesterId)
            {
                throw new RpcException(new Status(
                    StatusCode.PermissionDenied,
                    "This private exam is restricted to its assigned learner."));
            }
        }

        var res = ProtoHelper.MapToProto(exam, request.ShowAnswers);
        return res;
    }
    
    public override async Task<GetExamListResponse> GetExamList(GetExamListRequest request,
        ServerCallContext context)
    {
        var isAdmin = context.GetHttpContext()?.User?.IsInRole(Roles.Admin) == true;
        Guid? requesterId = Guid.TryParse(request.RequesterUserId, out var parsed) && parsed != Guid.Empty
            ? parsed
            : null;

        var query = _context.Exams.AsNoTracking()
            .Where(e => e.Status == ExamStatus.Published && (
                isAdmin
                || e.VisibilityScope != "PRIVATE_LEARNER"
                || (requesterId.HasValue && e.OwnerUserId == requesterId.Value)))
            .Include(x => x.Sections)
            .ThenInclude(s => s.Questions)
            .AsQueryable();
        
        // Apply filters
        if (!string.IsNullOrEmpty(request.Category))
        {
            query = query.Where(e => e.Category.ToString().ToUpper() == request.Category.ToUpper());
        }
        
        // Limit results
        var limit = request.Limit > 0 ? request.Limit : 50;
        
        var exams = await query.Take(limit).ToListAsync(context.CancellationToken);
        
        var response = new GetExamListResponse();
        foreach (var exam in exams)
        {
            var questionCount = exam.Sections.Sum(s => s.Questions.Count);
            response.Exams.Add(new Shared.Grpc.ExamInternal.ExamListItem
            {
                Id = exam.Id.ToString(),
                Title = exam.Title ?? "",
                Category = exam.Category.ToString(),
                QuestionCount = questionCount,
                DurationMin = exam.DurationMin
            });
        }
        
        return response;
    }
}