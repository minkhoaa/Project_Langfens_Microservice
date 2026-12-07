using MassTransit;
using Microsoft.EntityFrameworkCore;
using Shared.PublicContracts.Events;
using speaking_service.Features.Pronunciation;
using speaking_service.Features.Roleplay;
using speaking_service.Features.Storage;
using speaking_service.Infrastructure.Persistence;

namespace speaking_service.Features.RabbitMq;

/// <summary>
/// GDPR / Decree 13 right-to-erasure consumer: wipes user speaking audio, submissions,
/// evaluations, diagnostic summaries, grading jobs, roleplay history, memory facts, and Qdrant vectors.
/// </summary>
public sealed class UserErasureRequestedConsumer(
    SpeakingDbContext db,
    IPronunciationAudioStore audioStore,
    ISpeakingObjectStorage objectStorage,
    IAiMemoryClient aiMemory,
    ILogger<UserErasureRequestedConsumer> logger) : IConsumer<UserErasureRequestedEvent>
{
    public async Task Consume(ConsumeContext<UserErasureRequestedEvent> context)
    {
        var userId = context.Message.UserId;
        var ct = context.CancellationToken;
        if (userId == Guid.Empty) return;

        var aiWiped = await aiMemory.DeleteAllUserMemoryAsync(userId, ct);
        if (!aiWiped)
            throw new InvalidOperationException($"Failed to wipe Qdrant speaking memory for user {userId}; retrying erasure.");

        var l1l2Wiped = await aiMemory.WipeAssistantL1L2MemoryAsync(userId, ct);
        if (!l1l2Wiped)
            throw new InvalidOperationException($"Failed to wipe Redis L1/L2 assistant memory for user {userId}; retrying erasure.");

        var analyses = await db.PronunciationAnalyses.Where(a => a.UserId == userId).ToListAsync(ct);
        foreach (var a in analyses)
        {
            audioStore.Delete(a.Id);
            if (!string.IsNullOrWhiteSpace(a.StorageObjectKey))
                await objectStorage.DeleteAsync(a.StorageObjectKey, ct);
        }
        if (analyses.Count > 0) db.PronunciationAnalyses.RemoveRange(analyses);

        var jobs = await db.SpeakingGradingJobs.Where(j => j.UserId == userId).ToListAsync(ct);
        foreach (var j in jobs)
        {
            if (!string.IsNullOrWhiteSpace(j.AudioObjectKey))
                await objectStorage.DeleteAsync(j.AudioObjectKey, ct);
        }
        if (jobs.Count > 0) db.SpeakingGradingJobs.RemoveRange(jobs);

        // Also sweep any untracked placement/upload audio objects stored under speaking/{userId:N}/
        await objectStorage.DeleteByPrefixAsync($"speaking/{userId:N}/", ct);

        var summaries = await db.PronunciationDiagnosticSummaries.Where(s => s.UserId == userId).ToListAsync(ct);
        if (summaries.Count > 0) db.PronunciationDiagnosticSummaries.RemoveRange(summaries);

        var submissions = await db.SpeakingSubmissions
            .Include(s => s.SpeakingEvaluations)
            .Where(s => s.UserId == userId)
            .ToListAsync(ct);
        foreach (var sub in submissions)
        {
            if (sub.SpeakingEvaluations.Count > 0)
                db.SpeakingEvaluations.RemoveRange(sub.SpeakingEvaluations);
        }
        if (submissions.Count > 0) db.SpeakingSubmissions.RemoveRange(submissions);

        var sessions = await db.RoleplaySessions
            .Include(s => s.Turns)
            .Where(s => s.UserId == userId)
            .ToListAsync(ct);
        if (sessions.Count > 0) db.RoleplaySessions.RemoveRange(sessions);

        var facts = await db.LearnerMemoryFacts.Where(f => f.UserId == userId).ToListAsync(ct);
        if (facts.Count > 0) db.LearnerMemoryFacts.RemoveRange(facts);

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Completed speaking-service GDPR erasure for user {UserId}", userId);
    }
}

public sealed class UserErasureRequestedConsumerDefinition : ConsumerDefinition<UserErasureRequestedConsumer>
{
    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<UserErasureRequestedConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        SpeakingMessagingConfiguration.ConfigureRetry(endpointConfigurator);
        endpointConfigurator.UseEntityFrameworkOutbox<SpeakingDbContext>(context);
    }
}
