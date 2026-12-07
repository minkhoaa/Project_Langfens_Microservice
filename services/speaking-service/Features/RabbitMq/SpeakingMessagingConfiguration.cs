using MassTransit;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using speaking_service.Features.Pronunciation;
using speaking_service.Infrastructure.Persistence;

namespace speaking_service.Features.RabbitMq;

public static class SpeakingMessagingConfiguration
{
    /// <summary>
    /// Returns true for transient PostgreSQL/transport DB failures (e.g. serialization failure 40001,
    /// deadlock 40P01, connection blip, timeout) while explicitly excluding concurrency conflicts
    /// and caller cancellations.
    /// </summary>
    public static bool IsTransientDbException(Exception? ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is DbUpdateConcurrencyException or OperationCanceledException)
                return false;
            if (current is NpgsqlException { IsTransient: true } or TimeoutException)
                return true;
        }
        return false;
    }

    public static void ConfigureRetry(IReceiveEndpointConfigurator ep)
    {
        ep.UseMessageRetry(r =>
        {
            r.Ignore<UnauthorizedAccessException>();
            r.Exponential(5, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(2));
        });
    }

    /// <summary>
    /// Registers speaking-service consumers and EF Core Outbox/Inbox scoping.
    /// <list type="bullet">
    /// <item><see cref="SpeakingGradingConsumer"/> and <see cref="UserErasureRequestedConsumer"/> keep
    /// full endpoint-wide <c>UseEntityFrameworkOutbox&lt;SpeakingDbContext&gt;</c> (preserving <c>InboxState</c>
    /// deduplication and atomic Outbox for Placement Speaking and GDPR erasure).</item>
    /// <item><see cref="PronunciationConsumer"/> and <see cref="SpeakingGradingJobConsumer"/> opt out of
    /// endpoint-wide <c>REPEATABLE READ</c> transactions because they persist <c>"processing"</c> before
    /// 1-9 minutes of Whisper/ENS3/Groq inference and must never hide <c>"processing"</c> from polling clients
    /// or block concurrent cancel/delete/expiry. Both commit <c>"processing"</c> immediately and use a
    /// short-lived Bus Outbox commit scope for their final DB save + <c>LearningActivityCompletedEvent</c>.</item>
    /// </list>
    /// </summary>
    public static void ConfigureSpeakingBus(
        IBusRegistrationConfigurator cfg,
        Action<IEntityFrameworkOutboxConfigurator>? configureOutbox = null)
    {
        cfg.AddEntityFrameworkOutbox<SpeakingDbContext>(o =>
        {
            o.UsePostgres();
            o.UseBusOutbox();
            configureOutbox?.Invoke(o);
        });

        cfg.AddConsumer<SpeakingGradingConsumer, SpeakingGradingConsumerDefinition>();
        cfg.AddConsumer<SpeakingGradingJobConsumer, SpeakingGradingJobConsumerDefinition>();
        cfg.AddConsumer<PronunciationConsumer, PronunciationConsumerDefinition>();
        cfg.AddConsumer<UserErasureRequestedConsumer, UserErasureRequestedConsumerDefinition>();
    }
}
