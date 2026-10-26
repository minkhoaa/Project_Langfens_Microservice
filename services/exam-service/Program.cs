using Aspire.Npgsql.EntityFrameworkCore.PostgreSQL;
using exam_service.Features.Exams.AdminEndpoint;
using exam_service.Features.Exams.AdminEndpoint.ExamEndpoint;
using exam_service.Features.Exams.AdminEndpoint.OptionEndpoint;
using exam_service.Features.Exams.AdminEndpoint.QuestionEndpoint;
using exam_service.Features.Exams.AdminEndpoint.SectionEndpoint;
using exam_service.Features.Exams.InternalEndpoint;
using exam_service.Features.Exams.PublicEndpoint;
using exam_service.Features.QuestionBank;
using exam_service.Features.ReadingPaper;
using exam_service.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using Shared.Bootstrap;

var builder = WebApplication.CreateBuilder(args);

// ── Aspire service defaults (OTel, discovery, resilience, /health, /alive) ──
builder.AddServiceDefaults();

// ── Helpers ─────────────────────────────────────────────────────────────────
static string EnvOrDefault(string key, string fallback) =>
    Environment.GetEnvironmentVariable(key) ?? fallback;

// ── Shared bootstrap (JWT, Auth policies, CORS, Swagger) ────────────────────────────
builder.Services.AddLangfensAuth(key => Environment.GetEnvironmentVariable(key));
builder.Services.AddExamAuthorization();
builder.Services.AddLangfensCors();
builder.Services.AddLangfensSwagger("Exam Service");
builder.Services.AddHttpContextAccessor();

// ── Database ───────────────────────────────────────────────────────────────
// Npgsql 8+ requires explicit opt-in for jsonb → CLR type mapping (Dictionary, List, etc.)
// Aspire's AddNpgsqlDbContext builds its own NpgsqlDataSource; we hook in via
// the DbContextOptions action to call ConfigureDataSource with EnableDynamicJson.
builder.AddNpgsqlDbContext<ExamDbContext>("exam-db", configureDbContextOptions: opts =>
{
    opts.UseNpgsql(o => o.ConfigureDataSource(ds => ds.EnableDynamicJson()));
    opts.ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
});

// ── Services ─────────────────────────────────────────────────────────────
builder.Services.AddScoped<IExamService, exam_service.Features.Exams.PublicEndpoint.ExamService>();
builder.Services.AddScoped<IAdminExamService, AdminExamService>();
builder.Services.AddScoped<IAdminOptionService, AdminOptionService>();
builder.Services.AddScoped<IAdminSectionService, AdminSectionService>();
builder.Services.AddScoped<IInternalExamService, InternalExamService>();
builder.Services.AddScoped<IAdminQuestionService, AdminQuestionService>();
builder.Services.AddScoped<IQuestionBankService, QuestionBankService>();
builder.Services.AddSingleton<ReadingPaperCapsProfile>(serviceProvider =>
    ReadingPaperCapsProfile.FromConfiguration(serviceProvider.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton<CanaryRoutingService>();
var readingPaperHttpTimeouts = string.Equals(
    builder.Configuration["LOOP_CAPS_PROFILE_VERSION"],
    PinnedExecutionPolicy.QualityFirst13Q,
    StringComparison.Ordinal)
    ? ReadingPaperCapsProfile.GetHttpTimeouts(ReadingPaperCapsProfile.FromConfiguration(builder.Configuration))
    : ReadingPaperCapsProfile.GetHttpTimeouts(null);
builder.Services.AddHttpClient<ReadingPaperAiClient>(client =>
{
    var url = Environment.GetEnvironmentVariable("GENERATION_SERVICE_URL")
           ?? Environment.GetEnvironmentVariable("AI_SERVICE_URL")
           ?? "http://generation-service:8080";
    client.BaseAddress = new Uri(url.TrimEnd('/') + "/");
    client.Timeout = readingPaperHttpTimeouts.RequestTimeout;
    var internalKey = ReadingPaperAiClientConfiguration.ResolveInternalApiKey(builder.Configuration);
    if (!string.IsNullOrEmpty(internalKey))
    {
        client.DefaultRequestHeaders.Add(CheckpointService.InternalApiKeyHeader, internalKey);
    }
})
.AddStandardResilienceHandler(options =>
{
    options.TotalRequestTimeout.Timeout = readingPaperHttpTimeouts.RequestTimeout;
    options.AttemptTimeout.Timeout = readingPaperHttpTimeouts.AttemptTimeout;
    options.CircuitBreaker.SamplingDuration = readingPaperHttpTimeouts.CircuitSamplingDuration;
});
var workerEnabled = builder.Configuration.GetValue<bool>("ReadingPaper:WorkerEnabled", true)
    && Environment.GetEnvironmentVariable("READING_PAPER_WORKER_ENABLED") != "false";

if (workerEnabled)
{
    builder.Services.AddHostedService<ReadingPaperWorker>();
}

// ── gRPC + HTTP ports ───────────────────────────────────────────────────
// Under Aspire, ASPNETCORE_URLS is injected and Kestrel binds to those endpoints
// (HTTP/1.1 + HTTP/2 multiplexed on the same port). Only configure explicit
// HTTP/gRPC ports when running outside Aspire (compose path).
var aspireUrls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
if (string.IsNullOrEmpty(aspireUrls))
{
    var httpPort = int.TryParse(Environment.GetEnvironmentVariable("Kestrel__HttpPort"), out var hp) ? hp : 8080;
    var grpcPort = int.TryParse(Environment.GetEnvironmentVariable("Kestrel__GrpcPort"), out var gp) ? gp : 8081;
    builder.ConfigureLangfensKestrel(httpPort: httpPort, grpcPort: grpcPort);
}
builder.Services.AddGrpc();

builder.Services.AddHealthChecks()
    .AddNpgSql(
        connectionString: builder.Configuration.GetConnectionString("exam-db")!,
        name: "exam-db",
        failureStatus: HealthStatus.Unhealthy,
        tags: new[] { "db", "postgresql" });

// ── App ─────────────────────────────────────────────────────────────────
var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ExamDbContext>();
    if (db.Database.IsRelational())
    {
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        Console.WriteLine($"[EF] Pending migrations: {pending.Count} => {string.Join(", ", pending)}");
        await db.Database.MigrateAsync();
    }

    // Seed canonical IELTS Reading practice exams (idempotent — skipped when slug present).
    await exam_service.Data.ReadingSeeder.SeedReadingExamAsync(db);
}

app.MapDefaultEndpoints();

// `/healthz` alias over the same health checks (including the exam-db Npgsql check).
// Test/ops harnesses probe `/healthz` specifically — see
// services/generation-service/tests/test_t09_real_postgres_durability.py:53 —
// and generation-service (app/main.py:46) and ai-service (app/routers/health.py:9)
// both already serve it. Without this alias
// exam-service 404s on `/healthz`, and `urllib.request.urlopen` raises HTTPError on
// 404, so those reachability guards report "not reachable" even while the service is live.
app.MapHealthChecks("/healthz").AllowAnonymous();

// Static files (serves /uploads/images/...). Placed before auth so the
// images are publicly readable; the upload endpoint itself still requires Admin.
var webRoot = app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot");
Directory.CreateDirectory(Path.Combine(webRoot, "uploads", "images"));
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ExamDbContext>();
    await db.Database.MigrateAsync();
}

app.UseSwagger();
app.UseSwaggerUI();
app.UseStaticFiles();
app.UseCors("FE");
app.UseAuthentication();
app.UseAuthorization();

// gRPC and HTTP/1.1 are multiplexed on the same Kestrel pipeline.
// Under Aspire, ASPNETCORE_URLS is dynamic; clients distinguish gRPC from HTTP via content-type.
// Under compose, ConfigureLangfensKestrel binds separate HTTP and HTTP/2 ports.
app.MapGrpcService<ExamInternalGrpcService>().AllowAnonymous();

app.MapPublicExamEndpoints();
app.MapAdminExamEndpoint();
app.MapAdminSectionEndpoint();
app.MapAdminQuestionEndpoint();
app.MapAdminOptionEndpoint();
app.MapInternalExamEndpoint();
app.MapQuestionBankEndpoints();
app.MapReadingPaperEndpoints();
app.MapCheckpointEndpoints();
app.MapFeedbackEndpoints();
app.MapAdminUploadEndpoint();
app.Run();

namespace exam_service
{
    public partial class Program { }
}
