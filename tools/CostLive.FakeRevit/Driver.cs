using System.Diagnostics;
using CostLive.Contracts;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace CostLive.FakeRevit;

/// <summary>
/// Thin SignalR layer (spec 07 §2). All pushes happen on the single <see cref="RunAsync"/> loop;
/// hub callbacks only print or raise flags for that loop.
/// </summary>
public sealed class Driver : IAsyncDisposable
{
    private static readonly TimeSpan EstimateWait = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ResyncDedupWindow = TimeSpan.FromSeconds(2);

    private readonly DriverOptions _options;
    private readonly DriverSession _session;
    private readonly HubConnection _connection;
    private readonly EstimateTracker _estimates = new();
    private readonly SemaphoreSlim _wake = new(0);
    private readonly TextWriter _out;

    private volatile bool _handshakeNeeded = true;
    private volatile bool _resyncPending;
    private long _lastResyncTicks;
    private decimal? _lastTotal;

    public Driver(DriverOptions options, TextWriter? output = null)
    {
        _options = options;
        _out = output ?? Console.Out;
        _session = options.Host == ConnectorHosts.Rhino
            ? new DriverSession(options.ProjectId, new RhinoScript(options.Loop), options.DropSeq, identity: ConnectorIdentity.Rhino)
            : new DriverSession(options.ProjectId, Script.ForDemoBuilding(options.Loop), options.DropSeq);
        var auth = new DriverAuth(options);

        _connection = new HubConnectionBuilder()
            .WithUrl(options.Server + HubNames.Path, o => o.AccessTokenProvider = () => auth.GetTokenAsync())
            .WithAutomaticReconnect(new ForeverRetryPolicy())
            .AddJsonProtocol(o => ContractJson.Configure(o.PayloadSerializerOptions))
            .Build();

        _connection.On<long[]>(HubNames.SelectElements, ids => _out.WriteLine(ConsoleFormat.SelectLine(ids)));
        _connection.On(HubNames.ResyncRequested, OnResyncRequested);
        _connection.On<EstimateDto>(HubNames.EstimateUpdated, _estimates.Update);
        _connection.On<HeatmapDto>(HubNames.ApplyHeatmap, h => _out.WriteLine(ConsoleFormat.HeatmapLine(h)));
        _connection.On(HubNames.HeatmapCleared, () => _out.WriteLine("HEATMAP cleared"));
        _connection.On<BudgetAlertDto>(HubNames.BudgetAlert, a => _out.WriteLine(ConsoleFormat.BudgetAlertLine(a)));

        _connection.Reconnecting += ex =>
        {
            _out.WriteLine($"connection lost ({ex?.Message ?? "no error"}), reconnecting…");
            return Task.CompletedTask;
        };
        _connection.Reconnected += _ =>
        {
            _out.WriteLine("reconnected");
            _handshakeNeeded = true;
            _wake.Release();
            return Task.CompletedTask;
        };
    }

    /// <summary>Runs until the script ends (--once / --burst), Ctrl+C, or a rejected Hello. Returns the exit code.</summary>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        try
        {
            await ConnectAsync(ct);
            if (!await HandshakeAsync(ct)) return 1;

            if (_options.Once) return 0;
            if (_options.Burst is { } n) { await BurstAsync(n, ct); return 0; }

            return await ScriptLoopAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return 0;
        }
        finally
        {
            await _connection.StopAsync(CancellationToken.None);
            _out.WriteLine("disconnected");
        }
    }

    private async Task ConnectAsync(CancellationToken ct)
    {
        var url = _options.Server + HubNames.Path;
        while (true)
        {
            try
            {
                await _connection.StartAsync(ct);
                _out.WriteLine($"connected to {url}");
                return;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _out.WriteLine($"cannot connect to {url} ({ex.Message}); retrying in 2 s");
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
        }
    }

    /// <summary>Hello → WatchProject → snapshot (Sequence 1). False when the server rejects the connector.</summary>
    private async Task<bool> HandshakeAsync(CancellationToken ct)
    {
        var hello = await _connection.InvokeAsync<HelloResult>(HubNames.Hello, _session.Hello(), ct);
        if (!hello.Accepted)
        {
            _out.WriteLine($"server rejected Hello (server schema v{hello.ServerSchemaVersion}): {hello.Message}");
            return false;
        }

        var estimate = await _connection.InvokeAsync<EstimateDto>(HubNames.WatchProject, _options.ProjectId, ct);
        _estimates.Update(estimate);

        _handshakeNeeded = false;
        await PushSnapshotAsync(_session.ConnectSnapshot(), "snapshot", ct);
        return true;
    }

    private async Task PushSnapshotAsync(ModelSnapshot snapshot, string label, CancellationToken ct)
    {
        var ack = await _connection.InvokeAsync<PushAck>(HubNames.PushSnapshot, snapshot, ct);
        var description = $"{snapshot.Elements.Count} elements (seq {snapshot.Sequence})";
        await PrintAckAsync(label, ack, description, ct);
    }

    private async Task ResyncAsync(CancellationToken ct)
    {
        _resyncPending = false;
        Interlocked.Exchange(ref _lastResyncTicks, Environment.TickCount64);
        await PushSnapshotAsync(_session.ResyncSnapshot(), "resync", ct);
    }

    private void OnResyncRequested()
    {
        // The gap ack (ResyncRequired) and this event usually arrive together; answer only once.
        if (Environment.TickCount64 - Interlocked.Read(ref _lastResyncTicks) < ResyncDedupWindow.TotalMilliseconds) return;
        _out.WriteLine("server requested resync");
        _resyncPending = true;
        _wake.Release();
    }

    private async Task<int> ScriptLoopAsync(CancellationToken ct)
    {
        var interval = TimeSpan.FromSeconds(_options.IntervalSeconds);
        var announcedIdle = false;

        while (true)
        {
            // Wait out the interval, answering reconnects and resync requests as they come.
            var deadline = Stopwatch.GetTimestamp() + (long)(interval.TotalSeconds * Stopwatch.Frequency);
            while (true)
            {
                if (!await HandleFlagsAsync(ct)) return 1;
                if (_session.Script.IsFinished)
                {
                    if (!announcedIdle)
                    {
                        _out.WriteLine("script finished; staying connected (Ctrl+C to exit)");
                        announcedIdle = true;
                    }
                    await _wake.WaitAsync(ct);
                    continue;
                }
                var now = Stopwatch.GetTimestamp();
                if (now >= deadline) break;
                if (!await _wake.WaitAsync(Stopwatch.GetElapsedTime(now, deadline), ct)) break;
            }

            if (!await HandleFlagsAsync(ct)) return 1;
            if (_session.NextStep() is not { } next) continue;

            try
            {
                var ack = await _connection.InvokeAsync<PushAck>(HubNames.PushDelta, next.Delta, ct);
                if (ack.ResyncRequired)
                {
                    _out.WriteLine($"step {next.Change.Label}  seq {next.Delta.Sequence} rejected: sequence gap, resyncing");
                    await ResyncAsync(ct);
                }
                else
                {
                    await PrintAckAsync(next.Change.Label, ack, next.Change.Description, ct);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // The local state already holds the change; the snapshot after reconnect carries it.
                _out.WriteLine($"step {next.Change.Label} failed: {ex.Message}");
                _handshakeNeeded = true;
            }
        }
    }

    /// <summary>Re-handshakes after a reconnect and answers resync requests. False on a rejected Hello.</summary>
    private async Task<bool> HandleFlagsAsync(CancellationToken ct)
    {
        try
        {
            if (_handshakeNeeded && _connection.State == HubConnectionState.Connected)
            {
                _resyncPending = false; // the handshake snapshot covers it
                if (!await HandshakeAsync(ct)) return false;
            }
            if (_resyncPending && !_handshakeNeeded) await ResyncAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _out.WriteLine($"resync failed: {ex.Message}");
            _handshakeNeeded = true;
        }
        return true;
    }

    private async Task BurstAsync(int count, CancellationToken ct)
    {
        var burst = new BurstGenerator(_session.State);
        var roundTrips = new List<double>(count);
        var total = Stopwatch.StartNew();
        long lastRevision = 0;

        for (var i = 0; i < count; i++)
        {
            var delta = _session.ToDelta(burst.Next());
            var start = Stopwatch.GetTimestamp();
            var ack = await _connection.InvokeAsync<PushAck>(HubNames.PushDelta, delta, ct);
            roundTrips.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            lastRevision = ack.Revision;
            if (ack.ResyncRequired) await ResyncAsync(ct);
        }
        total.Stop();

        _out.WriteLine(ConsoleFormat.BurstSummary(count, total.Elapsed.TotalSeconds, roundTrips));
        var final = await _estimates.WaitForRevisionAsync(lastRevision, EstimateWait, ct);
        if (final is not null) _out.WriteLine($"final  rev {final.Revision}  total {ConsoleFormat.Money(final.TotalCost)}");
    }

    private async Task PrintAckAsync(string label, PushAck ack, string description, CancellationToken ct)
    {
        var estimate = await _estimates.WaitForRevisionAsync(ack.Revision, EstimateWait, ct);
        decimal? total = estimate?.TotalCost;
        decimal? delta = null;
        if (estimate is not null)
        {
            if (estimate.Revision == ack.Revision && estimate.LastChange is { } change) delta = change.DeltaCost;
            else if (_lastTotal is { } previous) delta = estimate.TotalCost - previous;
            _lastTotal = estimate.TotalCost;
        }
        _out.WriteLine(ConsoleFormat.StepLine(label, ack.Revision, total, delta, description));
    }

    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync();
        _wake.Dispose();
    }

    /// <summary>Reconnect forever: immediately, then every 2 s, then every 5 s.</summary>
    private sealed class ForeverRetryPolicy : IRetryPolicy
    {
        public TimeSpan? NextRetryDelay(RetryContext retryContext) => retryContext.PreviousRetryCount switch
        {
            0 => TimeSpan.Zero,
            < 5 => TimeSpan.FromSeconds(2),
            _ => TimeSpan.FromSeconds(5),
        };
    }
}
