using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CostLive.Api.Data;
using CostLive.Api.Features;
using CostLive.Api.Pricing;
using CostLive.Contracts;
using CostLive.Engine;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ModelSnapshot = CostLive.Contracts.ModelSnapshot;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CostLive.Api.Tests;

/// <summary>M9 (spec 02 §10–16, spec 04 §3–4): persistence of layers and options, budget alerts, heatmap, design stage, migration.</summary>
[Collection(ApiCollection.Name)]
public sealed class EstimateDepthApiTests(ApiFactory factory)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private readonly HttpClient _http = factory.AuthedClient();

    private static LayerDto Layer(string function, string material, double thickness, double area) =>
        new(function, material, function == LayerFunctions.Membrane ? 0 : thickness, area, function == LayerFunctions.Membrane ? 0 : area * thickness);

    private static ElementDto El(string key, long id, string category, string family, string type, Quantities q,
        Dictionary<string, string>? p = null, IReadOnlyList<LayerDto>? layers = null,
        string? option = null, DesignOptionKind kind = DesignOptionKind.Main) =>
        new(key, id, category, family, type, "Level 1", "New Construction", false, option, kind, q, p, layers,
            option is null ? null : "East Facade");

    private static readonly Dictionary<string, string> Exterior = new() { [ParamKeys.Function] = "Exterior" };

    private static IReadOnlyList<ElementDto> DepthModel() =>
    [
        El("w-layers", 1, Categories.Walls, "Basic Wall", "Ext - Brick on CMU", new Quantities(AreaSf: 1000), Exterior,
        [
            Layer(LayerFunctions.Finish1, "Masonry - Brick", 0.3, 1000),
            Layer(LayerFunctions.Membrane, "Air Barrier - Fluid Applied", 0, 1000),
            Layer(LayerFunctions.Insulation, "Insulation - Rigid Polyiso", 0.1667, 1000),
            Layer(LayerFunctions.Structure, "Masonry - Concrete Masonry Units", 0.6667, 1000),
        ]),
        El("w-brick", 2, Categories.Walls, "Basic Wall", "Ext - Brick on CMU", new Quantities(AreaSf: 1400), Exterior,
            option: "Brick", kind: DesignOptionKind.Primary),
        El("w-metal", 3, Categories.Walls, "Basic Wall", "Ext - Metal Panel on Stud", new Quantities(AreaSf: 1400), Exterior,
            option: "Metal Panel", kind: DesignOptionKind.Secondary),
        El("room-1", 4, Categories.Rooms, "Room", "Office", new Quantities(AreaSf: 1000, LengthLf: 130),
            new() { [ParamKeys.FloorFinish] = "Carpet Tile", [ParamKeys.WallFinish] = "Paint", [ParamKeys.HeightFt] = "9.5" }),
        El("area-1", 5, Categories.Areas, "Area", "Level 1", new Quantities(AreaSf: 12_000), new() { [ParamKeys.AreaScheme] = "Gross Building" }),
        El("floor-1", 6, Categories.Floors, "Floor", "Concrete Slab 8in", new Quantities(AreaSf: 11_000)),
        El("sip-1", 7, Categories.Walls, "Basic Wall", "SIP Panel 6in", new Quantities(AreaSf: 200)),
    ];

    [Fact]
    public async Task Layers_options_rooms_and_areas_survive_a_reload_from_the_database()
    {
        var projectId = await CreateProjectAsync();
        await using var hub = await ConnectorAsync(projectId);
        await hub.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "model-1", 1, DepthModel()));

        var expected = EstimateAggregator.Estimate(DepthModel(), SampleLibrary.CreateContext(budget: 5_000_000m));
        var live = await GetEstimateAsync(projectId);
        Assert.Equal(expected.TotalCost, live.TotalCost);
        Assert.Equal(12_000, live.GrossFloorAreaSf);
        Assert.Contains(live.Divisions.SelectMany(d => d.Lines), l => l.Source == LineSources.Assembly);
        Assert.Contains(live.Divisions.SelectMany(d => d.Lines), l => l.Source == LineSources.Room);
        Assert.NotEmpty(Assert.Single(live.Unpriced).Suggestions!);
        Assert.NotNull(live.Carbon);
        Assert.Equal(DesignStage.SchematicDesign, live.Range!.Stage);
        Assert.Equal("Metal Panel", Assert.Single(live.OptionSets!).Options[1].Name);

        var row = await factory.WithDbAsync(db => db.Elements.AsNoTracking().SingleAsync(e => e.ProjectId == projectId && e.Key == "w-metal"));
        Assert.Equal("East Facade", row.DesignOptionSet);
        var layered = await factory.WithDbAsync(db => db.Elements.AsNoTracking().SingleAsync(e => e.ProjectId == projectId && e.Key == "w-layers"));
        Assert.Equal(4, JsonSerializer.Deserialize<LayerDto[]>(layered.Layers!, ContractJson.Options)!.Length);

        factory.Services.GetRequiredService<ProjectStateStore>().Evict(projectId);
        var reloaded = await GetEstimateAsync(projectId);

        Assert.Equal(live.Revision, reloaded.Revision);
        Assert.Equal(
            JsonSerializer.Serialize(live with { ComputedAt = default, LastChange = null }, ContractJson.Options),
            JsonSerializer.Serialize(reloaded with { ComputedAt = default, LastChange = null }, ContractJson.Options));
    }

    [Fact]
    public async Task Budget_alert_is_sent_to_dashboards_and_connectors_only_when_the_status_changes()
    {
        var projectId = await CreateProjectAsync();
        await using var connector = await ConnectorAsync(projectId);
        await connector.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "model-1", 1, TestBuilding.Elements()));
        var baseTotal = (await GetEstimateAsync(projectId)).TotalCost;
        var budget = Math.Round(baseTotal * 1.2m, 2);
        (await _http.PatchAsJsonAsync($"/api/projects/{projectId}", new UpdateProject(null, budget, null, null, null, null, null), ContractJson.Options))
            .EnsureSuccessStatusCode();
        Assert.Equal(BudgetStatus.Under, (await GetEstimateAsync(projectId)).BudgetStatus);

        var dashboardAlerts = new ConcurrentQueue<BudgetAlertDto>();
        var connectorAlerts = new ConcurrentQueue<BudgetAlertDto>();
        var backUnder = new TaskCompletionSource();
        await using var dashboard = await ConnectAsync();
        dashboard.On<BudgetAlertDto>(HubNames.BudgetAlert, a =>
        {
            dashboardAlerts.Enqueue(a);
            if (a.Status == BudgetStatus.Under) backUnder.TrySetResult();
        });
        connector.On<BudgetAlertDto>(HubNames.BudgetAlert, connectorAlerts.Enqueue);
        await dashboard.InvokeAsync<EstimateDto>(HubNames.WatchProject, projectId);

        var bigWalls = Enumerable.Range(0, 40).Select(i => TestBuilding.Wall(2000 + i)).ToArray();
        var over = await connector.InvokeAsync<PushAck>(HubNames.PushDelta, Delta(projectId, 2, upserts: bigWalls));
        await connector.InvokeAsync<PushAck>(HubNames.PushDelta, Delta(projectId, 3, upserts: [TestBuilding.Wall(3000, area: 10)]));  // still Over
        await connector.InvokeAsync<PushAck>(HubNames.PushDelta, Delta(projectId, 4, removed: [.. bigWalls.Select(w => w.Key), "wall-3000"]));
        await backUnder.Task.WaitAsync(Timeout);

        var alerts = dashboardAlerts.ToArray();
        Assert.Equal([BudgetStatus.Over, BudgetStatus.Under], alerts.Select(a => a.Status));
        Assert.Equal(over.Revision, alerts[0].Revision);
        Assert.Equal(budget, alerts[0].Budget);
        Assert.Equal(alerts[0].TotalCost - budget, alerts[0].Variance);
        Assert.Equal(baseTotal, alerts[1].TotalCost);

        await WaitUntilAsync(() => connectorAlerts.Count >= 2);
        Assert.Equal([BudgetStatus.Over, BudgetStatus.Under], connectorAlerts.Select(a => a.Status));
    }

    [Fact]
    public async Task Heatmap_request_reaches_the_connector_and_clear_follows()
    {
        var projectId = await CreateProjectAsync();
        await using var connector = await ConnectorAsync(projectId);
        var applied = new TaskCompletionSource<HeatmapDto>();
        var cleared = new TaskCompletionSource();
        connector.On<HeatmapDto>(HubNames.ApplyHeatmap, h => applied.TrySetResult(h));
        connector.On(HubNames.HeatmapCleared, () => cleared.TrySetResult());
        await connector.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "model-1", 1, TestBuilding.Elements()));
        await using var dashboard = await ConnectAsync();

        var returned = await dashboard.InvokeAsync<HeatmapDto>(HubNames.RequestHeatmap, projectId, "cost");

        var heatmap = await applied.Task.WaitAsync(Timeout);
        Assert.Equal(JsonSerializer.Serialize(returned, ContractJson.Options), JsonSerializer.Serialize(heatmap, ContractJson.Options));
        Assert.Equal((projectId, "cost"), (heatmap.ProjectId, heatmap.Metric));
        // 20 identical doors share one bucket, so some buckets are empty and omitted; colors keep their palette order.
        var paletteIndex = heatmap.Buckets.Select(b => HeatmapBuilder.Palette.ToList().IndexOf(b.Color)).ToArray();
        Assert.All(paletteIndex, i => Assert.InRange(i, 0, 4));
        Assert.Equal(paletteIndex.Order(), paletteIndex);
        Assert.Equal("#FFFFB2", heatmap.Buckets[0].Color);
        var ids = heatmap.Buckets.SelectMany(b => b.ElementIds).ToArray();
        Assert.Equal(TestBuilding.Elements().Count - 1, ids.Length);   // every priced element; the SIP wall is unpriced
        Assert.DoesNotContain(1900L, ids);
        Assert.True(heatmap.Buckets.Zip(heatmap.Buckets.Skip(1)).All(p => p.First.To <= p.Second.From));

        await dashboard.InvokeAsync(HubNames.ClearHeatmap, projectId);
        await cleared.Task.WaitAsync(Timeout);

        var ex = await Assert.ThrowsAsync<HubException>(() => dashboard.InvokeAsync<HeatmapDto>(HubNames.RequestHeatmap, projectId, "carbon"));
        Assert.Contains("Unknown heatmap metric", ex.Message);
    }

    [Fact]
    public async Task Design_stage_and_near_band_are_project_settings_that_reprice()
    {
        var projectId = await CreateProjectAsync();
        await using var hub = await ConnectorAsync(projectId);
        await hub.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "model-1", 1, TestBuilding.Elements()));

        var response = await _http.PatchAsJsonAsync($"/api/projects/{projectId}",
            new UpdateProject(null, null, null, null, null, null, null, DesignStage.DesignDevelopment, 0.05m), ContractJson.Options);
        response.EnsureSuccessStatusCode();
        var detail = await response.Content.ReadFromJsonAsync<ProjectDetail>(ContractJson.Options);
        Assert.Equal((DesignStage.DesignDevelopment, 0.05m), (detail!.DesignStage, detail.BudgetNearPercent));

        var estimate = await GetEstimateAsync(projectId);
        var expected = EstimateAggregator.Range(estimate.TotalCost, DesignStage.DesignDevelopment, estimate.PricedCoverage);
        Assert.Equal(expected, estimate.Range);

        var bad = await _http.PatchAsJsonAsync($"/api/projects/{projectId}",
            new UpdateProject(null, null, null, null, null, null, null, null, 1.5m), ContractJson.Options);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var rules = await _http.GetFromJsonAsync<List<MappingRuleDto>>($"/api/projects/{projectId}/mapping-rules", ContractJson.Options);
        Assert.Contains(rules!, r => r is { MaterialContains: "Brick", Category: Categories.Walls });
        Assert.Contains(rules!, r => r is { RoomFinish: "Base", MaterialContains: "Rubber", QuantitySource: "Length" });
        var items = await _http.GetFromJsonAsync<List<CostItemDto>>($"/api/cost-libraries/{DbSeeder.SampleLibraryId}/items", ContractJson.Options);
        Assert.Equal(5.0m, items!.Single(i => i.Code == "B2010.31").CarbonFactor);
    }

    /// <summary>
    /// Spec 03 §4: a database created at M8 (Initial + old seed) gets the M9 SAMPLE data from migration EstimateDepth.
    /// Uses its own database on the shared container.
    /// </summary>
    [Fact]
    public async Task Estimate_depth_migration_upgrades_an_m8_database()
    {
        var cs = new NpgsqlConnectionStringBuilder(factory.ConnectionString) { Database = "upgrade_m8" }.ConnectionString;
        var options = new DbContextOptionsBuilder<CostLiveDbContext>().UseNpgsql(cs).UseSnakeCaseNamingConvention().Options;
        await using var db = new CostLiveDbContext(options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261026031924_Initial");

        // The M8 seed, reduced to what the migration touches.
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO organizations (id, name, slug, created_at) VALUES ('00000000-0000-0000-0000-00000000d001', 'Demo Firm', 'demo', now());
            INSERT INTO location_factors (id, region_code, name, factor, is_sample) VALUES ('00000000-0000-0000-0000-00000000e002', 'US-NC-CLT', 'Charlotte, NC', 0.92, true);
            INSERT INTO cost_libraries (id, organization_id, name, source, is_sample, created_at)
                VALUES ('00000000-0000-0000-0000-00000000c001', NULL, 'Sample Library 2026', 'sample', true, now());
            INSERT INTO cost_items (id, cost_library_id, code, uniformat, description, unit, rate, waste_factor, notes) VALUES
                (gen_random_uuid(), '00000000-0000-0000-0000-00000000c001', 'A1010.10', 'A1010', 'Spread footings, cast-in-place', 'CY', 650, 0.03, 'SAMPLE'),
                (gen_random_uuid(), '00000000-0000-0000-0000-00000000c001', 'B2020.20', 'B2020', 'Curtain wall, aluminum and glass', 'SF', 95, 0.02, 'SAMPLE'),
                (gen_random_uuid(), '00000000-0000-0000-0000-00000000c001', 'D20.ALW', 'D2000', 'Plumbing allowance', 'GSF', 14, 0, 'SAMPLE');
            INSERT INTO mapping_rules (id, organization_id, cost_library_id, category, param_key, param_value, quantity_source, cost_item_code, priority, created_at)
                VALUES (1, '00000000-0000-0000-0000-00000000d001', '00000000-0000-0000-0000-00000000c001', 'OST_Walls', 'WallKind', 'Curtain', 'Area', 'B2020.20', 100, now()),
                       (29, '00000000-0000-0000-0000-00000000d001', '00000000-0000-0000-0000-00000000c001', 'OST_StairsRailing', NULL, NULL, 'Length', 'C2010.20', 10, now());
            SELECT setval(pg_get_serial_sequence('mapping_rules', 'id'), 29);
            INSERT INTO projects (id, organization_id, name, cost_library_id, location_factor_id, budget, current_revision, created_at, updated_at)
                VALUES ('00000000-0000-0000-0000-00000000b001', '00000000-0000-0000-0000-00000000d001', 'Demo Building',
                        '00000000-0000-0000-0000-00000000c001', '00000000-0000-0000-0000-00000000e002', 9800000.00, 0, now(), now());
            """);

        await migrator.MigrateAsync();

        var items = await db.CostItems.AsNoTracking().ToDictionaryAsync(i => i.Code);
        Assert.Equal(3 + 45 + 13, items.Count);   // + the M19 wood frame items from migration WoodFrameSamples
        Assert.Equal(260m, items["A1010.10"].CarbonFactor);
        Assert.Equal((9m, (decimal?)null), (items["D20.ALW"].Rate, items["D20.ALW"].CarbonFactor));
        Assert.Equal((20m, 5m, "SAMPLE"), (items["B2010.31"].Rate, items["B2010.31"].CarbonFactor!.Value, items["B2010.31"].Notes));

        var rules = await db.MappingRules.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
        Assert.Equal(2 + 46 + 4 + 13, rules.Count);   // + the M19 Mass rules (RhinoHost, ids 76–79) and wood frame rules (WoodFrameSamples, 80–92)
        Assert.Equal("B2020.24", rules[0].CostItemCode);
        var added = rules.Skip(2).ToList();
        Assert.Equal(Enumerable.Range(30, 46 + 4 + 13).Select(i => (long)i), added.Select(r => r.Id));
        var sample = SampleLibrary.Rules.Where(r => r.Id >= 30).ToList();
        Assert.Equal(sample.Select(r => (r.Category, r.CostItemCode, r.MaterialContains, r.RoomFinish?.ToString(), r.TypeNameContains,
                r.FamilyNameContains, r.ParamKey, r.ParamValue, r.Quantity.ToString())),
            added.Select(r => (r.Category, r.CostItemCode, r.MaterialContains, r.RoomFinish, r.TypeNameContains,
                r.FamilyNameContains, r.ParamKey, r.ParamValue, r.QuantitySource)));
        Assert.Equal((36m, 4.5m), (items["B2010.80"].Rate, items["B2010.80"].CarbonFactor!.Value));

        var project = await db.Projects.AsNoTracking().SingleAsync();
        Assert.Equal((10_500_000m, "SchematicDesign", 0.03m), (project.Budget!.Value, project.DesignStage, project.BudgetNearPercent));

        await db.Database.EnsureDeletedAsync();
    }

    // --- helpers -------------------------------------------------------------

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("condition not met");
            await Task.Delay(20);
        }
    }

    private async Task<Guid> CreateProjectAsync()
    {
        var response = await _http.PostAsJsonAsync("/api/projects",
            new CreateProject($"Test {Guid.NewGuid():N}", "test", ApiFactory.CharlotteFactorId, DbSeeder.SampleLibraryId, 5_000_000m),
            ContractJson.Options);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ProjectDetail>(ContractJson.Options))!.Id;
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
        var hello = await hub.InvokeAsync<HelloResult>(HubNames.Hello,
            new ConnectorHello(projectId, "model-1", "Test.rvt", SchemaVersion.Current, "test-0.1", "test"));
        Assert.True(hello.Accepted, hello.Message);
        return hub;
    }

    private static ModelDelta Delta(Guid projectId, long sequence, ElementDto[]? upserts = null, string[]? removed = null) =>
        new(projectId, "model-1", sequence, upserts ?? [], removed ?? [], null, DateTimeOffset.UtcNow);
}
