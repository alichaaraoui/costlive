using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CostLive.Api.Platform;
using CostLive.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;
using static CostLive.Api.Tests.PlatformTestKit;

namespace CostLive.Api.Tests;

/// <summary>Two API instances sharing one Postgres and one Redis (spec 08 §7).</summary>
public sealed class ScaleOutFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:17-alpine").Build();
    private readonly RedisContainer _redis = new RedisBuilder("redis:7-alpine").Build();

    public Instance A { get; private set; } = null!;
    public Instance B { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_db.StartAsync(), _redis.StartAsync());
        A = new Instance(_db.GetConnectionString(), _redis.GetConnectionString());
        _ = A.Server; // start A first: it migrates and seeds the shared database
        B = new Instance(_db.GetConnectionString(), _redis.GetConnectionString());
        _ = B.Server;
    }

    public async Task DisposeAsync()
    {
        await A.DisposeAsync();
        await B.DisposeAsync();
        await _redis.DisposeAsync();
        await _db.DisposeAsync();
    }

    public sealed class Instance(string db, string redis) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Db", db);
            builder.UseSetting("Redis:ConnectionString", redis);
            builder.UseSetting("Live:BroadcastIntervalMs", "0");
        }

        public IProjectOwnership Ownership => Services.GetRequiredService<IProjectOwnership>();
    }
}

public sealed class ScaleOutTests(ScaleOutFixture fx) : IClassFixture<ScaleOutFixture>
{
    [Fact]
    public async Task Readiness_includes_redis()
    {
        var checks = (await fx.A.AuthedClient().GetFromJsonAsync<JsonElement>("/api/health/ready")).GetProperty("checks");
        Assert.Equal("ok", checks.GetProperty("redis").GetProperty("status").GetString());
        Assert.Equal("ok", checks.GetProperty("db").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Broadcast_from_the_owner_reaches_a_dashboard_on_the_other_instance()
    {
        var httpA = fx.A.AuthedClient();
        var httpB = fx.B.AuthedClient();
        var projectId = await CreateProjectAsync(httpA);

        await using var connector = await fx.A.ConnectorAsync(projectId);
        await connector.InvokeAsync<PushAck>(HubNames.PushSnapshot, Snapshot(projectId));

        await using var dashboard = await fx.B.StartedHubAsync();
        var updated = new TaskCompletionSource<EstimateDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        dashboard.On<EstimateDto>(HubNames.EstimateUpdated, e => { if (e.Revision == 2) updated.TrySetResult(e); });
        var watched = await dashboard.InvokeAsync<EstimateDto>(HubNames.WatchProject, projectId);
        Assert.Equal(1, watched.Revision);

        var ack = await connector.InvokeAsync<PushAck>(HubNames.PushDelta, Delta(projectId, 2, TestBuilding.Wall(800)));

        var received = await updated.Task.WaitAsync(WaitLimit);
        Assert.Equal(2, ack.Revision);
        Assert.Equal(2, received.Revision);
        // B doesn't own the project, so its REST read reloads from Postgres instead of a stale cache.
        var fromB = await EstimateAsync(httpB, projectId);
        Assert.Equal(received.TotalCost, fromB.TotalCost);
        Assert.Equal(2, fromB.Revision);
    }

    [Fact]
    public async Task Only_the_owner_accepts_writes_until_it_releases()
    {
        var httpA = fx.A.AuthedClient();
        var httpB = fx.B.AuthedClient();
        var projectId = await CreateProjectAsync(httpA);

        await using var connectorA = await fx.A.ConnectorAsync(projectId);
        await connectorA.InvokeAsync<PushAck>(HubNames.PushSnapshot, Snapshot(projectId));
        Assert.True(fx.A.Ownership.IsOwnedHere(projectId));
        Assert.Equal(fx.A.Ownership.InstanceId, await fx.B.Ownership.OwnerOfAsync(projectId));

        // A second connector landing on B is refused, and so is a REST write there.
        await using var connectorB = await fx.B.StartedHubAsync();
        var refused = await Assert.ThrowsAsync<HubException>(() => connectorB.InvokeAsync<HelloResult>(HubNames.Hello, Hello(projectId)));
        Assert.Contains("another CostLive server instance", refused.Message);

        var patchB = await httpB.PatchAsJsonAsync($"/api/projects/{projectId}", new { budget = 6_000_000m });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, patchB.StatusCode);
        Assert.True(patchB.Headers.Contains("Retry-After"));
        var patchA = await httpA.PatchAsJsonAsync($"/api/projects/{projectId}", new { budget = 6_000_000m });
        Assert.Equal(HttpStatusCode.OK, patchA.StatusCode);

        // A shuts down (releases its leases); B takes over and continues from the persisted state.
        await fx.A.Ownership.ReleaseAllAsync();
        Assert.Null(await fx.B.Ownership.OwnerOfAsync(projectId));

        var hello = await connectorB.InvokeAsync<HelloResult>(HubNames.Hello, Hello(projectId));
        Assert.True(hello.Accepted, hello.Message);
        var ack = await connectorB.InvokeAsync<PushAck>(HubNames.PushDelta, Delta(projectId, 2, TestBuilding.Wall(801)));

        Assert.False(ack.ResyncRequired);
        Assert.Equal(3, ack.Revision); // snapshot (1) + pricing change on A (2) + this delta
        Assert.True(fx.B.Ownership.IsOwnedHere(projectId));
        Assert.False(fx.A.Ownership.IsOwnedHere(projectId));
    }
}
