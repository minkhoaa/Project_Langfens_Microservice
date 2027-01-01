using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Moq;
using speaking_service.Features.Pronunciation;
using speaking_service.Features.Storage;
using Xunit;

namespace SpeakingPronunciation.Tests;

public sealed class PronunciationAudioStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"langfens-pronunciation-store-test-{Guid.NewGuid():N}");
    private PronunciationAudioStore Store(ISpeakingObjectStorage? objectStorage = null, string? root = null)
    {
        var dir = root ?? _root;
        var env = new Mock<IWebHostEnvironment>(); env.SetupGet(e => e.ContentRootPath).Returns(dir);
        return new(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Pronunciation:StoragePath"] = dir }).Build(),
            env.Object,
            objectStorage);
    }
    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

    private static FormFile Wav(double seconds)
    {
        var data = new MemoryStream(); using var writer = new BinaryWriter(data, System.Text.Encoding.ASCII, leaveOpen: true);
        var length = (int)(seconds * 16000) * 2;
        writer.Write("RIFF"u8); writer.Write(length + 36); writer.Write("WAVEfmt "u8); writer.Write(16);
        writer.Write((short)1); writer.Write((short)1); writer.Write(16000); writer.Write(32000); writer.Write((short)2); writer.Write((short)16);
        writer.Write("data"u8); writer.Write(length); writer.Write(new byte[length]); writer.Flush(); data.Position = 0;
        return new(data, 0, data.Length, "audio", "../../untrusted-file-name.wav");
    }

    [Fact]
    public async Task DecoderKeepsFullDurationAndRejectsOverLimitInsteadOfTruncating()
    {
        var store = Store(); var id = Guid.NewGuid();
        var stored = await store.SaveAsync(id, Wav(.5), default);
        Assert.Equal(64, stored.AudioSha256.Length);
        Assert.Null(stored.StorageObjectKey);
        await using (var normalized = store.Open(id)) Assert.Equal(16044, normalized.Length);
        Assert.Single(Directory.GetFiles(_root));
        await Assert.ThrowsAsync<InvalidDataException>(() => store.SaveAsync(Guid.NewGuid(), Wav(180.1), default));
        Assert.Single(Directory.GetFiles(_root));
        store.Delete(id); Assert.Empty(Directory.GetFiles(_root));
    }

    [Fact]
    public async Task SharedObjectStorage_UploadsNormalizedWav_DeletesLocalTempFile_AndAllowsCrossReplicaRead()
    {
        var sharedBucket = new ConcurrentDictionary<string, byte[]>(StringComparer.Ordinal);
        var objectStorage = new Mock<ISpeakingObjectStorage>();
        objectStorage.SetupGet(s => s.IsS3Configured).Returns(true);
        objectStorage.Setup(s => s.SaveStreamAsync(It.IsAny<string>(), It.IsAny<Stream>(), "audio/wav", It.IsAny<CancellationToken>()))
            .Returns<string, Stream, string, CancellationToken>(async (key, stream, ctType, ct) =>
            {
                using var ms = new MemoryStream();
                await stream.CopyToAsync(ms, ct);
                var bytes = ms.ToArray();
                sharedBucket[key] = bytes;
                return new StoredObjectInfo(key, ctType, bytes.Length, DateTimeOffset.UtcNow.AddHours(24), "minio_s3_private");
            });
        objectStorage.Setup(s => s.OpenAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns<string, CancellationToken>((key, _) =>
            {
                if (!sharedBucket.TryGetValue(key, out var bytes))
                    throw new FileNotFoundException(key);
                return Task.FromResult<Stream>(new MemoryStream(bytes));
            });
        objectStorage.Setup(s => s.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns<string, CancellationToken>((key, _ct) =>
            {
                sharedBucket.TryRemove(key, out _);
                return Task.CompletedTask;
            });

        var replicaARoot = Path.Combine(_root, "replica-a");
        var replicaBRoot = Path.Combine(_root, "replica-b");
        var replicaA = Store(objectStorage.Object, replicaARoot);
        var replicaB = Store(objectStorage.Object, replicaBRoot);

        var id = Guid.NewGuid();
        var stored = await replicaA.SaveAsync(id, Wav(.5), CancellationToken.None);

        Assert.Equal(PronunciationAudioStore.StorageKeyFor(id), stored.StorageObjectKey);
        Assert.Equal(64, stored.AudioSha256.Length);
        // Zero persistent local WAV files left on Replica A.
        Assert.Empty(Directory.GetFiles(replicaARoot));
        Assert.Empty(Directory.GetFiles(replicaBRoot));
        Assert.True(sharedBucket.ContainsKey(stored.StorageObjectKey!));

        // Replica B (different container, empty local directory) reads the exact normalized WAV via MinIO/S3.
        await using (var crossReplicaStream = await replicaB.OpenAsync(id, stored.StorageObjectKey, CancellationToken.None))
        {
            Assert.Equal(16044, crossReplicaStream.Length);
        }

        // Cleanup from Replica B deletes the shared object cleanly.
        await replicaB.DeleteAsync(id, stored.StorageObjectKey, CancellationToken.None);
        Assert.False(sharedBucket.ContainsKey(stored.StorageObjectKey!));
    }

    [Fact]
    public async Task UnsupportedPlaylistCannotFetchExternalOrLocalReferencedAudio()
    {
        var store = Store(); var input = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("#EXTM3U\nhttp://example.invalid/private\n"));
        await Assert.ThrowsAsync<InvalidDataException>(() => store.SaveAsync(Guid.NewGuid(), new FormFile(input, 0, input.Length, "audio", "evil.mp3"), default));
        Assert.Empty(Directory.GetFiles(_root));
    }

    [Fact]
    public void RetentionOnlyDeletesFeatureOwnedExpiredFiles()
    {
        var store = Store(); var oldAudio = Path.Combine(_root, $"{Guid.NewGuid():N}.wav");
        var orphan = Path.Combine(_root, $"{Guid.NewGuid():N}.upload");
        var unrelated = Path.Combine(_root, "leave-me.wav"); var current = Path.Combine(_root, $"{Guid.NewGuid():N}.wav");
        foreach (var path in new[] { oldAudio, orphan, unrelated, current }) File.WriteAllBytes(path, [1]);
        File.SetLastWriteTimeUtc(oldAudio, DateTime.UtcNow.AddHours(-25)); File.SetLastWriteTimeUtc(orphan, DateTime.UtcNow.AddMinutes(-16));
        File.SetLastWriteTimeUtc(unrelated, DateTime.UtcNow.AddDays(-5));
        store.PruneExpiredFiles(DateTimeOffset.UtcNow);
        Assert.False(File.Exists(oldAudio)); Assert.False(File.Exists(orphan)); Assert.True(File.Exists(unrelated)); Assert.True(File.Exists(current));
    }
}
