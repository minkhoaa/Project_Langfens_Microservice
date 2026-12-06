using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace speaking_service.Features.Helper;

public sealed record AudioQualityReport(
    int? OriginalSampleRateHz,
    bool IsNarrowband8kHz,
    double ClippedSampleRatio,
    double EstimatedSnrDb,
    IReadOnlyList<string> Warnings);

public static class AudioNormalizer
{
    public const int MaxBytes = 25 * 1024 * 1024;
    public const int MaxSeconds = 180;
    public const int SampleRate = 16000;
    public const int BytesPerSecond = SampleRate * 2;
    public const int WaveHeaderSize = 44;
    private const int MinPcmBytes = BytesPerSecond / 4;
    private const short ClipThreshold = 32440; // |sample| >= 0.99 * 32767

    public static async Task NormalizeTo16KWavAsync(string inputPath, string outputPath, CancellationToken token)
    {
        await NormalizeTo16KWavWithQualityAsync(inputPath, outputPath, token);
    }

    public static async Task<AudioQualityReport> NormalizeTo16KWavWithQualityAsync(
        string inputPath, string outputPath, CancellationToken token)
    {
        var originalRate = await ProbeSampleRateAsync(inputPath, token);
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

            var quality = AnalyzePcmQuality(source, originalRate);
            if (quality.ClippedSampleRatio > 0.50)
                throw new InvalidDataException("Audio recording is severely clipped (>50% samples). Please lower microphone gain and re-record.");

            source.Position = 0;
            await using var output = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            WriteWaveHeader(output, (int)source.Length);
            await source.CopyToAsync(output, token);
            return quality;
        }
        finally { File.Delete(pcm); }
    }

    public static async Task<int?> ProbeSampleRateAsync(string inputPath, CancellationToken token)
    {
        try
        {
            var info = new ProcessStartInfo("ffprobe")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var arg in new[] { "-v", "error", "-select_streams", "a:0",
                         "-show_entries", "stream=sample_rate", "-of", "default=noprint_wrappers=1:nokey=1", inputPath })
                info.ArgumentList.Add(arg);

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            using var process = Process.Start(info);
            if (process is null) return null;
            var stdout = await process.StandardOutput.ReadToEndAsync(deadline.Token);
            await process.WaitForExitAsync(deadline.Token);
            if (process.ExitCode == 0 && int.TryParse(stdout.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var rate) && rate > 0)
                return rate;
        }
        catch
        {
            // Non-fatal: ffprobe unavailable or stream header missing sample rate.
        }
        return null;
    }

    public static AudioQualityReport AnalyzePcmQuality(Stream pcmStream, int? originalSampleRateHz)
    {
        pcmStream.Position = 0;
        var frameRms = new List<double>();
        var frameBuf = new byte[640]; // 20ms @ 16kHz PCM16 = 320 samples = 640 bytes
        long totalSamples = 0;
        long clippedSamples = 0;
        int read;
        while ((read = pcmStream.Read(frameBuf, 0, frameBuf.Length)) >= 2)
        {
            var samples = read / 2;
            double sumSq = 0;
            for (var i = 0; i < samples; i++)
            {
                var s = (short)(frameBuf[i * 2] | (frameBuf[i * 2 + 1] << 8));
                if (s >= ClipThreshold || s <= -ClipThreshold) clippedSamples++;
                var norm = s / 32768.0;
                sumSq += norm * norm;
            }
            totalSamples += samples;
            frameRms.Add(Math.Sqrt(sumSq / samples));
        }

        var clippedRatio = totalSamples > 0 ? Math.Round((double)clippedSamples / totalSamples, 5) : 0.0;
        double snrDb = 0.0;
        if (frameRms.Count > 0)
        {
            frameRms.Sort();
            var p10 = frameRms[(int)Math.Floor((frameRms.Count - 1) * 0.10)];
            var p95 = frameRms[(int)Math.Floor((frameRms.Count - 1) * 0.95)];
            snrDb = Math.Round(20.0 * Math.Log10(Math.Max(p95, 1e-6) / Math.Max(p10, 1e-5)), 2);
        }

        var isNarrowband = originalSampleRateHz.HasValue && originalSampleRateHz.Value < 12000;
        var warnings = new List<string>();
        if (isNarrowband)
            warnings.Add($"narrowband_input_{originalSampleRateHz}hz");
        if (clippedRatio >= 0.02)
            warnings.Add("clipping_detected");
        if (snrDb < 10.0)
            warnings.Add("low_snr_audio");

        return new AudioQualityReport(originalSampleRateHz, isNarrowband, clippedRatio, snrDb, warnings);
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
