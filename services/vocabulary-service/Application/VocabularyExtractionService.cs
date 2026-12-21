using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Shared.Security.Claims;

namespace vocabulary_service.Application;

public interface IVocabularyExtractionService
{
    Task<AiExtractionResult> ExtractFromPassage(string passageText, int maxWords, CancellationToken token);
}

public record AiExtractionResult(
    bool IsSuccess,
    bool IsUnavailable,
    List<ExtractedWordDto>? Data,
    string? ErrorMessage
);

public class ExtractedWordDto
{
    public string Word { get; set; } = "";
    public string Definition { get; set; } = "";
    public string DefinitionVi { get; set; } = "";
    public string Ipa { get; set; } = "";
    public string Level { get; set; } = "";  // B1, B2, C1, C2
    public string Example { get; set; } = "";
}

public class VocabularyExtractionService(
    HttpClient httpClient,
    ILogger<VocabularyExtractionService> logger,
    IHttpContextAccessor? httpContextAccessor = null,
    IConfiguration? configuration = null) : IVocabularyExtractionService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private sealed class ExtractApiResponse
    {
        public List<ExtractedWordDto> Words { get; set; } = [];
    }

    public async Task<AiExtractionResult> ExtractFromPassage(string passageText, int maxWords, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(passageText))
            return new AiExtractionResult(false, false, null, "passageText is required");

        maxWords = Math.Clamp(maxWords, 1, 30);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/vocabulary/extract")
            {
                Content = JsonContent.Create(new { passageText, maxWords })
            };

            AttachInternalAuthHeaders(request);

            using var response = await httpClient.SendAsync(request, token);
            if (response.StatusCode == HttpStatusCode.ServiceUnavailable || (int)response.StatusCode >= 500)
            {
                var body = await response.Content.ReadAsStringAsync(token);
                logger.LogWarning("ai-service returned {StatusCode} for vocabulary extract: {Body}",
                    (int)response.StatusCode, body);
                return new AiExtractionResult(false, true, null, "AI vocabulary extraction service is currently unavailable");
            }

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(token);
                logger.LogWarning("ai-service vocabulary extract returned {StatusCode}: {Body}",
                    (int)response.StatusCode, body);
                return new AiExtractionResult(false, false, null, "AI vocabulary extraction failed");
            }

            var payload = await response.Content.ReadFromJsonAsync<ExtractApiResponse>(JsonOptions, token);
            if (payload is null)
            {
                logger.LogWarning("Failed to deserialize AI vocabulary extraction response");
                return new AiExtractionResult(false, false, null, "Failed to parse AI vocabulary extraction response");
            }

            return new AiExtractionResult(true, false, payload.Words ?? [], null);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "ai-service unreachable during vocabulary extraction");
            return new AiExtractionResult(false, true, null, "AI vocabulary extraction service is currently unavailable");
        }
        catch (TaskCanceledException ex) when (!token.IsCancellationRequested)
        {
            logger.LogWarning(ex, "ai-service timed out during vocabulary extraction");
            return new AiExtractionResult(false, true, null, "AI vocabulary extraction service is currently unavailable");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error extracting vocabulary from passage via ai-service");
            return new AiExtractionResult(false, false, null, "AI vocabulary extraction failed");
        }
    }

    private void AttachInternalAuthHeaders(HttpRequestMessage request)
    {
        var secret = configuration?["GATEWAY_INTERNAL_AUTH_SECRET"]
            ?? configuration?["Gateway:InternalAuthSecret"]
            ?? Environment.GetEnvironmentVariable("GATEWAY_INTERNAL_AUTH_SECRET");
        if (!string.IsNullOrWhiteSpace(secret))
            request.Headers.TryAddWithoutValidation("X-Gateway-Internal-Secret", secret);

        var user = httpContextAccessor?.HttpContext?.User;
        var userId = user?.FindFirstValue(CustomClaims.Sub)
            ?? user?.FindFirstValue(ClaimTypes.NameIdentifier);
        request.Headers.TryAddWithoutValidation(
            "X-Authenticated-User-Id",
            string.IsNullOrWhiteSpace(userId) ? "system-vocabulary" : userId);
    }
}
