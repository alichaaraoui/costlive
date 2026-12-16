using System.Net.Http.Json;
using CostLive.Api.Data;
using CostLive.Api.Features;
using CostLive.Contracts;
using CostLive.Engine;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using ModelSnapshot = CostLive.Contracts.ModelSnapshot;

namespace CostLive.Api.Tests;

/// <summary>M19 (spec 11 §9, spec 04 §3): connector host, Concept default for Rhino-first projects, masses, migration.</summary>
[Collection(ApiCollection.Name)]
public sealed class RhinoConnectorApiTests(ApiFactory factory)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private readonly HttpClient _http = factory.AuthedClient();

    [Fact]
    public async Task Hello_without_host_is_revit()
    {
        var projectId = await CreateProjectAsync();
        await using var hub = factory.CreateHubConnection();
        await hub.StartAsync();

        // An older connector: the payload has no "host" property at all.
        var result = await hub.InvokeAsync<HelloResult>(HubNames.Hello, new
        {
            projectId, modelKey = "old-model", modelTitle = "Old.rvt", schemaVersion = SchemaVersion.Current,
            connectorVersion = "0.9.0", revitVersion = "2025",
        });
        Assert.True(result.Accepted, result.Message);

        Assert.Equal(ConnectorHosts.Revit, await HostOfAsync(projectId, "old-model"));
        var detail = await GetProjectAsync(projectId);
        Assert.Equal(ConnectorHosts.Revit, detail.Connector.Host);
        Assert.Equal(DesignStage.SchematicDesign, detail.DesignStage);
    }

    [Fact]
    public async Task Rhino_hello_stores_the_host_and_connector_status_carries_it()
    {
        var projectId = await CreateProjectAsync();
        await using var dashboard = factory.CreateHubConnection();
        var connected = new TaskCompletionSource<ConnectorStatus>();
        dashboard.On<ConnectorStatus>(HubNames.ConnectorStatusChanged, s => { if (s.Connected) connected.TrySetResult(s); });
        await dashboard.StartAsync();
        await dashboard.InvokeAsync<EstimateDto>(HubNames.WatchProject, projectId);

        await using var rhino = await ConnectorAsync(RhinoHello(projectId));

        var status = await connected.Task.WaitAsync(Timeout);
        Assert.Equal((ConnectorHosts.Rhino, "Massing.3dm", "rhino-8.x"), (status.Host, status.ModelTitle, status.RevitVersion));
        Assert.Equal(ConnectorHosts.Rhino, await HostOfAsync(projectId, "rhino-model"));
        Assert.Equal(ConnectorHosts.Rhino, (await GetProjectAsync(projectId)).Connector.Host);
        var summaries = await _http.GetFromJsonAsync<List<ProjectSummary>>("/api/projects", ContractJson.Options);
        Assert.Equal(ConnectorHosts.Rhino, summaries!.Single(p => p.Id == projectId).Connector.Host);
    }

    [Fact]
    public async Task Status_after_api_restart_reads_the_stored_host()
    {
        // A stored Rhino model that this API instance never saw connect: the state right after a restart.
        var projectId = await CreateProjectAsync();
        var lastSeen = DateTimeOffset.UtcNow.AddMinutes(-5);
        await factory.WithDbAsync(async db =>
        {
            db.Models.Add(new ModelEntity
            {
                Id = Guid.CreateVersion7(), ProjectId = projectId, ModelKey = "rhino-model", Title = "Massing.3dm",
                RevitVersion = "rhino-8.x", Host = ConnectorHosts.Rhino, LastSeenAt = lastSeen,
            });
            return await db.SaveChangesAsync();
        });

        var detail = await GetProjectAsync(projectId);
        Assert.Equal((false, ConnectorHosts.Rhino, "Massing.3dm"), (detail.Connector.Connected, detail.Connector.Host, detail.Connector.ModelTitle));
        var summaries = await _http.GetFromJsonAsync<List<ProjectSummary>>("/api/projects", ContractJson.Options);
        Assert.Equal(ConnectorHosts.Rhino, summaries!.Single(p => p.Id == projectId).Connector.Host);

        await using var dashboard = factory.CreateHubConnection();
        var status = new TaskCompletionSource<ConnectorStatus>();
        dashboard.On<ConnectorStatus>(HubNames.ConnectorStatusChanged, s => status.TrySetResult(s));
        await dashboard.StartAsync();
        await dashboard.InvokeAsync<EstimateDto>(HubNames.WatchProject, projectId);
        Assert.Equal(ConnectorHosts.Rhino, (await status.Task.WaitAsync(Timeout)).Host);
    }

    [Fact]
    public async Task Host_names_are_case_insensitive_and_unknown_hosts_are_rejected()
    {
        var projectId = await CreateProjectAsync();
        await using var hub = factory.CreateHubConnection();
        await hub.StartAsync();

        var unknown = await hub.InvokeAsync<HelloResult>(HubNames.Hello, RhinoHello(projectId) with { Host = "SketchUp" });
        Assert.False(unknown.Accepted);
        Assert.Contains("SketchUp", unknown.Message);
        Assert.Equal(0, await factory.WithDbAsync(db => db.Models.CountAsync(m => m.ProjectId == projectId)));

        var lower = await hub.InvokeAsync<HelloResult>(HubNames.Hello, RhinoHello(projectId) with { Host = "rhino" });
        Assert.True(lower.Accepted, lower.Message);
        Assert.Equal(ConnectorHosts.Rhino, await HostOfAsync(projectId, "rhino-model"));
    }

    [Fact]
    public async Task Rhino_first_project_starts_at_concept_and_prices_the_mass()
    {
        var projectId = await CreateProjectAsync();
        await using var rhino = await ConnectorAsync(RhinoHello(projectId));

        Assert.Equal(DesignStage.Concept, (await GetProjectAsync(projectId)).DesignStage);
        Assert.False(await factory.WithDbAsync(db => db.Projects.Where(p => p.Id == projectId).Select(p => p.DesignStageSetByUser).SingleAsync()));

        await rhino.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "rhino-model", 1, R1()));
        var estimate = await GetEstimateAsync(projectId);
        Assert.Equal(18_000, estimate.GrossFloorAreaSf);
        Assert.Empty(estimate.Unpriced);
        Assert.Equal(6, estimate.ElementCount);
        Assert.Equal((DesignStage.Concept, -0.20m, 0.30m), (estimate.Range!.Stage, estimate.Range.LowPercent, estimate.Range.HighPercent));

        var expected = EstimateAggregator.Estimate(R1(), SampleLibrary.CreateContext(budget: 5_000_000m, stage: DesignStage.Concept));
        Assert.Equal(expected.TotalCost, estimate.TotalCost);

        // Reconnecting the same model is not a "first model": a stage the user picks afterwards stays.
        await PatchStageAsync(projectId, DesignStage.DesignDevelopment);
        await rhino.StopAsync();
        await using var again = await ConnectorAsync(RhinoHello(projectId));
        Assert.Equal(DesignStage.DesignDevelopment, (await GetProjectAsync(projectId)).DesignStage);
    }

    [Fact]
    public async Task Revit_first_and_user_chosen_stages_are_not_changed_by_rhino()
    {
        var revitFirst = await CreateProjectAsync();
        await using (var revit = await ConnectorAsync(RevitHello(revitFirst)))
        await using (var rhino = await ConnectorAsync(RhinoHello(revitFirst)))
            Assert.Equal(DesignStage.SchematicDesign, (await GetProjectAsync(revitFirst)).DesignStage);

        // The user explicitly kept the default stage before any model connected.
        var chosen = await CreateProjectAsync();
        await PatchStageAsync(chosen, DesignStage.SchematicDesign);
        await using (var rhino = await ConnectorAsync(RhinoHello(chosen)))
            Assert.Equal(DesignStage.SchematicDesign, (await GetProjectAsync(chosen)).DesignStage);
    }

    /// <summary>Spec 11 §11 Q2: a Rhino model and a Revit model in one project both count.</summary>
    [Fact]
    public async Task Rhino_and_revit_models_in_one_project_are_summed()
    {
        var projectId = await CreateProjectAsync();
        await using var revit = await ConnectorAsync(RevitHello(projectId));
        await revit.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "revit-model", 1, TestBuilding.Elements()));
        await using var rhino = await ConnectorAsync(RhinoHello(projectId));
        await rhino.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "rhino-model", 1, R1()));

        var estimate = await GetEstimateAsync(projectId);
        var both = TestBuilding.Elements().Concat(R1()).ToList();
        var expected = EstimateAggregator.Estimate(both, SampleLibrary.CreateContext(budget: 5_000_000m));
        Assert.Equal(expected.TotalCost, estimate.TotalCost);
        Assert.Equal(TestBuilding.Elements().Count + 6, estimate.ElementCount);
        Assert.Equal(22_000 + 18_000, estimate.GrossFloorAreaSf);
        Assert.Equal(DesignStage.SchematicDesign, estimate.Range!.Stage);

        var hosts = await factory.WithDbAsync(db => db.Models.Where(m => m.ProjectId == projectId).OrderBy(m => m.ModelKey).Select(m => m.Host).ToListAsync());
        Assert.Equal([ConnectorHosts.Revit, ConnectorHosts.Rhino], hosts);
    }

    // --- migration -----------------------------------------------------------------------------------------------

    /// <summary>Spec 03 §4: an M11 database gets <c>models.host</c> = Revit, the stage flag and the SAMPLE Mass rules.</summary>
    [Fact]
    public async Task Rhino_host_migration_upgrades_an_m11_database()
    {
        var cs = new NpgsqlConnectionStringBuilder(factory.ConnectionString) { Database = "upgrade_m11" }.ConnectionString;
        var options = new DbContextOptionsBuilder<CostLiveDbContext>().UseNpgsql(cs).UseSnakeCaseNamingConvention().Options;
        await using var db = new CostLiveDbContext(options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261104033729_AccountsAndSharing");

        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO organizations (id, name, slug, created_at) VALUES ('00000000-0000-0000-0000-00000000d001', 'Demo Firm', 'demo', now());
            INSERT INTO location_factors (id, region_code, name, factor, is_sample) VALUES ('00000000-0000-0000-0000-00000000e002', 'US-NC-CLT', 'Charlotte, NC', 0.92, true);
            INSERT INTO cost_libraries (id, organization_id, name, source, is_sample, created_at) VALUES
                ('00000000-0000-0000-0000-00000000c001', NULL, 'Sample Library 2026', 'sample', true, now());
            INSERT INTO cost_library_versions (id, cost_library_id, version, cost_index_date, source_note, is_sample, created_at) VALUES
                ('00000000-0000-0000-0000-00000000c101', '00000000-0000-0000-0000-00000000c001', 1, '2026-01-01', 'SAMPLE', true, now());
            INSERT INTO projects (id, organization_id, name, cost_library_id, cost_library_version_id, location_factor_id, design_stage, current_revision, created_at, updated_at) VALUES
                ('00000000-0000-0000-0000-00000000b001', '00000000-0000-0000-0000-00000000d001', 'Demo Building',
                 '00000000-0000-0000-0000-00000000c001', '00000000-0000-0000-0000-00000000c101', '00000000-0000-0000-0000-00000000e002', 'SchematicDesign', 0, now(), now()),
                ('00000000-0000-0000-0000-00000000b002', '00000000-0000-0000-0000-00000000d001', 'Tower DD',
                 '00000000-0000-0000-0000-00000000c001', '00000000-0000-0000-0000-00000000c101', '00000000-0000-0000-0000-00000000e002', 'DesignDevelopment', 0, now(), now());
            INSERT INTO models (id, project_id, model_key, title, revit_version) VALUES
                (gen_random_uuid(), '00000000-0000-0000-0000-00000000b001', 'old-model', 'Old.rvt', '2025');
            INSERT INTO mapping_rules (id, organization_id, project_id, cost_library_id, category, quantity_source, cost_item_code, priority, created_at) VALUES
                (11, '00000000-0000-0000-0000-00000000d001', NULL, '00000000-0000-0000-0000-00000000c001', 'OST_Floors', 'Area', 'B1010.10', 10, now());
            SELECT setval(pg_get_serial_sequence('mapping_rules', 'id'), 200);
            """);

        await migrator.MigrateAsync();

        Assert.Equal(ConnectorHosts.Revit, (await db.Models.AsNoTracking().SingleAsync()).Host);
        var flags = await db.Projects.AsNoTracking().OrderBy(p => p.Name).Select(p => new { p.Name, p.DesignStageSetByUser }).ToListAsync();
        Assert.Equal([("Demo Building", false), ("Tower DD", true)], flags.Select(f => (f.Name, f.DesignStageSetByUser)).ToList());

        var mass = await db.MappingRules.AsNoTracking().Where(r => r.TypeNameContains != null && r.TypeNameContains.StartsWith("Mass ")).OrderBy(r => r.Id).ToListAsync();
        var expected = SampleLibrary.Rules.Where(r => r.TypeNameContains?.StartsWith("Mass ") == true).ToList();
        Assert.Equal(4, expected.Count);
        Assert.Equal(
            expected.Select(r => (r.Category, r.TypeNameContains, r.CostItemCode, r.Quantity.ToString(), r.Priority)),
            mass.Select(r => (r.Category, r.TypeNameContains, r.CostItemCode, r.QuantitySource, r.Priority)));
        Assert.All(mass, r => Assert.True(r.Id > 200 && r.ProjectId is null && r.OrganizationId == DbSeeder.DemoOrgId));

        // A third host is refused by the database too.
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE models SET host = 'SketchUp'"));

        await db.Database.EnsureDeletedAsync();
    }

    // --- helpers -------------------------------------------------------------------------------------------------

    /// <summary>Spec 11 §6 test R1 as the connector sends it: the mass plus its derived elements.</summary>
    private static ElementDto[] R1()
    {
        const string id = "6f1c2a9e-0000-4000-8000-000000000001";
        ElementDto Part(string suffix, long elementId, string category, string type, double area, string? level = null,
            Dictionary<string, string>? p = null) =>
            new($"{id}{suffix}", elementId, category, "Massing", type, level, null, false, null, DesignOptionKind.Main,
                new Quantities(AreaSf: area, VolumeCf: suffix == "" ? 234_000 : 0, Count: 1), p);

        return
        [
            Part("", 900_000_001, Categories.Mass, "Massing", 18_000,
                p: new() { [ParamKeys.FloorToFloorFt] = "13", [ParamKeys.GlazingRatio] = "0.4" }),
            Part("#floor-0", 900_000_002, Categories.Floors, "Mass slab", 6_000, "Level 1"),
            Part("#floor-1", 900_000_003, Categories.Floors, "Mass slab", 6_000, "Level 2"),
            Part("#floor-2", 900_000_004, Categories.Floors, "Mass slab", 6_000, "Level 3"),
            Part("#facade", 900_000_005, Categories.Walls, "Mass facade", 7_488, p: new() { [ParamKeys.Function] = "Exterior" }),
            Part("#glazing", 900_000_006, Categories.CurtainWallPanels, "Mass glazing", 4_992),
            Part("#roof", 900_000_007, Categories.Roofs, "Mass roof", 6_000),
        ];
    }

    private static ConnectorHello RhinoHello(Guid projectId) =>
        new(projectId, "rhino-model", "Massing.3dm", SchemaVersion.Current, "0.1.0", "rhino-8.x", ConnectorHosts.Rhino);

    private static ConnectorHello RevitHello(Guid projectId) =>
        new(projectId, "revit-model", "Building.rvt", SchemaVersion.Current, "0.1.0", "2025");

    private async Task<HubConnection> ConnectorAsync(ConnectorHello hello)
    {
        var hub = factory.CreateHubConnection();
        await hub.StartAsync();
        var result = await hub.InvokeAsync<HelloResult>(HubNames.Hello, hello);
        Assert.True(result.Accepted, result.Message);
        return hub;
    }

    private Task<string> HostOfAsync(Guid projectId, string modelKey) =>
        factory.WithDbAsync(db => db.Models.Where(m => m.ProjectId == projectId && m.ModelKey == modelKey).Select(m => m.Host).SingleAsync());

    private async Task<Guid> CreateProjectAsync()
    {
        var response = await _http.PostAsJsonAsync("/api/projects",
            new CreateProject($"Rhino {Guid.NewGuid():N}", "test", ApiFactory.CharlotteFactorId, DbSeeder.SampleLibraryId, 5_000_000m),
            ContractJson.Options);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ProjectDetail>(ContractJson.Options))!.Id;
    }

    private async Task PatchStageAsync(Guid projectId, DesignStage stage)
    {
        var response = await _http.PatchAsJsonAsync($"/api/projects/{projectId}",
            new UpdateProject(null, null, null, null, null, null, null, DesignStage: stage), ContractJson.Options);
        response.EnsureSuccessStatusCode();
    }

    private async Task<ProjectDetail> GetProjectAsync(Guid projectId) =>
        (await _http.GetFromJsonAsync<ProjectDetail>($"/api/projects/{projectId}", ContractJson.Options))!;

    private async Task<EstimateDto> GetEstimateAsync(Guid projectId) =>
        (await _http.GetFromJsonAsync<EstimateDto>($"/api/projects/{projectId}/estimate", ContractJson.Options))!;
}
