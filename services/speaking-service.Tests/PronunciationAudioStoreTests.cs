using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Moq;
using speaking_service.Features.Pronunciation;
using Xunit;

namespace SpeakingPronunciation.Tests;

public sealed class PronunciationAudioStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"langfens-pronunciation-store-test-{Guid.NewGuid():N}");
    private PronunciationAudioStore Store()
    {
        var env = new Mock<IWebHostEnvironment>(); env.SetupGet(e => e.ContentRootPath).Returns(_root);
        return new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Pronunciation:StoragePath"] = _root }).Build(), env.Object);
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
        await using (var normalized = store.Open(id)) Assert.Equal(16044, normalized.Length);
        Assert.Single(Directory.GetFiles(_root));
        await Assert.ThrowsAsync<InvalidDataException>(() => store.SaveAsync(Guid.NewGuid(), Wav(180.1), default));
        Assert.Single(Directory.GetFiles(_root));
        store.Delete(id); Assert.Empty(Directory.GetFiles(_root));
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
