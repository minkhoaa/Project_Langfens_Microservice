using System.Threading.Channels;

namespace writing_service.Features.Helper;

/// <summary>
/// Best-effort in-process wakeup signal for <see cref="WritingGradingJobWorker"/>.
/// PostgreSQL (<c>writing_grading_jobs</c>) is the durable source of truth; if this
/// bounded channel is full or the process restarts, the worker's startup and periodic
/// database scan still picks up and recovers all runnable jobs without blocking callers.
/// </summary>
public class WritingGradingJobQueue
{
    public const int DefaultCapacity = 256;

    private readonly Channel<Guid> _channel;

    public WritingGradingJobQueue(int capacity = DefaultCapacity)
    {
        _channel = Channel.CreateBounded<Guid>(new BoundedChannelOptions(Math.Max(1, capacity))
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
            SingleWriter = false,
        });
    }

    public bool TrySignal(Guid jobId) => _channel.Writer.TryWrite(jobId);

    public ValueTask EnqueueAsync(Guid jobId, CancellationToken ct = default)
    {
        _ = _channel.Writer.TryWrite(jobId);
        return ValueTask.CompletedTask;
    }

    public ValueTask<bool> WaitToReadAsync(CancellationToken ct)
        => _channel.Reader.WaitToReadAsync(ct);

    public bool TryDequeue(out Guid jobId)
        => _channel.Reader.TryRead(out jobId);

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken ct)
        => _channel.Reader.ReadAllAsync(ct);
}
