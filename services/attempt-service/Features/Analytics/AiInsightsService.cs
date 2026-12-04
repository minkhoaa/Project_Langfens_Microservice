using System.Text.Json;
using attempt_service.Domain.Enums;
using attempt_service.Features.Helpers;
using attempt_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using OpenAI.Chat;

namespace attempt_service.Features.Analytics;

public interface IAiInsightsService
{
    Task<IResult> GetAiInsights(Guid userId, CancellationToken token);
}

public class AiInsightsService : IAiInsightsService
{
    private readonly AttemptDbContext _context;
    private readonly ChatClient _chatClient;
    private readonly ILogger<AiInsightsService> _logger;

    public AiInsightsService(
        AttemptDbContext context,
        ChatClient chatClient,
        ILogger<AiInsightsService> logger)
    {
        _context = context;
        _chatClient = chatClient;
        _logger = logger;
    }

    public async Task<IResult> GetAiInsights(Guid userId, CancellationToken token)
    {
        var placementResults = await _context.PlacementResults
            .AsNoTracking()
            .Where(pr => pr.UserId == userId && pr.Band > 0)
            .OrderByDescending(pr => pr.CreatedAt)
            .Take(20)
            .ToListAsync(token);

        var placementAttemptIds = placementResults.Select(pr => pr.AttemptId).ToHashSet();

        var gradedAttempts = await _context.Attempts
            .AsNoTracking()
            .Where(a => a.UserId == userId
                && a.Status == AttemptStatus.Graded
                && a.ScaledScore.HasValue
                && !placementAttemptIds.Contains(a.Id))
            .OrderByDescending(a => a.SubmittedAt ?? a.CreatedAt)
            .Take(20)
            .ToListAsync(token);

        var overallBands = new List<decimal>();
        var readingBands = new List<decimal>();
        var listeningBands = new List<decimal>();
        var writingBands = new List<decimal>();
        var speakingBands = new List<decimal>();

        foreach (var pr in placementResults)
        {
            overallBands.Add(pr.Band);
            if (pr.ReadingTotal > 0)
                readingBands.Add(IeltsBandConverter.FromScaledPercent((decimal)pr.ReadingCorrect / pr.ReadingTotal * 100m));
            if (pr.ListeningTotal > 0)
                listeningBands.Add(IeltsBandConverter.FromScaledPercent((decimal)pr.ListeningCorrect / pr.ListeningTotal * 100m, isListening: true));
            if (pr.WritingBand is > 0)
                writingBands.Add(pr.WritingBand.Value);
            if (pr.SpeakingBand is > 0)
                speakingBands.Add(pr.SpeakingBand.Value);
        }

        foreach (var attempt in gradedAttempts)
        {
            var skill = AnalyticsService.ExtractAttemptSkill(attempt.PaperJson);
            var isReading = string.Equals(skill, "READING", StringComparison.OrdinalIgnoreCase);
            var isListening = string.Equals(skill, "LISTENING", StringComparison.OrdinalIgnoreCase);
            if (!isReading && !isListening) continue;

            var band = IeltsBandConverter.FromScaledPercent(attempt.ScaledScore!.Value, isListening: isListening);
            overallBands.Add(band);
            if (isReading) readingBands.Add(band);
            else listeningBands.Add(band);
        }

        if (overallBands.Count < 1)
        {
            return Results.Ok(new
            {
                isSuccess = false,
                message = "Need at least 1 completed test for AI insights",
                data = (object?)null
            });
        }

        var overallBand = IeltsBandConverter.RoundHalfBand(overallBands.Average());
        decimal? readingBand = readingBands.Count > 0 ? IeltsBandConverter.RoundHalfBand(readingBands.Average()) : null;
        decimal? listeningBand = listeningBands.Count > 0 ? IeltsBandConverter.RoundHalfBand(listeningBands.Average()) : null;
        decimal? writingBand = writingBands.Count > 0 ? IeltsBandConverter.RoundHalfBand(writingBands.Average()) : null;
        decimal? speakingBand = speakingBands.Count > 0 ? IeltsBandConverter.RoundHalfBand(speakingBands.Average()) : null;

        var (strengths, weaknesses) = await GetStrengthsWeaknesses(userId, token);

        var userPrompt = AiInsightsPrompt.BuildUserPrompt(
            overallBand,
            readingBand,
            listeningBand,
            writingBand,
            speakingBand,
            overallBands.Count >= 5 ? "High" : overallBands.Count >= 3 ? "Medium" : "Low",
            overallBands.Count,
            strengths,
            weaknesses
        );

        try
        {
            var messages = new List<ChatMessage>
            {
                new SystemChatMessage(AiInsightsPrompt.SystemPrompt),
                new UserChatMessage(userPrompt)
            };

            var options = new ChatCompletionOptions
            {
                Temperature = 0.3f,
                MaxOutputTokenCount = 800,
                ResponseFormat = ChatResponseFormat.CreateJsonObjectFormat()
            };

            var completion = await _chatClient.CompleteChatAsync(messages, options, token);
            var content = completion.Value.Content.FirstOrDefault()?.Text;

            if (string.IsNullOrWhiteSpace(content))
            {
                _logger.LogWarning("Azure OpenAI returned empty content for AI insights");
                return Results.Ok(new
                {
                    isSuccess = false,
                    message = "AI could not generate insights",
                    data = (object?)null
                });
            }

            var trimmed = content.Trim();
            if (trimmed.StartsWith("```"))
            {
                var lines = trimmed.Split('\n');
                trimmed = string.Join('\n', lines.Skip(1).TakeWhile(l => !l.StartsWith("```")));
            }

            var llmResponse = JsonSerializer.Deserialize<LlmInsightsResponse>(trimmed, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (llmResponse == null)
            {
                return Results.Ok(new
                {
                    isSuccess = false,
                    message = "Failed to parse AI response",
                    data = (object?)null
                });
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
            _logger.LogError(ex, "Failed to generate AI insights for user {UserId}", userId);
            return Results.Ok(new
            {
                isSuccess = false,
                message = "Failed to generate AI insights",
                data = (object?)null
            });
        }
    }

    private async Task<(List<(string type, decimal accuracy)>? strengths, List<(string type, decimal accuracy)>? weaknesses)>
        GetStrengthsWeaknesses(Guid userId, CancellationToken token)
    {
        var (strengthDtos, weaknessDtos) = await AnalyticsService.ComputeStrengthsWeaknessesAsync(_context, userId, token);
        var strengths = strengthDtos.Select(s => (s.Type, (decimal)s.Accuracy)).ToList();
        var weaknesses = weaknessDtos.Select(w => (w.Type, (decimal)w.Accuracy)).ToList();
        return (
            strengths.Count > 0 ? strengths : null,
            weaknesses.Count > 0 ? weaknesses : null
        );
    }
}
