using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using MassTransit;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using speaking_service.Domains.Entities;
using speaking_service.Features.Pronunciation;
using speaking_service.Features.Services.Helper;
using speaking_service.Infrastructure.Persistence;
using Xunit;

namespace SpeakingPronunciation.Tests;

public sealed class PronunciationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
    private static SpeakingDbContext Database(DbContextOptions<SpeakingDbContext>? options = null) => new(options ??
        new DbContextOptionsBuilder<SpeakingDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private static PronunciationAnalysis Row(Guid? owner = null) => new()
    {
        UserId = owner ?? Guid.NewGuid(), RequestId = Guid.NewGuid(), Mode = "read_aloud", Reference = "Cats nap.",
        AudioSha256 = "a", OriginalSha256 = "b", CreatedAt = Now, Deadline = Now.AddMinutes(10), ExpiresAt = Now.AddHours(24)
    };
    private static FormFile Audio() => new(new MemoryStream([1, 2, 3]), 0, 3, "audio", "anything.webm");
    private static Mock<IPronunciationWorkerClient> Worker()
    {
        var worker = new Mock<IPronunciationWorkerClient>(); worker.SetupGet(w => w.IsConfigured).Returns(true); return worker;
    }
    private static Mock<IPronunciationAudioStore> Store()
    {
        var store = new Mock<IPronunciationAudioStore>();
        store.Setup(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredPronunciationAudio("b", "a"));
        store.Setup(s => s.Open(It.IsAny<Guid>())).Returns(() => new MemoryStream([1, 2, 3]));
        return store;
    }
    private static PronunciationService Service(SpeakingDbContext db, Mock<IPronunciationAudioStore>? store = null,
        Mock<IPronunciationWorkerClient>? worker = null, Mock<IPublishEndpoint>? bus = null) =>
        new(db, (store ?? Store()).Object, (worker ?? Worker()).Object, (bus ?? new Mock<IPublishEndpoint>()).Object,
            new Clock(), NullLogger<PronunciationService>.Instance);
    private static int? Status(IResult result) => (result as IStatusCodeHttpResult)?.StatusCode;

    [Fact]
    public async Task SubmitBindsOwnerAudioAndTextAndOnlyQueuesOnce()
    {
        await using var db = Database(); var owner = Guid.NewGuid(); var request = Guid.NewGuid(); var store = Store();
        var bus = new Mock<IPublishEndpoint>(); var service = Service(db, store, bus: bus);
        Assert.Equal(202, Status(await service.SubmitAsync(owner, request, Audio(), "read_aloud", "Cats nap.", default)));
        Assert.Equal(200, Status(await service.SubmitAsync(owner, request, Audio(), "read_aloud", "Cats nap.", default)));
        Assert.Equal(409, Status(await service.SubmitAsync(owner, request, Audio(), "read_aloud", "Birds sing.", default)));
        var row = Assert.Single(await db.PronunciationAnalyses.ToListAsync());
        Assert.Equal(owner, row.UserId); Assert.Equal("a", row.AudioSha256); Assert.Equal("queued", row.Status);
        bus.Verify(b => b.Publish(It.IsAny<PronunciationRequested>(), It.IsAny<CancellationToken>()), Times.Once);
        store.Verify(s => s.Delete(It.IsAny<Guid>()), Times.Exactly(2));
    }

    [Fact]
    public async Task InvalidModeMissingTextAndUnavailableWorkerCannotCreateSuccessfulData()
    {
        await using var db = Database(); var store = Store(); var worker = Worker(); var service = Service(db, store, worker);
        Assert.Equal(401, Status(await service.SubmitAsync(Guid.Empty, Guid.NewGuid(), Audio(), "free_speech", "", default)));
        Assert.Equal(422, Status(await service.SubmitAsync(Guid.NewGuid(), Guid.NewGuid(), Audio(), "read_aloud", "", default)));
        Assert.Equal(422, Status(await service.SubmitAsync(Guid.NewGuid(), Guid.NewGuid(), Audio(), "free_speech", "reference", default)));
        Assert.Equal(422, Status(await service.SubmitAsync(Guid.NewGuid(), Guid.NewGuid(), Audio(), "read_aloud", string.Join(" ", Enumerable.Repeat("word", 601)), default)));
        worker.SetupGet(w => w.IsConfigured).Returns(false);
        Assert.Equal(503, Status(await service.SubmitAsync(Guid.NewGuid(), Guid.NewGuid(), Audio(), "free_speech", "", default)));
        Assert.Empty(db.PronunciationAnalyses); store.Verify(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PerUserPendingLimitRejectsMoreAudioBeforeDecoding()
    {
        await using var db = Database(); var owner = Guid.NewGuid(); var store = Store();
        db.AddRange(Enumerable.Range(0, 3).Select(_ => Row(owner))); await db.SaveChangesAsync();
        Assert.Equal(429, Status(await Service(db, store).SubmitAsync(owner, Guid.NewGuid(), Audio(), "free_speech", "", default)));
        store.Verify(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task QueueFailureIsPersistedAsFailureNotEndlessProcessing()
    {
        await using var db = Database(); var bus = new Mock<IPublishEndpoint>();
        bus.Setup(b => b.Publish(It.IsAny<PronunciationRequested>(), It.IsAny<CancellationToken>())).ThrowsAsync(new Exception("broker unavailable"));
        await Service(db, bus: bus).SubmitAsync(Guid.NewGuid(), Guid.NewGuid(), Audio(), "free_speech", "", default);
        var row = Assert.Single(db.PronunciationAnalyses); Assert.Equal("failed", row.Status); Assert.Null(row.ResultJson);
    }

    [Fact]
    public async Task ForeignUsersCannotViewPlayOrDeleteAndLateJobsExpire()
    {
        await using var db = Database(); var row = Row(); db.Add(row); await db.SaveChangesAsync(); var store = Store();
        var service = Service(db, store); var stranger = Guid.NewGuid();
        Assert.Equal(404, Status(await service.GetAsync(stranger, row.Id, default)));
        Assert.Equal(404, Status(await service.AudioAsync(stranger, row.Id, default)));
        Assert.Equal(404, Status(await service.DeleteAsync(stranger, row.Id, default)));
        store.Verify(s => s.Open(It.IsAny<Guid>()), Times.Never); store.Verify(s => s.Delete(It.IsAny<Guid>()), Times.Never);
        row.Deadline = Now.AddSeconds(-1); await db.SaveChangesAsync();
        await service.GetAsync(row.UserId, row.Id, default); Assert.Equal("failed", row.Status);
        row.ExpiresAt = Now.AddSeconds(-1); await db.SaveChangesAsync();
        Assert.Equal(404, Status(await service.AudioAsync(row.UserId, row.Id, default)));
    }

    private static Mock<IPronunciationTranscriber> Transcriber()
    {
        var asr = new Mock<IPronunciationTranscriber>();
        asr.Setup(a => a.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>())).ReturnsAsync(
            new PronunciationTranscript("test-asr", new string('a', 64), [new("Cats nap.", 0, 1.5, .9f)]));
        return asr;
    }
    private static ConsumeContext<PronunciationRequested> Message(Guid id)
    {
        var message = new Mock<ConsumeContext<PronunciationRequested>>();
        message.SetupGet(m => m.Message).Returns(new PronunciationRequested(id)); return message.Object;
    }

    [Fact]
    public async Task ConsumerStoresPartialReportAndDuplicateMessageDoesNotRunInferenceTwice()
    {
        await using var db = Database(); var row = Row(); db.Add(row); await db.SaveChangesAsync();
        var worker = Worker(); var asr = Transcriber();
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), row.Mode, row.Reference, row.AudioSha256,
            It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(JsonSerializer.Deserialize<JsonElement>("{\"status\":\"partial\",\"issues\":[{\"kind\":\"phone_omission\"}]}"));
        var consumer = new PronunciationConsumer(db, Store().Object, asr.Object, worker.Object, new Clock(), new Mock<IPublishEndpoint>().Object, NullLogger<PronunciationConsumer>.Instance);
        await consumer.Consume(Message(row.Id)); await consumer.Consume(Message(row.Id));
        Assert.Equal("partial", row.Status); Assert.Contains("phone_omission", row.ResultJson);
        asr.Verify(a => a.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ConsumerFailureDoesNotProduceABandOrSuccess()
    {
        await using var db = Database(); var row = Row(); db.Add(row); await db.SaveChangesAsync(); var asr = Transcriber();
        asr.Setup(a => a.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>())).ThrowsAsync(new Exception("private error"));
        await new PronunciationConsumer(db, Store().Object, asr.Object, Worker().Object, new Clock(), new Mock<IPublishEndpoint>().Object, NullLogger<PronunciationConsumer>.Instance).Consume(Message(row.Id));
        Assert.Equal("failed", row.Status); Assert.Null(row.ResultJson); Assert.DoesNotContain("private error", row.Error);
    }

    [Fact]
    public async Task ConsumerReportsWorker422AsRecordingOrAlignmentError()
    {
        await using var db = Database(); var row = Row(); db.Add(row); await db.SaveChangesAsync();
        var worker = Worker();
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(SpeakingPipelineException.InvalidAudio("rejected"));
        await new PronunciationConsumer(db, Store().Object, Transcriber().Object, worker.Object, new Clock(), new Mock<IPublishEndpoint>().Object, NullLogger<PronunciationConsumer>.Instance).Consume(Message(row.Id));
        Assert.Equal("failed", row.Status);
        Assert.Contains("could not be analyzed reliably", row.Error);
        Assert.DoesNotContain("timed out", row.Error);
    }

    [Fact]
    public async Task DeletedAnalysisCannotBeResurrectedByLateWorkerReply()
    {
        var options = new DbContextOptionsBuilder<SpeakingDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = Database(options); var row = Row(); db.Add(row); await db.SaveChangesAsync(); var worker = Worker();
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(async () =>
            {
                await using var other = Database(options); other.Remove((await other.PronunciationAnalyses.FindAsync(row.Id))!); await other.SaveChangesAsync();
                return JsonSerializer.Deserialize<JsonElement>("{\"status\":\"completed\"}");
            });
        await new PronunciationConsumer(db, Store().Object, Transcriber().Object, worker.Object, new Clock(), new Mock<IPublishEndpoint>().Object, NullLogger<PronunciationConsumer>.Instance).Consume(Message(row.Id));
        Assert.Empty(db.PronunciationAnalyses);
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(respond(request));
    }

    private sealed class AsyncHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => respond(request, ct);
    }

    [Fact]
    public async Task WorkerClientSerializesConcurrentCallsAcrossInstances()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["Pronunciation:WorkerUrl"] = "http://127.0.0.1:1", ["Pronunciation:ApiKey"] = new string('x', 40) }).Build();
        var referenceHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("Cats nap.")));
        var inFlight = 0; var maxInFlight = 0;
        var firstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new AsyncHandler(async (_, ct) =>
        {
            var current = Interlocked.Increment(ref inFlight);
            maxInFlight = Math.Max(maxInFlight, current);
            if (firstEntered.TrySetResult()) await releaseFirst.Task.WaitAsync(ct);
            Interlocked.Decrement(ref inFlight);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($$"""
                    {"schema_version":"pronunciation-v2","mode":"read_aloud","audio_sha256":"a",
                     "reference_sha256":"{{referenceHash}}","validation_status":"not_human_validated","status":"completed"}
                    """)
            };
        });
        using var httpA = new HttpClient(handler, disposeHandler: false);
        using var httpB = new HttpClient(handler, disposeHandler: false);
        var transcript = new PronunciationTranscript("test-asr", new string('a', 64), [new("Cats nap.", 0, 1, .9f)]);
        var first = new PronunciationWorkerClient(httpA, config).AnalyzeAsync(new MemoryStream([1]), "read_aloud", "Cats nap.", "a", transcript, default);
        await firstEntered.Task;
        var second = new PronunciationWorkerClient(httpB, config).AnalyzeAsync(new MemoryStream([1]), "read_aloud", "Cats nap.", "a", transcript, default);
        await Task.Delay(50);
        Assert.Equal(1, Volatile.Read(ref inFlight));
        releaseFirst.SetResult();
        await Task.WhenAll(first, second);
        Assert.Equal(1, maxInFlight);
    }

    [Fact]
    public void WhisperModelDefaultsToBaseEnAndDerivesReportedNameFromPath()
    {
        Assert.Equal(("base.en", Whisper.net.Ggml.GgmlType.BaseEn), speaking_service.Features.Helper.WhisperModelHelper.ResolveModel(""));
        Assert.Equal(("small.en", Whisper.net.Ggml.GgmlType.SmallEn), speaking_service.Features.Helper.WhisperModelHelper.ResolveModel("small.en"));
        Assert.Equal("Whisper.net-base.en", new PronunciationWhisperModel("/models/ggml-base.en.bin").Name);
    }

    [Fact]
    public async Task WorkerClientRejectsAResultBoundToDifferentAudio()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["Pronunciation:WorkerUrl"] = "http://127.0.0.1:1", ["Pronunciation:ApiKey"] = new string('x', 40) }).Build();
        using var http = new HttpClient(new Handler(request =>
        {
            Assert.Equal(new string('x', 40), request.Headers.GetValues("X-Pronunciation-Key").Single());
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""
                {"schema_version":"pronunciation-v2","mode":"read_aloud","audio_sha256":"wrong",
                 "reference_sha256":"wrong","validation_status":"not_human_validated","status":"completed"}
                """) };
        }));
        var client = new PronunciationWorkerClient(http, config);
        await Assert.ThrowsAsync<InvalidDataException>(() => client.AnalyzeAsync(new MemoryStream([1]), "read_aloud", "Cats nap.", "a",
            new("test-asr", new string('a', 64), []), default));
    }

    private sealed class Auth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("Test-User", out var id)) return Task.FromResult(AuthenticateResult.NoResult());
            var user = new ClaimsPrincipal(new ClaimsIdentity([new("sub", id.ToString()), new(ClaimTypes.Role, Shared.Security.Roles.Roles.User)], "test"));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(user, "test")));
        }
    }

    [Fact]
    public async Task PublicRoutesRequireAuthAndReadOwnershipFromClaims()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseTestServer();
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, Auth>("test", _ => { });
        builder.Services.AddAuthorization(); builder.Services.AddHttpContextAccessor(); builder.Services.AddScoped<IUserContext, UserContext>();
        var databaseName = Guid.NewGuid().ToString();
        builder.Services.AddDbContext<SpeakingDbContext>(o => o.UseInMemoryDatabase(databaseName));
        builder.Services.AddSingleton<TimeProvider>(new Clock()); builder.Services.AddSingleton(Store().Object);
        var worker = Worker();
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(JsonSerializer.Deserialize<JsonElement>("{\"status\":\"partial\",\"issues\":[]}"));
        builder.Services.AddSingleton(worker.Object); builder.Services.AddSingleton(Transcriber().Object);
        builder.Services.AddMassTransit(config =>
        {
            config.AddConsumer<PronunciationConsumer, PronunciationConsumerDefinition>();
            config.UsingInMemory((context, bus) => bus.ConfigureEndpoints(context));
        });
        builder.Services.Configure<MassTransitHostOptions>(options => options.WaitUntilStarted = true);
        builder.Services.AddScoped<PronunciationService>();
        await using var app = builder.Build(); app.UseAuthentication(); app.UseAuthorization(); app.MapPronunciation(); await app.StartAsync();
        using var http = app.GetTestClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/speaking/pronunciation")).StatusCode);
        var owner = Guid.NewGuid();
        http.DefaultRequestHeaders.Add("Test-User", owner.ToString());
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/speaking/pronunciation")).StatusCode);
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent([1, 2, 3]), "audio", "real-upload.webm");
        form.Add(new StringContent("free_speech"), "mode"); form.Add(new StringContent(""), "reference");
        form.Add(new StringContent(Guid.NewGuid().ToString()), "requestId");
        var created = await http.PostAsync("/api/speaking/pronunciation", form);
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        var body = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = body.GetProperty("data").GetProperty("id").GetGuid();
        var detail = await http.GetAsync($"/api/speaking/pronunciation/{id}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        Assert.True(detail.Headers.CacheControl?.NoStore);
        string? status = null;
        for (var retry = 0; retry < 100 && status != "partial"; retry++)
        {
            await Task.Delay(20);
            var poll = await http.GetFromJsonAsync<JsonElement>($"/api/speaking/pronunciation/{id}");
            status = poll.GetProperty("data").GetProperty("status").GetString();
        }
        Assert.Equal("partial", status); // Actual MassTransit in-memory transport consumed the job.
        http.DefaultRequestHeaders.Remove("Test-User"); http.DefaultRequestHeaders.Add("Test-User", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"/api/speaking/pronunciation/{id}/audio")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"/api/speaking/pronunciation/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.DeleteAsync($"/api/speaking/pronunciation/{id}")).StatusCode);
        http.DefaultRequestHeaders.Remove("Test-User"); http.DefaultRequestHeaders.Add("Test-User", owner.ToString());
        Assert.Equal(HttpStatusCode.NoContent, (await http.DeleteAsync($"/api/speaking/pronunciation/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"/api/speaking/pronunciation/{id}")).StatusCode);
    }
}
