namespace attempt_service.Features.Analytics;

public static class AiInsightsPrompt
{
    public const string SystemPrompt = """
You are an expert IELTS tutor analyzing a student's test performance data.
Based on the provided data, generate helpful insights and study recommendations.

RESPONSE FORMAT (JSON only):
{
  "summary": "2-3 sentence natural language summary of current level and recent progress",
  "trendAnalysis": "1-2 sentences about improvement trend or areas needing attention",
  "recommendations": [
    "Specific actionable tip 1",
    "Specific actionable tip 2",
    "Specific actionable tip 3"
  ],
  "focusAreas": [
    {
      "skill": "Reading|Listening|Writing|Speaking",
      "area": "Specific area like 'Matching Headings' or 'Task Response'",
      "reason": "Brief explanation why this needs focus",
      "priority": 1
    }
  ]
}

GUIDELINES:
- Address the learner directly in the second person ("You...", "Your...") — never refer to them in the third person ("the student", "the learner")
- STRICT FACTUAL GROUNDING: NEVER contradict the exact per-skill bands or per-skill trend directions provided in STUDENT DATA. If two skills have different bands (for example Writing 4.5 vs Speaking 3.5), NEVER state or imply they are equal or match; cite the exact band numbers
- NEVER contradict a skill's computed chronological trend (improving, stable, declining, or insufficient data)
- NEVER classify Placement tests or placement results under Reading — Placement is a separate multi-skill diagnostic test
- Always refer to the Confidence field explicitly as "prediction confidence" (e.g., "The prediction confidence is currently low because..."); NEVER write "Your confidence is low" or imply the learner lacks personal self-confidence
- If prediction confidence is "Low", NEVER claim predictions are certain; note that completing more tests will improve prediction accuracy
- Be encouraging but honest
- Give specific, actionable recommendations (not generic advice)
- Focus on 2-4 priority areas maximum
- Write the summary, trend analysis, recommendations, and focus area reasons in clear English
- Keep responses concise and practical
""";

    public static string BuildUserPrompt(
        decimal overallBand,
        decimal? readingBand,
        decimal? listeningBand,
        decimal? writingBand,
        decimal? speakingBand,
        string confidence,
        int sampleSize,
        List<(string type, decimal accuracy)>? strengths,
        List<(string type, decimal accuracy)>? weaknesses,
        IReadOnlyDictionary<string, string>? skillTrends = null)
    {
        var strengthsStr = strengths != null && strengths.Count > 0
            ? string.Join(", ", strengths.Select(s => $"{s.type}: {s.accuracy:F0}%"))
            : "No data";
            
        var weaknessesStr = weaknesses != null && weaknesses.Count > 0
            ? string.Join(", ", weaknesses.Select(w => $"{w.type}: {w.accuracy:F0}%"))
            : "No data";

        string FormatSkillLine(string label, string key, decimal? band)
        {
            var bandStr = band.HasValue ? $"Band {band.Value:F1}" : "N/A";
            var trend = skillTrends != null && skillTrends.TryGetValue(key, out var t) && !string.IsNullOrWhiteSpace(t)
                ? t
                : "no data";
            return $"- {label}: {bandStr} (chronological trend: {trend})";
        }

        var scoredSkills = new (string Name, decimal? Band)[]
        {
            ("Reading", readingBand),
            ("Listening", listeningBand),
            ("Writing", writingBand),
            ("Speaking", speakingBand),
        }
        .Where(s => s.Band.HasValue)
        .Select(s => (s.Name, Band: s.Band!.Value))
        .OrderByDescending(s => s.Band)
        .ToList();

        var skillRankingLine = scoredSkills.Count >= 2
            ? $"- Highest skill: {scoredSkills[0].Name} (Band {scoredSkills[0].Band:F1}); Lowest skill: {scoredSkills[^1].Name} (Band {scoredSkills[^1].Band:F1})"
            : scoredSkills.Count == 1
                ? $"- Only scored skill so far: {scoredSkills[0].Name} (Band {scoredSkills[0].Band:F1})"
                : "- Skill ranking: No individual skill bands yet";

        return $"""
STUDENT DATA (EXACT VALUES — DO NOT CONTRADICT):
- Overall Predicted Band: {overallBand:F1}
- Prediction Confidence: {confidence} (based on {sampleSize} completed attempts — refer to this as "prediction confidence", NOT learner self-confidence)
{FormatSkillLine("Reading", "READING", readingBand)}
{FormatSkillLine("Listening", "LISTENING", listeningBand)}
{FormatSkillLine("Writing", "WRITING", writingBand)}
{FormatSkillLine("Speaking", "SPEAKING", speakingBand)}
{skillRankingLine}
- Strengths: {strengthsStr}
- Weaknesses: {weaknessesStr}

Generate insights and recommendations strictly grounded in these exact bands and chronological trends.
""";
    }
}
