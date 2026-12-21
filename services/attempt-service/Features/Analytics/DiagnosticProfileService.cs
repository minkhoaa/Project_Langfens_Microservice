using System.Text.Json;
using attempt_service.Domain.Entities;
using attempt_service.Features.Helpers;
using attempt_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts.Exam.Enums;
using Shared.PublicContracts.Contracts.Taxonomy;
using Shared.PublicContracts.Events;

namespace attempt_service.Features.Analytics;

public interface IDiagnosticProfileService
{
    Task RecordActivityAsync(
        Guid eventId,
        Guid userId,
        string skill,
        string activityType,
        Guid sourceId,
        double? score,
        double? maxScore,
        string evidenceSource,
        string? kcTag,
        string? provenanceJson,
        DateTime occurredAtUtc,
        CancellationToken token);

    Task RecordVocabularyActivatedAsync(VocabularyActivatedEvent msg, CancellationToken token);
}

public sealed class DiagnosticProfileService(
    AttemptDbContext db,
    ILogger<DiagnosticProfileService>? logger = null) : IDiagnosticProfileService
{
    private const double BaseEwmaAlpha = 0.35;
    private const double WeakEnterThreshold = 0.60;
    private const int WeakEnterMinSamples = 3;
    private const double MasteryExitThreshold = 0.75;
    private const int MasteryExitMinSessions = 2;
    private static readonly TimeSpan MasteryExitSessionGap = TimeSpan.FromHours(24);

    public async Task RecordVocabularyActivatedAsync(VocabularyActivatedEvent msg, CancellationToken token)
    {
        var kc = !string.IsNullOrWhiteSpace(msg.KcCode)
            ? msg.KcCode.Trim()
            : $"lex.{msg.Word.Trim().ToLowerInvariant()}";

        var provenance = JsonSerializer.Serialize(new
        {
            scorer = "vocabulary-service.sm2",
            word = msg.Word,
            sourceErrorId = msg.SourceErrorId,
            evidenceSource = EvidenceSource.Sm2Recall
        });

        await RecordActivityAsync(
            eventId: msg.EventId,
            userId: msg.UserId,
            skill: QuestionSkill.Vocabulary,
            activityType: "VOCABULARY_ACTIVATED",
            sourceId: msg.SourceErrorId ?? msg.EventId,
            score: 1.0,
            maxScore: 1.0,
            evidenceSource: EvidenceSource.Sm2Recall,
            kcTag: kc,
            provenanceJson: provenance,
            occurredAtUtc: msg.OccurredAtUtc,
            token: token);
    }

    public async Task RecordActivityAsync(
        Guid eventId,
        Guid userId,
        string skill,
        string activityType,
        Guid sourceId,
        double? score,
        double? maxScore,
        string evidenceSource,
        string? kcTag,
        string? provenanceJson,
        DateTime occurredAtUtc,
        CancellationToken token)
    {
        if (eventId != Guid.Empty)
        {
            var exists = await db.LearnerActivities
                .AsNoTracking()
                .AnyAsync(a => a.EventId == eventId, token);
            if (exists) return;
        }

        var normalizedSkill = string.IsNullOrWhiteSpace(skill)
            ? QuestionSkill.Reading
            : skill.Trim().ToUpperInvariant();
        var normalizedActivityType = string.IsNullOrWhiteSpace(activityType)
            ? "LEARNING_ACTIVITY"
            : activityType.Trim().ToUpperInvariant();
        var normalizedEvidence = string.IsNullOrWhiteSpace(evidenceSource)
            ? EvidenceSource.RoleplayHeuristic
            : evidenceSource.Trim();

        var weight = EvidenceSource.EvidenceWeight(normalizedEvidence);
        var normalizedScore = NormalizeScore(normalizedSkill, score, maxScore);
        var utcTime = occurredAtUtc.Kind == DateTimeKind.Utc
            ? occurredAtUtc
            : DateTime.SpecifyKind(occurredAtUtc, DateTimeKind.Utc);

        var activity = new LearnerActivity
        {
            Id = Guid.NewGuid(),
            EventId = eventId == Guid.Empty ? Guid.NewGuid() : eventId,
            UserId = userId,
            Skill = normalizedSkill,
            ActivityType = normalizedActivityType,
            SourceId = sourceId,
            Score = score,
            MaxScore = maxScore,
            NormalizedScore = normalizedScore,
            EvidenceSource = normalizedEvidence,
            EvidenceWeight = weight,
            KcTag = string.IsNullOrWhiteSpace(kcTag) ? null : kcTag.Trim(),
            ProvenanceJson = provenanceJson,
            OccurredAtUtc = utcTime,
            CreatedAtUtc = DateTime.UtcNow
        };
        db.LearnerActivities.Add(activity);

        // Zero-weight sources (roleplay_heuristic, asr_text_alignment) and coaching.roleplay.* tags
        // are logged in LearnerActivities for history, but NEVER mutate diagnostic mastery or bands.
        var isCoachingOnly = LangfensTaxonomy.IsCoachingRoleplay(kcTag);
        if (weight > 0.0 && !isCoachingOnly && normalizedScore.HasValue)
        {
            var effectiveAlpha = Math.Clamp(BaseEwmaAlpha * weight, 0.01, 1.0);
            var obs = normalizedScore.Value;

            var resolvedKc = !string.IsNullOrWhiteSpace(kcTag)
                ? kcTag.Trim()
                : $"skill.{normalizedSkill.ToLowerInvariant()}";

            await UpsertDiagnosticProfileAsync(
                userId,
                normalizedSkill,
                resolvedKc,
                obs,
                weight,
                effectiveAlpha,
                normalizedEvidence,
                provenanceJson,
                utcTime,
                token);

            await UpsertSkillSnapshotAsync(
                userId,
                normalizedSkill,
                obs,
                score,
                maxScore,
                weight,
                effectiveAlpha,
                normalizedEvidence,
                provenanceJson,
                utcTime,
                token);
        }
        else
        {
            // Still ensure snapshot tracks activity count / last seen for non-diagnostic activities if desired,
            // without altering EwmaMastery or EstimatedBand.
            logger?.LogDebug(
                "Recorded zero-weight or unscored activity {ActivityType} ({EvidenceSource}) for user {UserId}",
                normalizedActivityType, normalizedEvidence, userId);
        }

        await db.SaveChangesAsync(token);
    }

    private async Task UpsertDiagnosticProfileAsync(
        Guid userId,
        string skill,
        string kcTag,
        double observation,
        double weight,
        double alpha,
        string evidenceSource,
        string? provenanceJson,
        DateTime occurredAtUtc,
        CancellationToken token)
    {
        var profile = await db.LearnerDiagnosticProfiles
            .FirstOrDefaultAsync(p => p.UserId == userId && p.KcTag == kcTag, token);

        if (profile is null)
        {
            profile = new LearnerDiagnosticProfile
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Skill = skill,
                KcTag = kcTag,
                EwmaMastery = observation,
                TotalWeight = weight,
                SampleCount = 1,
                IsWeak = false,
                ConsecutiveMasterySessions = 0,
                LastEvidenceSource = evidenceSource,
                LastProvenanceJson = provenanceJson,
                UpdatedAtUtc = DateTime.UtcNow
            };
            db.LearnerDiagnosticProfiles.Add(profile);
        }
        else
        {
            profile.Skill = skill;
            profile.EwmaMastery = (1.0 - alpha) * profile.EwmaMastery + alpha * observation;
            profile.TotalWeight += weight;
            profile.SampleCount += 1;
            profile.LastEvidenceSource = evidenceSource;
            profile.LastProvenanceJson = provenanceJson;
            profile.UpdatedAtUtc = DateTime.UtcNow;
        }

        // Hysteresis Mastery-Exit state machine:
        // Enter weak when EwmaMastery < 0.60 with n >= 3;
        // Exit weak only after >= 2 sessions >= 24h apart with score >= 0.75 (and EwmaMastery >= 0.75).
        if (!profile.IsWeak)
        {
            if (profile.SampleCount >= WeakEnterMinSamples && profile.EwmaMastery < WeakEnterThreshold)
            {
                profile.IsWeak = true;
                profile.WeaknessEnteredAtUtc = occurredAtUtc;
                profile.ConsecutiveMasterySessions = 0;
                profile.LastMasterySessionAtUtc = null;
            }
        }
        else
        {
            if (observation >= MasteryExitThreshold)
            {
                if (profile.LastMasterySessionAtUtc is null)
                {
                    profile.ConsecutiveMasterySessions = 1;
                    profile.LastMasterySessionAtUtc = occurredAtUtc;
                }
                else if (occurredAtUtc - profile.LastMasterySessionAtUtc.Value >= MasteryExitSessionGap)
                {
                    profile.ConsecutiveMasterySessions += 1;
                    profile.LastMasterySessionAtUtc = occurredAtUtc;
                }

                if (profile.ConsecutiveMasterySessions >= MasteryExitMinSessions
                    && profile.EwmaMastery >= MasteryExitThreshold)
                {
                    profile.IsWeak = false;
                    profile.WeaknessExitedAtUtc = occurredAtUtc;
                }
            }
            else if (observation < WeakEnterThreshold)
            {
                profile.ConsecutiveMasterySessions = 0;
                profile.LastMasterySessionAtUtc = null;
            }
        }
    }

    private async Task UpsertSkillSnapshotAsync(
        Guid userId,
        string skill,
        double observation,
        double? rawScore,
        double? maxScore,
        double weight,
        double alpha,
        string evidenceSource,
        string? provenanceJson,
        DateTime occurredAtUtc,
        CancellationToken token)
    {
        var snapshot = await db.LearnerSkillSnapshots
            .FirstOrDefaultAsync(s => s.UserId == userId && s.Skill == skill, token);

        var observedBand = EstimateBandFromObservation(skill, rawScore, maxScore, observation);

        if (snapshot is null)
        {
            snapshot = new LearnerSkillSnapshot
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Skill = skill,
                EwmaMastery = observation,
                EstimatedBand = observedBand,
                ActivityCount = 1,
                WeightedSampleCount = weight,
                ScorerProvenance = BuildProvenanceLabel(evidenceSource, provenanceJson),
                LastActivityAtUtc = occurredAtUtc,
                UpdatedAtUtc = DateTime.UtcNow
            };
            db.LearnerSkillSnapshots.Add(snapshot);
        }
        else
        {
            snapshot.EwmaMastery = (1.0 - alpha) * snapshot.EwmaMastery + alpha * observation;
            if (observedBand.HasValue)
            {
                snapshot.EstimatedBand = snapshot.EstimatedBand.HasValue
                    ? IeltsBandConverter.RoundHalfBand(
                        (decimal)(1.0 - alpha) * snapshot.EstimatedBand.Value + (decimal)alpha * observedBand.Value)
                    : observedBand.Value;
            }
            snapshot.ActivityCount += 1;
            snapshot.WeightedSampleCount += weight;
            snapshot.ScorerProvenance = BuildProvenanceLabel(evidenceSource, provenanceJson);
            snapshot.LastActivityAtUtc = occurredAtUtc;
            snapshot.UpdatedAtUtc = DateTime.UtcNow;
        }
    }

    internal static double? NormalizeScore(string skill, double? score, double? maxScore)
    {
        if (!score.HasValue) return null;
        if (maxScore is > 0)
            return Math.Clamp(score.Value / maxScore.Value, 0.0, 1.0);

        if (skill is "WRITING" or "SPEAKING" && score.Value is >= 0 and <= 9.0)
            return Math.Clamp(score.Value / 9.0, 0.0, 1.0);

        if (score.Value is >= 0 and <= 1.0)
            return score.Value;

        if (score.Value is > 1.0 and <= 100.0)
            return Math.Clamp(score.Value / 100.0, 0.0, 1.0);

        return null;
    }

    private static decimal? EstimateBandFromObservation(string skill, double? score, double? maxScore, double normalized)
    {
        if (skill is not ("READING" or "LISTENING" or "WRITING" or "SPEAKING"))
            return null;

        if (score.HasValue && (maxScore is 9.0 || (maxScore is null && skill is "WRITING" or "SPEAKING" && score.Value <= 9.0)))
            return IeltsBandConverter.RoundHalfBand((decimal)score.Value);

        var pct = (decimal)(normalized * 100.0);
        return skill switch
        {
            "READING" => IeltsBandConverter.FromScaledPercent(pct, isListening: false),
            "LISTENING" => IeltsBandConverter.FromScaledPercent(pct, isListening: true),
            _ => IeltsBandConverter.RoundHalfBand((decimal)(normalized * 9.0))
        };
    }

    private static string BuildProvenanceLabel(string evidenceSource, string? provenanceJson)
    {
        if (string.IsNullOrWhiteSpace(provenanceJson))
            return evidenceSource;

        try
        {
            using var doc = JsonDocument.Parse(provenanceJson);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                var scorer = doc.RootElement.TryGetProperty("scorer", out var s) && s.ValueKind == JsonValueKind.String
                    ? s.GetString()
                    : doc.RootElement.TryGetProperty("model", out var m) && m.ValueKind == JsonValueKind.String
                        ? m.GetString()
                        : null;
                if (!string.IsNullOrWhiteSpace(scorer))
                    return $"{evidenceSource}:{scorer}";
            }
        }
        catch { }
        return evidenceSource;
    }
}
