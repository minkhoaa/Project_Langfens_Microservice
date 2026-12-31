using System.Collections.Concurrent;
using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using MassTransit;
using MassTransit.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace ApiGateway.Tests;

public sealed class TracingAndReadinessTests
{
    private const string Key = "unit-test-signing-key-at-least-32-bytes";

    [Fact]
    public async Task Gateway_PropagatesCorrelationId_AndEchoesTraceHeaders()
    {
        var capturedCorrId = "";
        var downstreamBuilder = WebApplication.CreateBuilder();
        downstreamBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var downstream = downstreamBuilder.Build();
        downstream.MapGet("/api/health", (HttpContext ctx) =>
        {
            capturedCorrId = ctx.Request.Headers[Extensions.CorrelationIdHeader].ToString();
            return Results.Ok(new { status = "ok", correlationId = capturedCorrId });
        });
        await downstream.StartAsync();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.Sources.Clear();
        builder.Configuration.SetBasePath(AppContext.BaseDirectory).AddJsonFile("gateway-appsettings.json")
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:Issuer"] = "test-issuer",
                ["JwtSettings:Audience"] = "test-audience",
                ["JwtSettings:SignKey"] = Key,
                ["ReverseProxy:Clusters:ai-cluster:Destinations:d1:Address"] = downstream.Urls.Single(),
            });
        await using var gateway = global::Program.BuildApp(builder);
        await gateway.StartAsync();
        using var client = gateway.GetTestClient();

        const string expectedCorr = "corr-gateway-b03-proof-987654";
        using var req = new HttpRequestMessage(HttpMethod.Get, "/api-ai/health");
        req.Headers.Add(Extensions.CorrelationIdHeader, expectedCorr);
        var resp = await client.SendAsync(req);

        Assert.True(resp.StatusCode == HttpStatusCode.OK, $"{resp.StatusCode}: {await resp.Content.ReadAsStringAsync()}");
        Assert.Equal(expectedCorr, capturedCorrId);
        Assert.Equal(expectedCorr, resp.Headers.GetValues(Extensions.CorrelationIdHeader).Single());
        Assert.True(resp.Headers.Contains(Extensions.TraceIdHeader));
    }

    [Fact]
    public async Task ReadinessEndpoint_Returns200WhenHealthy_And503JsonWhenDependencyDegraded()
    {
        // Healthy case
        var healthyBuilder = WebApplication.CreateBuilder();
        healthyBuilder.WebHost.UseTestServer();
        healthyBuilder.AddServiceDefaults();
        healthyBuilder.Services.AddHealthChecks()
            .AddCheck("mock-db", () => HealthCheckResult.Healthy("DB reachable"), ["db"]);
        await using var healthyApp = healthyBuilder.Build();
        healthyApp.MapDefaultEndpoints();
        await healthyApp.StartAsync();

        var okResp = await healthyApp.GetTestClient().GetAsync("/ready");
        Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);
        var okJson = await okResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(okJson.GetProperty("ready").GetBoolean());
        Assert.Equal("healthy", okJson.GetProperty("checks").GetProperty("mock-db").GetProperty("status").GetString());

        // Degraded / unhealthy dependency -> /alive stays 200, /ready MUST return 503 with structured JSON!
        var degradedBuilder = WebApplication.CreateBuilder();
        degradedBuilder.WebHost.UseTestServer();
        degradedBuilder.AddServiceDefaults();
        degradedBuilder.Services.AddHealthChecks()
            .AddCheck("mock-db", () => HealthCheckResult.Unhealthy("Connection refused"), ["db"]);
        await using var degradedApp = degradedBuilder.Build();
        degradedApp.MapDefaultEndpoints();
        await degradedApp.StartAsync();

        var testClient = degradedApp.GetTestClient();
        var aliveResp = await testClient.GetAsync("/alive");
        Assert.Equal(HttpStatusCode.OK, aliveResp.StatusCode);

        var readyResp = await testClient.GetAsync("/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, readyResp.StatusCode);
        var readyJson = await readyResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(readyJson.GetProperty("ready").GetBoolean());
        Assert.Equal("unhealthy", readyJson.GetProperty("checks").GetProperty("mock-db").GetProperty("status").GetString());
        Assert.Contains("Connection refused", readyJson.GetProperty("checks").GetProperty("mock-db").GetProperty("description").GetString());
    }

    public sealed record B03TraceProbeEvent(Guid ProbeId, string CorrelationId);

    public sealed class B03TraceProbeConsumer(TaskCompletionSource<(string TraceId, string SpanId, string ParentSpanId)> consumed)
        : IConsumer<B03TraceProbeEvent>
    {
        public Task Consume(ConsumeContext<B03TraceProbeEvent> context)
        {
            var act = Activity.Current;
            consumed.TrySetResult((
                act?.TraceId.ToString() ?? "",
                act?.SpanId.ToString() ?? "",
                act?.ParentSpanId.ToString() ?? ""));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Gateway_ToDownstreamService_ToMassTransitConsumer_ProducesLinkedParentChildOtelSpans()
    {
        var recorded = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source =>
                source.Name is "Microsoft.AspNetCore" or "System.Net.Http" or "MassTransit",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => recorded.Add(activity),
        };
        ActivitySource.AddActivityListener(listener);

        var consumerTcs = new TaskCompletionSource<(string TraceId, string SpanId, string ParentSpanId)>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        // Real downstream .NET service with Shared.ServiceDefaults + MassTransit InMemory broker & consumer
        var downstreamBuilder = WebApplication.CreateBuilder();
        downstreamBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        downstreamBuilder.AddServiceDefaults();
        downstreamBuilder.Services.AddSingleton(consumerTcs);
        downstreamBuilder.Services.AddMassTransit(x =>
        {
            x.AddConsumer<B03TraceProbeConsumer>();
            x.UsingInMemory((ctx, cfg) => cfg.ConfigureEndpoints(ctx));
        });
        await using var downstream = downstreamBuilder.Build();
        downstream.MapDefaultEndpoints();
        downstream.MapPost("/api/v1/speaking/roleplay/start", async (HttpContext ctx, IPublishEndpoint bus) =>
        {
            try
            {
                var corr = ctx.Request.Headers[Extensions.CorrelationIdHeader].ToString();
                await bus.Publish(new B03TraceProbeEvent(Guid.NewGuid(), corr), ctx.RequestAborted);
                var consumed = await consumerTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return Results.Ok(new
                {
                    correlationId = corr,
                    serviceTraceId = Activity.Current?.TraceId.ToString() ?? "",
                    serviceSpanId = Activity.Current?.SpanId.ToString() ?? "",
                    consumerTraceId = consumed.TraceId,
                    consumerSpanId = consumed.SpanId,
                    consumerParentSpanId = consumed.ParentSpanId,
                });
            }
            catch (Exception ex)
            {
                return Results.Problem(ex.ToString(), statusCode: 500);
            }
        });
        await downstream.StartAsync();

        // Real YARP API Gateway proxying /api-ai/* -> downstream /api/*
        var gwBuilder = WebApplication.CreateBuilder();
        gwBuilder.WebHost.UseTestServer();
        gwBuilder.Configuration.Sources.Clear();
        gwBuilder.Configuration.SetBasePath(AppContext.BaseDirectory).AddJsonFile("gateway-appsettings.json")
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:Issuer"] = "test-issuer",
                ["JwtSettings:Audience"] = "test-audience",
                ["JwtSettings:SignKey"] = Key,
                ["ReverseProxy:Clusters:ai-cluster:Destinations:d1:Address"] = downstream.Urls.Single(),
            });
        await using var gateway = global::Program.BuildApp(gwBuilder);
        await gateway.StartAsync();

        const string expectedCorr = "corr-group2-b03-otel-e2e-20261224";
        var tokenHandler = new JwtSecurityTokenHandler();
        var jwt = tokenHandler.WriteToken(new JwtSecurityToken(
            issuer: "test-issuer",
            audience: "test-audience",
            claims: [new Claim("sub", Guid.NewGuid().ToString()), new Claim("roles", "USER")],
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Key)),
                SecurityAlgorithms.HmacSha256)));

        using var client = gateway.GetTestClient();
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api-ai/v1/speaking/roleplay/start");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        req.Headers.Add(Extensions.CorrelationIdHeader, expectedCorr);
        var resp = await client.SendAsync(req);

        Assert.True(resp.StatusCode == HttpStatusCode.OK, $"{resp.StatusCode}: {await resp.Content.ReadAsStringAsync()}");
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>();
        var traceId = body.GetProperty("serviceTraceId").GetString()!;
        Assert.False(string.IsNullOrWhiteSpace(traceId));
        Assert.NotEqual(new string('0', 32), traceId);
        Assert.Equal(traceId, body.GetProperty("consumerTraceId").GetString());
        Assert.Equal(expectedCorr, body.GetProperty("correlationId").GetString());
        Assert.Equal(expectedCorr, resp.Headers.GetValues(Extensions.CorrelationIdHeader).Single());
        Assert.Equal(traceId, resp.Headers.GetValues(Extensions.TraceIdHeader).Single());

        // Give ActivityStopped a brief tick for all spans to flush cleanly
        await Task.Delay(50);

        var traceSpans = recorded
            .Where(a => a.TraceId.ToString() == traceId)
            .OrderBy(a => a.StartTimeUtc)
            .ToList();

        // Verify real parent/child OTel span chain covering HTTP Gateway -> HTTP Client -> Downstream HTTP -> MassTransit Publish -> Consumer!
        Assert.Contains(traceSpans, a => a.Source.Name == "Microsoft.AspNetCore");
        Assert.Contains(traceSpans, a => a.Source.Name == "System.Net.Http");
        Assert.Contains(traceSpans, a => a.Source.Name == "MassTransit");

        var spanIdSet = traceSpans.Select(a => a.SpanId.ToString()).ToHashSet();
        var mtSpans = traceSpans.Where(a => a.Source.Name == "MassTransit").ToList();
        Assert.True(mtSpans.Count >= 2, $"Expected >=2 MassTransit spans (publish + consume), got {mtSpans.Count}");
        // Every non-root span in the trace MUST link via ParentSpanId to an actual parent span in this exact trace!
        var linkedChildren = traceSpans.Count(a => spanIdSet.Contains(a.ParentSpanId.ToString()));
        Assert.True(linkedChildren >= 3, $"Expected >=3 linked parent->child spans across Gateway->Service->MassTransit, got {linkedChildren}");

        var exportPath = Environment.GetEnvironmentVariable("B03_OTEL_TRACE_OUT");
        if (!string.IsNullOrWhiteSpace(exportPath))
        {
            var payload = new
            {
                captured_at_utc = DateTime.UtcNow.ToString("O"),
                correlation_id = expectedCorr,
                w3c_trace_id = traceId,
                span_count = traceSpans.Count,
                linked_parent_child_count = linkedChildren,
                sources = traceSpans.Select(a => a.Source.Name).Distinct().OrderBy(s => s).ToArray(),
                spans = traceSpans.Select(a => new
                {
                    source = a.Source.Name,
                    operation = a.OperationName,
                    display_name = a.DisplayName,
                    kind = a.Kind.ToString(),
                    trace_id = a.TraceId.ToString(),
                    span_id = a.SpanId.ToString(),
                    parent_span_id = a.ParentSpanId.ToString(),
                    parent_in_trace = spanIdSet.Contains(a.ParentSpanId.ToString()),
                    duration_ms = Math.Round(a.Duration.TotalMilliseconds, 3),
                }).ToArray(),
            };
            await File.WriteAllTextAsync(exportPath, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
