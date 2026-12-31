using attempt_service.Domain.Entities;
using attempt_service.Domain.Enums;
using attempt_service.Features.Analytics;
using attempt_service.Features.Helpers;
using attempt_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;
using Shared.PublicContracts.Contracts.Taxonomy;

namespace attempt_service.Features.StudyPlan;

public interface IStudyPlanService
{
    Task<IResult> CreateOrUpdateGoal(Guid userId, CreateGoalRequest request, CancellationToken token);
    Task<IResult> GetActiveGoal(Guid userId, CancellationToken token);
    Task<IResult> GetProgress(Guid userId, CancellationToken token);
    Task<IResult> DeleteGoal(Guid userId, Guid goalId, CancellationToken token);
}

public class StudyPlanService(AttemptDbContext context) : IStudyPlanService
{
    public async Task<IResult> CreateOrUpdateGoal(Guid userId, CreateGoalRequest request, CancellationToken token)
    {
        // Validate input
        if (request.TargetBandScore < 5.0m || request.TargetBandScore > 9.0m)
            return Results.BadRequest(new ApiResultDto(false, "Target band score must be between 5.0 and 9.0", null!));
        
        if (request.TargetDate <= DateTime.UtcNow)
            return Results.BadRequest(new ApiResultDto(false, "Target date must be in the future", null!));
        
        if (request.StudyHoursPerDay < 0.5m || request.StudyHoursPerDay > 8.0m)
            return Results.BadRequest(new ApiResultDto(false, "Study hours per day must be between 0.5 and 8.0",null!));

        var normalizedTargetDate = request.TargetDate.Kind == DateTimeKind.Local
            ? request.TargetDate.ToUniversalTime()
            : DateTime.SpecifyKind(request.TargetDate, DateTimeKind.Utc);
        var normalizedSkills = request.FocusSkills is { Count: > 0 }
            ? request.FocusSkills
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s.Trim().ToUpperInvariant())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList()
            : new List<string> { "READING", "LISTENING" };

        // Update existing active goal in place so Id & CreatedAt (and accumulated progress) are preserved.
        var existingGoals = await context.StudyGoals
            .Where(g => g.UserId == userId && g.IsActive)
            .OrderByDescending(g => g.CreatedAt)
            .ToListAsync(token);

        StudyGoal goal;
        string responseMessage;
        if (existingGoals.Count > 0)
        {
            goal = existingGoals[0];
            goal.TargetBandScore = request.TargetBandScore;
            goal.TargetDate = normalizedTargetDate;
            goal.FocusSkills = normalizedSkills;
            goal.StudyHoursPerDay = request.StudyHoursPerDay;
            goal.UpdatedAt = DateTime.UtcNow;

            for (var i = 1; i < existingGoals.Count; i++)
                existingGoals[i].IsActive = false;

            responseMessage = "Goal updated";
        }
        else
        {
            goal = new StudyGoal
            {
                UserId = userId,
                TargetBandScore = request.TargetBandScore,
                TargetDate = normalizedTargetDate,
                FocusSkills = normalizedSkills,
                StudyHoursPerDay = request.StudyHoursPerDay,
                IsActive = true
            };
            context.StudyGoals.Add(goal);
            responseMessage = "Goal created";
        }

        await context.SaveChangesAsync(token);

        // Calculate weekly targets
        var daysRemaining = Math.Max(0, (int)(normalizedTargetDate - DateTime.UtcNow).TotalDays);
        var weeklyTargets = CalculateWeeklyTargets(goal);

        return Results.Ok(new ApiResultDto(true, responseMessage, new CreateGoalResponseDto(
            goal.Id,
            daysRemaining,
            weeklyTargets
        )));
    }

    public async Task<IResult> GetActiveGoal(Guid userId, CancellationToken token)
    {
        var goal = await context.StudyGoals
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.UserId == userId && g.IsActive, token);

        if (goal == null)
            return Results.Ok(new ApiResultDto(true, "No active goal found", null!));

        var dto = new StudyGoalDto(
            goal.Id,
            goal.TargetBandScore,
            goal.TargetDate,
            goal.FocusSkills,
            goal.StudyHoursPerDay,
            goal.IsActive,
            goal.CreatedAt
        );

        return Results.Ok(new ApiResultDto(true, "Goal fetched", dto));
    }

    public async Task<IResult> GetProgress(Guid userId, CancellationToken token)
    {
        var goal = await context.StudyGoals
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.UserId == userId && g.IsActive, token);

        if (goal == null)
            return Results.Ok(new ApiResultDto(true, "No active goal found", null));

        var attempts = await context.Attempts
            .AsNoTracking()
            .Where(a => a.UserId == userId 
                && a.Status == AttemptStatus.Graded
                && a.SubmittedAt >= goal.CreatedAt
                && a.ScaledScore.HasValue)
            .ToListAsync(token);

        var activities = await context.LearnerActivities
            .AsNoTracking()
            .Where(a => a.UserId == userId
                && a.ActivityType != "EXAM_ATTEMPT"
                && a.OccurredAtUtc >= goal.CreatedAt)
            .ToListAsync(token);

        var snapshots = await context.LearnerSkillSnapshots
            .AsNoTracking()
            .Where(s => s.UserId == userId && s.EstimatedBand.HasValue && s.EstimatedBand.Value > 0
                && s.Skill != "PRONUNCIATION")
            .ToListAsync(token);

        var attemptBands = attempts.Select(a =>
        {
            var isListening = string.Equals(
                AnalyticsService.ExtractAttemptSkill(a.PaperJson),
                "LISTENING",
                StringComparison.OrdinalIgnoreCase);
            return IeltsBandConverter.FromScaledPercent(a.ScaledScore!.Value, isListening: isListening);
        }).ToList();
        var activityBands = activities
            // Acoustic practice (even complete) is not an IELTS band observation.
            .Where(a => a.EvidenceWeight > 0 && a.NormalizedScore.HasValue
                && !AcousticDiagnosticEvidence.IsAcoustic(a.Skill, a.EvidenceSource))
            .Select(a => IeltsBandConverter.RoundHalfBand((decimal)(a.NormalizedScore!.Value * 9.0)))
            .ToList();
        var allBands = attemptBands.Concat(activityBands).ToList();

        var fallbackAvgBand = allBands.Count > 0
            ? IeltsBandConverter.RoundHalfBand(allBands.Average())
            : (snapshots.Count > 0 ? IeltsBandConverter.RoundHalfBand(snapshots.Average(s => s.EstimatedBand!.Value)) : 0m);

        // Keep /study-plan Current Band synced with /analytics Predicted Band (falling back only when no prediction exists).
        var predicted = await BandPredictorService.ComputePredictedBandAsync(context, userId, token);
        var avgBand = predicted is not null ? predicted.OverallBand : fallbackAvgBand;

        var completedTasks = attempts.Count + activities.Count;
        var studyHours = (attempts.Sum(a => a.DurationSec) + activities.Count * 600) / 3600;
        var currentProgress = new CurrentProgressDto(
            avgBand,
            completedTasks,
            studyHours
        );

        // Calculate progress metrics + true task-based Study Plan adherence %
        var totalDays = (goal.TargetDate - goal.CreatedAt).TotalDays;
        var daysElapsed = Math.Max(0, (DateTime.UtcNow - goal.CreatedAt).TotalDays);
        var timeProgress = totalDays > 0 ? (int)Math.Clamp(daysElapsed / totalDays * 100, 0, 100) : 100;

        var scoreProgress = avgBand > 0
            ? (int)Math.Min(100, avgBand / goal.TargetBandScore * 100)
            : 0;

        var weeklyTargets = CalculateWeeklyTargets(goal);
        var weeksElapsed = Math.Max(1.0, daysElapsed / 7.0);
        var plannedTasks = Math.Max(1, (int)Math.Ceiling(weeksElapsed * weeklyTargets.TestsPerWeek));
        var adherencePercent = (int)Math.Clamp(Math.Round((double)completedTasks / plannedTasks * 100.0), 0, 100);

        // Determine status using both adherence and band gap so 0% adherence or large gaps never read "AHEAD"
        string status = DetermineStatus(avgBand, goal.TargetBandScore, scoreProgress, timeProgress, adherencePercent, completedTasks);

        var progressMetrics = new ProgressMetricsDto(
            scoreProgress,
            timeProgress,
            status,
            adherencePercent,
            completedTasks,
            plannedTasks);

        var goalDto = new StudyGoalDto(
            goal.Id,
            goal.TargetBandScore,
            goal.TargetDate,
            goal.FocusSkills,
            goal.StudyHoursPerDay,
            goal.IsActive,
            goal.CreatedAt
        );

        return Results.Ok(new ApiResultDto(true, "Progress fetched", new GoalProgressDto(
            goalDto,
            currentProgress,
            progressMetrics
        )));
    }

    public async Task<IResult> DeleteGoal(Guid userId, Guid goalId, CancellationToken token)
    {
        var goal = await context.StudyGoals
            .FirstOrDefaultAsync(g => g.Id == goalId && g.UserId == userId, token);

        if (goal == null)
            return Results.NotFound(new ApiResultDto(false, "Goal not found", null));

        context.StudyGoals.Remove(goal);
        await context.SaveChangesAsync(token);

        return Results.Ok(new ApiResultDto(true, "Goal deleted", null));
    }

    private static WeeklyTargetsDto CalculateWeeklyTargets(StudyGoal goal)
    {
        // Recommend 2-4 tests per week based on study hours
        var testsPerWeek = goal.StudyHoursPerDay switch
        {
            <= 1.0m => 2,
            <= 2.0m => 3,
            <= 4.0m => 4,
            _ => 5
        };

        // Distribute focus across skills
        var focusDistribution = new Dictionary<string, int>();
        var skillCount = goal.FocusSkills.Count > 0 ? goal.FocusSkills.Count : 1;
        var percentPerSkill = 100 / skillCount;
        
        foreach (var skill in goal.FocusSkills)
            focusDistribution[skill] = percentPerSkill;

        return new WeeklyTargetsDto(testsPerWeek, goal.StudyHoursPerDay, focusDistribution);
    }

    private static string DetermineStatus(
        decimal avgBand,
        decimal targetBand,
        int scoreProgress,
        int timeProgress,
        int adherencePercent,
        int completedTasks)
    {
        if (completedTasks <= 0 || adherencePercent < 50)
            return "BEHIND";

        var bandGap = avgBand > 0 ? targetBand - avgBand : targetBand;

        if (avgBand > 0 && adherencePercent >= 80 &&
            (avgBand >= targetBand || (bandGap <= 1.0m && scoreProgress - timeProgress >= 10 && adherencePercent >= 100)))
        {
            return "AHEAD";
        }

        if ((avgBand > 0 && bandGap >= 2.0m && adherencePercent < 80) || scoreProgress - timeProgress <= -10)
            return "BEHIND";

        return "ON_TRACK";
    }
}
