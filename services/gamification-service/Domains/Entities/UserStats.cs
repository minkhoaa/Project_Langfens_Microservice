namespace gamification_service.Domains.Entities;

public class UserStats
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string? DisplayName { get; set; } // Public display name for leaderboard (never store full email)
    public int TotalXp { get; set; }
    public int Level { get; set; } = 1;
    public int CurrentStreak { get; set; }
    public int LongestStreak { get; set; }
    public DateTime? LastActivityDate { get; set; }
    public int TotalTestsCompleted { get; set; }
    public int TotalCardsReviewed { get; set; }
    public int TotalLessonsCompleted { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public static string SanitizeDisplayName(string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return "IELTS Learner";

        var trimmed = displayName.Trim();
        var atIndex = trimmed.IndexOf('@');
        if (atIndex >= 0)
        {
            var localPart = trimmed[..atIndex].Trim();
            return string.IsNullOrEmpty(localPart) ? "IELTS Learner" : localPart;
        }

        return trimmed;
    }

    public static int CalculateLevel(int totalXp)
    {
        // Cumulative XP thresholds: Level 2 at 100, Level 3 at 350, Level 4 at 750, Level 5 at 1300...
        // Increment per level l: l * 100 + (l - 1) * 50
        int level = 1;
        int requiredXp = 100;
        while (totalXp >= requiredXp)
        {
            level++;
            requiredXp += level * 100 + (level - 1) * 50;
        }
        return level;
    }

    public static int GetXpForNextLevel(int currentLevel)
    {
        int totalRequired = 0;
        for (int l = 1; l <= currentLevel; l++)
        {
            totalRequired += l * 100 + (l - 1) * 50;
        }
        return totalRequired;
    }
}
