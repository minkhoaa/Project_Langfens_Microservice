using attempt_service.Domain.Entities;
using attempt_service.Features.Analytics;
using attempt_service.Features.StudyPlan;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;
using Shared.PublicContracts.Contracts.Taxonomy;
using Xunit;

namespace attempt_service.Tests.Helpers;

public sealed class AcousticDiagnosticRegressionTests
{
    private const string Full = """{"scorer":"ens3_full_coverage_v1","status":"completed","coverage_verified":true,"phones_total":4,"phones_analyzed":4}""";
    private const string Partial = """{"scorer":"ens3_full_coverage_v1","status":"partial","coverage_verified":false,"phones_total":100,"phones_analyzed":1}""";
    private static Task Record(DiagnosticProfileService service, Guid user, double? score, string? provenance) =>
        service.RecordActivityAsync(Guid.NewGuid(), user, "PRONUNCIATION", "READ_ALOUD", Guid.NewGuid(),
            score, score.HasValue ? 1 : null, EvidenceSource.Ens3Acoustic, "phon.read_aloud", provenance, DateTime.UtcNow, default);

    [Theory]
    [InlineData(null)]
    [InlineData("{}")]
    [InlineData("not-json")]
    [InlineData(Partial)]
    [InlineData("""{"scorer":"ens3_full_coverage_v1","status":"completed","coverage_verified":true,"phones_total":100,"phones_analyzed":1}""")]
    public async Task RollingUpgradeAndLowCoverageKeepActivityButNeverCreateNumericMastery(string? provenance)
    {
        await using var db = new OfflineAttemptDbContext();
        var user = Guid.NewGuid();
        var svc = new DiagnosticProfileService(db);
        await Record(svc, user, 1, provenance);

        var activity = await db.LearnerActivities.SingleAsync();
        Assert.Null(activity.NormalizedScore);
        Assert.Equal(0, activity.EvidenceWeight);
        Assert.Empty(db.LearnerDiagnosticProfiles);
        Assert.Empty(db.LearnerSkillSnapshots);

        var (strengths, weaknesses) = await AnalyticsService.ComputeStrengthsWeaknessesAsync(db, user, default);
        Assert.Empty(strengths);
        Assert.Empty(weaknesses);
        var history = Assert.IsType<ApiResultDto>(((IValueHttpResult)await new AnalyticsService(db).GetRecentActivity(user, 5, default)).Value);
        Assert.Null(Assert.Single(Assert.IsType<RecentActivitiesDto>(history.data).Activities).Score);
    }

    [Fact]
    public async Task FullCoverageIsDiagnosticNotSyntheticCorrectAnswersOrBand()
    {
        await using var db = new OfflineAttemptDbContext();
        var user = Guid.NewGuid();
        var svc = new DiagnosticProfileService(db);
        await Record(svc, user, .75, Full);
        var profile = Assert.Single(db.LearnerDiagnosticProfiles);
        Assert.Equal(.75, profile.EwmaMastery);
        Assert.Null(Assert.Single(db.LearnerSkillSnapshots).EstimatedBand);

        var (strengths, _) = await AnalyticsService.ComputeStrengthsWeaknessesAsync(db, user, default);
        var strength = Assert.Single(strengths);
        Assert.Equal(75, strength.Accuracy);
        Assert.Equal("diagnostic_mastery", strength.MeasurementKind);
        Assert.Equal(1, strength.SampleCount);
        Assert.Null(strength.CorrectAnswers);
        Assert.Null(strength.TotalQuestions);

        db.StudyGoals.Add(new StudyGoal { UserId = user, CreatedAt = DateTime.UtcNow.AddDays(-1),
            TargetDate = DateTime.UtcNow.AddDays(30), TargetBandScore = 8m, StudyHoursPerDay = 1m,
            FocusSkills = ["SPEAKING"], IsActive = true });
        await db.SaveChangesAsync();
        var response = Assert.IsType<ApiResultDto>(((IValueHttpResult)await new StudyPlanService(db).GetProgress(user, default)).Value);
        var progress = Assert.IsType<GoalProgressDto>(response.data);
        Assert.Equal(0m, progress.Current.AvgScore);
        Assert.Equal(1, progress.Current.TestsCompleted); // still counts as completed study practice
    }

    [Fact]
    public async Task LegacyAcousticProjectionIsNotShownOrBlendedIntoQualifiedObservation()
    {
        await using var db = new OfflineAttemptDbContext();
        var user = Guid.NewGuid();
        db.LearnerDiagnosticProfiles.Add(new LearnerDiagnosticProfile
        {
            UserId = user, Skill = "PRONUNCIATION", KcTag = "phon.read_aloud", EwmaMastery = 1,
            TotalWeight = 99, SampleCount = 99, LastEvidenceSource = EvidenceSource.Ens3Acoustic, LastProvenanceJson = "{}"
        });
        db.LearnerSkillSnapshots.Add(new LearnerSkillSnapshot
        {
            UserId = user, Skill = "PRONUNCIATION", EwmaMastery = 1, ActivityCount = 99,
            WeightedSampleCount = 99, ScorerProvenance = EvidenceSource.Ens3Acoustic
        });
        db.LearnerActivities.Add(new LearnerActivity
        {
            EventId = Guid.NewGuid(), SourceId = Guid.NewGuid(), UserId = user, Skill = "PRONUNCIATION",
            ActivityType = "READ_ALOUD", Score = 1, MaxScore = 1, NormalizedScore = 1,
            EvidenceWeight = 1, EvidenceSource = EvidenceSource.Ens3Acoustic, KcTag = "phon.read_aloud",
            ProvenanceJson = "{}", OccurredAtUtc = DateTime.UtcNow.AddDays(-1)
        });
        await db.SaveChangesAsync();
        var (before, _) = await AnalyticsService.ComputeStrengthsWeaknessesAsync(db, user, default);
        Assert.Empty(before);
        var history = Assert.IsType<ApiResultDto>(((IValueHttpResult)await new AnalyticsService(db).GetRecentActivity(user, 5, default)).Value);
        Assert.Null(Assert.Single(Assert.IsType<RecentActivitiesDto>(history.data).Activities).Score);

        var svc = new DiagnosticProfileService(db);
        await Record(svc, user, .75, Full);
        var profile = Assert.Single(db.LearnerDiagnosticProfiles);
        var snapshot = Assert.Single(db.LearnerSkillSnapshots);
        Assert.Equal(.75, profile.EwmaMastery);
        Assert.Equal(1, profile.SampleCount);
        Assert.Equal(.75, snapshot.EwmaMastery);
        Assert.Equal(1, snapshot.ActivityCount);
        Assert.Equal(2, db.LearnerActivities.Count()); // historical rows preserved
        await Record(svc, user, 1, Partial);
        Assert.Equal(1, profile.SampleCount);
        Assert.Equal(.75, profile.EwmaMastery);
        Assert.Equal(1, snapshot.ActivityCount);
    }
}
