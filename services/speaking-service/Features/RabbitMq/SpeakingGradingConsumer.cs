using MassTransit;
using Microsoft.Extensions.Logging.Abstractions;
using Shared.ExamDto.Contracts.Speaking;
using Shared.PublicContracts.Contracts.Taxonomy;
using Shared.PublicContracts.Events;
using speaking_service.Features.Helper;
using speaking_service.Features.Pronunciation;
using speaking_service.Features.Storage;

namespace speaking_service.Features.RabbitMq;

public class SpeakingGradingConsumer(
    IAudioDownloader audioDownloader,
    SpeakingAudioPipeline pipeline,
    ISpeakingObjectStorage? objectStorage = null,
    ILogger<SpeakingGradingConsumer>? logger = null)
    : IConsumer<SpeakingGradingRequestMessage>
{
    private readonly ILogger<SpeakingGradingConsumer> _logger = logger ?? NullLogger<SpeakingGradingConsumer>.Instance;

    public async Task Consume(ConsumeContext<SpeakingGradingRequestMessage> context)
    {
        var request = context.Message;
        var ct = context.CancellationToken;
        if (request.UserId == Guid.Empty)
            throw new UnauthorizedAccessException("Speaking grading request requires a valid UserId.");
        if (request.Bytes > AudioNormalizer.MaxBytes) throw SpeakingPipelineException.AudioTooLarge();

        var task = string.IsNullOrWhiteSpace(request.Prompt) ? "Respond to the speaking task in English." : request.Prompt;
        var audioRef = !string.IsNullOrWhiteSpace(request.PublicId) ? request.PublicId : request.AudioUrl;
        var ownedStorageKey = ValidateTenantOwnershipAndResolveStorageKey(request, audioRef);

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

            await context.Publish(new LearningActivityCompletedEvent(
                Guid.NewGuid(),
                request.UserId,
                "SPEAKING",
                "PLACEMENT_SPEAKING",
                result.PronunciationAnalysisId,
                grade.OverallBand,
                9.0,
                EvidenceSource.LlmRubric,
                LangfensTaxonomy.RubricPrefix + "speaking",
                null,
                DateTime.UtcNow), ct);
        }

        if (ownedStorageKey is not null && objectStorage is not null)
        {
            try
            {
                await objectStorage.DeleteAsync(ownedStorageKey, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to cleanup placement speaking audio {StorageKey} for user {UserId}", ownedStorageKey, request.UserId);
            }
        }
    }

    private string? ValidateTenantOwnershipAndResolveStorageKey(SpeakingGradingRequestMessage request, string? audioRef)
    {
        if (string.IsNullOrWhiteSpace(audioRef))
            throw SpeakingPipelineException.InvalidAudio("Audio storage key is required.");

        var expectedPrefix = $"speaking/{request.UserId:N}/";
        var trimmed = audioRef.Trim();
        var isHttpUrl = Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            && uri.Scheme is "http" or "https";

        // PublicId is always an internal storage key; non-HTTP references are always internal storage keys.
        if (!string.IsNullOrWhiteSpace(request.PublicId) || !isHttpUrl)
        {
            string normalizedKey;
            try
            {
                normalizedKey = SpeakingObjectStorage.ValidateAndNormalizeKey(trimmed);
            }
            catch (InvalidDataException ex)
            {
                throw new UnauthorizedAccessException("Rejected invalid speaking audio storage key.", ex);
            }

            if (!normalizedKey.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning(
                    "Blocked cross-tenant placement speaking audio access: UserId={UserId}, Key={Key}",
                    request.UserId, normalizedKey);
                throw new UnauthorizedAccessException("Audio storage key does not belong to the requesting user.");
            }
            return normalizedKey;
        }

        // If an HTTP(S) URL targets our configured internal storage endpoint, enforce owner prefix as well.
        if (objectStorage is not null && objectStorage.IsAllowedInternalEndpoint(uri!))
        {
            var path = uri!.AbsolutePath.Replace('\\', '/');
            var idx = path.IndexOf(expectedPrefix, StringComparison.OrdinalIgnoreCase);
            if (idx < 0 || (idx > 0 && path[idx - 1] != '/'))
            {
                _logger.LogWarning(
                    "Blocked cross-tenant internal storage URL access: UserId={UserId}, Path={Path}",
                    request.UserId, path);
                throw new UnauthorizedAccessException("Internal audio URL does not belong to the requesting user.");
            }
            return SpeakingObjectStorage.ValidateAndNormalizeKey(path[idx..]);
        }

        return null;
    }
}
