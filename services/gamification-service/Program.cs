using Aspire.Npgsql.EntityFrameworkCore.PostgreSQL;
using MassTransit;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using gamification_service.Features;
using gamification_service.Features.Consumers;
using gamification_service.Infrastructure;
using gamification_service.Infrastructure.Persistence;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

// ── ServiceDefaults (OTel + Health + Discovery) ──────────────────────────
builder.AddServiceDefaults();

// ── Shared bootstrap ────────────────────────────────────────────────────
builder.Services.AddLangfensAuth(key => Environment.GetEnvironmentVariable(key));
builder.Services.AddGamificationAuthorization();
builder.Services.AddLangfensCors();
builder.Services.AddLangfensSwagger("Gamification Service");
builder.Services.AddHttpContextAccessor();

// ── RabbitMQ ─────────────────────────────────────────────────────────────
var rabbitHost = Environment.GetEnvironmentVariable("RABBITMQ__HOST") ?? "localhost";
var rabbitUser = Environment.GetEnvironmentVariable("RABBITMQ__USERNAME") ?? throw new InvalidOperationException("RABBITMQ__USERNAME is required");
var rabbitPass = Environment.GetEnvironmentVariable("RABBITMQ__PASSWORD") ?? throw new InvalidOperationException("RABBITMQ__PASSWORD is required");
var rabbitVhost = Environment.GetEnvironmentVariable("RABBITMQ__VHOST") ?? "/";
var rabbitPort = ushort.TryParse(Environment.GetEnvironmentVariable("RABBITMQ__PORT"), out var rp) ? rp : (ushort)5672;

// Get connection string before adding health checks
var connectionString = builder.Configuration.GetConnectionString("gamification-db") ?? throw new InvalidOperationException("gamification-db connection string is required");

// AddMassTransit registers the bus/endpoints health check using its own RabbitMQ.Client version.
builder.Services.AddHealthChecks()
    .AddNpgSql(connectionString, name: "gamification-db", failureStatus: HealthStatus.Unhealthy, tags: new[] { "db", "postgresql" });

// ── Database ─────────────────────────────────────────────────────────────
builder.AddNpgsqlDbContext<GamificationDbContext>("gamification-db", configureDbContextOptions: opts =>
{
    opts.UseNpgsql(npgsqlOpts => npgsqlOpts.ExecutionStrategy(deps => new Microsoft.EntityFrameworkCore.Storage.NonRetryingExecutionStrategy(deps)));
});

// ── MassTransit (RabbitMQ + EF Core Outbox/Inbox) ────────────────────────
builder.Services.AddMassTransit(cfg =>
{
    cfg.AddConsumer<AttemptCompletedConsumer>();
    cfg.AddConsumer<CardReviewedConsumer>();
    cfg.AddConsumer<LessonCompletedConsumer>();
    cfg.AddConsumer<UserCreatedConsumer>();
    cfg.AddConsumer<LearningActivityCompletedConsumer>();
    cfg.AddConsumer<UserErasureRequestedConsumer>();

    cfg.AddEntityFrameworkOutbox<GamificationDbContext>(o =>
    {
        o.UsePostgres();
        o.UseBusOutbox();
    });

    cfg.AddConfigureEndpointsCallback((ctx, _, e) =>
    {
        e.UseMessageRetry(r => r.Intervals(50, 150, 400, 1000, 2000));
        e.UseEntityFrameworkOutbox<GamificationDbContext>(ctx);
    });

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

// ── Services ─────────────────────────────────────────────────────────────
builder.Services.AddScoped<IUserContext, UserContext>();
builder.Services.AddScoped<IGamificationService, GamificationService>();
builder.Services.AddScoped<INotificationService, NotificationService>();

// ── App ──────────────────────────────────────────────────────────────────
var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<GamificationDbContext>();
    if (db.Database.IsRelational())
        await db.Database.MigrateAsync();
}

app.MapDefaultEndpoints();

app.UseLangfensSwagger();
app.UseCors("FE");
app.UseAuthentication();
app.UseAuthorization();

app.MapGamificationEndpoints();
app.MapNotificationEndpoints();
app.Run();

public partial class Program { }
