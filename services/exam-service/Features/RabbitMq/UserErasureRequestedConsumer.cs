using exam_service.Infrastructure.Persistence;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.PublicContracts.Events;

namespace exam_service.Features.RabbitMq;

/// <summary>
/// GDPR / Decree 13 right-to-erasure consumer for exam-service:
/// removes PRIVATE_LEARNER exams owned by the erased user and anonymizes
/// user references on any remaining exams or editorial audit logs.
/// </summary>
public sealed class UserErasureRequestedConsumer(
    ExamDbContext db,
    ILogger<UserErasureRequestedConsumer> logger) : IConsumer<UserErasureRequestedEvent>
{
    public async Task Consume(ConsumeContext<UserErasureRequestedEvent> context)
    {
        var userId = context.Message.UserId;
        var ct = context.CancellationToken;
        if (userId == Guid.Empty) return;

        var privateExams = await db.Exams
            .Where(e => e.OwnerUserId == userId && e.VisibilityScope == "PRIVATE_LEARNER")
            .ToListAsync(ct);
        if (privateExams.Count > 0)
            db.Exams.RemoveRange(privateExams);

        var otherOwnedExams = await db.Exams
            .Where(e => e.OwnerUserId == userId && e.VisibilityScope != "PRIVATE_LEARNER")
            .ToListAsync(ct);
        foreach (var exam in otherOwnedExams)
            exam.OwnerUserId = null;

        var auditLogs = await db.EditorialAuditLogs
            .Where(l => l.ActorUserId == userId)
            .ToListAsync(ct);
        foreach (var log in auditLogs)
            log.ActorUserId = null;

        await db.SaveChangesAsync(ct);
        logger.LogInformation(
            "Processed UserErasureRequestedEvent {EventId} in exam-service for user {UserId}: deleted {PrivateExams} PRIVATE_LEARNER exams, anonymized {OtherExams} owned exams and {AuditLogs} audit logs",
            context.Message.EventId, userId, privateExams.Count, otherOwnedExams.Count, auditLogs.Count);
    }
}
