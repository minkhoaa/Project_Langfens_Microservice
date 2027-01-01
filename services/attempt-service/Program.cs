using System.Text.Json;
using Aspire.Npgsql.EntityFrameworkCore.PostgreSQL;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Shared.Bootstrap;
using attempt_service.Features.Analytics;
using attempt_service.Features.Attempt;
using attempt_service.Features.Attempt.AttemptEndpoint;
using attempt_service.Features.Bookmarks;
using attempt_service.Features.Helpers;
using attempt_service.Features.Helpers.Listening;
using attempt_service.Features.Helpers.RagExplainer;
using attempt_service.Features.Helpers.Reading;
using attempt_service.Features.Notes;
using attempt_service.Features.RabbitMq;
using attempt_service.Features.StudyPlan;
using attempt_service.Infrastructure.Persistence;
using MassTransit;
using Shared.Grpc.ExamInternal;

// ── HTTP/2 cleartext (h2c) support — MUST be set before any HttpClient/gRPC setup ──
AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);

var builder = WebApplication.CreateBuilder(args);

// ── ServiceDefaults (OTel + Health + Discovery) ───────────────────────────────
builder.AddServiceDefaults();

// ── Helpers ───────────────────────────────────────────────────────────────────
static string EnvOrDefault(string key, string fallback) =>
    Environment.GetEnvironmentVariable(key) ?? fallback;

// ── Shared bootstrap (JWT, CORS, Swagger, JSON) ───────────────────────────────
builder.Services.AddLangfensAuth(key => Environment.GetEnvironmentVariable(key));
builder.Services.AddAttemptAuthorization();
builder.Services.AddLangfensCors();
builder.Services.AddLangfensSwagger("Attempt Service");
builder.Services.AddLangfensJson();

var internalApiKey = Environment.GetEnvironmentVariable("EXAMSERVICE__INTERNAL__API__KEY")
    ?? throw new InvalidOperationException("EXAMSERVICE__INTERNAL__API__KEY is required");
if (string.IsNullOrWhiteSpace(internalApiKey))
    throw new InvalidOperationException("EXAMSERVICE__INTERNAL__API__KEY is required");

// ── gRPC client ───────────────────────────────────────────────────────────────
var examGrpcAddress = Environment.GetEnvironmentVariable("ExamService__GrpcAddress")
    ?? "http://exam-service:8081";
builder.Services
    .AddGrpcClient<ExamInternal.ExamInternalClient>(o =>
    {
        o.Address = new Uri(examGrpcAddress);
    })
    .AddCallCredentials((context, metadata) =>
    {
        metadata.Add("X-Internal-Key", internalApiKey);
        return Task.CompletedTask;
    })
    // Exam uses h2c on the internal network, just like the keyed HTTP client below.
    .ConfigureChannel(o => o.UnsafeUseInsecureChannelCallCredentials = true)
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        EnableMultipleHttp2Connections = true,
        // Required for cleartext HTTP/2 (h2c) inside Docker without TLS
        // AppContext switch alone is not reliable after runtime init
        PooledConnectionIdleTimeout = TimeSpan.FromMinutes(5),
    });


// ── Internal HTTP client ─────────────────────────────────────────────────────
builder.Services.AddHttpClient("ExamServiceInternal", (sp, http) =>
{
    http.BaseAddress = new Uri(EnvOrDefault("EXAMSERVICE__EXAM__ADDRESS", "http://exam-service:8080"));
    http.DefaultRequestHeaders.Add("X-Internal-Key", internalApiKey);
});

// ── AI service (RAG explainers) ──────────────────────────────────────────
// When run via Aspire, AI_SERVICE_URL is set by AppHost to the internal
// docker-network endpoint (http://ai-service:8080). When run standalone
// via `dotnet run`, the URL is dynamic — Aspire allocates a different
// host port per launch. Auto-discover it by asking the Docker socket
// for the running ai-service container's host port. The user can still
// override by setting AI_SERVICE_URL explicitly.
var aiServiceUrl = EnvOrDefault("AI_SERVICE_URL", null) ?? DiscoverAiServiceUrl();
if (string.IsNullOrEmpty(aiServiceUrl))
{
    aiServiceUrl = "http://localhost:8092";
}
Console.WriteLine($"[INFO] AI service URL: {aiServiceUrl}");
var aiInternalKey = builder.Configuration["AiService:InternalKey"]
    ?? builder.Configuration["AI_INTERNAL_KEY"]
    ?? EnvOrDefault("AI_INTERNAL_KEY", null);
void ApplyAiInternalAuth(HttpClient http)
{
    if (!string.IsNullOrWhiteSpace(aiInternalKey))
    {
        http.DefaultRequestHeaders.TryAddWithoutValidation("X-Internal-Key", aiInternalKey);
    }
    http.DefaultRequestHeaders.TryAddWithoutValidation("X-Authenticated-User-Id", "service-attempt");
}
builder.Services.AddHttpClient<IReadingExplainerClient, ReadingExplainerClient>(http =>
{
    http.BaseAddress = new Uri(aiServiceUrl);
    http.Timeout = TimeSpan.FromSeconds(10);
    ApplyAiInternalAuth(http);
});
builder.Services.AddHttpClient<IListeningExplainerClient, ListeningExplainerClient>(http =>
{
    http.BaseAddress = new Uri(aiServiceUrl);
    http.Timeout = TimeSpan.FromSeconds(10);
    ApplyAiInternalAuth(http);
});
builder.Services.AddHttpClient<IAiInsightsService, AiInsightsService>(http =>
{
    http.BaseAddress = new Uri(aiServiceUrl);
    http.Timeout = TimeSpan.FromSeconds(15);
});
builder.Services.AddHttpClient<IAdminTelemetryService, AdminTelemetryService>(http =>
{
    http.BaseAddress = new Uri(aiServiceUrl);
    http.Timeout = TimeSpan.FromSeconds(10);
});

// ── RabbitMQ ───────────────────────────────────────────────────────────────────
var rabbitHost = EnvOrDefault("RABBITMQ__HOST", "localhost");
var rabbitUser = Environment.GetEnvironmentVariable("RABBITMQ__USERNAME")
    ?? throw new InvalidOperationException("RABBITMQ__USERNAME is required");
var rabbitPass = Environment.GetEnvironmentVariable("RABBITMQ__PASSWORD")
    ?? throw new InvalidOperationException("RABBITMQ__PASSWORD is required");
var rabbitVhost = EnvOrDefault("RABBITMQ__VHOST", "/");
var rabbitPort = ushort.TryParse(Environment.GetEnvironmentVariable("RABBITMQ__PORT"), out var port) ? port : (ushort)5672;

// ── Database (Aspire) ──────────────────────────────────────────────────────────
// Disable retrying execution strategy because Submit uses explicit transactions
builder.AddNpgsqlDbContext<AttemptDbContext>("attempt-db", configureDbContextOptions: opts =>
{
    opts.UseNpgsql(npgsqlOpts => npgsqlOpts.ExecutionStrategy(deps => new NonRetryingExecutionStrategy(deps)));
});

// ── Health checks ───────────────────────────────────────────────────────────
var attemptConnectionString = builder.Configuration.GetConnectionString("attempt-db")
    ?? throw new InvalidOperationException("attempt-db connection string is required");

// AddMassTransit registers the bus/endpoints health check using its own RabbitMQ.Client version.
builder.Services.AddHealthChecks()
    .AddNpgSql(attemptConnectionString, name: "attempt-db", failureStatus: HealthStatus.Unhealthy, tags: new[] { "db", "postgresql" });

// ── MassTransit (RabbitMQ + EF Core Outbox/Inbox) ────────────────────────────
builder.Services.AddMassTransit(cfg =>
{
    cfg.AddConsumer<WritingGradedConsumer>();
    cfg.AddConsumer<SpeakingGradedConsumer>();
    cfg.AddConsumer<LearningActivityCompletedConsumer>();
    cfg.AddConsumer<VocabularyActivatedConsumer>();
    cfg.AddConsumer<UserErasureRequestedConsumer>();

    cfg.AddEntityFrameworkOutbox<AttemptDbContext>(o =>
    {
        o.UsePostgres();
        o.UseBusOutbox();
    });

    cfg.UsingRabbitMq((ctx, bus) =>
    {
        bus.Host(rabbitHost, rabbitPort, rabbitVhost, h =>
        {
            h.Username(rabbitUser);
            h.Password(rabbitPass);
        });
        bus.ReceiveEndpoint("writing-graded-response", e =>
        {
            e.UseMessageRetry(r => r.Intervals(50, 150, 400, 1000, 2000));
            e.UseEntityFrameworkOutbox<AttemptDbContext>(ctx);
            e.ConfigureConsumer<WritingGradedConsumer>(ctx);
        });
        bus.ReceiveEndpoint("speaking-graded-response", e =>
        {
            e.UseMessageRetry(r => r.Intervals(50, 150, 400, 1000, 2000));
            e.UseEntityFrameworkOutbox<AttemptDbContext>(ctx);
            e.ConfigureConsumer<SpeakingGradedConsumer>(ctx);
        });
        bus.ReceiveEndpoint("attempt-learning-activity-completed", e =>
        {
            e.UseMessageRetry(r => r.Intervals(50, 150, 400, 1000, 2000));
            e.UseEntityFrameworkOutbox<AttemptDbContext>(ctx);
            e.ConfigureConsumer<LearningActivityCompletedConsumer>(ctx);
        });
        bus.ReceiveEndpoint("attempt-vocabulary-activated", e =>
        {
            e.UseMessageRetry(r => r.Intervals(50, 150, 400, 1000, 2000));
            e.UseEntityFrameworkOutbox<AttemptDbContext>(ctx);
            e.ConfigureConsumer<VocabularyActivatedConsumer>(ctx);
        });
        bus.ReceiveEndpoint("attempt-user-erasure-requested", e =>
        {
            e.UseMessageRetry(r => r.Intervals(50, 150, 400, 1000, 2000));
            e.UseEntityFrameworkOutbox<AttemptDbContext>(ctx);
            e.ConfigureConsumer<UserErasureRequestedConsumer>(ctx);
        });
    });
});

// ── DI: Domain services ──────────────────────────────────────────────────────
builder.Services.AddScoped<IAttemptService, AttemptService>();
builder.Services.AddScoped<IExamGateway, ExamGateway>();
builder.Services.AddScoped<IUserContext, UserContext>();
builder.Services.AddScoped<IAnalyticsService, AnalyticsService>();
builder.Services.AddScoped<IBandPredictorService, BandPredictorService>();
builder.Services.AddScoped<IRecommendationService, RecommendationService>();
builder.Services.AddScoped<IStudyPlanService, StudyPlanService>();
builder.Services.AddScoped<IDiagnosticProfileService, DiagnosticProfileService>();
builder.Services.AddScoped<BookmarkService>();
builder.Services.AddScoped<NoteService>();

// ── DI: Graders ───────────────────────────────────────────────────────────────
builder.Services.AddSingleton<IAnswerKeyBuilder, AnswerKeyBuilder>();
builder.Services.AddSingleton<IIndexBuilder, IndexBuilder>();
builder.Services.AddSingleton<IAnswerValidator, AnswerValidator>();

builder.Services.AddSingleton<SingleChoiceGrader>();
builder.Services.AddSingleton<MultipleChoiceGrader>();
builder.Services.AddSingleton<CompletionGrader>();
builder.Services.AddSingleton<LabelGrader>();
builder.Services.AddSingleton<MatchingHeadingGrader>();
builder.Services.AddSingleton<FlowChartGrader>();
builder.Services.AddSingleton<ShortAnswerGrader>();

builder.Services.AddSingleton<IQuestionGraderRegistration, SingleChoiceGraderRegistration>();
builder.Services.AddSingleton<IQuestionGraderRegistration, MultipleChoiceGraderRegistration>();
builder.Services.AddSingleton<IQuestionGraderRegistration, CompletionGraderRegistration>();
builder.Services.AddSingleton<IQuestionGraderRegistration, LabelGraderRegistration>();
builder.Services.AddSingleton<IQuestionGraderRegistration, MatchingHeadingGraderRegistration>();
builder.Services.AddSingleton<IQuestionGraderRegistration, FlowChartGraderRegistration>();
builder.Services.AddSingleton<IQuestionGraderRegistration, ShortAnswerGraderRegistration>();
builder.Services.AddSingleton<IQuestionGraderFactory, QuestionGraderFactory>();
builder.Services.AddScoped<IPlacementWorkflow, PlacementWorkflow>();
builder.Services.AddHostedService<PlacementTimeoutHostedService>();

// ── DI: RAG explainer orchestrator ───────────────────────────────────────
builder.Services.AddSingleton<ISectionContextLookup, SectionContextLookup>();
builder.Services.AddScoped<ISkillRagExplainer, SkillRagExplainer>();

builder.Services.AddHttpContextAccessor();
builder.Services.AddResponseCompression();

static string? DiscoverAiServiceUrl()
{
    // When attempt-service runs outside Aspire (e.g. `dotnet run` from VS
    // Code) the Aspire-allocated host port is not known to us. Probe the
    // Docker socket for a running ai-service container and extract the
    // host port bound to container port 8080. Returns null on any failure
    // so the caller falls back to the legacy localhost:8092 default.
    try
    {
        var socket = Environment.GetEnvironmentVariable("DOCKER_HOST") ?? "unix:///var/run/docker.sock";
        if (!socket.StartsWith("unix://")) return null;

        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "docker",
            ArgumentList = {
                "ps", "--filter", "ancestor=ai-service", "--filter", "status=running",
                "-q"
            },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using var p = System.Diagnostics.Process.Start(psi);
        if (p is null) return null;
        var cid = p.StandardOutput.ReadToEnd().Trim();
        p.WaitForExit(2000);
        if (string.IsNullOrEmpty(cid)) return null;

        var psi3 = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "docker",
            ArgumentList = { "port", cid, "8080/tcp" },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using var p3 = System.Diagnostics.Process.Start(psi3);
        if (p3 is null) return null;
        var portLine = p3.StandardOutput.ReadToEnd().Trim();
        p3.WaitForExit(2000);
        // Format: "127.0.0.1:32832" or "0.0.0.0:32832"
        var parts = portLine.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        var firstPort = parts[0].Trim();
        var colon = firstPort.LastIndexOf(':');
        if (colon < 0) return null;
        var port = firstPort[(colon + 1)..];
        return $"http://127.0.0.1:{port}";
    }
    catch
    {
        return null;
    }
}

// ── App ──────────────────────────────────────────────────────────────────────
var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AttemptDbContext>();
    if (db.Database.IsRelational())
    {
        var all     = db.Database.GetMigrations().ToList();
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        Console.WriteLine($"[EF] All:     {string.Join(", ", all)}");
        Console.WriteLine($"[EF] Applied: {string.Join(", ", applied)}");
        Console.WriteLine($"[EF] Pending: {string.Join(", ", pending)}");
        await db.Database.MigrateAsync();
    }
}

app.MapDefaultEndpoints();

app.UseResponseCompression();
app.UseCors("FE");
app.UseLangfensSwagger();
app.UseAuthentication();
app.UseAuthorization();
app.MapAttemptEndpoint();
app.MapAdminEndpoint();
app.MapAnalyticsEndpoints();
app.MapStudyPlanEndpoints();
app.MapBookmarkEndpoints();
app.MapNoteEndpoints();
app.Run();

public partial class Program { }