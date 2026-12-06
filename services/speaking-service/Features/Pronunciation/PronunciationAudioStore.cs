using System.Security.Cryptography;
using speaking_service.Features.Helper;

namespace speaking_service.Features.Pronunciation;

public sealed record StoredPronunciationAudio(
    string OriginalSha256,
    string AudioSha256,
    AudioQualityReport? AudioQuality = null);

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
    // Private local audio storage assumes a single speaking-service instance; use private shared storage before scaling horizontally.
    private readonly string _root;

    public PronunciationAudioStore(IConfiguration config, IWebHostEnvironment environment)
    {
        _root = Path.GetFullPath(config["Pronunciation:StoragePath"] ?? Path.Combine(environment.ContentRootPath, ".pronunciation-data"));
        Directory.CreateDirectory(_root);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(_root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private string PathFor(Guid id) => Path.Combine(_root, $"{id:N}.wav");
    public Stream Open(Guid id) => File.OpenRead(PathFor(id));
    public void Delete(Guid id) => File.Delete(PathFor(id));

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
            var quality = await AudioNormalizer.NormalizeTo16KWavWithQualityAsync(input, PathFor(id), ct);
            await using var normalized = Open(id);
            return new(originalSha, Convert.ToHexStringLower(await SHA256.HashDataAsync(normalized, ct)), quality);
        }
        catch { Delete(id); throw; }
        finally { File.Delete(input); }
    }
}
