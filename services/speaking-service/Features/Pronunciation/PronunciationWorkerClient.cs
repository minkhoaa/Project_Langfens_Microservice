using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using speaking_service.Features.Helper;
using Whisper.net;

namespace speaking_service.Features.Pronunciation;

public sealed record PronunciationAsrWord(string Word, double Start, double End, float? Probability = null);

public sealed record PronunciationAsrSegment(
    string Text,
    double Start,
    double End,
    float Probability,
    IReadOnlyList<PronunciationAsrWord>? Words = null);

public sealed record PronunciationTranscript(string Model,
    [property: JsonPropertyName("model_sha256")] string ModelSha256, IReadOnlyList<PronunciationAsrSegment> Segments)
{
    [JsonIgnore]
    public string Text => string.Join(" ", Segments.Select(s => s.Text.Trim()));
}

public sealed class PronunciationWhisperModel(string path)
{
    public string Path { get; } = path;
    public string Name { get; } = DeriveName(path);
    public string Sha256 => _hash.Value;
    private readonly Lazy<string> _hash = new(() =>
    {
        using var source = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(source));
    });

    private static string DeriveName(string path)
    {
        var stem = System.IO.Path.GetFileNameWithoutExtension(path);
        if (stem.StartsWith("ggml-", StringComparison.OrdinalIgnoreCase)) stem = stem[5..];
        return string.IsNullOrWhiteSpace(stem) ? "Whisper.net" : $"Whisper.net-{stem}";
    }
}

public interface IPronunciationTranscriber
{
    Task<PronunciationTranscript> TranscribeAsync(Stream audio, CancellationToken ct);
}

public sealed class PronunciationTranscriber(IWhisperModelProvider modelProvider) : IPronunciationTranscriber
{
    private const double MaxSegmentSeconds = 14.5;

    public async Task<PronunciationTranscript> TranscribeAsync(Stream audio, CancellationToken ct)
    {
        WhisperFactory factory;
        try
        {
            factory = await modelProvider.GetFactoryAsync(ct);
        }
        catch (InvalidOperationException ex)
        {
            throw new SpeakingPipelineException(503, "whisper_unavailable",
                modelProvider.DegradedReason ?? "Speech recognition model is unavailable.", ex);
        }

        await using var processor = factory.CreateBuilder().WithLanguage("en").WithTokenTimestamps()
            .WithMaxSegmentLength(80).SplitOnWord().WithProbabilities().Build();

        var segments = new List<PronunciationAsrSegment>();
        await foreach (var segment in processor.ProcessAsync(audio, ct))
        {
            var text = segment.Text.Trim();
            if (text.Length == 0) continue;
            if (segment.End <= segment.Start || !float.IsFinite(segment.Probability))
                throw new InvalidDataException("Speech recognition could not locate the recording reliably.");

            var segStart = segment.Start.TotalSeconds;
            var segEnd = segment.End.TotalSeconds;
            var words = ExtractWords(segment, segStart, segEnd);

            if (segEnd - segStart > MaxSegmentSeconds && words.Count >= 2)
            {
                foreach (var split in SplitSegmentAtWordBoundaries(words, segStart, segEnd, segment.Probability))
                {
                    segments.Add(split);
                    if (segments.Count > 600) throw new InvalidDataException("Use a recording with at most 600 ASR segments.");
                }
            }
            else
            {
                segments.Add(new PronunciationAsrSegment(text, segStart, segEnd, segment.Probability, words.Count > 0 ? words : null));
                if (segments.Count > 600) throw new InvalidDataException("Use a recording with at most 600 ASR segments.");
            }
        }
        if (segments.Count == 0) throw new InvalidDataException("No speech was recognized. Please record again.");
        return new(modelProvider.ModelName, modelProvider.ModelSha256 ?? new string('0', 64), segments);
    }

    private static List<PronunciationAsrWord> ExtractWords(SegmentData segment, double segStart, double segEnd)
    {
        var list = new List<PronunciationAsrWord>();
        if (segment.Tokens is not { Length: > 0 })
        {
            var rawWords = segment.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (rawWords.Length == 0) return list;
            var step = (segEnd - segStart) / rawWords.Length;
            for (var i = 0; i < rawWords.Length; i++)
                list.Add(new PronunciationAsrWord(rawWords[i], Math.Round(segStart + i * step, 3), Math.Round(segStart + (i + 1) * step, 3), segment.Probability));
            return list;
        }

        // Merge Whisper BPE subword tokens into whitespace-delimited words
        var curWord = new StringBuilder();
        double? curStart = null;
        double curEnd = segStart;
        var probs = new List<float>();

        void Flush()
        {
            if (curWord.Length == 0) return;
            var s = Math.Clamp(curStart ?? segStart, segStart, segEnd);
            var e = Math.Clamp(Math.Max(curEnd, s), s, segEnd);
            var prob = probs.Count > 0 ? probs.Average() : segment.Probability;
            list.Add(new PronunciationAsrWord(curWord.ToString(), Math.Round(s, 3), Math.Round(e, 3), prob));
            curWord.Clear();
            curStart = null;
            probs.Clear();
        }

        foreach (var tok in segment.Tokens)
        {
            var tokText = tok.Text ?? "";
            if (string.IsNullOrEmpty(tokText) || (tokText.StartsWith("[_") && tokText.EndsWith(']')))
                continue;

            var startsNew = char.IsWhiteSpace(tokText[0]);
            var trimmed = tokText.Trim();
            if (trimmed.Length == 0) continue;

            if (startsNew && curWord.Length > 0)
                Flush();

            var tStart = tok.Start / 100.0; // WhisperToken timestamps are in 10ms centiseconds
            var tEnd = tok.End / 100.0;
            if (curStart is null) curStart = tStart > 0 ? tStart : curEnd;
            if (tEnd >= (curStart ?? 0)) curEnd = tEnd;
            curWord.Append(trimmed);
            if (float.IsFinite(tok.Probability)) probs.Add(tok.Probability);
        }
        Flush();
        return list;
    }

    private static IEnumerable<PronunciationAsrSegment> SplitSegmentAtWordBoundaries(
        IReadOnlyList<PronunciationAsrWord> words, double segStart, double segEnd, float prob)
    {
        var chunk = new List<PronunciationAsrWord>();
        var chunkStart = segStart;
        foreach (var w in words)
        {
            if (chunk.Count > 0 && w.End - chunkStart > MaxSegmentSeconds)
            {
                var cEnd = Math.Min(segEnd, chunk[^1].End);
                if (cEnd <= chunkStart) cEnd = Math.Min(segEnd, chunkStart + 0.05);
                yield return new PronunciationAsrSegment(
                    string.Join(" ", chunk.Select(x => x.Word)),
                    Math.Round(chunkStart, 3),
                    Math.Round(cEnd, 3),
                    prob,
                    chunk.ToArray());
                chunk.Clear();
                chunkStart = w.Start;
            }
            chunk.Add(w);
        }
        if (chunk.Count > 0)
        {
            yield return new PronunciationAsrSegment(
                string.Join(" ", chunk.Select(x => x.Word)),
                Math.Round(chunkStart, 3),
                Math.Round(segEnd, 3),
                prob,
                chunk.ToArray());
        }
    }
}

public interface IPronunciationWorkerClient
{
    bool IsConfigured { get; }
    Task<JsonElement> AnalyzeAsync(Stream audio, string mode, string reference, string audioSha256,
        PronunciationTranscript transcript, CancellationToken ct) =>
        AnalyzeAsync(audio, mode, reference, audioSha256, transcript, "us", ct);

    Task<JsonElement> AnalyzeAsync(Stream audio, string mode, string reference, string audioSha256,
        PronunciationTranscript transcript, string accent, CancellationToken ct);
}

public sealed class PronunciationWorkerClient(HttpClient http, IConfiguration config) : IPronunciationWorkerClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public bool IsConfigured => Uri.TryCreate(config["Pronunciation:WorkerUrl"], UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https" && config["Pronunciation:ApiKey"] is { Length: >= 32 };

    public Task<JsonElement> AnalyzeAsync(Stream audio, string mode, string reference, string audioSha256,
        PronunciationTranscript transcript, CancellationToken ct) =>
        AnalyzeAsync(audio, mode, reference, audioSha256, transcript, "us", ct);

    public async Task<JsonElement> AnalyzeAsync(Stream audio, string mode, string reference, string audioSha256,
        PronunciationTranscript transcript, string accent, CancellationToken ct)
    {
        if (!IsConfigured) throw new InvalidOperationException("Pronunciation worker is not configured.");
        var normalizedAccent = string.IsNullOrWhiteSpace(accent) ? "us" : accent.Trim().ToLowerInvariant();
        await Gate.WaitAsync(ct);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post,
                new Uri(new Uri(config["Pronunciation:WorkerUrl"]!), "/internal/pronunciation/analyze"));
            request.Headers.Add("X-Pronunciation-Key", config["Pronunciation:ApiKey"]);
            using var body = new MultipartFormDataContent();
            var content = new StreamContent(audio);
            content.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            body.Add(content, "audio", "recording.wav");
            body.Add(new StringContent(mode), "mode");
            body.Add(new StringContent(reference), "reference");
            body.Add(new StringContent(normalizedAccent), "accent");
            body.Add(new StringContent(JsonSerializer.Serialize(transcript, JsonOptions), Encoding.UTF8, "application/json"), "transcription");
            request.Content = body;
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode is System.Net.HttpStatusCode.UnprocessableEntity or System.Net.HttpStatusCode.RequestEntityTooLarge)
                    throw SpeakingPipelineException.InvalidAudio("The pronunciation worker could not analyze this recording or reference.");
                throw new HttpRequestException($"Pronunciation worker returned HTTP {(int)response.StatusCode}.", null, response.StatusCode);
            }
            await response.Content.LoadIntoBufferAsync(4 * 1024 * 1024, ct);
            var result = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            var expectedText = mode == "read_aloud" ? reference : transcript.Text;
            var referenceHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(expectedText)));
            if (result.GetProperty("schema_version").GetString() != "pronunciation-v2" ||
                result.GetProperty("mode").GetString() != mode || result.GetProperty("audio_sha256").GetString() != audioSha256 ||
                result.GetProperty("reference_sha256").GetString() != referenceHash ||
                result.GetProperty("validation_status").GetString() != "not_human_validated" ||
                result.GetProperty("status").GetString() is not ("completed" or "partial" or "failed"))
                throw new InvalidDataException("Pronunciation result does not match this audio/reference revision.");
            return result;
        }
        finally
        {
            Gate.Release();
        }
    }
}
