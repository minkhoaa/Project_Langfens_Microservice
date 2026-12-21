using System.Net;

namespace speaking_service.Features.Roleplay;

public interface IAiMemoryClient
{
    Task<bool> DeleteSessionMemoryAsync(Guid userId, string externalSessionId, CancellationToken ct);
    Task<bool> DeleteAllUserMemoryAsync(Guid userId, CancellationToken ct);
    Task<bool> WipeAssistantL1L2MemoryAsync(Guid userId, CancellationToken ct) => Task.FromResult(true);
}

public sealed class AiMemoryClient(HttpClient http, IConfiguration configuration, ILogger<AiMemoryClient> logger)
    : IAiMemoryClient
{
    private string? InternalSecret =>
        configuration["Gateway:InternalAuthSecret"]
        ?? configuration["GATEWAY_INTERNAL_AUTH_SECRET"]
        ?? Environment.GetEnvironmentVariable("GATEWAY_INTERNAL_AUTH_SECRET");

    public async Task<bool> DeleteSessionMemoryAsync(Guid userId, string externalSessionId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(externalSessionId))
            return true;

        var escapedSessionId = Uri.EscapeDataString(externalSessionId);
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/speaking/memory/{escapedSessionId}");
        AttachAuthHeaders(request, userId);

        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound)
                return true;

            logger.LogWarning(
                "ai-service memory delete returned HTTP {StatusCode} for user {UserId} session {SessionId}",
                (int)response.StatusCode, userId, externalSessionId);
            return false;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex,
                "Failed to reach ai-service for cascade delete of user {UserId} session {SessionId}",
                userId, externalSessionId);
            return false;
        }
    }

    public async Task<bool> DeleteAllUserMemoryAsync(Guid userId, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, "/api/v1/speaking/memory");
        AttachAuthHeaders(request, userId);

        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound)
                return true;

            logger.LogWarning(
                "ai-service delete-all memory returned HTTP {StatusCode} for user {UserId}",
                (int)response.StatusCode, userId);
            return false;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Failed to reach ai-service for full memory erasure of user {UserId}", userId);
            return false;
        }
    }

    public async Task<bool> WipeAssistantL1L2MemoryAsync(Guid userId, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, "/api/v1/assistant/memory?skip_l3=true&skip_qdrant=true");
        AttachAuthHeaders(request, userId);

        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound)
                return true;

            logger.LogWarning(
                "ai-service assistant L1/L2 memory wipe returned HTTP {StatusCode} for user {UserId}",
                (int)response.StatusCode, userId);
            return false;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Failed to reach ai-service for assistant L1/L2 memory wipe of user {UserId}", userId);
            return false;
        }
    }

    private void AttachAuthHeaders(HttpRequestMessage request, Guid userId)
    {
        request.Headers.Add("X-Authenticated-User-Id", userId.ToString());
        if (!string.IsNullOrEmpty(InternalSecret))
            request.Headers.Add("X-Gateway-Internal-Secret", InternalSecret);
    }
}
