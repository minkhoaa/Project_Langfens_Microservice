using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Shared.Security.Claims;

namespace vocabulary_service.Application;

public interface IAiEnrichmentService
{
    Task<AiEnrichmentResult> EnrichWord(string word, CancellationToken token);
}

public record AiEnrichmentResult(
    bool IsSuccess,
    bool IsUnavailable,
    EnrichedWordDto? Data,
    string? ErrorMessage
);

public class EnrichedWordDto
{
    public string Word { get; set; } = "";
    public string Definition { get; set; } = "";
    public string DefinitionVi { get; set; } = "";
    public string Ipa { get; set; } = "";
    public string PartOfSpeech { get; set; } = "";
    public string Example { get; set; } = "";
    public List<string> Synonyms { get; set; } = new();
    public string Level { get; set; } = "";  // B1, B2, C1, C2
}

public class AiEnrichmentService(
    HttpClient httpClient,
    ILogger<AiEnrichmentService> logger,
    IHttpContextAccessor? httpContextAccessor = null,
    IConfiguration? configuration = null) : IAiEnrichmentService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<AiEnrichmentResult> EnrichWord(string word, CancellationToken token)
    {
        var normalizedWord = word.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(normalizedWord))
            return new AiEnrichmentResult(false, false, null, "Word is required");

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/vocabulary/enrich")
            {
                Content = JsonContent.Create(new { word = normalizedWord })
            };

            AttachInternalAuthHeaders(request);

            using var response = await httpClient.SendAsync(request, token);
            if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
            {
                logger.LogWarning("ai-service returned 503 for vocabulary enrich: {Word}", normalizedWord);
                return new AiEnrichmentResult(false, true, null, "AI enrichment service is currently unavailable");
            }

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(token);
                logger.LogWarning("ai-service vocabulary enrich returned {StatusCode} for {Word}: {Body}",
                    (int)response.StatusCode, normalizedWord, body);
                return new AiEnrichmentResult(false, false, null, "AI enrichment failed");
            }

            var enriched = await response.Content.ReadFromJsonAsync<EnrichedWordDto>(JsonOptions, token);
            if (enriched is null)
            {
                logger.LogWarning("Failed to deserialize AI enrichment response for word: {Word}", normalizedWord);
                return new AiEnrichmentResult(false, false, null, "Failed to parse AI enrichment response");
            }

            return new AiEnrichmentResult(true, false, enriched, null);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "ai-service unreachable during vocabulary enrich for {Word}", normalizedWord);
            return new AiEnrichmentResult(false, true, null, "AI enrichment service is currently unavailable");
        }
        catch (TaskCanceledException ex) when (!token.IsCancellationRequested)
        {
            logger.LogWarning(ex, "ai-service timed out during vocabulary enrich for {Word}", normalizedWord);
            return new AiEnrichmentResult(false, true, null, "AI enrichment service is currently unavailable");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error enriching word: {Word}", normalizedWord);
            return new AiEnrichmentResult(false, false, null, "AI enrichment failed");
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
