using CostLive.Api.Auth;
using CostLive.Api.Data;
using CostLive.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace CostLive.Api.Tests;

/// <summary>API host against a throwaway Postgres container. Shared by all tests; each test works in its own project.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly Guid CharlotteFactorId = Guid.Parse("00000000-0000-0000-0000-00000000e002");

    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public Task InitializeAsync() => _db.StartAsync();

    /// <summary>The test container's connection string (for tests that need their own database on it).</summary>
    public string ConnectionString => _db.GetConnectionString();

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _db.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Db", _db.GetConnectionString());
        builder.UseSetting("Live:BroadcastIntervalMs", "0");
    }

    /// <summary>A hub connection signed in as <paramref name="token"/> (default: Demo Firm's owner).</summary>
    public HubConnection CreateHubConnection(string? token = null)
    {
        token ??= this.TokenFor();
        return new HubConnectionBuilder()
            .WithUrl(new Uri(Server.BaseAddress, HubNames.Path.TrimStart('/')), o =>
            {
                o.HttpMessageHandlerFactory = _ => Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .AddJsonProtocol(o => ContractJson.Configure(o.PayloadSerializerOptions))
            .Build();
    }

    /// <summary>Runs <paramref name="query"/> on the owner connection (no RLS), like the seeder and migrations.</summary>
    public async Task<T> WithDbAsync<T>(Func<CostLiveDbContext, Task<T>> query)
    {
        await using var db = Services.GetRequiredService<SystemDb>().Create();
        return await query(db);
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
