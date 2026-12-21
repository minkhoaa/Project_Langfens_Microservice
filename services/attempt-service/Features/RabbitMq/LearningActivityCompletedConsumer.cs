using attempt_service.Features.Analytics;
using MassTransit;
using Shared.PublicContracts.Events;

namespace attempt_service.Features.RabbitMq;

public class LearningActivityCompletedConsumer(
    IDiagnosticProfileService diagnosticProfileService,
    ILogger<LearningActivityCompletedConsumer> logger) : IConsumer<LearningActivityCompletedEvent>
{
    public async Task Consume(ConsumeContext<LearningActivityCompletedEvent> context)
    {
        var msg = context.Message;
        logger.LogInformation(
            "Recording LearningActivityCompletedEvent {EventId} ({Skill}/{ActivityType}, evidence={EvidenceSource}) for user {UserId}",
            msg.EventId, msg.Skill, msg.ActivityType, msg.EvidenceSource, msg.UserId);

        await diagnosticProfileService.RecordActivityAsync(
            msg.EventId,
            msg.UserId,
            msg.Skill,
            msg.ActivityType,
            msg.SourceId,
            msg.Score,
            msg.MaxScore,
            msg.EvidenceSource,
            msg.KcTag,
            msg.ProvenanceJson,
            msg.OccurredAtUtc,
            context.CancellationToken);
    }
}
