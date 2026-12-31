using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using attempt_service.Domain.Enums;
using attempt_service.Features.Helpers;
using attempt_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace attempt_service.Features.Analytics;

public interface IAiInsightsService
{
    Task<IResult> GetAiInsights(Guid userId, CancellationToken token);
}

public class AiInsightsService : IAiInsightsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly AttemptDbContext _context;
    private readonly HttpClient _httpClient;
    private readonly ILogger<AiInsightsService> _logger;
    private readonly IConfiguration? _configuration;

    public AiInsightsService(
        AttemptDbContext context,
        HttpClient httpClient,
        ILogger<AiInsightsService> logger,
        IConfiguration? configuration = null)
    {
        _context = context;
        _httpClient = httpClient;
        _logger = logger;
        _configuration = configuration;
    }

    public async Task<IResult> GetAiInsights(Guid userId, CancellationToken token)
    {
        var predicted = await BandPredictorService.ComputePredictedBandAsync(_context, userId, token);
        if (predicted is null)
        {
            return Results.Ok(new
            {
                isSuccess = false,
                message = "Need at least 1 completed test for AI insights",
                data = (object?)null
            });
        }

        var (strengths, weaknesses) = await GetStrengthsWeaknesses(userId, token);
        var skillTrends = await ComputeSkillTrendsAsync(_context, userId, token);

        var userPrompt = AiInsightsPrompt.BuildUserPrompt(
            predicted.OverallBand,
            predicted.ReadingBand,
            predicted.ListeningBand,
            predicted.WritingBand,
            predicted.SpeakingBand,
            predicted.Confidence,
            predicted.SampleSize,
            strengths,
            weaknesses,
            skillTrends
        );

        try
        {
            var payload = new
            {
                system_prompt = AiInsightsPrompt.SystemPrompt,
                user_prompt = userPrompt,
                user_id = userId.ToString()
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, "/internal/v1/assistant/insights")
            {
                Content = JsonContent.Create(payload)
            };

            var internalKey = FirstNonEmpty(
                _configuration?["AI_INTERNAL_KEY"],
                _configuration?["KB_ADMIN_KEY"],
                _configuration?["PRONUNCIATION_INTERNAL_KEY"],
                Environment.GetEnvironmentVariable("AI_INTERNAL_KEY"),
                Environment.GetEnvironmentVariable("KB_ADMIN_KEY"),
                Environment.GetEnvironmentVariable("PRONUNCIATION_INTERNAL_KEY"));
            if (!string.IsNullOrWhiteSpace(internalKey))
                request.Headers.TryAddWithoutValidation("X-Internal-Key", internalKey);

            var secret = FirstNonEmpty(
                _configuration?["GATEWAY_INTERNAL_AUTH_SECRET"],
                _configuration?["Gateway:InternalAuthSecret"],
                Environment.GetEnvironmentVariable("GATEWAY_INTERNAL_AUTH_SECRET"));
            if (!string.IsNullOrWhiteSpace(secret))
                request.Headers.TryAddWithoutValidation("X-Gateway-Internal-Secret", secret);
            request.Headers.TryAddWithoutValidation("X-Authenticated-User-Id", userId.ToString());

            using var response = await _httpClient.SendAsync(request, token);
            if (!response.IsSuccessStatusCode)
            {
                var errBody = await response.Content.ReadAsStringAsync(token);
                _logger.LogWarning("ai-service insights returned {StatusCode}: {Body}", (int)response.StatusCode, errBody);
                return ServiceUnavailable();
            }

            var rawBody = await response.Content.ReadAsStringAsync(token);
            var llmResponse = ParseInsightsResponse(rawBody);
            if (llmResponse == null)
            {
                _logger.LogWarning("Failed to parse ai-service insights response for user {UserId}", userId);
                return ServiceUnavailable();
            }

            var result = new AiInsightsDto(
                llmResponse.Summary,
                llmResponse.TrendAnalysis,
                llmResponse.Recommendations,
                llmResponse.FocusAreas.Select(f => new FocusAreaDto(f.Skill, f.Area, f.Reason, f.Priority)).ToList(),
                DateTime.UtcNow
            );

            return Results.Ok(new
            {
                isSuccess = true,
                message = "AI insights generated",
                data = result
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to generate AI insights via ai-service for user {UserId}", userId);
            return ServiceUnavailable();
        }
    }

    private static string? FirstNonEmpty(params string?[] candidates) =>
        candidates.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();

    private static IResult ServiceUnavailable() => Results.Json(
        new
        {
            isSuccess = false,
            message = "AI insights service is currently unavailable.",
            data = (object?)null
        },
        statusCode: StatusCodes.Status503ServiceUnavailable);

    internal static LlmInsightsResponse? ParseInsightsResponse(string rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody)) return null;

        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            var root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.Object)
            {
                // Direct JSON matching LlmInsightsResponse
                if (root.TryGetProperty("summary", out _))
                {
                    return root.Deserialize<LlmInsightsResponse>(JsonOptions);
                }

                // Assistant turn wrapper: { agent_reply: "...", coaching_payload: ... }
                if (root.TryGetProperty("agent_reply", out var replyProp) && replyProp.ValueKind == JsonValueKind.String)
                {
                    var replyText = ExtractJsonFromText(replyProp.GetString());
                    if (!string.IsNullOrWhiteSpace(replyText))
                    {
                        var parsed = JsonSerializer.Deserialize<LlmInsightsResponse>(replyText, JsonOptions);
                        if (parsed != null && !string.IsNullOrWhiteSpace(parsed.Summary))
                            return parsed;
                    }
                }
            }
        }
        catch (JsonException)
        {
            var extracted = ExtractJsonFromText(rawBody);
            if (!string.IsNullOrWhiteSpace(extracted))
            {
                try
                {
                    return JsonSerializer.Deserialize<LlmInsightsResponse>(extracted, JsonOptions);
                }
                catch { }
            }
        }

        return null;
    }

    private static string? ExtractJsonFromText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var trimmed = text.Trim();
        if (trimmed.StartsWith("```"))
        {
            var lines = trimmed.Split('\n');
            trimmed = string.Join('\n', lines.Skip(1).TakeWhile(l => !l.StartsWith("```"))).Trim();
        }
        var start = trimmed.IndexOf('{');
        var end = trimmed.LastIndexOf('}');
        if (start >= 0 && end > start)
            return trimmed[start..(end + 1)];
        return null;
    }

    internal static async Task<Dictionary<string, string>> ComputeSkillTrendsAsync(
        AttemptDbContext context,
        Guid userId,
        CancellationToken token)
    {
        var samplesBySkill = new Dictionary<string, List<(DateTime Date, decimal Band)>>(StringComparer.OrdinalIgnoreCase)
        {
            ["READING"] = new(),
            ["LISTENING"] = new(),
            ["WRITING"] = new(),
            ["SPEAKING"] = new(),
        };

        var gradedAttempts = await context.Attempts
            .AsNoTracking()
            .Where(a => a.UserId == userId
                && a.Status == AttemptStatus.Graded
                && a.ScaledScore.HasValue)
            .OrderBy(a => a.SubmittedAt ?? a.CreatedAt)
            .ToListAsync(token);

        foreach (var attempt in gradedAttempts)
        {
            var skill = AnalyticsService.ExtractAttemptSkill(attempt.PaperJson);
            if (!string.Equals(skill, "READING", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(skill, "LISTENING", StringComparison.OrdinalIgnoreCase))
            {
                // Keep Placement separate — never classify Placement attempts under Reading.
                continue;
            }

            var isListening = string.Equals(skill, "LISTENING", StringComparison.OrdinalIgnoreCase);
            var band = IeltsBandConverter.FromScaledPercent(attempt.ScaledScore!.Value, isListening: isListening);
            samplesBySkill[isListening ? "LISTENING" : "READING"].Add((attempt.SubmittedAt ?? attempt.CreatedAt, band));
        }

        var activities = await context.LearnerActivities
            .AsNoTracking()
            .Where(a => a.UserId == userId
                && a.ActivityType != "EXAM_ATTEMPT"
                && a.EvidenceWeight > 0
                && a.NormalizedScore.HasValue)
            .OrderBy(a => a.OccurredAtUtc)
            .ToListAsync(token);

        foreach (var act in activities)
        {
            var sk = act.Skill.Trim().ToUpperInvariant();
            if (!samplesBySkill.TryGetValue(sk, out var list)) continue;

            decimal band;
            if (act.Score.HasValue && (act.MaxScore is 9.0 || (act.MaxScore is null && sk is "WRITING" or "SPEAKING" && act.Score.Value <= 9.0)))
                band = IeltsBandConverter.RoundHalfBand((decimal)act.Score.Value);
            else if (sk is "READING" or "LISTENING")
                band = IeltsBandConverter.FromScaledPercent((decimal)(act.NormalizedScore!.Value * 100.0), isListening: sk == "LISTENING");
            else
                band = IeltsBandConverter.RoundHalfBand((decimal)(act.NormalizedScore!.Value * 9.0));

            if (band <= 0) continue;
            list.Add((act.OccurredAtUtc, band));
        }

        var trends = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (skill, rawSamples) in samplesBySkill)
        {
            var ordered = rawSamples.OrderBy(s => s.Date).ToList();
            if (ordered.Count == 0)
            {
                trends[skill] = "no data";
                continue;
            }
            if (ordered.Count == 1)
            {
                trends[skill] = $"insufficient data (1 attempt at Band {ordered[0].Band:F1})";
                continue;
            }

            var split = ordered.Count / 2;
            var earlyAvg = ordered.Take(split).Average(s => s.Band);
            var lateAvg = ordered.Skip(split).Average(s => s.Band);
            var delta = lateAvg - earlyAvg;
            var direction = delta >= 0.5m ? "improving" : delta <= -0.5m ? "declining" : "stable";
            trends[skill] = $"{direction} (early avg {earlyAvg:F1} -> recent avg {lateAvg:F1} across {ordered.Count} attempts)";
        }

        return trends;
    }

    private async Task<(List<(string type, decimal accuracy)>? strengths, List<(string type, decimal accuracy)>? weaknesses)>
        GetStrengthsWeaknesses(Guid userId, CancellationToken token)
    {
        var (strengthDtos, weaknessDtos) = await AnalyticsService.ComputeStrengthsWeaknessesAsync(_context, userId, token);

        static string LabelWithSkill(QuestionTypeAccuracyDto dto)
        {
            var label = dto.Type;
            if (!string.IsNullOrWhiteSpace(dto.Skill))
            {
                var skillTitle = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(dto.Skill.ToLowerInvariant());
                if (!label.StartsWith(skillTitle, StringComparison.OrdinalIgnoreCase))
                    label = $"{skillTitle} - {label}";
            }
            return dto.MeasurementKind == "diagnostic_mastery" ? $"{label} (diagnostic mastery, not answer accuracy)" : label;
        }

        var strengths = strengthDtos.Take(5).Select(s => (LabelWithSkill(s), (decimal)s.Accuracy)).ToList();
        var weaknesses = weaknessDtos.Take(5).Select(w => (LabelWithSkill(w), (decimal)w.Accuracy)).ToList();
        return (
            strengths.Count > 0 ? strengths : null,
            weaknesses.Count > 0 ? weaknesses : null
        );
    }
}
