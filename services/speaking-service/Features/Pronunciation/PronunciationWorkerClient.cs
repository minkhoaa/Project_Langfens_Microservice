using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Whisper.net;

namespace speaking_service.Features.Pronunciation;

public sealed record PronunciationAsrSegment(string Text, double Start, double End, float Probability);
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

public sealed class PronunciationTranscriber(WhisperFactory factory, PronunciationWhisperModel model) : IPronunciationTranscriber
{
    public async Task<PronunciationTranscript> TranscribeAsync(Stream audio, CancellationToken ct)
    {
        await using var processor = factory.CreateBuilder().WithLanguage("en").WithTokenTimestamps()
            .WithMaxSegmentLength(80).SplitOnWord().WithProbabilities().Build();
        var segments = new List<PronunciationAsrSegment>();
        await foreach (var segment in processor.ProcessAsync(audio, ct))
        {
            var text = segment.Text.Trim();
            if (text.Length == 0) continue;
            if (segment.End <= segment.Start || !float.IsFinite(segment.Probability))
                throw new InvalidDataException("Speech recognition could not locate the recording reliably.");
            segments.Add(new(text, segment.Start.TotalSeconds, segment.End.TotalSeconds, segment.Probability));
            if (segments.Count > 600) throw new InvalidDataException("Use a recording with at most 600 ASR segments.");
        }
        if (segments.Count == 0) throw new InvalidDataException("No speech was recognized. Please record again.");
        return new(model.Name, model.Sha256, segments);
    }
}

public interface IPronunciationWorkerClient
{
    bool IsConfigured { get; }
    Task<JsonElement> AnalyzeAsync(Stream audio, string mode, string reference, string audioSha256,
        PronunciationTranscript transcript, CancellationToken ct);
}

public sealed class PronunciationWorkerClient(HttpClient http, IConfiguration config) : IPronunciationWorkerClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    // ponytail: single-instance gate matching ai-service's non-blocking _scoring lock; replace with distributed lock/queue if scaling speaking-service horizontally.
    private static readonly SemaphoreSlim Gate = new(1, 1);
    public bool IsConfigured => Uri.TryCreate(config["Pronunciation:WorkerUrl"], UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https" && config["Pronunciation:ApiKey"] is { Length: >= 32 };

    public async Task<JsonElement> AnalyzeAsync(Stream audio, string mode, string reference, string audioSha256,
        PronunciationTranscript transcript, CancellationToken ct)
    {
        if (!IsConfigured) throw new InvalidOperationException("Pronunciation worker is not configured.");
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
