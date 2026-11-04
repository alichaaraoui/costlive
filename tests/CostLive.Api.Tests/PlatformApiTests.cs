using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CostLive.Api.Live;
using CostLive.Api.Platform;
using CostLive.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using static CostLive.Api.Tests.PlatformTestKit;

namespace CostLive.Api.Tests;

/// <summary>Spec 08 §7–10 (M12) on a single instance: health, connector release, limits, shutdown flush, metrics.</summary>
[Collection(ApiCollection.Name)]
public sealed class PlatformApiTests(ApiFactory factory)
{
    private readonly HttpClient _http = factory.AuthedClient();

    private WebApplicationFactory<Program> With(params (string Key, string Value)[] settings) =>
        factory.WithWebHostBuilder(b =>
        {
            foreach (var (key, value) in settings) b.UseSetting(key, value);
        });

    [Fact]
    public async Task Liveness_is_ok_without_checking_dependencies()
    {
        var response = await _http.GetAsync("/api/health/live");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ok", body.GetProperty("status").GetString());
        Assert.Empty(body.GetProperty("checks").EnumerateObject());
    }

    [Fact]
    public async Task Readiness_checks_the_database_and_has_no_redis_check_by_default()
    {
        var response = await _http.GetAsync("/api/health/ready");
        var checks = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("checks");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ok", checks.GetProperty("db").GetProperty("status").GetString());
        Assert.Equal("ok", checks.GetProperty("shutdown").GetProperty("status").GetString());
        Assert.False(checks.TryGetProperty("redis", out _));
    }

    [Fact]
    public async Task Readiness_fails_when_the_database_is_unreachable()
    {
        await using var broken = With(("ConnectionStrings:Db", "Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=2"));
        // Outside Development (no migrate/seed on start) with OIDC configured; health needs no token.
        var http = broken.WithWebHostBuilder(b => b.UseEnvironment("Testing")
            .UseSetting("Auth:Mode", "Oidc").UseSetting("Auth:Authority", "https://idp.example.test")).CreateClient();

        var response = await http.GetAsync("/api/health/ready");
        var checks = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("checks");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("unhealthy", checks.GetProperty("db").GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/health/live")).StatusCode);
    }

    [Fact]
    public async Task Connector_latest_is_204_until_configured()
    {
        Assert.Equal(HttpStatusCode.NoContent, (await _http.GetAsync("/api/connector/latest")).StatusCode);

        await using var configured = With(
            ("Connector:LatestVersion", "0.2.0"),
            ("Connector:DownloadUrl", "https://example.test/CostLive-Connector-0.2.0.zip"),
            ("Connector:MinSupported", "0.1.0"));
        var release = await configured.AuthedClient().GetFromJsonAsync<ConnectorRelease>("/api/connector/latest", ContractJson.Options);

        Assert.Equal(new ConnectorRelease("0.2.0", "https://example.test/CostLive-Connector-0.2.0.zip", "0.1.0"), release);
    }

    [Fact]
    public async Task Rest_rate_limit_returns_429_with_retry_after_and_spares_health()
    {
        await using var limited = With(("RateLimiting:Enabled", "true"), ("RateLimiting:RestPermitsPerWindow", "3"));
        var http = limited.AuthedClient();

        for (var i = 0; i < 3; i++) Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/location-factors")).StatusCode);
        var rejected = await http.GetAsync("/api/location-factors");

        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.True(rejected.Headers.Contains("Retry-After"));
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/health/live")).StatusCode);
    }

    [Fact]
    public async Task Hub_connection_attempts_are_rate_limited()
    {
        await using var limited = With(("RateLimiting:Enabled", "true"), ("RateLimiting:HubConnectsPerWindow", "1"));

        await using var first = await limited.StartedHubAsync();
        await using var second = limited.HubConnection();

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => second.StartAsync());
        Assert.Equal(HttpStatusCode.TooManyRequests, ex.StatusCode);
    }

    [Fact]
    public async Task Oversized_rest_body_is_413()
    {
        await using var small = With(("Limits:MaxRestBodyBytes", "100"));
        var body = new StringContent(JsonSerializer.Serialize(new { name = new string('x', 500) }), Encoding.UTF8, "application/json");

        var response = await small.AuthedClient().PostAsync("/api/projects", body);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Shutdown_flush_sends_the_coalesced_estimate_immediately()
    {
        // A 60 s window: without the flush the second estimate would wait a minute.
        await using var slow = With(("Live:BroadcastIntervalMs", "60000"));
        var http = slow.AuthedClient();
        var projectId = await CreateProjectAsync(http);
        await using var connector = await slow.ConnectorAsync(projectId);
        await using var dashboard = await slow.StartedHubAsync();
        var second = new TaskCompletionSource<EstimateDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        dashboard.On<EstimateDto>(HubNames.EstimateUpdated, e => { if (e.Revision == 2) second.TrySetResult(e); });
        await dashboard.InvokeAsync<EstimateDto>(HubNames.WatchProject, projectId);

        await connector.InvokeAsync<PushAck>(HubNames.PushSnapshot, Snapshot(projectId)); // first: sent at once
        await connector.InvokeAsync<PushAck>(HubNames.PushDelta, Delta(projectId, 2, TestBuilding.Wall(900)));  // held for the window
        await Task.Delay(300);
        Assert.False(second.Task.IsCompleted);

        var sent = await slow.Services.GetRequiredService<BroadcastCoalescer>().FlushAllAsync();

        Assert.Equal(1, sent);
        Assert.Equal(2, (await second.Task.WaitAsync(WaitLimit)).Revision);
    }

    [Fact]
    public async Task Deltas_are_counted_and_timed()
    {
        long deltas = 0;
        var pricingSamples = 0;
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == CostLiveMetrics.MeterName) l.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, _, _) =>
        {
            if (instrument.Name == "costlive.deltas.applied") Interlocked.Add(ref deltas, value);
        });
        listener.SetMeasurementEventCallback<double>((instrument, _, _, _) =>
        {
            if (instrument.Name == "costlive.pricing.duration") Interlocked.Increment(ref pricingSamples);
        });
        listener.Start();

        var projectId = await CreateProjectAsync(_http);
        await using var connector = await factory.ConnectorAsync(projectId);
        await connector.InvokeAsync<PushAck>(HubNames.PushSnapshot, Snapshot(projectId));
        await connector.InvokeAsync<PushAck>(HubNames.PushDelta, Delta(projectId, 2, TestBuilding.Wall(901)));

        Assert.True(Interlocked.Read(ref deltas) >= 1);
        Assert.True(pricingSamples >= 2);
    }
}
