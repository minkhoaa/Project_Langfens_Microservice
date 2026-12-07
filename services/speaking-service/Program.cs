using DotNetEnv;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.OpenApi;
using speaking_service.Features;
using speaking_service.Features.Helper;
using speaking_service.Features.Pronunciation;
using speaking_service.Features.RabbitMq;
using speaking_service.Features.Roleplay;
using speaking_service.Features.Services.Admin;
using speaking_service.Features.Services.Helper;
using speaking_service.Features.Services.User;
using speaking_service.Features.Storage;
using speaking_service.Infrastructure.Persistence;
using Whisper.net.LibraryLoader;

Env.Load();
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// ── Helpers ─────────────────────────────────────────────────────────────────
static string EnvOrDefault(string key, string fallback) =>
    Environment.GetEnvironmentVariable(key) ?? fallback;

// ── Shared bootstrap ────────────────────────────────────────────────────
builder.Services.AddLangfensAuth(key => Environment.GetEnvironmentVariable(key));
builder.Services.AddSpeakingWebSocketAuthentication();
builder.Services.AddSpeakingAuthorization();
builder.Services.AddLangfensCors();
builder.Services.AddLangfensSwagger("Speaking Service");
builder.Services.ConfigureSwaggerGen(options =>
{
    options.MapType<IFormFile>(() => new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" });
    options.OperationFilter<MultipartFormFileOperationFilter>();
});

// ── Kestrel: 50MB upload limit ───────────────────────────────────────────
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 50 * 1024 * 1024;
});

// ── Database (Aspire) ─────────────────────────────────────────────────────
builder.AddNpgsqlDbContext<SpeakingDbContext>("speaking-db", configureDbContextOptions: opts =>
{
    opts.UseNpgsql(npgsqlOpts => npgsqlOpts.ExecutionStrategy(deps => new Microsoft.EntityFrameworkCore.Storage.NonRetryingExecutionStrategy(deps)));
});

// ── RabbitMQ + EF Core Outbox/Inbox ─────────────────────────────────────
var rabbitHost = EnvOrDefault("RABBITMQ__HOST", "localhost");
var rabbitUser = EnvOrDefault("RABBITMQ__USERNAME", "guest");
var rabbitPass = EnvOrDefault("RABBITMQ__PASSWORD", "guest");
var rabbitVhost = EnvOrDefault("RABBITMQ__VHOST", "/");
var rabbitPort = ushort.TryParse(Environment.GetEnvironmentVariable("RABBITMQ__PORT"), out var rp) ? rp : (ushort)5672;

var connectionString = builder.Configuration.GetConnectionString("speaking-db")
    ?? $"Host=localhost;Port=5432;Database=speaking-db;Username=speaking;Password=speaking";

builder.Services.AddHealthChecks()
    .AddNpgSql(connectionString, name: "speaking-db", failureStatus: HealthStatus.Unhealthy, tags: new[] { "db", "postgresql" });

builder.Services.AddMassTransit(cfg =>
{
    cfg.AddEntityFrameworkOutbox<SpeakingDbContext>(o =>
    {
        o.UsePostgres();
        o.UseBusOutbox();
    });

    cfg.AddConfigureEndpointsCallback((ctx, _, ep) =>
    {
        ep.UseMessageRetry(r =>
        {
            r.Ignore<UnauthorizedAccessException>();
            r.Exponential(5, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(2));
        });
        ep.UseEntityFrameworkOutbox<SpeakingDbContext>(ctx);
    });

    cfg.AddConsumer<SpeakingGradingConsumer>();
    cfg.AddConsumer<SpeakingGradingJobConsumer>();
    cfg.AddConsumer<PronunciationConsumer, PronunciationConsumerDefinition>();
    cfg.AddConsumer<UserErasureRequestedConsumer>();

    cfg.UsingRabbitMq((ctx, bus) =>
    {
        bus.Host(new Uri($"rabbitmq://{rabbitHost}:{rabbitPort}/{rabbitVhost}"), h =>
        {
            h.Username(rabbitUser);
            h.Password(rabbitPass);
        });
        bus.ConfigureEndpoints(ctx);
    });
});

// ── Auth + context ───────────────────────────────────────────────────────
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IUserContext, UserContext>();

// ── Private Storage & Services ──────────────────────────────────────────
builder.Services.AddHttpClient<ISpeakingObjectStorage, SpeakingObjectStorage>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddScoped<ICloudinaryService, CloudinaryService>();
builder.Services.AddScoped<IWhisperService, WhisperService>();
builder.Services.AddScoped<ISpeakingService, SpeakingService>();
builder.Services.AddScoped<IAdminService, AdminService>();
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
builder.Services.AddSingleton<IPronunciationAudioStore, PronunciationAudioStore>();
builder.Services.AddScoped<PronunciationService>();
builder.Services.AddScoped<SpeakingAudioPipeline>();
builder.Services.AddScoped<IPronunciationTranscriber, PronunciationTranscriber>();
builder.Services.AddHttpClient<IPronunciationWorkerClient, PronunciationWorkerClient>(client => client.Timeout = TimeSpan.FromMinutes(9));
builder.Services.AddHostedService<PronunciationRetention>();

// ── Whisper (Non-blocking startup + honest degraded state) ──────────────
RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cuda, RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];
builder.Services.AddSingleton<IWhisperModelProvider, WhisperModelProvider>();
builder.Services.AddHostedService<WhisperModelWarmupService>();

// SSRF-hardened AudioDownloader (disables HTTP redirects + pins resolved public IPs in ConnectCallback)
builder.Services.AddHttpClient<IAudioDownloader, AudioDownloader>()
    .ConfigurePrimaryHttpMessageHandler(sp =>
        AudioDownloader.CreateSsrfSafeHandler(sp.GetRequiredService<ISpeakingObjectStorage>()));

// ── AI Service Clients ──────────────────────────────────────────────────
var aiServiceUrl = EnvOrDefault("AI_SERVICE_URL", "http://localhost:8092");
builder.Services.AddHttpClient<ISpeakingGrader, AiSpeakingGrader>(client =>
{
    client.BaseAddress = new Uri(aiServiceUrl);
    client.Timeout = TimeSpan.FromMinutes(3);
});
builder.Services.AddHttpClient<IAiMemoryClient, AiMemoryClient>(client =>
{
    client.BaseAddress = new Uri(aiServiceUrl);
    client.Timeout = TimeSpan.FromSeconds(15);
});

// ── App ──────────────────────────────────────────────────────────────────
var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<SpeakingDbContext>();
    if (db.Database.IsRelational())
    {
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        Console.WriteLine($"[EF] Pending migrations: {pending.Count} => {string.Join(", ", pending)}");
        await db.Database.MigrateAsync();
    }
}

app.MapDefaultEndpoints();
app.UseLangfensSwagger();
app.UseCors("FE");
app.UseWebSockets();
app.UseAuthentication();
app.UseAuthorization();

app.MapSpeakingEndpoint();
app.MapSpeakingJobs();
app.MapRoleplayHistory();
app.MapRoleplayScenarioAdmin();
app.MapLearnerMemory();
app.MapPronunciation();
app.MapWebsocketSpeaking();
app.MapSpeakingAdminEndpoint();
app.MapUploadEndpoint();

app.Run();

public partial class Program { }
