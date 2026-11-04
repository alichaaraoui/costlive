using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CostLive.Api.Data;
using CostLive.Api.Features;
using CostLive.Contracts;
using CostLive.Engine;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Tests;

/// <summary>Spec 04 §7.</summary>
[Collection(ApiCollection.Name)]
public sealed class LiveApiTests(ApiFactory factory)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private readonly HttpClient _http = factory.AuthedClient();

    [Fact]
    public async Task Health_is_ok()
    {
        var body = await _http.GetFromJsonAsync<JsonElement>("/api/health");
        Assert.Equal("ok", body.GetProperty("status").GetString());
        Assert.Equal("ok", body.GetProperty("db").GetString());
    }

    [Fact]
    public async Task Seeded_demo_project_has_empty_estimate()
    {
        var estimate = await GetEstimateAsync(DbSeeder.DemoProjectId);
        Assert.Equal(0, estimate.Revision);
        Assert.True(estimate.IsSampleData);
        Assert.Equal(DbSeeder.DemoBudget, estimate.Budget);
    }

    [Fact]
    public async Task Hello_with_unsupported_schema_version_is_rejected()
    {
        var projectId = await CreateProjectAsync();
        await using var hub = await ConnectAsync();

        var result = await hub.InvokeAsync<HelloResult>(HubNames.Hello, Hello(projectId) with { SchemaVersion = SchemaVersion.Current + 1 });

        Assert.False(result.Accepted);
        Assert.Contains("update", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Push_without_hello_fails()
    {
        var projectId = await CreateProjectAsync();
        await using var hub = await ConnectAsync();

        var ex = await Assert.ThrowsAsync<HubException>(() =>
            hub.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "m", 1, TestBuilding.Elements())));
        Assert.Contains("Hello required", ex.Message);
    }

    [Fact]
    public async Task Snapshot_estimate_matches_the_engine()
    {
        var projectId = await CreateProjectAsync();
        await using var hub = await ConnectorAsync(projectId);

        var ack = await hub.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "model-1", 1, TestBuilding.Elements()));

        var expected = EstimateAggregator.Estimate(TestBuilding.Elements(), SampleLibrary.CreateContext(budget: 5_000_000m));
        var estimate = await GetEstimateAsync(projectId);
        Assert.Equal(1, ack.Revision);
        Assert.Equal(1, estimate.Revision);
        Assert.Equal(expected.TotalCost, estimate.TotalCost);
        Assert.Equal(expected.DirectCost, estimate.DirectCost);
        Assert.Equal("SIP Panel 6in", Assert.Single(estimate.Unpriced).TypeName);
        Assert.Equal(expected.TotalCost, estimate.LastChange!.DeltaCost);

        var stored = await factory.WithDbAsync(db => db.Elements.CountAsync(e => e.ProjectId == projectId));
        Assert.Equal(TestBuilding.Elements().Count, stored);
    }

    [Fact]
    public async Task Delta_records_a_change_event_with_the_cost_difference()
    {
        var projectId = await CreateProjectAsync();
        await using var hub = await ConnectorAsync(projectId);
        await hub.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "model-1", 1, TestBuilding.Elements()));
        var before = await GetEstimateAsync(projectId);

        var ack = await hub.InvokeAsync<PushAck>(HubNames.PushDelta, Delta(projectId, 2, upserts: [TestBuilding.Wall(500, "Int - Gypsum Stud 4 7/8in", "Interior", 300)], description: "Added partition"));

        var after = await GetEstimateAsync(projectId);
        Assert.Equal(before.Revision + 1, ack.Revision);
        Assert.Equal(before.Revision + 1, after.Revision);
        // 300 SF × 1.08 waste × $14.00 × 0.92, plus compounding markups.
        Assert.True(after.TotalCost > before.TotalCost);
        Assert.Equal("Added partition", after.LastChange!.Description);

        var change = await factory.WithDbAsync(db => db.ChangeEvents.Where(c => c.ProjectId == projectId).OrderByDescending(c => c.Id).FirstAsync());
        Assert.Equal(ChangeKinds.Delta, change.Kind);
        Assert.Equal(after.TotalCost - before.TotalCost, change.DeltaCost);
        Assert.Equal(after.TotalCost, change.TotalAfter);
        Assert.Equal(2, change.Sequence);
    }

    [Fact]
    public async Task Removing_what_was_added_restores_the_exact_total()
    {
        var projectId = await CreateProjectAsync();
        await using var hub = await ConnectorAsync(projectId);
        await hub.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "model-1", 1, TestBuilding.Elements()));
        var baseTotal = (await GetEstimateAsync(projectId)).TotalCost;

        await hub.InvokeAsync<PushAck>(HubNames.PushDelta, Delta(projectId, 2, upserts: [TestBuilding.Wall(600), TestBuilding.Wall(601)]));
        await hub.InvokeAsync<PushAck>(HubNames.PushDelta, Delta(projectId, 3, removed: ["wall-600", "wall-601"]));

        Assert.Equal(baseTotal, (await GetEstimateAsync(projectId)).TotalCost);
    }

    [Fact]
    public async Task Sequence_gap_requests_resync_and_applies_nothing()
    {
        var projectId = await CreateProjectAsync();
        await using var hub = await ConnectorAsync(projectId);
        var resync = new TaskCompletionSource();
        hub.On(HubNames.ResyncRequested, () => resync.TrySetResult());
        await hub.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "model-1", 1, TestBuilding.Elements()));
        var before = await GetEstimateAsync(projectId);

        var ack = await hub.InvokeAsync<PushAck>(HubNames.PushDelta, Delta(projectId, 5, upserts: [TestBuilding.Wall(700)]));

        Assert.True(ack.ResyncRequired);
        await resync.Task.WaitAsync(Timeout);
        var after = await GetEstimateAsync(projectId);
        Assert.Equal(before.Revision, after.Revision);
        Assert.Equal(before.TotalCost, after.TotalCost);
    }

    [Fact]
    public async Task Duplicate_sequence_is_ignored()
    {
        var projectId = await CreateProjectAsync();
        await using var hub = await ConnectorAsync(projectId);
        await hub.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "model-1", 1, TestBuilding.Elements()));
        var first = await hub.InvokeAsync<PushAck>(HubNames.PushDelta, Delta(projectId, 2, upserts: [TestBuilding.Wall(800)]));

        var duplicate = await hub.InvokeAsync<PushAck>(HubNames.PushDelta, Delta(projectId, 2, upserts: [TestBuilding.Wall(801)]));

        Assert.False(duplicate.ResyncRequired);
        Assert.Equal(first.Revision, duplicate.Revision);
        var estimate = await GetEstimateAsync(projectId);
        Assert.Equal(first.Revision, estimate.Revision);
    }

    [Fact]
    public async Task Exact_mapping_rule_prices_an_unpriced_type()
    {
        var projectId = await CreateProjectAsync();
        await using var hub = await ConnectorAsync(projectId);
        await hub.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "model-1", 1, TestBuilding.Elements()));
        var before = await GetEstimateAsync(projectId);

        var response = await _http.PostAsJsonAsync($"/api/projects/{projectId}/mapping-rules",
            new CreateMappingRule(Categories.Walls, "SIP Panel 6in", "C1010.10", "Area"), ContractJson.Options);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var rule = await response.Content.ReadFromJsonAsync<MappingRuleDto>(ContractJson.Options);
        Assert.Equal(1000, rule!.Priority);
        Assert.Equal("project", rule.Scope);

        var after = await GetEstimateAsync(projectId);
        Assert.Empty(after.Unpriced);
        Assert.True(after.TotalCost > before.TotalCost);
        Assert.Equal(1.0, after.PricedCoverage);
        var change = await factory.WithDbAsync(db => db.ChangeEvents.Where(c => c.ProjectId == projectId).OrderByDescending(c => c.Id).FirstAsync());
        Assert.Equal(ChangeKinds.Pricing, change.Kind);
        Assert.Contains("SIP Panel 6in", change.Description);

        // Assigning the same type again replaces the rule instead of adding a second one.
        var again = await _http.PostAsJsonAsync($"/api/projects/{projectId}/mapping-rules",
            new CreateMappingRule(Categories.Walls, "sip panel 6in", "C1010.90", "Area"), ContractJson.Options);
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        var projectRules = await factory.WithDbAsync(db => db.MappingRules.CountAsync(r => r.ProjectId == projectId));
        Assert.Equal(1, projectRules);
    }

    [Fact]
    public async Task Mapping_rule_with_wrong_unit_is_a_validation_error()
    {
        var projectId = await CreateProjectAsync();

        var response = await _http.PostAsJsonAsync($"/api/projects/{projectId}/mapping-rules",
            new CreateMappingRule(Categories.Walls, "SIP Panel 6in", "C1020.10", "Area"), ContractJson.Options);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(problem.GetProperty("errors").TryGetProperty("quantitySource", out _));
    }

    [Fact]
    public async Task Watching_dashboard_receives_updates_and_connector_status()
    {
        var projectId = await CreateProjectAsync();
        await using var dashboard = await ConnectAsync();
        var updated = new TaskCompletionSource<EstimateDto>();
        var connected = new TaskCompletionSource<ConnectorStatus>();
        dashboard.On<EstimateDto>(HubNames.EstimateUpdated, e => { if (e.Revision >= 1) updated.TrySetResult(e); });
        dashboard.On<ConnectorStatus>(HubNames.ConnectorStatusChanged, s => { if (s.Connected) connected.TrySetResult(s); });

        var initial = await dashboard.InvokeAsync<EstimateDto>(HubNames.WatchProject, projectId);
        Assert.Equal(0, initial.Revision);

        await using var connector = await ConnectorAsync(projectId);
        var status = await connected.Task.WaitAsync(Timeout);
        Assert.Equal("Test.rvt", status.ModelTitle);

        await connector.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "model-1", 1, TestBuilding.Elements()));
        var estimate = await updated.Task.WaitAsync(Timeout);
        Assert.Equal(projectId, estimate.ProjectId);
        Assert.True(estimate.TotalCost > 0);
    }

    [Fact]
    public async Task Select_request_reaches_the_connector()
    {
        var projectId = await CreateProjectAsync();
        await using var connector = await ConnectorAsync(projectId);
        var selected = new TaskCompletionSource<long[]>();
        connector.On<long[]>(HubNames.SelectElements, ids => selected.TrySetResult(ids));
        await using var dashboard = await ConnectAsync();

        await dashboard.InvokeAsync(HubNames.RequestSelect, projectId, new long[] { 1000, 1001 });

        var ids = await selected.Task.WaitAsync(Timeout);
        Assert.Equal(new long[] { 1000, 1001 }, ids);
    }

    [Fact]
    public async Task Markups_and_budget_changes_reprice()
    {
        var projectId = await CreateProjectAsync();
        await using var hub = await ConnectorAsync(projectId);
        await hub.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "model-1", 1, TestBuilding.Elements()));
        var before = await GetEstimateAsync(projectId);

        var put = await _http.PutAsJsonAsync($"/api/projects/{projectId}/markups", new[] { new MarkupDto("OH&P", 0.10m, 1) }, ContractJson.Options);
        put.EnsureSuccessStatusCode();
        var patch = await _http.PatchAsJsonAsync($"/api/projects/{projectId}", new UpdateProject(null, 1_000_000m, null, null, null, null, null), ContractJson.Options);
        patch.EnsureSuccessStatusCode();

        var after = await GetEstimateAsync(projectId);
        Assert.Equal(before.DirectCost, after.DirectCost);
        Assert.Equal(Math.Round(before.DirectCost * 1.10m, 2, MidpointRounding.AwayFromZero), after.TotalCost);
        Assert.Equal(1_000_000m, after.Budget);
        Assert.Equal(after.TotalCost - 1_000_000m, after.Variance);
        Assert.Equal(before.Revision + 2, after.Revision);

        var timeline = await _http.GetFromJsonAsync<List<TimelinePoint>>($"/api/projects/{projectId}/timeline", ContractJson.Options);
        Assert.Equal(["snapshot", "pricing", "pricing"], timeline!.Select(t => t.Kind));
    }

    [Fact]
    public async Task Unknown_project_is_not_found()
    {
        var response = await _http.GetAsync($"/api/projects/{Guid.NewGuid()}/estimate");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // --- helpers -------------------------------------------------------------

    private async Task<Guid> CreateProjectAsync()
    {
        var response = await _http.PostAsJsonAsync("/api/projects",
            new CreateProject($"Test {Guid.NewGuid():N}", "test", ApiFactory.CharlotteFactorId, DbSeeder.SampleLibraryId, 5_000_000m),
            ContractJson.Options);
        response.EnsureSuccessStatusCode();
        var detail = await response.Content.ReadFromJsonAsync<ProjectDetail>(ContractJson.Options);
        return detail!.Id;
    }

    private async Task<EstimateDto> GetEstimateAsync(Guid projectId) =>
        (await _http.GetFromJsonAsync<EstimateDto>($"/api/projects/{projectId}/estimate", ContractJson.Options))!;

    private async Task<HubConnection> ConnectAsync()
    {
        var hub = factory.CreateHubConnection();
        await hub.StartAsync();
        return hub;
    }

    private async Task<HubConnection> ConnectorAsync(Guid projectId)
    {
        var hub = await ConnectAsync();
        var hello = await hub.InvokeAsync<HelloResult>(HubNames.Hello, Hello(projectId));
        Assert.True(hello.Accepted, hello.Message);
        return hub;
    }

    private static ConnectorHello Hello(Guid projectId) =>
        new(projectId, "model-1", "Test.rvt", SchemaVersion.Current, "test-0.1", "test");

    private static ModelDelta Delta(Guid projectId, long sequence, ElementDto[]? upserts = null, string[]? removed = null, string? description = null) =>
        new(projectId, "model-1", sequence, upserts ?? [], removed ?? [], description, DateTimeOffset.UtcNow);
}
