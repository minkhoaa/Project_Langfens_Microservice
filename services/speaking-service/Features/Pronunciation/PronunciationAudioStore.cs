using System.Security.Cryptography;
using speaking_service.Features.Helper;
using speaking_service.Features.Storage;

namespace speaking_service.Features.Pronunciation;

public sealed record StoredPronunciationAudio(
    string OriginalSha256,
    string AudioSha256,
    AudioQualityReport? AudioQuality = null,
    string? StorageObjectKey = null);

public interface IPronunciationAudioStore
{
    Task<StoredPronunciationAudio> SaveAsync(Guid id, IFormFile audio, CancellationToken ct);
    Stream Open(Guid id);
    void Delete(Guid id);
    void PruneExpiredFiles(DateTimeOffset now);
}

public sealed class PronunciationAudioStore : IPronunciationAudioStore
{
    public const int MaxBytes = AudioNormalizer.MaxBytes;
    // When MinIO/S3 (ISpeakingObjectStorage) is configured, normalized 16 kHz WAVs are persisted
    // to shared private object storage (pronunciation/{id:N}.wav) and local temp files are deleted
    // immediately so speaking-service replicas can scale horizontally without local-disk affinity.
    // Falls back to private local directory (0700) only when S3/MinIO is unconfigured.
    private readonly string _root;
    private readonly ISpeakingObjectStorage? _objectStorage;

    public PronunciationAudioStore(
        IConfiguration config,
        IWebHostEnvironment environment,
        ISpeakingObjectStorage? objectStorage = null)
    {
        _objectStorage = objectStorage;
        _root = Path.GetFullPath(config["Pronunciation:StoragePath"] ?? Path.Combine(environment.ContentRootPath, ".pronunciation-data"));
        Directory.CreateDirectory(_root);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(_root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    public bool UsesSharedObjectStorage => _objectStorage is { IsS3Configured: true };
    public static string StorageKeyFor(Guid id) => $"pronunciation/{id:N}.wav";

    private string PathFor(Guid id) => Path.Combine(_root, $"{id:N}.wav");
    public Stream Open(Guid id) => File.OpenRead(PathFor(id));

    public Task<Stream> OpenAsync(Guid id, string? storageObjectKey, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(storageObjectKey) && _objectStorage is not null)
            return _objectStorage.OpenAsync(storageObjectKey, ct);
        if (UsesSharedObjectStorage)
            return _objectStorage!.OpenAsync(StorageKeyFor(id), ct);
        return Task.FromResult(Open(id));
    }

    public void Delete(Guid id) => File.Delete(PathFor(id));

    public async Task DeleteAsync(Guid id, string? storageObjectKey, CancellationToken ct)
    {
        Delete(id);
        var key = !string.IsNullOrWhiteSpace(storageObjectKey)
            ? storageObjectKey
            : (UsesSharedObjectStorage ? StorageKeyFor(id) : null);
        if (!string.IsNullOrWhiteSpace(key) && _objectStorage is not null)
            await _objectStorage.DeleteAsync(key, ct);
    }

    public void PruneExpiredFiles(DateTimeOffset now)
    {
        foreach (var path in Directory.EnumerateFiles(_root))
        {
            var extension = Path.GetExtension(path);
            if (extension is not (".wav" or ".upload" or ".pcm")) continue;
            var name = Path.GetFileNameWithoutExtension(path);
            if (extension == ".pcm") name = Path.GetFileNameWithoutExtension(name);
            if (!Guid.TryParseExact(name, "N", out _)) continue;
            var retention = extension == ".wav" ? TimeSpan.FromHours(24) : TimeSpan.FromMinutes(15);
            if (File.GetLastWriteTimeUtc(path) <= now.UtcDateTime - retention) File.Delete(path);
        }
    }

    public async Task<StoredPronunciationAudio> SaveAsync(Guid id, IFormFile audio, CancellationToken ct)
    {
        if (audio.Length is <= 0 or > MaxBytes)
            throw new InvalidDataException("Use a non-empty recording up to 25 MiB.");
        var input = Path.Combine(_root, $"{id:N}.upload");
        var localWav = PathFor(id);
        string? uploadedKey = null;
        try
        {
            await using (var target = new FileStream(input, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await using (var source = audio.OpenReadStream())
            {
                var buffer = new byte[65536];
                int read, total = 0;
                while ((read = await source.ReadAsync(buffer, ct)) > 0)
                {
                    total += read;
                    if (total > MaxBytes) throw new InvalidDataException("Recording exceeds 25 MiB.");
                    await target.WriteAsync(buffer.AsMemory(0, read), ct);
                }
            }
            string originalSha;
            await using (var source = File.OpenRead(input))
                originalSha = Convert.ToHexStringLower(await SHA256.HashDataAsync(source, ct));
            var quality = await AudioNormalizer.NormalizeTo16KWavWithQualityAsync(input, localWav, ct);
            string audioSha;
            await using (var normalized = File.OpenRead(localWav))
                audioSha = Convert.ToHexStringLower(await SHA256.HashDataAsync(normalized, ct));

            if (UsesSharedObjectStorage)
            {
                var objectKey = StorageKeyFor(id);
                await using (var normalized = File.OpenRead(localWav))
                    await _objectStorage!.SaveStreamAsync(objectKey, normalized, "audio/wav", ct);
                uploadedKey = objectKey;
                // Remove local temp WAV immediately so no node-local audio state remains.
                File.Delete(localWav);
                return new(originalSha, audioSha, quality, objectKey);
            }

            return new(originalSha, audioSha, quality, null);
        }
        catch
        {
            Delete(id);
            if (!string.IsNullOrWhiteSpace(uploadedKey) && _objectStorage is not null)
            {
                try { await _objectStorage.DeleteAsync(uploadedKey, CancellationToken.None); }
                catch { /* best-effort cleanup */ }
            }
            throw;
        }
        finally { File.Delete(input); }
    }
}
