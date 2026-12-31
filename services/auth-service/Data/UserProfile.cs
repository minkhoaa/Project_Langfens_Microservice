using auth_service.Infrastructure.Persistence;

namespace auth_service.Data;

public class UserProfile
{
    public string UserId { get; set; } = default!;
    public string? DisplayName { get; set; }
    public double? TargetBand { get; set; }
    public string? CurrentLevel { get; set; }
    public string? StudyFocus { get; set; }
    public int? DailyMinutes { get; set; }
    public bool OnboardingCompleted { get; set; }
    public bool ConsentAiMemory { get; set; } = false;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public User? User { get; set; }
}
