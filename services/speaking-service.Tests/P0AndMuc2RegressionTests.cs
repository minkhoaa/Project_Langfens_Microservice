using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using speaking_service.Domains.Entities;
using speaking_service.Features.Helper;
using speaking_service.Features.Pronunciation;
using speaking_service.Features.Storage;
using speaking_service.Infrastructure.Persistence;
using Xunit;

namespace SpeakingPronunciation.Tests;

public sealed class P0AndMuc2RegressionTests
{
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.0.0.5")]
    [InlineData("172.16.0.10")]
    [InlineData("192.168.1.20")]
    [InlineData("169.254.169.254")] // Cloud IMDS
    [InlineData("100.64.0.1")]      // CGNAT
    [InlineData("::1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:169.254.169.254")]
    [InlineData("fe80::1")]
    [InlineData("fc00::1")]
    public void AudioDownloader_IsDisallowedIp_RejectsPrivateAndMetadataAddresses(string ipText)
    {
        var ip = IPAddress.Parse(ipText);
        Assert.True(AudioDownloader.IsDisallowedIp(ip));
    }

    [Fact]
    public void AudioDownloader_IsDisallowedIp_AllowsPublicAddresses()
    {
        Assert.False(AudioDownloader.IsDisallowedIp(IPAddress.Parse("8.8.8.8")));
        Assert.False(AudioDownloader.IsDisallowedIp(IPAddress.Parse("93.184.216.34")));
    }

    [Theory]
    [InlineData("http://cdn.example.com/audio.webm")]
    [InlineData("https://169.254.169.254/latest/meta-data/")]
    [InlineData("https://127.0.0.1/secret.wav")]
    [InlineData("https://10.0.0.4/internal.wav")]
    [InlineData("https://192.168.1.1/lan.wav")]
    public async Task AudioDownloader_RejectsNonHttpsAndSsrfTargetsBeforeHttpCall(string url)
    {
        var handlerCalled = false;
        using var http = new HttpClient(new StubHttpHandler(_ =>
        {
            handlerCalled = true;
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));
        var storage = new Mock<ISpeakingObjectStorage>();
        storage.Setup(s => s.IsAllowedInternalEndpoint(It.IsAny<Uri>())).Returns(false);

        var downloader = new AudioDownloader(http, storage.Object);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            downloader.GetAudioStreamAsync(url, CancellationToken.None));
        Assert.False(handlerCalled);
    }

    [Fact]
    public async Task AudioDownloader_RejectsHttpRedirects()
    {
        using var http = new HttpClient(new StubHttpHandler(_ =>
        {
            var resp = new HttpResponseMessage(HttpStatusCode.Found);
            resp.Headers.Location = new Uri("https://169.254.169.254/latest/meta-data/");
            return resp;
        }));
        var storage = new Mock<ISpeakingObjectStorage>();
        storage.Setup(s => s.IsAllowedInternalEndpoint(It.IsAny<Uri>())).Returns(false);

        var downloader = new AudioDownloader(http, storage.Object);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            downloader.GetAudioStreamAsync("https://8.8.8.8/clip.webm", CancellationToken.None));
    }

    [Fact]
    public async Task AudioDownloader_ResolvesInternalStorageObjectKeyWithoutHttp()
    {
        var handlerCalled = false;
        using var http = new HttpClient(new StubHttpHandler(_ =>
        {
            handlerCalled = true;
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));
        var storage = new Mock<ISpeakingObjectStorage>();
        storage.Setup(s => s.OpenAsync("speaking/u1/sample.wav", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream(Encoding.UTF8.GetBytes("RIFFtest")));

        var downloader = new AudioDownloader(http, storage.Object);
        var (file, stream) = await downloader.GetAudioStreamAsync("speaking/u1/sample.wav", CancellationToken.None);
        await using (stream)
        {
            Assert.False(handlerCalled);
            Assert.Equal("audio/wav", file.ContentType);
            Assert.Equal(8, stream.Length);
        }
    }

    [Fact]
    public async Task DiagnosticSummary_PersistsFluencyMetrics_AndSurvives24hWavAndAnalysisPurge()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddDbContext<SpeakingDbContext>(o => o.UseInMemoryDatabase(dbName));
        var storeMock = new Mock<IPronunciationAudioStore>();
        var objMock = new Mock<ISpeakingObjectStorage>();
        services.AddSingleton(storeMock.Object);
        services.AddSingleton(objMock.Object);

        await using var provider = services.BuildServiceProvider();
        var userId = Guid.NewGuid();
        var expiredAnalysisId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        using var reportDoc = JsonDocument.Parse("""
        {
          "schema_version": "pronunciation-v2",
          "status": "completed",
          "coverage": { "phones": 20, "phones_analyzed": 19 },
          "words": [
            {
              "text": "think",
              "target": "think",
              "status": "analyzed",
              "phones": [
                { "index": 0, "ipa": "θ", "status": "analyzed", "call": "S" }
              ]
            }
          ],
          "fluency_metrics": {
            "wpm": 138.4,
            "articulation_rate": 4.2,
            "mid_clause_pause_rate": 0.12,
            "mlr": 7.5,
            "filled_pause_density": 0.04
          },
          "gaps": []
        }
        """);

        await using (var setupScope = provider.CreateAsyncScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
            db.PronunciationAnalyses.Add(new PronunciationAnalysis
            {
                Id = expiredAnalysisId,
                UserId = userId,
                RequestId = Guid.NewGuid(),
                Mode = "read_aloud",
                Accent = "us",
                Reference = "I think about this.",
                Status = "completed",
                AudioSha256 = new string('a', 64),
                OriginalSha256 = new string('b', 64),
                StorageObjectKey = "speaking/expired/audio.wav",
                CreatedAt = now.AddHours(-25),
                Deadline = now.AddHours(-24),
                ExpiresAt = now.AddMinutes(-5),
            });

            var summary = PronunciationConsumer.BuildDiagnosticSummary(
                userId,
                expiredAnalysisId,
                submissionId: null,
                mode: "read_aloud",
                accent: "us",
                status: "completed",
                report: reportDoc.RootElement,
                now: now);
            db.PronunciationDiagnosticSummaries.Add(summary);
            await db.SaveChangesAsync();
        }

        // Run one cycle of PronunciationRetention via StartAsync/StopAsync.
        var retention = new PronunciationRetention(
            provider.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            NullLogger<PronunciationRetention>.Instance);

        using var cts = new CancellationTokenSource();
        await retention.StartAsync(cts.Token);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(5);
        while (DateTimeOffset.UtcNow < deadline)
        {
            await using var pollScope = provider.CreateAsyncScope();
            var pollDb = pollScope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
            if (!await pollDb.PronunciationAnalyses.AnyAsync())
                break;
            await Task.Delay(50);
        }
        await retention.StopAsync(CancellationToken.None);

        await using (var verifyScope = provider.CreateAsyncScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
            Assert.Empty(await db.PronunciationAnalyses.ToListAsync());

            var retained = await db.PronunciationDiagnosticSummaries.SingleAsync();
            Assert.Equal(expiredAnalysisId, retained.AnalysisId);
            Assert.Equal(userId, retained.UserId);
            Assert.Equal(19, retained.PhonesAnalyzed);
            Assert.Equal(1, retained.SubstitutionsCount);
            Assert.Equal(138.4, retained.Wpm);
            Assert.Equal(4.2, retained.ArticulationRate);
            Assert.Equal(0.12, retained.MidClausePauseRate);
            Assert.Equal(7.5, retained.MeanLengthOfRun);
            Assert.Equal(0.04, retained.FilledPauseDensity);
            Assert.NotNull(retained.FluencyMetricsJson);
        }

        storeMock.Verify(s => s.Delete(expiredAnalysisId), Times.Once);
        objMock.Verify(s => s.DeleteAsync("speaking/expired/audio.wav", It.IsAny<CancellationToken>()), Times.Once);
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
