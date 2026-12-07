using Aspire.Npgsql.EntityFrameworkCore.PostgreSQL;
using exam_service.Features.Exams.AdminEndpoint;
using exam_service.Features.Exams.AdminEndpoint.ExamEndpoint;
using exam_service.Features.Exams.AdminEndpoint.OptionEndpoint;
using exam_service.Features.Exams.AdminEndpoint.QuestionEndpoint;
using exam_service.Features.Exams.AdminEndpoint.SectionEndpoint;
using exam_service.Features.Exams.InternalEndpoint;
using exam_service.Features.Exams.PublicEndpoint;
using exam_service.Features.QuestionBank;
using exam_service.Features.RabbitMq;
using exam_service.Infrastructure.Persistence;
using MassTransit;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.Internal;

var builder = WebApplication.CreateBuilder(args);

// ── Aspire service defaults (OTel, discovery, resilience, /health, /alive) ──
builder.AddServiceDefaults();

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
});

// ── Services ─────────────────────────────────────────────────────────────
builder.Services.AddScoped<IExamService, exam_service.Features.Exams.PublicEndpoint.ExamService>();
builder.Services.AddScoped<IAdminExamService, AdminExamService>();
builder.Services.AddScoped<IAdminOptionService, AdminOptionService>();
builder.Services.AddScoped<IAdminSectionService, AdminSectionService>();
builder.Services.AddScoped<IInternalExamService, InternalExamService>();
builder.Services.AddScoped<IAdminQuestionService, AdminQuestionService>();
builder.Services.AddScoped<IQuestionBankService, QuestionBankService>();

// ── RabbitMQ (GDPR erasure consumer) ─────────────────────────────────────
static string ConfigOrEnv(IConfiguration cfg, string cfgKey, string envKey, string fallback) =>
    !string.IsNullOrWhiteSpace(cfg[cfgKey]) ? cfg[cfgKey]!
    : !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(envKey)) ? Environment.GetEnvironmentVariable(envKey)!
    : fallback;

var rabbitHost = ConfigOrEnv(builder.Configuration, "RABBITMQ:HOST", "RABBITMQ__HOST", "localhost");
var rabbitUser = ConfigOrEnv(builder.Configuration, "RABBITMQ:USERNAME", "RABBITMQ__USERNAME", "guest");
var rabbitPass = ConfigOrEnv(builder.Configuration, "RABBITMQ:PASSWORD", "RABBITMQ__PASSWORD", "guest");
var rabbitVhost = ConfigOrEnv(builder.Configuration, "RABBITMQ:VHOST", "RABBITMQ__VHOST", "/");
var rabbitPort = ushort.TryParse(ConfigOrEnv(builder.Configuration, "RABBITMQ:PORT", "RABBITMQ__PORT", "5672"), out var rPort) ? rPort : (ushort)5672;
var rabbitUseSsl = bool.TryParse(ConfigOrEnv(builder.Configuration, "RABBITMQ:USESSL", "RABBITMQ__USESSL", "false"), out var rSsl) && rSsl;

builder.Services.AddMassTransit(cfg =>
{
    cfg.AddConsumer<UserErasureRequestedConsumer>();
    cfg.UsingRabbitMq((ctx, bus) =>
    {
        bus.Host(rabbitHost, rabbitPort, rabbitVhost, h =>
        {
            h.Username(rabbitUser);
            h.Password(rabbitPass);
            if (rabbitUseSsl)
                h.UseSsl(s => s.Protocol = System.Security.Authentication.SslProtocols.Tls12);
        });
        bus.ReceiveEndpoint("exam-user-erasure-requested", e =>
        {
            e.UseMessageRetry(r => r.Exponential(5, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(2)));
            e.ConfigureConsumer<UserErasureRequestedConsumer>(ctx);
        });
    });
});

// ── gRPC + HTTP ports ───────────────────────────────────────────────────
// Under Aspire, ASPNETCORE_URLS is injected and Kestrel binds to those endpoints
// (HTTP/1.1 + HTTP/2 multiplexed on the same port). Only configure explicit
// HTTP/gRPC ports when running outside Aspire (compose path).
var aspireUrls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
var hasExplicitKestrelPorts =
    !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("Kestrel__HttpPort")) ||
    !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("Kestrel__GrpcPort"));
if (string.IsNullOrEmpty(aspireUrls) || hasExplicitKestrelPorts)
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
}

app.MapDefaultEndpoints();

// Static files (serves /uploads/images/...). Placed before auth so the
// images are publicly readable; the upload endpoint itself still requires Admin.
var webRoot = app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot");
Directory.CreateDirectory(Path.Combine(webRoot, "uploads", "images"));

app.UseLangfensSwagger();
app.UseStaticFiles();
app.UseCors("FE");
app.UseAuthentication();
app.UseAuthorization();

// gRPC and HTTP/1.1 are multiplexed on the same Kestrel pipeline.
// Under Aspire, ASPNETCORE_URLS is dynamic; clients distinguish gRPC from HTTP via content-type.
// Under compose, ConfigureLangfensKestrel binds separate HTTP and HTTP/2 ports.
app.MapGrpcService<ExamInternalGrpcService>().RequireAuthorization(InternalExamAccess.Policy);

app.MapPublicExamEndpoints();
app.MapAdminExamEndpoint();
app.MapAdminSectionEndpoint();
app.MapAdminQuestionEndpoint();
app.MapAdminOptionEndpoint();
app.MapInternalExamEndpoint();
app.MapQuestionBankEndpoints();
app.MapAdminUploadEndpoint();
app.Run();

public partial class Program { }
