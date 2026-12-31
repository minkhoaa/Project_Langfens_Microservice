using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Microsoft.Extensions.Hosting;

public static class Extensions
{
    public const string CorrelationIdHeader = "X-Correlation-Id";
    public const string TraceIdHeader = "X-Trace-Id";

    private const string HealthEndpointPath = "/health";
    private const string AlivenessEndpointPath = "/alive";
    private const string ReadinessEndpointPath = "/ready";

    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.ConfigureOpenTelemetry();
        builder.AddDefaultHealthChecks();

        builder.Services.AddServiceDiscovery();
        builder.Services.AddTransient<CorrelationIdDelegatingHandler>();

        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            http.AddHttpMessageHandler<CorrelationIdDelegatingHandler>();
            http.AddStandardResilienceHandler(options =>
            {
                options.TotalRequestTimeout.Timeout = TimeSpan.FromMinutes(5);
                options.AttemptTimeout.Timeout = TimeSpan.FromMinutes(5);
                options.CircuitBreaker.SamplingDuration = TimeSpan.FromMinutes(10);
            });
            http.AddServiceDiscovery();
        });

        return builder;
    }

    public static TBuilder ConfigureOpenTelemetry<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        builder.Services.AddOpenTelemetry()
            .WithMetrics(metrics =>
            {
                metrics.AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation();
            })
            .WithTracing(tracing =>
            {
                tracing.AddSource(builder.Environment.ApplicationName);
                // B03: Capture MassTransit RabbitMQ publish/consume spans inside the same W3C trace.
                tracing.AddSource("MassTransit");
                tracing.AddAspNetCoreInstrumentation()
                    .AddGrpcClientInstrumentation()
                    .AddHttpClientInstrumentation();
            });

        builder.AddOpenTelemetryExporters();

        return builder;
    }

    private static TBuilder AddOpenTelemetryExporters<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        var useOtlpExporter = !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);
        if (useOtlpExporter)
        {
            builder.Services.AddOpenTelemetry().UseOtlpExporter();
        }

        return builder;
    }

    public static TBuilder AddDefaultHealthChecks<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"]);

        return builder;
    }

    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        // B03: End-to-end correlation ID & W3C trace propagation across HTTP + MassTransit + logs.
        app.Use(async (context, next) =>
        {
            var incoming = context.Request.Headers[CorrelationIdHeader].FirstOrDefault()?.Trim();
            var correlationId = !string.IsNullOrWhiteSpace(incoming) && incoming.Length <= 128
                ? incoming
                : (Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"));
            var traceId = Activity.Current?.TraceId.ToString() ?? correlationId;

            context.Items[CorrelationIdHeader] = correlationId;
            Activity.Current?.SetTag("correlation.id", correlationId);
            Activity.Current?.SetBaggage("correlation.id", correlationId);

            context.Response.OnStarting(() =>
            {
                context.Response.Headers[CorrelationIdHeader] = correlationId;
                context.Response.Headers[TraceIdHeader] = traceId;
                return Task.CompletedTask;
            });

            var logger = context.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("Correlation");
            using (logger?.BeginScope(new Dictionary<string, object>
            {
                ["CorrelationId"] = correlationId,
                ["TraceId"] = traceId,
            }))
            {
                await next();
            }
        });

        // Always map. Endpoints opt out of auth via .AllowAnonymous() for container/orchestrator probes.
        app.MapHealthChecks(HealthEndpointPath).AllowAnonymous();

        app.MapHealthChecks(AlivenessEndpointPath, new HealthCheckOptions
        {
            Predicate = r => r.Tags.Contains("live")
        }).AllowAnonymous();

        // B04: Structured readiness endpoint returning HTTP 503 when any dependency is degraded or unhealthy.
        app.MapHealthChecks(ReadinessEndpointPath, new HealthCheckOptions
        {
            Predicate = _ => true,
            ResultStatusCodes =
            {
                [HealthStatus.Healthy] = StatusCodes.Status200OK,
                [HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable,
                [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
            },
            ResponseWriter = WriteReadinessJsonAsync,
        }).AllowAnonymous();

        return app;
    }

    private static Task WriteReadinessJsonAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        var payload = new
        {
            status = report.Status.ToString().ToLowerInvariant(),
            ready = report.Status == HealthStatus.Healthy,
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
            checks = report.Entries.ToDictionary(
                kvp => kvp.Key,
                kvp => new
                {
                    status = kvp.Value.Status.ToString().ToLowerInvariant(),
                    durationMs = Math.Round(kvp.Value.Duration.TotalMilliseconds, 2),
                    description = kvp.Value.Description ?? kvp.Value.Exception?.Message,
                    tags = kvp.Value.Tags,
                }),
        };
        return context.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }
}

internal sealed class CorrelationIdDelegatingHandler : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!request.Headers.Contains(Extensions.CorrelationIdHeader))
        {
            var correlationId = Activity.Current?.GetBaggageItem("correlation.id")
                ?? Activity.Current?.GetTagItem("correlation.id")?.ToString()
                ?? Activity.Current?.TraceId.ToString();
            if (!string.IsNullOrWhiteSpace(correlationId))
                request.Headers.TryAddWithoutValidation(Extensions.CorrelationIdHeader, correlationId);
        }
        return base.SendAsync(request, cancellationToken);
    }
}
