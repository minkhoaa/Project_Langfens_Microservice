using System.Net.Http.Headers;
using System.Net.WebSockets;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using speaking_service.Features.Services.Helper;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Moq;
using speaking_service.Features.Helper;
using speaking_service.Features.Pronunciation;
using Whisper.net;
using Whisper.net.LibraryLoader;
using Xunit;

namespace SpeakingPronunciation.Tests;

public sealed class LocalPronunciationFactAttribute : FactAttribute
{
    public LocalPronunciationFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("LANGFENS_LOCAL_PRONUNCIATION_TEST") != "1")
            Skip = "Opt-in: requires explicitly selected local WAV, frozen models and an authenticated loopback worker; no downloads.";
    }
}

public sealed class PronunciationLocalModelTests
{
    private static IWhisperModelProvider MockProvider(WhisperFactory factory, string modelPath)
    {
        var meta = new PronunciationWhisperModel(modelPath);
        var provider = new Mock<IWhisperModelProvider>();
        provider.SetupGet(p => p.IsReady).Returns(true);
        provider.SetupGet(p => p.Status).Returns("ready");
        provider.SetupGet(p => p.ModelName).Returns(meta.Name);
        provider.SetupGet(p => p.ModelPath).Returns(meta.Path);
        provider.SetupGet(p => p.ModelSha256).Returns(() => meta.Sha256);
        provider.Setup(p => p.GetFactoryAsync(It.IsAny<CancellationToken>())).ReturnsAsync(factory);
        return provider.Object;
    }

    private static string Required(string key) => Environment.GetEnvironmentVariable(key)
        ?? throw new InvalidOperationException($"Set {key} explicitly.");

    [LocalPronunciationFact]
    public async Task NewWholeRecordingRunsRealWhisperAndEns3WithoutADatasetLookup()
    {
        var sourcePath = Path.GetFullPath(Required("LANGFENS_SMOKE_AUDIO"));
        var modelPath = Path.GetFullPath(Required("LANGFENS_SMOKE_WHISPER"));
        var reference = Required("LANGFENS_SMOKE_REFERENCE");
        var workerUrl = new Uri(Required("LANGFENS_SMOKE_WORKER"));
        Assert.True(workerUrl.IsLoopback);
        Assert.True(File.Exists(sourcePath) && File.Exists(modelPath));
        var root = Path.Combine(Path.GetTempPath(), $"langfens-pronunciation-native-{Guid.NewGuid():N}");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Pronunciation:StoragePath"] = root, ["Pronunciation:WorkerUrl"] = workerUrl.ToString(),
            ["Pronunciation:ApiKey"] = Required("LANGFENS_SMOKE_KEY")
        }).Build();
        var environment = new Mock<IWebHostEnvironment>(); environment.SetupGet(e => e.ContentRootPath).Returns(root);
        var store = new PronunciationAudioStore(config, environment.Object);
        var id = Guid.NewGuid();
        try
        {
            await using var source = File.OpenRead(sourcePath);
            var stored = await store.SaveAsync(id, new FormFile(source, 0, source.Length, "audio", "new-recording.wav"), default);
            RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];
            using var factory = WhisperFactory.FromPath(modelPath);
            var transcriber = new PronunciationTranscriber(MockProvider(factory, modelPath));
            PronunciationTranscript transcript;
            await using (var wav = store.Open(id)) transcript = await transcriber.TranscribeAsync(wav, default);
            Assert.NotEmpty(transcript.Segments);
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            var worker = new PronunciationWorkerClient(http, config);
            await using var recording = store.Open(id);
            var result = await worker.AnalyzeAsync(recording, "read_aloud", reference, stored.AudioSha256, transcript, default);
            var words = result.GetProperty("words");
            Assert.True(words.GetArrayLength() >= 12);
            Assert.Equal("yesterday", words[words.GetArrayLength() - 1].GetProperty("normalized").GetString());
            Assert.True(result.GetProperty("coverage").GetProperty("phones_analyzed").GetInt32() >= 12);
            Assert.Equal(result.GetProperty("coverage").GetProperty("phones").GetInt32() + 1, result.GetProperty("gaps").GetArrayLength());
            Assert.Equal("not_human_validated", result.GetProperty("validation_status").GetString());
            Console.WriteLine($"NATIVE_REPORT words={words.GetArrayLength()} coverage={result.GetProperty("coverage")} status={result.GetProperty("status")}");
            if (Environment.GetEnvironmentVariable("LANGFENS_SMOKE_REPORT") is { Length: > 0 } reportPath)
                await File.WriteAllTextAsync(reportPath, result.GetRawText());
            await using var freeAudio = store.Open(id);
            var free = await worker.AnalyzeAsync(freeAudio, "free_speech", "", stored.AudioSha256, transcript, default);
            Assert.Equal("asr_inferred", free.GetProperty("reference_source").GetString());
            Assert.False(free.GetProperty("issues").EnumerateArray().Any(issue => issue.GetProperty("kind").GetString()!.StartsWith("word_")));
            Assert.True(free.GetProperty("coverage").GetProperty("phones_analyzed").GetInt32() >= 12);
            Console.WriteLine($"NATIVE_FREE_REPORT coverage={free.GetProperty("coverage")} status={free.GetProperty("status")}");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    [LocalPronunciationFact]
    public async Task UploadAndWebSocketGradeWithRealWhisperAndEns3()
    {
        var aiUrl = new Uri(Required("LANGFENS_SMOKE_WORKER"));
        Assert.True(aiUrl.IsLoopback);
        var modelPath = Path.GetFullPath(Required("LANGFENS_SMOKE_WHISPER"));
        var reference = Required("LANGFENS_SMOKE_REFERENCE");
        var root = Path.Combine(Path.GetTempPath(), $"langfens-speaking-smoke-{Guid.NewGuid():N}");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Pronunciation:StoragePath"] = root, ["Pronunciation:WorkerUrl"] = aiUrl.ToString(),
            ["Pronunciation:ApiKey"] = Required("LANGFENS_SMOKE_KEY"),
        }).Build();
        RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];
        using var whisper = WhisperFactory.FromPath(modelPath);
        using var aiHttp = new HttpClient { BaseAddress = aiUrl, Timeout = TimeSpan.FromMinutes(9) };
        try
        {
            await using var app = await SpeakingPipelineTests.StartAsync(services =>
            {
                services.AddSingleton<IPronunciationAudioStore>(sp =>
                    new PronunciationAudioStore(config, sp.GetRequiredService<IWebHostEnvironment>()));
                services.AddSingleton<IPronunciationTranscriber>(new PronunciationTranscriber(MockProvider(whisper, modelPath)));
                services.AddSingleton<IPronunciationWorkerClient>(new PronunciationWorkerClient(aiHttp, config));
                services.AddSingleton<ISpeakingGrader>(new AiSpeakingGrader(aiHttp, config));
            });
            using var http = app.GetTestClient();
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", SpeakingPipelineTests.Token());
            var wave = await File.ReadAllBytesAsync(Required("LANGFENS_SMOKE_AUDIO"));
            using var submitted = await SpeakingPipelineTests.SubmitAsync(http, SpeakingPipelineTests.ExamId, wave);
            var receipt = await submitted.Content.ReadAsStringAsync();
            Assert.True(submitted.IsSuccessStatusCode, receipt);
            var upload = SpeakingPipelineTests.ExtractData(receipt);
            var uploadId = upload.GetProperty("pronunciationAnalysisId").GetGuid();
            Assert.NotEqual(Guid.Empty, uploadId);
            CheckGrade("POST", uploadId, upload.GetProperty("res"));

            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            using var socket = await SpeakingPipelineTests.ConnectAsync(app, "container", queryToken: true);
            var stream = await File.ReadAllBytesAsync(Required("LANGFENS_SMOKE_STREAM_AUDIO"), timeout.Token);
            for (var position = 0; position < stream.Length; position += 4096)
            {
                var chunk = stream.AsMemory(position, Math.Min(4096, stream.Length - position));
                await socket.SendAsync(chunk, WebSocketMessageType.Binary, true, timeout.Token);
            }
            await SpeakingPipelineTests.ControlAsync(socket, new
            {
                action = "finalize", examId = SpeakingPipelineTests.ExamId,
                mode = "read_aloud", reference, timeSpentSeconds = 10,
            }, timeout.Token);
            JsonElement result;
            do { result = await SpeakingPipelineTests.ReadAsync(socket, timeout.Token); }
            while (result.GetProperty("type").GetString() == "partial_transcript");
            Assert.True(result.GetProperty("type").GetString() == "final_result", result.GetRawText());
            var id = result.GetProperty("pronunciationAnalysisId").GetGuid();
            Assert.NotEqual(Guid.Empty, id);
            Assert.NotEqual(uploadId, id);
            var report = result.GetProperty("pronunciation");
            Assert.Equal("pronunciation-v2", report.GetProperty("schema_version").GetString());
            Assert.True(report.GetProperty("coverage").GetProperty("phones_analyzed").GetInt32() > 0);
            CheckGrade("WS", id, result.GetProperty("grade"));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }

        static void CheckGrade(string entryPoint, Guid id, JsonElement grade)
        {
            var pronunciation = grade.GetProperty("pr");
            var band = pronunciation.GetProperty("band").GetDouble();
            Assert.InRange(band, 0, 9);
            Assert.Equal(Math.Round(band * 2), band * 2);
            var comment = pronunciation.GetProperty("comment").GetString();
            Assert.False(string.IsNullOrWhiteSpace(comment));
            Console.WriteLine($"NATIVE_SPEAKING {entryPoint} analysis={id} pronunciation={band} comment={comment}");
        }
    }

}
