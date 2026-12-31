using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using speaking_service.Infrastructure.Persistence;
using Xunit;

namespace SpeakingPronunciation.Tests;

public sealed class StartupRegressionTests
{
    private static SpeakingDbContext ModelOnly() => new(new DbContextOptionsBuilder<SpeakingDbContext>()
        .UseNpgsql("Host=127.0.0.1;Port=1;Database=model_only;Username=unused;Password=unused").Options);

    [Fact]
    public void ImageColumnMigrationIsDiscoveredBeforeItsDefaultIsChanged()
    {
        using var db = ModelOnly();
        Assert.Equal(new[]
        {
            "20251121172611_InitSpeakingDb",
            "20260608000000_AddImageUrlToSpeakingExam",
            "20260609040344_SyncSnapshotImageUrl",
            "20261130042458_AddPronunciationAnalyses",
            "20261130173316_LinkSpeakingSubmissionToPronunciation",
            "20261201200723_AddRoleplayHistory",
            "20261205082701_AddSpeakingM1M2AndRoleplayMemoryOutbox",
            "20261224150000_AddPronunciationRecoveryLease",
            "20261225110000_AddPronunciationSummaryProvenance"
        }, db.Database.GetMigrations());
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public void UpgradeFromInitialSpeakingSchemaAddsImageColumnBeforeAlteringIt()
    {
        using var db = ModelOnly();
        var sql = db.GetService<IMigrator>().GenerateScript("20251121172611_InitSpeakingDb");
        var add = sql.IndexOf("ADD COLUMN IF NOT EXISTS \"ImageUrl\"", StringComparison.Ordinal);
        var alter = sql.IndexOf("ALTER COLUMN \"ImageUrl\" DROP DEFAULT", StringComparison.Ordinal);
        Assert.True(add >= 0 && alter > add);
        Assert.Contains("text NOT NULL DEFAULT ''", sql);
        Assert.Contains("CREATE TABLE pronunciation_analyses", sql);
        Assert.Contains("ALTER TABLE speaking_submissions ADD \"PronunciationAnalysisId\" uuid", sql);
    }

    [Fact]
    public void SummaryProvenanceMigrationAddsNullableMetadataWithoutRewritingRows()
    {
        using var db = ModelOnly();
        var sql = db.GetService<IMigrator>().GenerateScript("20261224150000_AddPronunciationRecoveryLease");
        Assert.Contains("ADD \"ReportSchemaVersion\" character varying(64)", sql);
        Assert.Contains("ADD \"VersionsJson\" jsonb", sql);
        Assert.DoesNotContain("DELETE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("UPDATE pronunciation_diagnostic_summaries", sql, StringComparison.OrdinalIgnoreCase);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task MassTransitProvidesARealReadinessCheckWithoutTheIncompatibleRabbitMqProbe()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMassTransit(config => config.UsingInMemory((context, bus) => bus.ConfigureEndpoints(context)));
        await using var provider = services.BuildServiceProvider();
        var health = provider.GetRequiredService<HealthCheckService>();
        var bus = provider.GetRequiredService<IBusControl>();
        var before = await health.CheckHealthAsync();
        Assert.NotEmpty(before.Entries);
        Assert.Equal(HealthStatus.Unhealthy, before.Status);
        try
        {
            await bus.StartAsync();
            var ready = await health.CheckHealthAsync();
            Assert.Equal(HealthStatus.Healthy, ready.Status);
            Assert.Contains(ready.Entries, entry => entry.Key.Contains("masstransit", StringComparison.OrdinalIgnoreCase));
        }
        finally { await bus.StopAsync(); }
        var stopped = await health.CheckHealthAsync();
        Assert.Equal(HealthStatus.Unhealthy, stopped.Status);
    }
}
