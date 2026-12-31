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
    public async Task AccentIsPartOfIdempotencyAndNormalizedDuplicatesDoNotRequeue()
    {
        await using var db = Database();
        var owner = Guid.NewGuid();
        var request = Guid.NewGuid();
        var bus = new Mock<IPublishEndpoint>();
        var store = Store();
        var service = Service(db, store, bus: bus);

        Assert.Equal(202, Status(await service.SubmitAsync(owner, request, Audio(), "read_aloud", "Cats nap.", " US ", default)));
        Assert.Equal(200, Status(await service.SubmitAsync(owner, request, Audio(), "read_aloud", "Cats nap.", "us", default)));
        Assert.Equal(409, Status(await service.SubmitAsync(owner, request, Audio(), "read_aloud", "Cats nap.", "uk", default)));
        Assert.Equal("us", Assert.Single(db.PronunciationAnalyses).Accent);
        bus.Verify(b => b.Publish(It.IsAny<PronunciationRequested>(), It.IsAny<CancellationToken>()), Times.Once);
        store.Verify(s => s.Delete(It.IsAny<Guid>()), Times.Exactly(2));
    }

    [Theory]
    [InlineData("partial", 100, 1, 1, false)]
    [InlineData("partial", 1, 1, 1, false)]
    [InlineData("completed", 100, 100, 1, false)]
    [InlineData("completed", 0, 0, 0, false)]
    [InlineData("completed", 4, 4, 4, true)]
    public async Task AcousticActivityScoreRequiresVerifiedFullCoverageAndRetainsProvenance(
        string status, int total, int analyzed, int actualPhones, bool expectedScore)
    {
        await using var db = Database();
        var row = Row(); db.Add(row); await db.SaveChangesAsync();
        var worker = Worker();
        var report = JsonSerializer.SerializeToElement(new
        {
            schema_version = "pronunciation-v2",
            status,
            coverage = new { phones = total, phones_analyzed = analyzed },
            words = new[] { new { status = "analyzed",
                phones = Enumerable.Range(0, actualPhones).Select(i => new { status = "analyzed", call = i == 0 ? "S" : "C" }) } },
            gaps = Array.Empty<object>(),
            versions = new { model = "fixture-model", model_sha256 = "fixture-sha", policy = "fixture-policy", asr = "fixture-asr", private_data = "not-metadata" }
        });
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), row.Mode, row.Reference, row.AudioSha256,
            It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(report);
        var events = new List<Shared.PublicContracts.Events.LearningActivityCompletedEvent>();
        var bus = new Mock<IPublishEndpoint>();
        bus.Setup(b => b.Publish(It.IsAny<Shared.PublicContracts.Events.LearningActivityCompletedEvent>(), It.IsAny<CancellationToken>()))
            .Callback<Shared.PublicContracts.Events.LearningActivityCompletedEvent, CancellationToken>((ev, _) => events.Add(ev))
            .Returns(Task.CompletedTask);
        var consumer = new PronunciationConsumer(db, Store().Object, Transcriber().Object, worker.Object, new Clock(),
            bus.Object, NullLogger<PronunciationConsumer>.Instance);

        await consumer.Consume(Message(row.Id));
        await consumer.Consume(Message(row.Id));
        var summary = Assert.Single(db.PronunciationDiagnosticSummaries);
        var ev = Assert.Single(events);
        Assert.Equal(expectedScore, ev.Score.HasValue);
        Assert.Equal(expectedScore, ev.MaxScore.HasValue);
        Assert.Equal(expectedScore, Shared.PublicContracts.Contracts.Taxonomy.AcousticDiagnosticEvidence.HasQualifiedCoverage(ev.ProvenanceJson));
        if (expectedScore) Assert.Equal(0.75, ev.Score);
        Assert.Equal(status, summary.Status);
        Assert.Equal(total, summary.PhonesTotal);
        Assert.Equal(analyzed, summary.PhonesAnalyzed);
        Assert.Equal("pronunciation-v2", summary.ReportSchemaVersion);
        var versions = JsonSerializer.Deserialize<JsonElement>(summary.VersionsJson!);
        Assert.Equal("fixture-model", versions.GetProperty("model").GetString());
        Assert.Equal("fixture-sha", versions.GetProperty("model_sha256").GetString());
        Assert.Equal("fixture-policy", versions.GetProperty("policy").GetString());
        Assert.False(versions.TryGetProperty("private_data", out _));

        // Simulate retention deleting the transient raw result; owner API still exposes exact provenance.
        db.PronunciationAnalyses.Remove(row);
        await db.SaveChangesAsync();
        Assert.Empty(db.PronunciationAnalyses);
        var service = Service(db);
        var result = await service.ListSummariesAsync(row.UserId, default);
        var data = JsonSerializer.SerializeToElement(((IValueHttpResult)result).Value, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            .GetProperty("data").EnumerateArray().Single();
        Assert.Equal("fixture-policy", data.GetProperty("versions").GetProperty("policy").GetString());
        Assert.Equal("pronunciation-v2", data.GetProperty("reportSchemaVersion").GetString());
        var foreignResult = await service.ListSummariesAsync(Guid.NewGuid(), default);
        var foreignData = JsonSerializer.SerializeToElement(((IValueHttpResult)foreignResult).Value, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            .GetProperty("data");
        Assert.Equal(0, foreignData.GetArrayLength());
    }

    [Fact]
    public void SummaryWithoutWorkerVersionsRemainsUnknown()
    {
        var raw = JsonSerializer.Deserialize<JsonElement>("""{"status":"partial","coverage":{"phones":2,"phones_analyzed":1}}""");
        var summary = PronunciationConsumer.BuildDiagnosticSummary(Guid.NewGuid(), Guid.NewGuid(), null, "read_aloud", "us", "partial", raw, Now);
        Assert.Null(summary.VersionsJson);
        Assert.Null(summary.ReportSchemaVersion);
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

    private sealed class MutableClock(DateTimeOffset current) : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = current;
        public override DateTimeOffset GetUtcNow() => Current;
    }

    [Fact]
    public void SpeakingModelSnapshotHasNoPendingModelChanges()
    {
        var opts = new DbContextOptionsBuilder<SpeakingDbContext>()
            .UseNpgsql("Host=localhost;Database=speaking_model_check;Username=test;Password=test")
            .Options;
        using var db = new SpeakingDbContext(opts);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task ConsumerDoesNotDoubleProcessActiveInFlightJobWithUnexpiredLease()
    {
        await using var db = Database();
        var clock = new MutableClock(Now.AddMinutes(1));
        var row = Row();
        row.Status = "processing";
        row.LeaseExpiresAt = Now.AddMinutes(3); // active lease, 2 minutes left
        db.Add(row);
        await db.SaveChangesAsync();

        var asr = Transcriber();
        var worker = Worker();
        var bus = new Mock<IPublishEndpoint>();
        var consumer = new PronunciationConsumer(db, Store().Object, asr.Object, worker.Object, clock, bus.Object, NullLogger<PronunciationConsumer>.Instance);

        await consumer.Consume(Message(row.Id));

        Assert.Equal("processing", row.Status);
        Assert.Equal(0, row.RecoveryCount);
        asr.Verify(a => a.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()), Times.Never);
        worker.Verify(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ConsumerReleasesLeaseBackToQueuedOnGracefulCancellationAndRecoversCleanly()
    {
        var options = new DbContextOptionsBuilder<SpeakingDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = Database(options);
        var row = Row();
        db.Add(row);
        await db.SaveChangesAsync();

        using var shutdownCts = new CancellationTokenSource();
        var worker = Worker();
        var callCount = 0;
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                callCount++;
                if (callCount == 1)
                {
                    shutdownCts.Cancel();
                    await Task.Yield();
                    throw new OperationCanceledException(shutdownCts.Token);
                }
                return JsonSerializer.Deserialize<JsonElement>("{\"status\":\"completed\",\"coverage\":{\"phones\":4,\"phones_analyzed\":4},\"words\":[],\"gaps\":[],\"issues\":[]}");
            });

        var msg1 = new Mock<ConsumeContext<PronunciationRequested>>();
        msg1.SetupGet(m => m.Message).Returns(new PronunciationRequested(row.Id));
        msg1.SetupGet(m => m.CancellationToken).Returns(shutdownCts.Token);

        var bus = new Mock<IPublishEndpoint>();
        var consumer = new PronunciationConsumer(db, Store().Object, Transcriber().Object, worker.Object, new Clock(), bus.Object, NullLogger<PronunciationConsumer>.Instance);
        await Assert.ThrowsAsync<OperationCanceledException>(() => consumer.Consume(msg1.Object));

        await db.Entry(row).ReloadAsync();
        Assert.Equal("queued", row.Status);
        Assert.Null(row.LeaseExpiresAt);

        // Redelivery after restart completes cleanly and emits exactly one summary & event
        await consumer.Consume(Message(row.Id));
        await consumer.Consume(Message(row.Id)); // Replay is idempotent
        await db.Entry(row).ReloadAsync();
        Assert.Equal("completed", row.Status);
        Assert.Null(row.LeaseExpiresAt);
        Assert.Single(await db.PronunciationDiagnosticSummaries.ToListAsync());
        bus.Verify(b => b.Publish(It.IsAny<Shared.PublicContracts.Events.LearningActivityCompletedEvent>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RecoverStaleProcessingRequeuesCrashedJobAndFailsAfterMaxRecoveryAttempts()
    {
        await using var db = Database();
        var clock = new MutableClock(Now);
        var row = Row();
        row.Status = "processing";
        row.LeaseExpiresAt = Now.AddMinutes(3);
        db.Add(row);
        await db.SaveChangesAsync();

        var bus = new Mock<IPublishEndpoint>();
        // Before lease expiry -> untouched
        Assert.Equal(0, await PronunciationConsumer.RecoverStaleProcessingAsync(db, bus.Object, Now.AddMinutes(2), default));
        Assert.Equal("processing", row.Status);

        // Attempt 1 recovery after lease expires
        clock.Current = Now.AddMinutes(4);
        Assert.Equal(1, await PronunciationConsumer.RecoverStaleProcessingAsync(db, bus.Object, clock.Current, default));
        Assert.Equal("queued", row.Status);
        Assert.Equal(1, row.RecoveryCount);
        Assert.Null(row.LeaseExpiresAt);
        bus.Verify(b => b.Publish(It.Is<PronunciationRequested>(e => e.AnalysisId == row.Id), It.IsAny<CancellationToken>()), Times.Once);

        // Simulate second crash and recovery
        row.Status = "processing";
        row.LeaseExpiresAt = clock.Current.AddMinutes(3);
        await db.SaveChangesAsync();
        clock.Current = clock.Current.AddMinutes(4);
        Assert.Equal(1, await PronunciationConsumer.RecoverStaleProcessingAsync(db, bus.Object, clock.Current, default));
        Assert.Equal("queued", row.Status);
        Assert.Equal(2, row.RecoveryCount);

        // Simulate third crash -> exceeds MaxRecoveryAttempts -> terminal failed, no republish
        row.Status = "processing";
        row.LeaseExpiresAt = clock.Current.AddMinutes(1);
        await db.SaveChangesAsync();
        clock.Current = clock.Current.AddMinutes(1).AddSeconds(5);
        Assert.Equal(0, await PronunciationConsumer.RecoverStaleProcessingAsync(db, bus.Object, clock.Current, default));
        Assert.Equal("failed", row.Status);
        Assert.Contains("maximum recovery attempts", row.Error);
        bus.Verify(b => b.Publish(It.IsAny<PronunciationRequested>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task ConsumerReclaimsExpiredLeaseDirectlyOnRedeliveryWithoutDuplicateSummary()
    {
        await using var db = Database();
        var clock = new MutableClock(Now.AddMinutes(5));
        var row = Row();
        row.Status = "processing";
        row.LeaseExpiresAt = Now.AddMinutes(3); // expired 2 min ago, before 10 min Deadline
        db.Add(row);
        await db.SaveChangesAsync();

        var worker = Worker();
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(JsonSerializer.Deserialize<JsonElement>("{\"status\":\"completed\",\"coverage\":{\"phones\":3,\"phones_analyzed\":3},\"words\":[],\"gaps\":[],\"issues\":[]}"));
        var bus = new Mock<IPublishEndpoint>();
        var consumer = new PronunciationConsumer(db, Store().Object, Transcriber().Object, worker.Object, clock, bus.Object, NullLogger<PronunciationConsumer>.Instance);

        await consumer.Consume(Message(row.Id));
        Assert.Equal("completed", row.Status);
        Assert.Equal(1, row.RecoveryCount);
        Assert.Single(await db.PronunciationDiagnosticSummaries.ToListAsync());
        bus.Verify(b => b.Publish(It.IsAny<Shared.PublicContracts.Events.LearningActivityCompletedEvent>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ConsumerRenewsLeaseWithClaimTokenForLongRunningTaskPreventingPrematureRecovery()
    {
        var dbName = Guid.NewGuid().ToString("N");
        var services = new ServiceCollection();
        services.AddDbContext<SpeakingDbContext>(o => o.UseInMemoryDatabase(dbName));
        await using var sp = services.BuildServiceProvider();

        var startNow = TimeProvider.System.GetUtcNow();
        var row = new PronunciationAnalysis
        {
            UserId = Guid.NewGuid(),
            RequestId = Guid.NewGuid(),
            Mode = "read_aloud",
            Reference = "Long running pronunciation task.",
            AudioSha256 = new string('a', 64),
            OriginalSha256 = new string('b', 64),
            CreatedAt = startNow,
            Deadline = startNow.AddMinutes(10),
            ExpiresAt = startNow.AddHours(24),
        };
        using (var seedScope = sp.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
            seedDb.Add(row);
            await seedDb.SaveChangesAsync();
        }

        // Simulate a healthy analysis lasting ~360ms with a 150ms lease and 40ms heartbeat renewal
        // (analogous to a 5-minute real inference outliving a 3-minute base lease).
        var initialLeaseRecorded = new TaskCompletionSource<DateTimeOffset>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = Worker();
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns<Stream, string, string, string, PronunciationTranscript, string, CancellationToken>(async (_, _, _, _, _, _, ct) =>
            {
                using (var s = sp.CreateScope())
                {
                    var cur = await s.ServiceProvider.GetRequiredService<SpeakingDbContext>()
                        .PronunciationAnalyses.AsNoTracking().SingleAsync(a => a.Id == row.Id, ct);
                    initialLeaseRecorded.TrySetResult(cur.LeaseExpiresAt!.Value);
                }
                await Task.Delay(360, ct);
                return JsonSerializer.Deserialize<JsonElement>(
                    "{\"status\":\"completed\",\"coverage\":{\"phones\":4,\"phones_analyzed\":4},\"words\":[],\"gaps\":[],\"issues\":[]}");
            });

        var bus = new Mock<IPublishEndpoint>();
        using var consumerScope = sp.CreateScope();
        var consumerDb = consumerScope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
        var consumer = new PronunciationConsumer(
            consumerDb,
            Store().Object,
            Transcriber().Object,
            worker.Object,
            TimeProvider.System,
            bus.Object,
            NullLogger<PronunciationConsumer>.Instance,
            sp.GetRequiredService<IServiceScopeFactory>(),
            new PronunciationLeaseOptions(TimeSpan.FromMilliseconds(150), TimeSpan.FromMilliseconds(40)));

        var consumeTask = consumer.Consume(Message(row.Id));
        var initialLease = await initialLeaseRecorded.Task;

        // Wait past the initial 150ms lease while the healthy worker is still running -> heartbeat must have renewed it!
        await Task.Delay(230);
        using (var checkScope = sp.CreateScope())
        {
            var checkDb = checkScope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
            var checkNow = TimeProvider.System.GetUtcNow();
            var mid = await checkDb.PronunciationAnalyses.AsNoTracking().SingleAsync(a => a.Id == row.Id);
            Assert.Equal("processing", mid.Status);
            Assert.True(mid.LeaseExpiresAt > initialLease, $"Expected renewed lease > {initialLease:O}, got {mid.LeaseExpiresAt:O}");

            // Recovery sweep while healthy task is still running MUST NOT steal it!
            var recovered = await PronunciationConsumer.RecoverStaleProcessingAsync(checkDb, bus.Object, checkNow, default);
            Assert.Equal(0, recovered);
        }

        await consumeTask;
        using var verifyScope = sp.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
        var finalRow = await verifyDb.PronunciationAnalyses.AsNoTracking().SingleAsync(a => a.Id == row.Id);
        Assert.Equal("completed", finalRow.Status);
        Assert.Equal(0, finalRow.RecoveryCount);
        Assert.Single(await verifyDb.PronunciationDiagnosticSummaries.AsNoTracking().Where(s => s.AnalysisId == row.Id).ToListAsync());
    }
}
