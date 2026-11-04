using System.Net.Http.Json;
using CostLive.Api.Data;
using CostLive.Api.Features;
using CostLive.Contracts;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace CostLive.Api.Tests;

/// <summary>Helpers for M12 platform tests that run against any <see cref="WebApplicationFactory{Program}"/> (derived or second instance).</summary>
internal static class PlatformTestKit
{
    public static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    /// <summary>A hub connection carrying <paramref name="token"/> (default: Demo Firm's owner, M11).</summary>
    public static HubConnection HubConnection(this WebApplicationFactory<Program> factory, string? token = null)
    {
        _ = factory.Server; // start the host before minting a token from its services
        token ??= factory.TokenFor();
        return new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, HubNames.Path.TrimStart('/')), o =>
            {
                o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .AddJsonProtocol(o => ContractJson.Configure(o.PayloadSerializerOptions))
            .Build();
    }

    public static async Task<HubConnection> StartedHubAsync(this WebApplicationFactory<Program> factory, string? token = null)
    {
        var hub = factory.HubConnection(token);
        await hub.StartAsync();
        return hub;
    }

    public static async Task<HubConnection> ConnectorAsync(this WebApplicationFactory<Program> factory, Guid projectId, string? token = null)
    {
        var hub = await factory.StartedHubAsync(token);
        var hello = await hub.InvokeAsync<HelloResult>(HubNames.Hello, Hello(projectId));
        Assert.True(hello.Accepted, hello.Message);
        return hub;
    }

    public static async Task<Guid> CreateProjectAsync(HttpClient http)
    {
        var response = await http.PostAsJsonAsync("/api/projects",
            new CreateProject($"Platform {Guid.NewGuid():N}", "test", ApiFactory.CharlotteFactorId, DbSeeder.SampleLibraryId, 5_000_000m),
            ContractJson.Options);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ProjectDetail>(ContractJson.Options))!.Id;
    }

    public static async Task<EstimateDto> EstimateAsync(HttpClient http, Guid projectId) =>
        (await http.GetFromJsonAsync<EstimateDto>($"/api/projects/{projectId}/estimate", ContractJson.Options))!;

    public static ConnectorHello Hello(Guid projectId) =>
        new(projectId, "model-1", "Test.rvt", SchemaVersion.Current, "test-0.1", "test");

    public static ModelSnapshot Snapshot(Guid projectId) => new(projectId, "model-1", 1, TestBuilding.Elements());

    public static ModelDelta Delta(Guid projectId, long sequence, params ElementDto[] upserts) =>
        new(projectId, "model-1", sequence, upserts, [], null, DateTimeOffset.UtcNow);
}
