using System.Net.Http.Json;
using CostLive.Api.Data;
using CostLive.Api.Features;
using CostLive.Contracts;
using CostLive.Engine;
using Microsoft.AspNetCore.SignalR.Client;
using ModelSnapshot = CostLive.Contracts.ModelSnapshot;

namespace CostLive.Api.Tests;

/// <summary>Spec 04 §3, spec 02 §18: <c>GET /api/projects/{id}/systems</c> prices the live model as other structural systems.</summary>
[Collection(ApiCollection.Name)]
public sealed class SystemComparisonApiTests(ApiFactory factory)
{
    private readonly HttpClient _http = factory.AuthedClient();

    [Fact]
    public async Task Systems_price_the_live_model_like_the_engine()
    {
        var response = await _http.PostAsJsonAsync("/api/projects",
            new CreateProject($"Systems {Guid.NewGuid():N}", "office", ApiFactory.CharlotteFactorId, DbSeeder.SampleLibraryId, 5_000_000m),
            ContractJson.Options);
        response.EnsureSuccessStatusCode();
        var projectId = (await response.Content.ReadFromJsonAsync<ProjectDetail>(ContractJson.Options))!.Id;

        await using var hub = factory.CreateHubConnection();
        await hub.StartAsync();
        var hello = await hub.InvokeAsync<HelloResult>(HubNames.Hello,
            new ConnectorHello(projectId, "systems-model", "Building.rvt", SchemaVersion.Current, "0.1.0", "2025"));
        Assert.True(hello.Accepted, hello.Message);
        await hub.InvokeAsync<PushAck>(HubNames.PushSnapshot, new ModelSnapshot(projectId, "systems-model", 1, TestBuilding.Elements()));

        var systems = (await _http.GetFromJsonAsync<SystemComparisonDto>($"/api/projects/{projectId}/systems", ContractJson.Options))!;

        var pricer = new ElementPricer(SampleLibrary.CreateContext(budget: 5_000_000m));
        var expected = StructuralSystems.Compare(TestBuilding.Elements().Select(pricer.Price).OfType<PricedElement>(), pricer);
        Assert.Equal(11_000, systems.SupportedAreaSf);
        Assert.Equal(StructuralSystems.ConcreteFlatPlate, systems.ModelledSystem);
        Assert.Equal(expected.ModelledTotal, systems.ModelledTotal);
        Assert.Equal(expected.Systems.Select(s => (s.Code, s.TotalCost, s.CarbonKgCo2e)),
                     systems.Systems.Select(s => (s.Code, s.TotalCost, s.CarbonKgCo2e)));
        Assert.Equal(4, systems.Systems.Count);
    }
}
