using attempt_service.Features.Analytics;
using MassTransit;
using Shared.PublicContracts.Events;

namespace attempt_service.Features.RabbitMq;

public class VocabularyActivatedConsumer(
    IDiagnosticProfileService diagnosticProfileService,
    ILogger<VocabularyActivatedConsumer> logger) : IConsumer<VocabularyActivatedEvent>
{
    public async Task Consume(ConsumeContext<VocabularyActivatedEvent> context)
    {
        var msg = context.Message;
        logger.LogInformation(
            "Recording VocabularyActivatedEvent {EventId} (word={Word}, kc={KcCode}) for user {UserId}",
            msg.EventId, msg.Word, msg.KcCode, msg.UserId);

        await diagnosticProfileService.RecordVocabularyActivatedAsync(msg, context.CancellationToken);
    }
}
