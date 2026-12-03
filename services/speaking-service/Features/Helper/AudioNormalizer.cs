using System.Diagnostics;
using System.Text;

namespace speaking_service.Features.Helper;

public static class AudioNormalizer
{
    public const int MaxBytes = 25 * 1024 * 1024;
    public const int MaxSeconds = 180;
    public const int SampleRate = 16000;
    public const int BytesPerSecond = SampleRate * 2;
    public const int WaveHeaderSize = 44;
    private const int MinPcmBytes = BytesPerSecond / 4;

    public static async Task NormalizeTo16KWavAsync(string inputPath, string outputPath, CancellationToken token)
    {
        var pcm = outputPath + ".pcm";
        try
        {
            var info = new ProcessStartInfo("ffmpeg")
            {
                RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            };
            // Decode past the duration limit so oversized recordings are rejected.
            foreach (var arg in new[] { "-nostdin", "-v", "error", "-protocol_whitelist", "file,pipe",
                         "-format_whitelist", "wav,mp3,ogg,mov,matroska,webm,aac,flac", "-i", inputPath,
                         "-vn", "-ac", "1", "-ar", "16000", "-t", "180.25", "-f", "s16le", pcm })
                info.ArgumentList.Add(arg);

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(30));
            using var process = Process.Start(info) ?? throw new InvalidOperationException("Audio decoder could not start.");
            var stderr = process.StandardError.ReadToEndAsync(deadline.Token);
            try
            {
                await process.WaitForExitAsync(deadline.Token);
                await stderr;
            }
            finally
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            if (process.ExitCode != 0) throw new InvalidDataException("Unsupported or invalid audio recording.");

            await using var source = File.OpenRead(pcm);
            ValidatePcmLength(source.Length);
            await using var output = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            WriteWaveHeader(output, (int)source.Length);
            await source.CopyToAsync(output, token);
        }
        finally { File.Delete(pcm); }
    }

    public static void ValidatePcmLength(long length)
    {
        if (length < MinPcmBytes || length > MaxSeconds * BytesPerSecond || length % 2 != 0)
            throw new InvalidDataException("Provide a valid recording between 0.25 and 180 seconds.");
    }

    public static void WriteWaveHeader(Stream output, int length)
    {
        using var writer = new BinaryWriter(output, Encoding.ASCII, leaveOpen: true);
        writer.Write("RIFF"u8);
        writer.Write(length + 36);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(SampleRate);
        writer.Write(BytesPerSecond);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(length);
        writer.Flush();
    }
}
