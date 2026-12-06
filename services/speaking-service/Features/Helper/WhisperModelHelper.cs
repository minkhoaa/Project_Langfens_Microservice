using System.Security.Cryptography;
using Whisper.net;
using Whisper.net.Ggml;

namespace speaking_service.Features.Helper;

public static class WhisperModelHelper
{
    public static (string Name, GgmlType Type) ResolveModel(string? configured = null) =>
        (configured ?? Environment.GetEnvironmentVariable("WHISPER_MODEL"))?.Trim().ToLowerInvariant() switch
        {
            "tiny.en" => ("tiny.en", GgmlType.TinyEn),
            "small.en" => ("small.en", GgmlType.SmallEn),
            "medium.en" => ("medium.en", GgmlType.MediumEn),
            _ => ("base.en", GgmlType.BaseEn),
        };

    public static string ResolveModelPath(string? configuredPath = null)
    {
        var explicitPath = configuredPath ?? Environment.GetEnvironmentVariable("WHISPER_MODEL_PATH");
        if (!string.IsNullOrWhiteSpace(explicitPath))
            return Path.GetFullPath(explicitPath.Trim());

        var (name, _) = ResolveModel();
        var modelDir = Path.Combine(AppContext.BaseDirectory, "Models");
        return Path.Combine(modelDir, $"ggml-{name}.bin");
    }

    public static async Task<string> EnsureModelDownloadedAsync(CancellationToken ct = default)
    {
        var (_, type) = ResolveModel();
        var modelPath = ResolveModelPath();
        Directory.CreateDirectory(Path.GetDirectoryName(modelPath)!);

        if (!File.Exists(modelPath))
        {
            var tempPath = $"{modelPath}.{Guid.NewGuid():N}.tmp";
            try
            {
                await using var modelStream = await WhisperGgmlDownloader.Default.GetGgmlModelAsync(type, cancellationToken: ct);
                await using (var fileWriter = File.Create(tempPath))
                    await modelStream.CopyToAsync(fileWriter, ct);
                File.Move(tempPath, modelPath, overwrite: true);
            }
            catch
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
                throw;
            }
        }

        return modelPath;
    }
}

public interface IWhisperModelProvider
{
    string Status { get; }
    bool IsReady { get; }
    string? DegradedReason { get; }
    string ModelName { get; }
    string ModelPath { get; }
    string? ModelSha256 { get; }
    Task<WhisperFactory> GetFactoryAsync(CancellationToken ct);
    Task EnsureInitializedAsync(CancellationToken ct);
}

/// <summary>
/// Non-blocking Whisper model provider: never blocks app.Run() with synchronous 142MB downloads,
/// uses pre-baked weights immediately when present, and reports honest degraded state until ready.
/// </summary>
public sealed class WhisperModelProvider : IWhisperModelProvider, IDisposable
{
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private readonly ILogger<WhisperModelProvider> _logger;
    private WhisperFactory? _factory;
    private string? _sha256;

    public WhisperModelProvider(IConfiguration config, ILogger<WhisperModelProvider> logger)
    {
        _logger = logger;
        var (name, _) = WhisperModelHelper.ResolveModel(config["WHISPER_MODEL"]);
        ModelName = $"Whisper.net-{name}";
        ModelPath = WhisperModelHelper.ResolveModelPath(config["WHISPER_MODEL_PATH"]);

        if (File.Exists(ModelPath))
        {
            Status = "ready";
        }
        else
        {
            Status = "initializing";
            DegradedReason = "Whisper model weights are initializing in the background.";
        }
    }

    public string Status { get; private set; }
    public bool IsReady => Status == "ready" && File.Exists(ModelPath);
    public string? DegradedReason { get; private set; }
    public string ModelName { get; }
    public string ModelPath { get; }
    public string? ModelSha256 => _sha256 ??= File.Exists(ModelPath) ? ComputeSha256(ModelPath) : null;

    public async Task<WhisperFactory> GetFactoryAsync(CancellationToken ct)
    {
        if (_factory is not null) return _factory;

        await _initLock.WaitAsync(ct);
        try
        {
            if (_factory is not null) return _factory;
            if (!File.Exists(ModelPath))
                throw new InvalidOperationException(DegradedReason ?? "Whisper model weights are not available.");

            _factory = WhisperFactory.FromPath(ModelPath);
            _sha256 ??= ComputeSha256(ModelPath);
            Status = "ready";
            DegradedReason = null;
            return _factory;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async Task EnsureInitializedAsync(CancellationToken ct)
    {
        if (File.Exists(ModelPath))
        {
            Status = "ready";
            DegradedReason = null;
            _sha256 ??= ComputeSha256(ModelPath);
            return;
        }

        if (string.Equals(Environment.GetEnvironmentVariable("WHISPER_DISABLE_DOWNLOAD"), "true", StringComparison.OrdinalIgnoreCase))
        {
            Status = "degraded";
            DegradedReason = $"Pre-baked Whisper weights missing at '{ModelPath}' and WHISPER_DISABLE_DOWNLOAD=true.";
            _logger.LogWarning("{Reason}", DegradedReason);
            return;
        }

        try
        {
            Status = "downloading";
            _logger.LogInformation("Background Whisper warmup starting for {ModelPath}", ModelPath);
            await WhisperModelHelper.EnsureModelDownloadedAsync(ct);
            _sha256 = ComputeSha256(ModelPath);
            Status = "ready";
            DegradedReason = null;
            _logger.LogInformation("Whisper model ready at {ModelPath}", ModelPath);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Status = "degraded";
            DegradedReason = $"Whisper model initialization failed ({ex.GetType().Name}). Transcription is temporarily unavailable.";
            _logger.LogWarning(ex, "Whisper background warmup failed; service remains in honest degraded state.");
        }
    }

    private static string ComputeSha256(string path)
    {
        using var fs = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(fs));
    }

    public void Dispose()
    {
        _factory?.Dispose();
        _initLock.Dispose();
    }
}

public sealed class WhisperModelWarmupService(
    IWhisperModelProvider provider) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        provider.EnsureInitializedAsync(stoppingToken);
}
