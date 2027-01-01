using System.Net;
using System.Text;
using System.Text.Json;
using MassTransit;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shared.ExamDto.Contracts.Speaking;
using Shared.PublicContracts.Events;
using speaking_service.Contracts;
using speaking_service.Domains.Entities;
using speaking_service.Features.Helper;
using speaking_service.Features.Pronunciation;
using speaking_service.Features.RabbitMq;
using speaking_service.Features.Roleplay;
using speaking_service.Features.Services.Helper;
using speaking_service.Features.Storage;
using speaking_service.Infrastructure.Persistence;
using Xunit;

namespace SpeakingPronunciation.Tests;

public sealed class WaveARegressionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(responder(request));
    }

    private static IWebHostEnvironment TempEnv(string root)
    {
        var env = new Mock<IWebHostEnvironment>();
        env.SetupGet(e => e.ContentRootPath).Returns(root);
        return env.Object;
    }

    // -----------------------------------------------------------------------
    // A2: MinIO config binding + AES-256 SSE + DeleteByPrefixAsync
    // -----------------------------------------------------------------------

    [Fact]
    public async Task SpeakingObjectStorage_BindsMinioKeys_SendsAes256Sse_AndDeletesByPrefix()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"minio-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var requests = new List<(HttpMethod Method, Uri Uri, Dictionary<string, string> Headers)>();
            using var http = new HttpClient(new StubHttpHandler(req =>
            {
                var hdrs = req.Headers.ToDictionary(
                    h => h.Key.ToLowerInvariant(),
                    h => string.Join(",", h.Value));
                requests.Add((req.Method, req.RequestUri!, hdrs));

                if (req.Method == HttpMethod.Get && req.RequestUri!.Query.Contains("list-type=2"))
                {
                    const string xml = """
                        <?xml version="1.0" encoding="UTF-8"?>
                        <ListBucketResult xmlns="http://s3.amazonaws.com/doc/2006-03-01/">
                          <IsTruncated>false</IsTruncated>
                          <Contents><Key>speaking/11111111111111111111111111111111/20261207/a.wav</Key></Contents>
                          <Contents><Key>speaking/11111111111111111111111111111111/20261207/b.wav</Key></Contents>
                        </ListBucketResult>
                        """;
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(xml, Encoding.UTF8, "application/xml")
                    };
                }

                return new HttpResponseMessage(HttpStatusCode.OK);
            }));

            var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Minio:Endpoint"] = "http://minio:9000",
                ["Minio:AccessKey"] = "langfensminio",
                ["Minio:SecretKey"] = "langfensminiosecret",
                ["Minio:Bucket"] = "langfens-audio",
                ["Storage:LocalRoot"] = tempDir,
            }).Build();

            var storage = new SpeakingObjectStorage(http, cfg, TempEnv(tempDir), NullLogger<SpeakingObjectStorage>.Instance);
            Assert.True(storage.IsS3Configured);
            Assert.Equal("langfens-audio", storage.BucketName);
            Assert.True(storage.IsServerSideEncryptionEnabled);
            Assert.True(storage.IsAllowedInternalHostPort("minio", 9000));
            Assert.False(storage.IsAllowedInternalHostPort("169.254.169.254", 80));

            using var payload = new MemoryStream(Encoding.UTF8.GetBytes("RIFF-wave-data"));
            var info = await storage.SaveStreamAsync("speaking/11111111111111111111111111111111/20261207/a.wav", payload, "audio/wav", CancellationToken.None);
            Assert.Equal("minio_s3_private", info.Provider);

            var putReq = Assert.Single(requests, r => r.Method == HttpMethod.Put);
            Assert.Equal("http://minio:9000/langfens-audio/speaking/11111111111111111111111111111111/20261207/a.wav", putReq.Uri.ToString());
            Assert.Equal("AES256", putReq.Headers["x-amz-server-side-encryption"]);
            Assert.Contains("x-amz-server-side-encryption", putReq.Headers["authorization"]);

            var deleted = await storage.DeleteByPrefixAsync("speaking/11111111111111111111111111111111/", CancellationToken.None);
            Assert.Equal(2, deleted);
            Assert.Equal(2, requests.Count(r => r.Method == HttpMethod.Delete));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task SpeakingObjectStorage_DeleteAsync_ThrowsOnS3Error_AndTreats404AsIdempotent()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"minio-del-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var nextStatus = HttpStatusCode.InternalServerError;
            using var http = new HttpClient(new StubHttpHandler(_ => new HttpResponseMessage(nextStatus)));
            var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Minio:Endpoint"] = "http://minio:9000",
                ["Minio:AccessKey"] = "key",
                ["Minio:SecretKey"] = "secret",
                ["Minio:Bucket"] = "langfens-audio",
                ["Storage:LocalRoot"] = tempDir,
            }).Build();

            var storage = new SpeakingObjectStorage(http, cfg, TempEnv(tempDir), NullLogger<SpeakingObjectStorage>.Instance);
            await Assert.ThrowsAsync<HttpRequestException>(() => storage.DeleteAsync("speaking/u1/a.wav", CancellationToken.None));

            nextStatus = HttpStatusCode.Forbidden;
            await Assert.ThrowsAsync<HttpRequestException>(() => storage.DeleteAsync("speaking/u1/a.wav", CancellationToken.None));

            nextStatus = HttpStatusCode.NotFound;
            await storage.DeleteAsync("speaking/u1/a.wav", CancellationToken.None);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task SpeakingObjectStorage_RespectsDisableSseFlag()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"minio-nosse-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            Dictionary<string, string>? putHeaders = null;
            using var http = new HttpClient(new StubHttpHandler(req =>
            {
                putHeaders = req.Headers.ToDictionary(h => h.Key.ToLowerInvariant(), h => string.Join(",", h.Value));
                return new HttpResponseMessage(HttpStatusCode.OK);
            }));

            var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Minio:Endpoint"] = "http://minio:9000",
                ["Minio:AccessKey"] = "key",
                ["Minio:SecretKey"] = "secret",
                ["Minio:Bucket"] = "langfens-audio",
                ["Minio:EnableServerSideEncryption"] = "false",
                ["Storage:LocalRoot"] = tempDir,
            }).Build();

            var storage = new SpeakingObjectStorage(http, cfg, TempEnv(tempDir), NullLogger<SpeakingObjectStorage>.Instance);
            Assert.False(storage.IsServerSideEncryptionEnabled);

            using var payload = new MemoryStream(Encoding.UTF8.GetBytes("audio-bytes"));
            await storage.SaveStreamAsync("speaking/u1/clip.wav", payload, "audio/wav", CancellationToken.None);
            Assert.NotNull(putHeaders);
            Assert.False(putHeaders!.ContainsKey("x-amz-server-side-encryption"));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    // -----------------------------------------------------------------------
    // A3 + A4: Placement Speaking IDOR check, post-grading cleanup,
    // LearningActivityCompletedEvent, and SSRF ConnectCallback IP pinning
    // -----------------------------------------------------------------------

    [Theory]
    [InlineData("speaking/22222222222222222222222222222222/20261207/victim.wav")]
    [InlineData("speaking/11111111111111111111111111111111/../22222222222222222222222222222222/victim.wav")]
    [InlineData("other-prefix/clip.wav")]
    public async Task SpeakingGradingConsumer_BlocksCrossTenantAndTraversalKeysBeforeDownload(string maliciousKey)
    {
        var requesterId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var downloader = new Mock<IAudioDownloader>(MockBehavior.Strict);
        var storage = new Mock<ISpeakingObjectStorage>();

        await using var db = new SpeakingDbContext(
            new DbContextOptionsBuilder<SpeakingDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var pipeline = new SpeakingAudioPipeline(
            db,
            new Mock<IPronunciationAudioStore>().Object,
            new Mock<IPronunciationTranscriber>().Object,
            new Mock<IPronunciationWorkerClient>().Object,
            new Mock<ISpeakingGrader>().Object,
            new FixedClock(),
            NullLogger<SpeakingAudioPipeline>.Instance);

        var request = new SpeakingGradingRequestMessage(
            Guid.NewGuid(), requesterId, Guid.NewGuid(), "SPEAKING",
            "Describe a hobby.", maliciousKey, "wav", 10, 1024, maliciousKey);
        var ctx = new Mock<ConsumeContext<SpeakingGradingRequestMessage>>();
        ctx.SetupGet(c => c.Message).Returns(request);
        ctx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        var consumer = new SpeakingGradingConsumer(downloader.Object, pipeline, storage.Object);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => consumer.Consume(ctx.Object));
        downloader.Verify(d => d.GetAudioStreamAsync(It.IsAny<string>(), It.IsAny<CancellationToken>(), It.IsAny<string>()), Times.Never);
    }

    [Theory]
    [InlineData("http://minio:9000/langfens-audio/speaking/22222222222222222222222222222222/speaking/11111111111111111111111111111111/victim.wav")]
    [InlineData("http://minio:9000/other-bucket/speaking/11111111111111111111111111111111/secret.wav")]
    [InlineData("http://minio:9000/langfens-audio/speaking/11111111111111111111111111111111/%2e%2e/22222222222222222222222222222222/victim.wav")]
    public async Task SpeakingGradingConsumer_BlocksInternalHttpUrlPrefixSpoofingAndEncodedTraversal(string maliciousUrl)
    {
        var requesterId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var downloader = new Mock<IAudioDownloader>(MockBehavior.Strict);
        var storage = new Mock<ISpeakingObjectStorage>();
        storage.Setup(s => s.IsAllowedInternalEndpoint(It.Is<Uri>(u => u.Host == "minio" && u.Port == 9000))).Returns(true);
        storage.SetupGet(s => s.BucketName).Returns("langfens-audio");
        storage.SetupGet(s => s.EndpointBasePath).Returns("");

        await using var db = new SpeakingDbContext(
            new DbContextOptionsBuilder<SpeakingDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var pipeline = new SpeakingAudioPipeline(
            db,
            new Mock<IPronunciationAudioStore>().Object,
            new Mock<IPronunciationTranscriber>().Object,
            new Mock<IPronunciationWorkerClient>().Object,
            new Mock<ISpeakingGrader>().Object,
            new FixedClock(),
            NullLogger<SpeakingAudioPipeline>.Instance);

        var request = new SpeakingGradingRequestMessage(
            Guid.NewGuid(), requesterId, Guid.NewGuid(), "SPEAKING",
            "Describe a hobby.", maliciousUrl, "wav", 10, 1024, null);
        var ctx = new Mock<ConsumeContext<SpeakingGradingRequestMessage>>();
        ctx.SetupGet(c => c.Message).Returns(request);
        ctx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        var consumer = new SpeakingGradingConsumer(downloader.Object, pipeline, storage.Object);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => consumer.Consume(ctx.Object));
        downloader.Verify(d => d.GetAudioStreamAsync(It.IsAny<string>(), It.IsAny<CancellationToken>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SpeakingGradingConsumer_ValidInternalHttpUrl_DownloadsViaValidatedStorageKey()
    {
        var ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var ownedKey = $"speaking/{ownerId:N}/20261207/sample.wav";
        var internalUrl = $"http://minio:9000/langfens-audio/{ownedKey}";

        var storage = new Mock<ISpeakingObjectStorage>();
        storage.Setup(s => s.IsAllowedInternalEndpoint(It.Is<Uri>(u => u.Host == "minio" && u.Port == 9000))).Returns(true);
        storage.SetupGet(s => s.BucketName).Returns("langfens-audio");
        storage.SetupGet(s => s.EndpointBasePath).Returns("");

        string? requestedRef = null;
        var downloader = new Mock<IAudioDownloader>();
        downloader.Setup(d => d.GetAudioStreamAsync(It.IsAny<string>(), It.IsAny<CancellationToken>(), It.IsAny<string>()))
            .Callback<string, CancellationToken, string>((r, _, _) => requestedRef = r)
            .ThrowsAsync(new OperationCanceledException("stop-after-key-check"));

        await using var db = new SpeakingDbContext(
            new DbContextOptionsBuilder<SpeakingDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var pipeline = new SpeakingAudioPipeline(
            db,
            new Mock<IPronunciationAudioStore>().Object,
            new Mock<IPronunciationTranscriber>().Object,
            new Mock<IPronunciationWorkerClient>().Object,
            new Mock<ISpeakingGrader>().Object,
            new FixedClock(),
            NullLogger<SpeakingAudioPipeline>.Instance);

        var ctx = new Mock<ConsumeContext<SpeakingGradingRequestMessage>>();
        ctx.SetupGet(c => c.Message).Returns(new SpeakingGradingRequestMessage(
            Guid.NewGuid(), ownerId, Guid.NewGuid(), "SPEAKING",
            "Describe a hobby.", internalUrl, "wav", 10, 1024, null));
        ctx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        var consumer = new SpeakingGradingConsumer(downloader.Object, pipeline, storage.Object);
        await Assert.ThrowsAsync<OperationCanceledException>(() => consumer.Consume(ctx.Object));
        Assert.Equal(ownedKey, requestedRef);
    }

    [Fact]
    public async Task SpeakingGradingConsumer_OwnerKey_PublishesGradeAndLearningActivity_AndDeletesAudio()
    {
        var ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var ownedKey = $"speaking/{ownerId:N}/20261207/sample.wav";

        await using var db = new SpeakingDbContext(
            new DbContextOptionsBuilder<SpeakingDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<IFormFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredPronunciationAudio("orig", "norm"));
        audioStore.Setup(s => s.Open(It.IsAny<Guid>())).Returns(() => new MemoryStream([1, 2, 3, 4]));

        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("hello world", 0, 1.5, 0.95f)]));

        using var reportDoc = JsonDocument.Parse("""
        {
          "status": "completed",
          "coverage": { "phones": 4, "phones_analyzed": 4 },
          "words": [
            {
              "text": "hello",
              "status": "analyzed",
              "phones": [
                { "index": 0, "ipa": "h", "status": "analyzed", "call": "C" },
                { "index": 1, "ipa": "ə", "status": "analyzed", "call": "C" },
                { "index": 2, "ipa": "l", "status": "analyzed", "call": "C" },
                { "index": 3, "ipa": "oʊ", "status": "analyzed", "call": "C" }
              ]
            }
          ],
          "gaps": []
        }
        """);

        var worker = new Mock<IPronunciationWorkerClient>();
        worker.SetupGet(w => w.IsConfigured).Returns(true);
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(reportDoc.RootElement.Clone());

        var grader = new Mock<ISpeakingGrader>();
        grader.Setup(g => g.GradeAsync(It.IsAny<ContentSubmission>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SpeakingGradeResult
            {
                Response = new SpeakingGradeResponseDto
                {
                    OverallBand = 6.5,
                    WordCount = 25,
                    FluencyAndCoherence = new CriterionScore { Band = 6.5 },
                    LexicalResource = new CriterionScore { Band = 6.5 },
                    GrammaticalRangeAndAccuracy = new CriterionScore { Band = 6.5 },
                    Pronunciation = new CriterionScore { Band = 6.5 },
                },
                Compact = new LlmSpeakingScoreCompact(),
                Model = "test-model",
                ModelProvider = "groq",
            });

        var pipeline = new SpeakingAudioPipeline(
            db, audioStore.Object, transcriber.Object, worker.Object, grader.Object,
            new FixedClock(), NullLogger<SpeakingAudioPipeline>.Instance);

        var downloader = new Mock<IAudioDownloader>();
        downloader.Setup(d => d.GetAudioStreamAsync(ownedKey, It.IsAny<CancellationToken>(), It.IsAny<string>()))
            .ReturnsAsync(() =>
            {
                var ms = new MemoryStream([1, 2, 3, 4]);
                return (new FormFile(ms, 0, ms.Length, "file", "sample.wav"), ms);
            });

        var storage = new Mock<ISpeakingObjectStorage>();
        SpeakingGradingResponseMessage? publishedGrade = null;
        LearningActivityCompletedEvent? publishedActivity = null;

        var ctx = new Mock<ConsumeContext<SpeakingGradingRequestMessage>>();
        ctx.SetupGet(c => c.Message).Returns(new SpeakingGradingRequestMessage(
            Guid.NewGuid(), ownerId, Guid.NewGuid(), "SPEAKING",
            "Describe a hobby.", ownedKey, "wav", 12, 1024, ownedKey));
        ctx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        ctx.Setup(c => c.Publish(It.IsAny<SpeakingGradingResponseMessage>(), It.IsAny<CancellationToken>()))
            .Callback<SpeakingGradingResponseMessage, CancellationToken>((m, _) => publishedGrade = m)
            .Returns(Task.CompletedTask);
        ctx.Setup(c => c.Publish(It.IsAny<LearningActivityCompletedEvent>(), It.IsAny<CancellationToken>()))
            .Callback<LearningActivityCompletedEvent, CancellationToken>((m, _) => publishedActivity = m)
            .Returns(Task.CompletedTask);

        var consumer = new SpeakingGradingConsumer(downloader.Object, pipeline, storage.Object);
        await consumer.Consume(ctx.Object);

        Assert.NotNull(publishedGrade);
        Assert.Equal(6.5, publishedGrade!.OverallBand);
        Assert.NotNull(publishedActivity);
        Assert.Equal("SPEAKING", publishedActivity!.Skill);
        Assert.Equal("PLACEMENT_SPEAKING", publishedActivity.ActivityType);
        Assert.Equal(6.5, publishedActivity.Score);
        storage.Verify(s => s.DeleteAsync(ownedKey, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AudioDownloader_SsrfSafeHandler_BlocksLoopbackDisablesProxyAndBlocksIpv6Transitions()
    {
        var storage = new Mock<ISpeakingObjectStorage>();
        storage.Setup(s => s.IsAllowedInternalHostPort(It.IsAny<string>(), It.IsAny<int>())).Returns(false);

        using var handler = AudioDownloader.CreateSsrfSafeHandler(storage.Object);
        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseProxy);
        using var client = new HttpClient(handler);

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => client.GetAsync("http://127.0.0.1:9/secret.wav"));
        Assert.Contains("SSRF blocked", ex.ToString());

        Assert.True(AudioDownloader.IsDisallowedIp(IPAddress.Parse("64:ff9b::169.254.169.254")));
        Assert.True(AudioDownloader.IsDisallowedIp(IPAddress.Parse("64:ff9b::127.0.0.1")));
        Assert.True(AudioDownloader.IsDisallowedIp(IPAddress.Parse("::127.0.0.1")));
        Assert.True(AudioDownloader.IsDisallowedIp(IPAddress.Parse("::ffff:0:127.0.0.1")));
        Assert.True(AudioDownloader.IsDisallowedIp(IPAddress.Parse("2002:7f00:0001::1")));
        Assert.True(AudioDownloader.IsDisallowedIp(IPAddress.Parse("192.0.0.1")));
        Assert.True(AudioDownloader.IsDisallowedIp(IPAddress.Parse("198.18.0.1")));
        Assert.False(AudioDownloader.IsDisallowedIp(IPAddress.Parse("93.184.216.34")));
    }

    // -----------------------------------------------------------------------
    // A5: PronunciationConsumer publishes accuracy (1 - clamp(WER, 0, 1))
    // -----------------------------------------------------------------------

    [Theory]
    [InlineData(4, 0, 0, 0.0)]  // 100% substitutions -> WER = 1.0 -> accuracy = 0.0 (NOT coverage 1.0!)
    [InlineData(1, 0, 0, 0.75)] // 1/4 substitution -> WER = 0.25 -> accuracy = 0.75
    [InlineData(0, 4, 0, 0.0)]  // 4/4 omissions -> WER = 1.25 -> clamped to 0.0
    [InlineData(0, 0, 0, 1.0)]  // 0 errors -> WER = 0.0 -> accuracy = 1.0
    public async Task PronunciationConsumer_PublishesAccuracyScore_NotCoverage(
        int subs, int omis, int ins, double expectedScore)
    {
        await using var db = new SpeakingDbContext(
            new DbContextOptionsBuilder<SpeakingDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        var row = new PronunciationAnalysis
        {
            Id = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            RequestId = Guid.NewGuid(),
            Mode = "read_aloud",
            Accent = "us",
            Reference = "test words",
            Status = "queued",
            AudioSha256 = new string('a', 64),
            OriginalSha256 = new string('b', 64),
            CreatedAt = Now,
            Deadline = Now.AddMinutes(10),
            ExpiresAt = Now.AddHours(24),
        };
        db.PronunciationAnalyses.Add(row);
        await db.SaveChangesAsync();

        var phoneItems = new List<object>();
        for (int i = 0; i < 4; i++)
        {
            var call = i < subs ? "S" : (i < subs + omis ? "O" : "C");
            phoneItems.Add(new { index = i, ipa = "t", status = "analyzed", call });
        }
        var gapItems = Enumerable.Range(0, ins).Select(_ => new { status = "analyzed", call = "I" }).ToList();
        var reportJson = JsonSerializer.Serialize(new
        {
            status = "completed",
            coverage = new { phones = 4, phones_analyzed = 4 },
            words = new[] { new { text = "test", status = "analyzed", phones = phoneItems } },
            gaps = gapItems,
        });
        using var doc = JsonDocument.Parse(reportJson);

        var audioStore = new Mock<IPronunciationAudioStore>();
        audioStore.Setup(s => s.Open(row.Id)).Returns(() => new MemoryStream([1, 2, 3]));
        var transcriber = new Mock<IPronunciationTranscriber>();
        transcriber.Setup(t => t.TranscribeAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PronunciationTranscript("base.en", new string('a', 64), [new("test", 0, 1, 0.9f)]));
        var worker = new Mock<IPronunciationWorkerClient>();
        worker.Setup(w => w.AnalyzeAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<PronunciationTranscript>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(doc.RootElement.Clone());

        LearningActivityCompletedEvent? published = null;
        var bus = new Mock<IPublishEndpoint>();
        bus.Setup(b => b.Publish(It.IsAny<LearningActivityCompletedEvent>(), It.IsAny<CancellationToken>()))
            .Callback<LearningActivityCompletedEvent, CancellationToken>((ev, _) => published = ev)
            .Returns(Task.CompletedTask);

        var ctx = new Mock<ConsumeContext<PronunciationRequested>>();
        ctx.SetupGet(c => c.Message).Returns(new PronunciationRequested(row.Id));
        ctx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        var consumer = new PronunciationConsumer(
            db, audioStore.Object, transcriber.Object, worker.Object, new FixedClock(), bus.Object,
            NullLogger<PronunciationConsumer>.Instance);
        await consumer.Consume(ctx.Object);

        Assert.NotNull(published);
        Assert.Equal(expectedScore, published!.Score);
    }

    // -----------------------------------------------------------------------
    // A10: GDPR Pronunciation Delete + Erasure Prefix & L1/L2 + skip_qdrant
    // -----------------------------------------------------------------------

    [Fact]
    public async Task PronunciationDelete_RemovesAnalysisSummaryAndStorageObjectKey()
    {
        await using var db = new SpeakingDbContext(
            new DbContextOptionsBuilder<SpeakingDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        var userId = Guid.NewGuid();
        var analysisId = Guid.NewGuid();
        db.PronunciationAnalyses.Add(new PronunciationAnalysis
        {
            Id = analysisId,
            UserId = userId,
            RequestId = Guid.NewGuid(),
            Mode = "read_aloud",
            Accent = "us",
            Reference = "Hello.",
            Status = "completed",
            AudioSha256 = "a",
            OriginalSha256 = "b",
            StorageObjectKey = $"speaking/{userId:N}/20261207/audio.wav",
            CreatedAt = Now,
            Deadline = Now.AddMinutes(10),
            ExpiresAt = Now.AddHours(24),
        });
        db.PronunciationDiagnosticSummaries.Add(new PronunciationDiagnosticSummary
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            AnalysisId = analysisId,
            Mode = "read_aloud",
            Accent = "us",
            Status = "completed",
            CreatedAt = Now,
        });
        await db.SaveChangesAsync();

        var audioStore = new Mock<IPronunciationAudioStore>();
        var objStorage = new Mock<ISpeakingObjectStorage>();
        var svc = new PronunciationService(
            db, audioStore.Object, new Mock<IPronunciationWorkerClient>().Object,
            new Mock<IPublishEndpoint>().Object, new FixedClock(),
            NullLogger<PronunciationService>.Instance, objStorage.Object);

        var result = await svc.DeleteAsync(userId, analysisId, CancellationToken.None);
        var status = Assert.IsAssignableFrom<IStatusCodeHttpResult>(result);
        Assert.Equal(204, status.StatusCode);

        Assert.Empty(db.PronunciationAnalyses);
        Assert.Empty(db.PronunciationDiagnosticSummaries);
        audioStore.Verify(s => s.Delete(analysisId), Times.Once);
        objStorage.Verify(s => s.DeleteAsync($"speaking/{userId:N}/20261207/audio.wav", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UserErasureConsumer_WipesQdrantL1L2AndUserAudioPrefix_AndThrowsOnL1L2Failure()
    {
        await using var db = new SpeakingDbContext(
            new DbContextOptionsBuilder<SpeakingDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var userId = Guid.NewGuid();

        var audioStore = new Mock<IPronunciationAudioStore>();
        var objStorage = new Mock<ISpeakingObjectStorage>();
        objStorage.Setup(s => s.DeleteByPrefixAsync($"speaking/{userId:N}/", It.IsAny<CancellationToken>()))
            .ReturnsAsync(3);
        var aiMem = new Mock<IAiMemoryClient>();
        aiMem.Setup(m => m.DeleteAllUserMemoryAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        aiMem.Setup(m => m.WipeAssistantL1L2MemoryAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var ctx = new Mock<ConsumeContext<UserErasureRequestedEvent>>();
        ctx.SetupGet(c => c.Message).Returns(new UserErasureRequestedEvent(Guid.NewGuid(), userId, DateTime.UtcNow));
        ctx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        var consumer = new UserErasureRequestedConsumer(
            db, audioStore.Object, objStorage.Object, aiMem.Object, NullLogger<UserErasureRequestedConsumer>.Instance);
        await consumer.Consume(ctx.Object);

        aiMem.Verify(m => m.DeleteAllUserMemoryAsync(userId, It.IsAny<CancellationToken>()), Times.Once);
        aiMem.Verify(m => m.WipeAssistantL1L2MemoryAsync(userId, It.IsAny<CancellationToken>()), Times.Once);
        objStorage.Verify(s => s.DeleteByPrefixAsync($"speaking/{userId:N}/", It.IsAny<CancellationToken>()), Times.Once);

        // If L1/L2 wipe fails, consumer MUST throw so MassTransit exponential retry handles it.
        aiMem.Setup(m => m.WipeAssistantL1L2MemoryAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        await Assert.ThrowsAsync<InvalidOperationException>(() => consumer.Consume(ctx.Object));
    }

    [Fact]
    public async Task LearnerMemoryInternalDelete_WithSkipQdrantTrue_SkipsCircularQdrantCall()
    {
        var userId = Guid.NewGuid();
        var aiMem = new Mock<IAiMemoryClient>(MockBehavior.Strict);
        var dbName = Guid.NewGuid().ToString();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["InternalAuth:ServiceBridgeKey"] = "bridge-secret-for-test",
            ["Gateway:InternalAuthSecret"] = "gateway-secret-must-be-rejected",
            ["Pronunciation:ApiKey"] = "pronunciation-key-must-be-rejected-32ch",
        });
        builder.Services.AddDbContext<SpeakingDbContext>(o => o.UseInMemoryDatabase(dbName));
        builder.Services.AddSingleton<TimeProvider>(new FixedClock());
        builder.Services.AddSingleton(aiMem.Object);
        builder.Services.AddAuthentication();
        builder.Services.AddAuthorization();

        await using var app = builder.Build();
        app.MapLearnerMemory();
        await app.StartAsync();

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
            db.LearnerMemoryFacts.Add(new LearnerMemoryFact
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Skill = "speaking",
                Topic = "tense",
                FactType = "weakness",
                CanonicalKey = "speaking:tense",
                Summary = "Past tense slips",
                Status = "RECURRING",
                CreatedAt = Now,
                UpdatedAt = Now,
                LastSeenAt = Now,
            });
            await db.SaveChangesAsync();
        }

        using var client = app.GetTestClient();

        // Gateway secret and pronunciation key must be rejected on the service bridge channel.
        using (var badGw = new HttpRequestMessage(HttpMethod.Delete, $"/internal/speaking/memory/facts/{userId}?skip_qdrant=true"))
        {
            badGw.Headers.Add("X-Gateway-Internal-Secret", "gateway-secret-must-be-rejected");
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(badGw)).StatusCode);
        }
        using (var badPron = new HttpRequestMessage(HttpMethod.Delete, $"/internal/speaking/memory/facts/{userId}?skip_qdrant=true"))
        {
            badPron.Headers.Add("X-Pronunciation-Key", "pronunciation-key-must-be-rejected-32ch");
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(badPron)).StatusCode);
        }

        using var req = new HttpRequestMessage(HttpMethod.Delete, $"/internal/speaking/memory/facts/{userId}?skip_qdrant=true");
        req.Headers.Add("X-Service-Bridge-Key", "bridge-secret-for-test");
        var resp = await client.SendAsync(req);

        Assert.Equal(HttpStatusCode.NoContent, resp.StatusCode);
        aiMem.Verify(m => m.DeleteAllUserMemoryAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
            Assert.Empty(await db.LearnerMemoryFacts.ToListAsync());
        }
    }
}
