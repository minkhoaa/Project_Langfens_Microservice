using MassTransit;
using Shared.ExamDto.Contracts.Speaking;
using speaking_service.Features.Helper;
using speaking_service.Features.Pronunciation;

namespace speaking_service.Features.RabbitMq;

public class SpeakingGradingConsumer(IAudioDownloader audioDownloader, SpeakingAudioPipeline pipeline)
    : IConsumer<SpeakingGradingRequestMessage>
{
    public async Task Consume(ConsumeContext<SpeakingGradingRequestMessage> context)
    {
        var request = context.Message;
        var ct = context.CancellationToken;
        if (request.Bytes > AudioNormalizer.MaxBytes) throw SpeakingPipelineException.AudioTooLarge();
        var task = string.IsNullOrWhiteSpace(request.Prompt) ? "Respond to the speaking task in English." : request.Prompt;
        var audioRef = !string.IsNullOrWhiteSpace(request.PublicId) ? request.PublicId : request.AudioUrl;
        var (file, stream) = await audioDownloader.GetAudioStreamAsync(audioRef, ct);
        await using (stream)
        {
            var result = await pipeline.RunAsync(file, request.UserId, "free_speech", "", task, ct);
            var grade = result.Grade!.Response;
            await context.Publish(new SpeakingGradingResponseMessage
            {
                AttemptId = request.AttemptId,
                UserId = request.UserId,
                QuestionId = request.QuestionId,
                PronunciationAnalysisId = result.PronunciationAnalysisId,
                PronunciationStatus = result.PronunciationStatus,
                TaskText = request.Prompt ?? "",
                TranscriptRaw = result.Transcript,
                TranscriptNormalized = result.Transcript,
                WordCount = grade.WordCount,
                OverallBand = grade.OverallBand,
                FluencyAndCoherence = grade.FluencyAndCoherence,
                LexicalResource = grade.LexicalResource,
                GrammaticalRangeAndAccuracy = grade.GrammaticalRangeAndAccuracy,
                Pronunciation = grade.Pronunciation,
                Suggestions = grade.Suggestions,
                ImprovedAnswer = grade.ImprovedAnswer,
            }, ct);
        }
    }
}
