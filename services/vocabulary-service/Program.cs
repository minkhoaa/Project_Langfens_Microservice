using Aspire.Npgsql.EntityFrameworkCore.PostgreSQL;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using vocabulary_service.Application;
using vocabulary_service.Features;
using vocabulary_service.Features.Admin;
using vocabulary_service.Features.Public;
using vocabulary_service.Features.RabbitMq;
using vocabulary_service.Features.User;
using vocabulary_service.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// ── Shared bootstrap ────────────────────────────────────────────────────
builder.Services.AddLangfensAuth(key => Environment.GetEnvironmentVariable(key));
builder.Services.AddVocabularyAuthorization();
builder.Services.AddLangfensCors();
builder.Services.AddLangfensSwagger("Vocabulary Service");
builder.Services.AddHttpContextAccessor();

// ── Database ─────────────────────────────────────────────────────────────
builder.AddNpgsqlDbContext<VocabularyDbContext>("vocabulary-db", configureDbContextOptions: opts =>
{
    opts.UseNpgsql(npgsqlOpts => npgsqlOpts.ExecutionStrategy(deps => new Microsoft.EntityFrameworkCore.Storage.NonRetryingExecutionStrategy(deps)));
});

static string EnvOrDefault(string key, string fallback) =>
    Environment.GetEnvironmentVariable(key) ?? fallback;

var rabbitHost = EnvOrDefault("RABBITMQ__HOST", "localhost");
var rabbitUser = Environment.GetEnvironmentVariable("RABBITMQ__USERNAME")
    ?? throw new InvalidOperationException("RABBITMQ__USERNAME is required");
var rabbitPass = Environment.GetEnvironmentVariable("RABBITMQ__PASSWORD")
    ?? throw new InvalidOperationException("RABBITMQ__PASSWORD is required");
var rabbitVhost = EnvOrDefault("RABBITMQ__VHOST", "/");
var rabbitPort = ushort.TryParse(Environment.GetEnvironmentVariable("RABBITMQ__PORT"), out var port) ? port : (ushort)5672;

// ── Health checks ────────────────────────────────────────────────────────
// AddMassTransit registers the bus/endpoints health check using its own RabbitMQ.Client version.
builder.Services.AddHealthChecks()
    .AddNpgSql(
        connectionString: builder.Configuration.GetConnectionString("vocabulary-db")!,
        name: "vocabulary-db",
        failureStatus: HealthStatus.Unhealthy,
        tags: new[] { "db", "postgresql" });

// ── MassTransit (RabbitMQ + EF Core Outbox/Inbox) ────────────────────────
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<UserErasureRequestedConsumer>();
    x.AddEntityFrameworkOutbox<VocabularyDbContext>(o =>
    {
        o.UsePostgres();
        o.UseBusOutbox();
    });
    x.AddConfigureEndpointsCallback((context, _, endpointCfg) =>
    {
        endpointCfg.UseEntityFrameworkOutbox<VocabularyDbContext>(context);
    });
    x.UsingRabbitMq((ctx, cfg) =>
    {
        cfg.Host(rabbitHost, rabbitPort, rabbitVhost, h =>
        {
            h.Username(rabbitUser);
            h.Password(rabbitPass);
        });
        cfg.ConfigureEndpoints(ctx);
    });
});

// ── AI client (ai-service HTTP) ──────────────────────────────────────────
var aiServiceUrl = EnvOrDefault("AI_SERVICE_URL", "http://localhost:8092");
builder.Services.AddHttpClient<IAiEnrichmentService, AiEnrichmentService>(client =>
{
    client.BaseAddress = new Uri(aiServiceUrl);
    client.Timeout = TimeSpan.FromSeconds(60);
});
builder.Services.AddHttpClient<IVocabularyExtractionService, VocabularyExtractionService>(client =>
{
    client.BaseAddress = new Uri(aiServiceUrl);
    client.Timeout = TimeSpan.FromSeconds(60);
});

// ── Services ─────────────────────────────────────────────────────────────
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IPublicService, PublicService>();
builder.Services.AddScoped<IAdminService, AdminService>();

// ── App ───────────────────────────────────────────────────────────────────
var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<VocabularyDbContext>();
    if (db.Database.IsRelational())
        await db.Database.MigrateAsync();
}

app.MapDefaultEndpoints();

app.UseLangfensSwagger();
app.UseCors("FE");
app.UseAuthentication();
app.UseAuthorization();

app.MapPublicVocabularyEndpoints();
app.MapUserVocabularyEndpoints();
app.Run();

public partial class Program { }
