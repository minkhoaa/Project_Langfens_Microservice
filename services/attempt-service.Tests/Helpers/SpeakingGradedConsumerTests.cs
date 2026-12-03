using System.Text.Json;
using attempt_service.Features.Helpers;
using attempt_service.Features.RabbitMq;
using MassTransit;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shared.ExamDto.Contracts.Speaking;
using Xunit;

namespace attempt_service.Tests.Helpers;

public sealed class SpeakingGradedConsumerTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("partial")]
    [InlineData("completed")]
    public async Task ForwardsLegacyAndEns3ResponsesToThePlacementWorkflow(string? status)
    {
        var payload = new SpeakingGradingResponseMessage
        {
            AttemptId = Guid.NewGuid(), UserId = Guid.NewGuid(), QuestionId = Guid.NewGuid(), OverallBand = 6.5,
            PronunciationAnalysisId = status is null ? null : Guid.NewGuid(),
            PronunciationStatus = status, Pronunciation = new CriterionScore { Band = 5, Comment = "Practise the /θ/ sound." },
        };
        var message = JsonSerializer.Deserialize<SpeakingGradingResponseMessage>(JsonSerializer.Serialize(payload))!;
        using var cancellation = new CancellationTokenSource();
        var context = new Mock<ConsumeContext<SpeakingGradingResponseMessage>>();
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(cancellation.Token);
        var workflow = new Mock<IPlacementWorkflow>();
        workflow.Setup(w => w.OnSpeakingGradedAsync(message, cancellation.Token)).Returns(Task.CompletedTask);

        await new SpeakingGradedConsumer(NullLogger<SpeakingGradedConsumer>.Instance, workflow.Object).Consume(context.Object);

        workflow.Verify(w => w.OnSpeakingGradedAsync(It.Is<SpeakingGradingResponseMessage>(response =>
            response.AttemptId == payload.AttemptId && response.UserId == payload.UserId &&
            response.QuestionId == payload.QuestionId && response.PronunciationAnalysisId == payload.PronunciationAnalysisId &&
            response.PronunciationStatus == status && response.Pronunciation.Band == 5), cancellation.Token), Times.Once);
    }
}
