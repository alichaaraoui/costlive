using System.Net;
using System.Net.Http.Json;
using CostLive.Api.Data;
using CostLive.Api.Features;
using CostLive.Api.Pricing;
using CostLive.Contracts;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using ModelSnapshot = CostLive.Contracts.ModelSnapshot;

namespace CostLive.Api.Tests;

/// <summary>LP4 v1 (spec 12 §5.1): index growth math, no database.</summary>
public sealed class MarketEscalationTests
{
    private static CostIndexValue V(string series, int year, int month, decimal value) => new() { SeriesId = series, Period = new DateOnly(year, month, 1), Value = value };

    private static readonly CostIndexValue[] Values =
    [
        V(MarketEscalation.LaborSeries, 2026, 1, 100m), V(MarketEscalation.LaborSeries, 2026, 4, 102m), V(MarketEscalation.LaborSeries, 2026, 7, 104m),
        V(MarketEscalation.MaterialSeries, 2026, 1, 200m), V(MarketEscalation.MaterialSeries, 2026, 6, 210m), V(MarketEscalation.MaterialSeries, 2026, 9, 190m),
    ];

    [Fact]
    public void Blends_labor_and_material_growth_to_the_latest_common_month()
    {
        // Through 2026-07-01 (labor's latest; materials go further): labor 104/100, materials 210/200 (June is the latest at or before July).
        var growth = MarketEscalation.Compute(Values, new DateOnly(2026, 1, 1), new DateOnly(2028, 7, 1));
        Assert.Equal(new MarketIndexGrowth(0.40m * 1.04m + 0.60m * 1.05m, new DateOnly(2026, 7, 1)), growth);
    }

    [Fact]
    public void Caps_at_the_midpoint()
    {
        var growth = MarketEscalation.Compute(Values, new DateOnly(2026, 1, 1), new DateOnly(2026, 5, 15));
        Assert.Equal(new MarketIndexGrowth(0.40m * 1.02m + 0.60m * 1.00m, new DateOnly(2026, 5, 15)), growth);
    }

    [Fact]
    public void No_value_at_or_before_the_index_date_means_no_market_data()
    {
        Assert.Null(MarketEscalation.Compute(Values, new DateOnly(2025, 6, 1), new DateOnly(2028, 7, 1)));
        Assert.Null(MarketEscalation.Compute(Values.Where(v => v.SeriesId == MarketEscalation.LaborSeries).ToList(), new DateOnly(2026, 1, 1), new DateOnly(2028, 7, 1)));
    }

    [Fact]
    public void Index_date_after_the_data_grows_by_nothing_known()
    {
        Assert.Equal(new MarketIndexGrowth(1m, new DateOnly(2026, 12, 1)), MarketEscalation.Compute(Values, new DateOnly(2026, 12, 1), new DateOnly(2028, 7, 1)));
    }
}

/// <summary>LP4 v1: metro location factors and the market escalation basis through the API (spec 03 MarketData, spec 04).</summary>
[Collection(ApiCollection.Name)]
public sealed class MarketDataApiTests(ApiFactory factory)
{
    private readonly HttpClient _http = factory.AuthedClient();

    [Fact]
    public async Task Market_data_migration_loads_reference_data()
    {
        Assert.Equal(393, await factory.WithDbAsync(db => db.LocationFactors.CountAsync(f => f.RegionCode.StartsWith("US-CBSA-"))));
        var clt = await factory.WithDbAsync(db => db.LocationFactors.AsNoTracking().SingleAsync(f => f.RegionCode == "US-CBSA-16740"));
        Assert.Equal((0.9666m, 0.9165m, 0.40m, "metro", "NC", false), (clt.Factor, clt.LaborFactor!.Value, clt.LaborShare!.Value, clt.Basis, clt.State, clt.IsSample));
        Assert.Equal("state", (await factory.WithDbAsync(db => db.LocationFactors.AsNoTracking().SingleAsync(f => f.RegionCode == "US-CBSA-20580"))).Basis);
        foreach (var series in MarketEscalation.Series)
            Assert.True(await factory.WithDbAsync(db => db.CostIndexValues.AnyAsync(v => v.SeriesId == series && v.Period == new DateOnly(2026, 1, 1))), series);
    }

    [Fact]
    public async Task Location_list_puts_samples_first_then_metros_by_state()
    {
        var factors = (await _http.GetFromJsonAsync<List<LocationFactorDto>>("/api/location-factors", ContractJson.Options))!;
        var firstMetro = factors.FindIndex(f => !f.IsSample);
        Assert.True(firstMetro > 0);
        Assert.All(factors.Take(firstMetro), f => Assert.True(f.IsSample));
        var states = factors.Skip(firstMetro).Select(f => f.State!).ToList();
        Assert.Equal(states.Order(StringComparer.Ordinal), states);
        var sf = factors.Single(f => f.RegionCode == "US-CBSA-41860");
        Assert.Equal((1.1955m, 1.4887m, "BLS OEWS May 2025"), (sf.Factor, sf.LaborFactor!.Value, sf.SourceNote));
    }

    [Fact]
    public async Task Picking_a_metro_reprices_with_its_factor()
    {
        var projectId = await CreateProjectAsync();
        await using var hub = await PushSnapshotAsync(projectId);
        var before = await GetEstimateAsync(projectId);
        var sf = await factory.WithDbAsync(db => db.LocationFactors.AsNoTracking().SingleAsync(f => f.RegionCode == "US-CBSA-41860"));

        (await PatchAsync(projectId, new UpdateProject(null, null, null, null, null, sf.Id, null))).EnsureSuccessStatusCode();

        var detail = (await _http.GetFromJsonAsync<ProjectDetail>($"/api/projects/{projectId}", ContractJson.Options))!;
        Assert.Equal(("US-CBSA-41860", 1.4887m, "metro"), (detail.LocationFactor.RegionCode, detail.LocationFactor.LaborFactor!.Value, detail.LocationFactor.Basis));
        var after = await GetEstimateAsync(projectId);
        Assert.True(after.DirectCost > before.DirectCost);
    }

    [Fact]
    public async Task Market_basis_uses_published_indexes_then_the_rate()
    {
        var projectId = await CreateProjectAsync();
        await using var hub = await PushSnapshotAsync(projectId);
        var midpoint = new DateOnly(2028, 7, 1);
        (await PatchAsync(projectId, new UpdateProject(null, null, null, null, null, null, null, EscalationMidpoint: midpoint, EscalationRate: 0.04m))).EnsureSuccessStatusCode();
        Assert.Equal(0.1032m, (await GetEstimateAsync(projectId)).Markups.Single(m => m.Name == "Escalation").Percent);   // flat: spec 02 E23

        var response = await PatchAsync(projectId, new UpdateProject(null, null, null, null, null, null, null, EscalationBasis: "market"));
        response.EnsureSuccessStatusCode();
        var detail = (await response.Content.ReadFromJsonAsync<ProjectDetail>(ContractJson.Options))!;

        var growth = await factory.WithDbAsync(db => MarketEscalation.ComputeAsync(db, new DateOnly(2026, 1, 1), midpoint, CancellationToken.None));
        Assert.NotNull(growth);
        Assert.True(growth.KnownThrough > new DateOnly(2026, 1, 1));
        Assert.Equal("market", detail.EscalationBasis);
        Assert.Equal((growth.KnownThrough, Math.Round(growth.KnownFactor - 1m, 4, MidpointRounding.AwayFromZero)),
            (detail.MarketEscalation!.KnownThrough!.Value, detail.MarketEscalation.KnownPercent!.Value));
        var expected = new Engine.Escalation(midpoint, 0.04m, growth.KnownFactor, growth.KnownThrough).PercentFrom(new DateOnly(2026, 1, 1));
        Assert.Equal(expected, (await GetEstimateAsync(projectId)).Markups.Single(m => m.Name == "Escalation").Percent);

        Assert.Equal(HttpStatusCode.BadRequest, (await PatchAsync(projectId, new UpdateProject(null, null, null, null, null, null, null, EscalationBasis: "guess"))).StatusCode);
        (await PatchAsync(projectId, new UpdateProject(null, null, null, null, null, null, null, EscalationBasis: "flat"))).EnsureSuccessStatusCode();
        Assert.Equal(0.1032m, (await GetEstimateAsync(projectId)).Markups.Single(m => m.Name == "Escalation").Percent);
    }

    private Task<HttpResponseMessage> PatchAsync(Guid projectId, UpdateProject body) =>
        _http.PatchAsJsonAsync($"/api/projects/{projectId}", body, ContractJson.Options);

    private async Task<Guid> CreateProjectAsync()
    {
        var response = await _http.PostAsJsonAsync("/api/projects",
            new CreateProject($"Test {Guid.NewGuid():N}", "test", ApiFactory.CharlotteFactorId, DbSeeder.SampleLibraryId, 5_000_000m), ContractJson.Options);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ProjectDetail>(ContractJson.Options))!.Id;
    }

    private async Task<EstimateDto> GetEstimateAsync(Guid projectId) =>
        (await _http.GetFromJsonAsync<EstimateDto>($"/api/projects/{projectId}/estimate", ContractJson.Options))!;

    private async Task<HubConnection> PushSnapshotAsync(Guid projectId)
    {
        var hub = factory.CreateHubConnection();
        await hub.StartAsync();
        var hello = await hub.InvokeAsync<HelloResult>(HubNames.Hello,
            new ConnectorHello(projectId, "model-1", "Test.rvt", SchemaVersion.Current, "test-0.1", "test"));
        Assert.True(hello.Accepted, hello.Message);
        await hub.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "model-1", 1, TestBuilding.Elements()));
        return hub;
    }
}
