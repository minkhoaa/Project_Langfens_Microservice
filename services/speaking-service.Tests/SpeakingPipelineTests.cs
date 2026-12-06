using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using MassTransit;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using Moq;
using Shared.ExamDto.Contracts.Speaking;
using Shared.Security.Claims;
using Shared.Security.Roles;
using speaking_service.Contracts;
using speaking_service.Domains.Entities;
using speaking_service.Features;
using speaking_service.Features.Helper;
using speaking_service.Features.Pronunciation;
using speaking_service.Features.RabbitMq;
using speaking_service.Features.Services.Helper;
using speaking_service.Features.Services.User;
using speaking_service.Features.Storage;
using speaking_service.Infrastructure.Persistence;
using Xunit;

namespace SpeakingPronunciation.Tests;

public sealed class SpeakingPipelineTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private static readonly Guid Owner = Guid.NewGuid();
    private const string SigningKey = "isolated-speaking-pipeline-test-signing-key";

    [Theory]
    [InlineData("completed")]
    [InlineData("partial")]
    public async Task SubmitPersistsGradeAndPrivateAnalysisLinkInHistory(string status)
    {
        var dependencies = new Dependencies(status);
        await using var app = await StartAsync(dependencies.Add);
        using var http = app.GetTestClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token());
        using var submitted = await SubmitAsync(http, ExamId);
        submitted.EnsureSuccessStatusCode();
        var data = ExtractData(await submitted.Content.ReadAsStringAsync());
        var id = data.GetProperty("id").GetGuid();
        var analysisId = data.GetProperty("pronunciationAnalysisId").GetGuid();
        Assert.Equal(status, data.GetProperty("pronunciationStatus").GetString());
        Assert.Equal(5.5, data.GetProperty("res").GetProperty("pr").GetProperty("band").GetDouble());

        using var details = await http.GetAsync($"/api/speaking/history/{id}");
        details.EnsureSuccessStatusCode();
        var history = ExtractData(await details.Content.ReadAsStringAsync());
        Assert.Equal(analysisId, history.GetProperty("pronunciationAnalysisId").GetGuid());
        Assert.Equal(status, history.GetProperty("pronunciationStatus").GetString());
        Assert.Equal(5.5, history.GetProperty("pronunciation").GetProperty("band").GetDouble());
        Assert.Equal(JsonValueKind.Null, history.GetProperty("rawLlmJson").ValueKind);
        dependencies.VerifyAnalysis(Times.Once());

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
        var analysis = await db.PronunciationAnalyses.SingleAsync();
        Assert.Equal(analysisId, analysis.Id);
        Assert.Equal(Owner, analysis.UserId);
        Assert.Equal(TimeSpan.FromHours(24), analysis.ExpiresAt - analysis.CreatedAt);

        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"/api/speaking/history/{id}")).StatusCode);
    }

    [Theory]
    [InlineData("worker_error", 503)]
    [InlineData("invalid_worker_payload", 503)]
    [InlineData("failed", 422)]
    [InlineData("low_coverage", 422)]
    public async Task SubmitReturnsFailureWithoutCallingGrader(string status, int expectedStatus)
    {
        var dependencies = new Dependencies(status);
        await using var app = await StartAsync(dependencies.Add);
        using var http = app.GetTestClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token());
        using var response = await SubmitAsync(http, ExamId);
        Assert.Equal(expectedStatus, (int)response.StatusCode);
        dependencies.VerifyGrade(Times.Never());
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
        Assert.Empty(db.SpeakingSubmissions);
        Assert.Empty(db.SpeakingEvaluations);
        var saved = await db.PronunciationAnalyses.SingleAsync();
        Assert.NotNull(saved.Error);
        var problem = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
        Assert.Equal(saved.Id, problem.GetProperty("pronunciationAnalysisId").GetGuid());
    }

    [Theory]
    [InlineData("completed")]
    [InlineData("partial")]
    [InlineData("worker_error")]
    [InlineData("invalid_worker_payload")]
    [InlineData("failed")]
    [InlineData("low_coverage")]
    public async Task AttemptConsumerOnlyPublishesAnEvidenceBasedGrade(string status)
    {
        var dependencies = new Dependencies(status);
        await using var app = await StartAsync(dependencies.Add);
        await using var scope = app.Services.CreateAsyncScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<SpeakingAudioPipeline>();
        var request = new SpeakingGradingRequestMessage(Guid.NewGuid(), Owner, Guid.NewGuid(), "Speaking",
            "Describe your trip.", "https://example.invalid/audio", "wav", 1, null, null);
        using var audio = new MemoryStream(Wave());
        var download = new Mock<IAudioDownloader>();
        download.Setup(x => x.GetAudioStreamAsync(request.AudioUrl, default, It.IsAny<string>()))
            .ReturnsAsync((new FormFile(audio, 0, audio.Length, "speech", "test.wav"), audio));
        var context = new Mock<ConsumeContext<SpeakingGradingRequestMessage>>();
        context.SetupGet(c => c.Message).Returns(request);
        SpeakingGradingResponseMessage? published = null;
        context.Setup(c => c.Publish(It.IsAny<SpeakingGradingResponseMessage>(), default))
            .Callback<SpeakingGradingResponseMessage, CancellationToken>((message, _) => published = message)
            .Returns(Task.CompletedTask);

        var consumer = new SpeakingGradingConsumer(download.Object, pipeline);
        if (status is "completed" or "partial")
        {
            await consumer.Consume(context.Object);
            Assert.NotNull(published);
            Assert.Equal(request.AttemptId, published.AttemptId);
            Assert.Equal(request.QuestionId, published.QuestionId);
            Assert.Equal(Owner, published.UserId);
            Assert.Equal(status, published.PronunciationStatus);
            Assert.NotNull(published.PronunciationAnalysisId);
            Assert.Equal(5.5, published.Pronunciation.Band);
            dependencies.VerifyAnalysis(Times.Once());
        }
        else
        {
            await Assert.ThrowsAsync<SpeakingPipelineException>(() => consumer.Consume(context.Object));
            context.Verify(c => c.Publish(It.IsAny<SpeakingGradingResponseMessage>(), default), Times.Never);
            dependencies.VerifyGrade(Times.Never());
        }
    }

    [Theory]
    [InlineData("container", false)]
    [InlineData("pcm16", true)]
    public async Task WebSocketReassemblesAudioAndFinalizesWithTheSamePipeline(string format, bool queryToken)
    {
        var dependencies = new Dependencies("partial");
        await using var app = await StartAsync(dependencies.Add);
        using var socket = await ConnectAsync(app, format, queryToken);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        byte[] audio = format == "pcm16" ? new byte[AudioNormalizer.BytesPerSecond] : Wave();
        await socket.SendAsync(audio.AsMemory(0, 17), WebSocketMessageType.Binary, false, timeout.Token);
        await socket.SendAsync(audio.AsMemory(17, 12000), WebSocketMessageType.Binary, true, timeout.Token);
        await socket.SendAsync(audio.AsMemory(12017), WebSocketMessageType.Binary, true, timeout.Token);
        await ControlAsync(socket, new { action = "finalize", examId = ExamId, mode = "free_speech", timeSpentSeconds = 10 }, timeout.Token);

        var json = await ReadAsync(socket, timeout.Token);
        Assert.Equal("final_result", json.GetProperty("type").GetString());
        Assert.NotEqual(Guid.Empty, json.GetProperty("submissionId").GetGuid());
        Assert.NotEqual(Guid.Empty, json.GetProperty("pronunciationAnalysisId").GetGuid());
        Assert.Equal("partial", json.GetProperty("pronunciation").GetProperty("status").GetString());
        Assert.Equal("This is a speaking answer.", json.GetProperty("transcript").GetString());
        Assert.Equal(5.5, json.GetProperty("grade").GetProperty("pr").GetProperty("band").GetDouble());
        dependencies.VerifyAnalysis(Times.Once());
    }

    [Theory]
    [InlineData("cancel", "cancelled", null)]
    [InlineData("oversized", "error", "audio_too_large")]
    [InlineData("too_short", "error", "invalid_audio")]
    [InlineData("worker_error", "error", "pronunciation_unavailable")]
    public async Task WebSocketRejectsInvalidSessionsAndDoesNotGradeCancelledAudio(string scenario, string type, string? code)
    {
        var dependencies = new Dependencies(scenario == "worker_error" ? "worker_error" : "completed");
        await using var app = await StartAsync(dependencies.Add);
        using var socket = await ConnectAsync(app, scenario == "too_short" ? "pcm16" : "container");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        if (scenario == "oversized")
        {
            var frame = new byte[1024 * 1024];
            for (var i = 0; i < 26; i++)
                await socket.SendAsync(frame.AsMemory(), WebSocketMessageType.Binary, i == 25, timeout.Token);
        }
        else
        {
            await socket.SendAsync((scenario == "too_short" ? new byte[128] : Wave()).AsMemory(),
                WebSocketMessageType.Binary, true, timeout.Token);
            await ControlAsync(socket, scenario == "cancel" ? new { action = "cancel" } :
                (object)new { action = "finalize", examId = ExamId }, timeout.Token);
        }
        var json = await ReadAsync(socket, timeout.Token);
        Assert.Equal(type, json.GetProperty("type").GetString());
        if (code is not null) Assert.Equal(code, json.GetProperty("code").GetString());
        dependencies.VerifyGrade(Times.Never());
    }

    [Fact]
    public async Task WebSocketRequiresJwtAndDoesNotOverrideAnAuthorizationHeader()
    {
        var dependencies = new Dependencies("completed");
        await using var app = await StartAsync(dependencies.Add);
        var client = app.GetTestServer().CreateWebSocketClient();
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.ConnectAsync(new("ws://localhost/ws/speaking/transcript"), default));
        client.ConfigureRequest = request => request.Headers.Authorization = "Bearer invalid";
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.ConnectAsync(new($"ws://localhost/ws/speaking/transcript?access_token={Token()}"), default));
        dependencies.VerifyGrade(Times.Never());
    }

    [Fact]
    public async Task WebSocketReadAloudWithoutExamReturnsOwnedReportWithoutGrade()
    {
        var dependencies = new Dependencies("completed");
        await using var app = await StartAsync(dependencies.Add);
        using var socket = await ConnectAsync(app, "container");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await socket.SendAsync(Wave().AsMemory(), WebSocketMessageType.Binary, true, timeout.Token);
        await ControlAsync(socket, new { action = "finalize", mode = "read_aloud", reference = "This is a speaking answer." }, timeout.Token);

        var json = await ReadAsync(socket, timeout.Token);
        Assert.Equal("final_result", json.GetProperty("type").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("submissionId").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("grade").ValueKind);
        var id = json.GetProperty("pronunciationAnalysisId").GetGuid();
        await using var scope = app.Services.CreateAsyncScope();
        var analysis = await scope.ServiceProvider.GetRequiredService<SpeakingDbContext>().PronunciationAnalyses.SingleAsync();
        Assert.Equal(id, analysis.Id);
        Assert.Equal(Owner, analysis.UserId);
        Assert.Equal("read_aloud", analysis.Mode);
        dependencies.VerifyGrade(Times.Never());
    }

    [Fact]
    public async Task TranscriptAndAudioUploadEndpointsRequireUserAuth()
    {
        var dependencies = new Dependencies("completed");
        await using var app = await StartAsync(services =>
        {
            dependencies.Add(services);
            services.AddSingleton(new Mock<ICloudinaryService>().Object);
        }, mapUpload: true);
        using var http = app.GetTestClient();

        using var transcriptForm = new MultipartFormDataContent();
        transcriptForm.Add(new ByteArrayContent(Wave()), "request", "recording.wav");
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.PostAsync("/api/speaking/transcript", transcriptForm)).StatusCode);

        using var uploadForm = new MultipartFormDataContent();
        uploadForm.Add(new ByteArrayContent(Wave()), "file", "recording.wav");
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.PostAsync("/api/upload/audio", uploadForm)).StatusCode);
    }

    internal static readonly Guid ExamId = Guid.NewGuid();

    internal static async Task<WebApplication> StartAsync(Action<IServiceCollection> add, bool mapUpload = false)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var databaseName = Guid.NewGuid().ToString();
        builder.Services.AddDbContext<SpeakingDbContext>(options => options.UseInMemoryDatabase(databaseName));
        builder.Services.AddLangfensAuth(key => key switch
        {
            "JwtSettings__Issuer" => "speaking-pipeline-test",
            "JwtSettings__Audience" => "speaking-pipeline-test",
            "JwtSettings__SignKey" => SigningKey,
            _ => null
        });
        builder.Services.AddSpeakingAuthorization();
        builder.Services.AddSpeakingWebSocketAuthentication();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<IUserContext, UserContext>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<SpeakingAudioPipeline>();
        builder.Services.AddScoped<ISpeakingService, SpeakingService>();
        builder.Services.AddScoped<IWhisperService, WhisperService>();
        builder.Services.AddSingleton(new Mock<ISpeakingObjectStorage>().Object);
        builder.Services.AddSingleton(new Mock<IPublishEndpoint>().Object);
        add(builder.Services);
        var app = builder.Build();
        app.UseWebSockets();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapSpeakingEndpoint();
        app.MapWebsocketSpeaking();
        if (mapUpload) app.MapUploadEndpoint();
        await app.StartAsync();
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
        db.Add(new SpeakingExam { Id = ExamId, Title = "Speaking test", TaskText = "Describe a recent trip." });
        await db.SaveChangesAsync();
        return app;
    }

    internal static string Token(Guid? id = null) => new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
        issuer: "speaking-pipeline-test", audience: "speaking-pipeline-test",
        claims: [new Claim(CustomClaims.Sub, (id ?? Owner).ToString()), new Claim(CustomClaims.Roles, Roles.User)],
        expires: DateTime.UtcNow.AddMinutes(5),
        signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)), SecurityAlgorithms.HmacSha256)));

    internal static async Task<HttpResponseMessage> SubmitAsync(HttpClient http, Guid examId, byte[]? audio = null)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(examId.ToString()), "ExamId");
        form.Add(new StringContent("10"), "TimeSpentSeconds");
        form.Add(new ByteArrayContent(audio ?? Wave()), "Speech", "recording.wav");
        return await http.PostAsync("/api/speaking/grade", form);
    }

    internal static Task<WebSocket> ConnectAsync(WebApplication app, string format, bool queryToken = false)
    {
        var client = app.GetTestServer().CreateWebSocketClient();
        if (!queryToken)
            client.ConfigureRequest = request => request.Headers.Authorization = $"Bearer {Token()}";
        var query = $"?format={format}" + (queryToken ? $"&access_token={Token()}" : "");
        return client.ConnectAsync(new("ws://localhost/ws/speaking/transcript" + query), default);
    }

    internal static async Task ControlAsync(WebSocket socket, object message, CancellationToken token) =>
        await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message, WebJson).AsMemory(), WebSocketMessageType.Text, true, token);

    internal static async Task<JsonElement> ReadAsync(WebSocket socket, CancellationToken token)
    {
        using var data = new MemoryStream();
        var buffer = new byte[8192];
        ValueWebSocketReceiveResult frame;
        do
        {
            frame = await socket.ReceiveAsync(buffer.AsMemory(), token);
            Assert.Equal(WebSocketMessageType.Text, frame.MessageType);
            data.Write(buffer, 0, frame.Count);
        } while (!frame.EndOfMessage);
        return JsonSerializer.Deserialize<JsonElement>(data.ToArray());
    }

    internal static JsonElement ExtractData(string json) => JsonSerializer.Deserialize<JsonElement>(json).GetProperty("data");

    private static byte[] Wave()
    {
        using var wav = new MemoryStream();
        AudioNormalizer.WriteWaveHeader(wav, AudioNormalizer.BytesPerSecond);
        wav.Write(new byte[AudioNormalizer.BytesPerSecond]);
        return wav.ToArray();
    }

    private sealed class Dependencies
    {
        private readonly Mock<IPronunciationTranscriber> _transcriber = new();
        private readonly Mock<IPronunciationWorkerClient> _worker = new();
        private readonly Mock<IPronunciationAudioStore> _store = new();
        private readonly Mock<ISpeakingGrader> _grader = new();

        public Dependencies(string status)
        {
            _store.Setup(x => x.SaveAsync(It.IsAny<Guid>(), It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new StoredPronunciationAudio("original", "normalized"));
            _store.Setup(x => x.Open(It.IsAny<Guid>())).Returns(() => new MemoryStream(Wave()));
            _transcriber.Setup(x => x.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PronunciationTranscript("test", new string('a', 64), [new("This is a speaking answer.", 0, 1, .9f)]));
            _worker.SetupGet(x => x.IsConfigured).Returns(true);
            var analyze = _worker.Setup(x => x.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(),
                "normalized", It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()));
            if (status == "worker_error") analyze.ThrowsAsync(new HttpRequestException("ENS3 offline"));
            else if (status == "invalid_worker_payload") analyze.ThrowsAsync(new InvalidDataException("Recording digest mismatch"));
            else analyze.ReturnsAsync(Report(status));
            _grader.Setup(x => x.GradeAsync(It.Is<ContentSubmission>(c => c.PronunciationAnalysis.HasValue), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SpeakingGradeResult
                {
                    Response = new SpeakingGradeResponseDto { WordCount = 5, OverallBand = 6.5, Pronunciation = new CriterionScore { Band = 5.5, Comment = "Practice θ." } },
                });
            _grader.Setup(x => x.MapToEvaluation(It.IsAny<SpeakingGradeResponse>(), It.IsAny<LlmSpeakingScoreCompact>()))
                .Returns((SpeakingGradeResponse response, LlmSpeakingScoreCompact _) => new SpeakingEvaluation
                {
                    SubmissionId = response.SubmissionId, OverallBand = response.OverallBand,
                    PronunciationBand = response.Pronunciation.Band, PronunciationComment = response.Pronunciation.Comment,
                });
        }

        public void Add(IServiceCollection services)
        {
            services.AddSingleton(_store.Object);
            services.AddSingleton(_transcriber.Object);
            services.AddSingleton(_worker.Object);
            services.AddSingleton(_grader.Object);
        }

        public void VerifyAnalysis(Times times)
        {
            _transcriber.Verify(x => x.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()), times);
            _worker.Verify(x => x.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(),
                "normalized", It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), times);
            VerifyGrade(times);
        }

        public void VerifyGrade(Times times) =>
            _grader.Verify(x => x.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()), times);

        private static JsonElement Report(string status) => JsonSerializer.SerializeToElement(new
        {
            schema_version = "pronunciation-v2",
            status = status == "low_coverage" ? "partial" : status,
            coverage = new { phones = 4, phones_analyzed = status == "low_coverage" ? 0 : 4 },
            words = new[] { new { status = "analyzed", phones = Enumerable.Repeat(new { status = "analyzed" }, 4) } },
            gaps = Array.Empty<object>(),
            segments = Array.Empty<object>(),
        });
    }
}
