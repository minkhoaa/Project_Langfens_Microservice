using exam_service.Domains.Entities;

namespace exam_service.Features.Exams.InternalEndpoint;

internal static class PrivateExamAccess
{
    public static bool CanDeliver(Exam exam, Guid? requesterId, bool isAdmin) =>
        isAdmin || !string.Equals(exam.VisibilityScope, "PRIVATE_LEARNER", StringComparison.Ordinal)
        || (exam.OwnerUserId is Guid owner && owner != Guid.Empty
            && requesterId is Guid requester && requester != Guid.Empty && owner == requester);
}
