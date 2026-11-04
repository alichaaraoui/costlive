using CostLive.Api.Live;

namespace CostLive.Api.Platform;

/// <summary>
/// Graceful shutdown (spec 08 §9). Container Apps sends SIGTERM and waits <c>Shutdown:TimeoutSeconds</c>:
/// 1. <see cref="StoppingAsync"/> (before the server stops): readiness turns unhealthy and every coalesced
///    <c>EstimateUpdated</c> still waiting for its window is sent now, while dashboards are still connected.
/// 2. Kestrel drains in-flight requests and closes hub connections (connectors reconnect and resync).
/// 3. <see cref="StoppedAsync"/>: project leases are released so another instance can take them at once
///    instead of waiting for the TTL. Released last so no in-flight push here overlaps a new owner.
/// </summary>
public sealed class ShutdownCoordinator(
    BroadcastCoalescer broadcaster,
    IProjectOwnership ownership,
    ILogger<ShutdownCoordinator> log) : IHostedLifecycleService
{
    private volatile bool _stopping;

    public bool Stopping => _stopping;

    public async Task StoppingAsync(CancellationToken cancellationToken)
    {
        _stopping = true;
        try
        {
            var sent = await broadcaster.FlushAllAsync().WaitAsync(cancellationToken);
            log.LogInformation("Shutdown: flushed {Count} pending estimate broadcast(s)", sent);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Shutdown: flushing pending broadcasts failed");
        }
    }

    public async Task StoppedAsync(CancellationToken cancellationToken)
    {
        try
        {
            await ownership.ReleaseAllAsync().WaitAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Shutdown: releasing project leases failed");
        }
    }

    public Task StartingAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
