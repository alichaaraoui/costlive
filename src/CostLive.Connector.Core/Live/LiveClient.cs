using System.Diagnostics;
using CostLive.Contracts;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace CostLive.Connector.Core.Live;

/// <summary>
/// SignalR connection to <c>/hubs/live</c> (spec 04 §3, spec 06 §3/§5, spec 11 §7), shared by the Revit and Rhino
/// connectors. Runs entirely on background threads and never touches a host API: snapshots are requested through a
/// callback that the session marshals onto the host's thread, and server events are handed to callbacks the same way.
/// </summary>
public sealed class LiveClient : IAsyncDisposable
{
    /// <summary>Above this many buffered changes a snapshot is cheaper than a delta (spec 06 §5).</summary>
    public const int SnapshotThreshold = 5_000;

    private readonly HubConnection _connection;
    private readonly ConnectorHello _hello;
    private readonly ChangeBuffer _buffer;
    private readonly SequenceCounter _sequence;
    private readonly Action<long> _requestSnapshot;
    private readonly Action<long[]> _onSelect;
    private readonly Action<string> _onRejected;
    private readonly IConnectorLog _log;

    // Serialises every hub push so sequences go out in order.
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    // Makes "mark snapshot pending" atomic with the flusher's "check ready + swap out buffer".
    private readonly object _gate = new();
    private readonly CancellationTokenSource _stop = new();

    private long _latestSnapshotTicket;
    private long _sentSnapshotTicket;
    private volatile bool _helloAccepted;
    private volatile bool _rejected;
    private volatile bool _stopping;

    public LiveClient(
        string hubUrl,
        ConnectorHello hello,
        ChangeBuffer buffer,
        SequenceCounter sequence,
        Action<long> requestSnapshot,
        Action<long[]> onSelect,
        Action<string> onRejected,
        Action<HeatmapDto>? onHeatmap = null,
        Action? onHeatmapCleared = null,
        string? accessToken = null,
        IConnectorLog? log = null)
    {
        _log = log ?? NullConnectorLog.Instance;
        _hello = hello;
        _buffer = buffer;
        _sequence = sequence;
        _requestSnapshot = requestSnapshot;
        _onSelect = onSelect;
        _onRejected = onRejected;

        _connection = new HubConnectionBuilder()
            // M11: the device token travels as the access token (spec 06 §8, spec 04 §6).
            .WithUrl(hubUrl, o => o.AccessTokenProvider = () => Task.FromResult(accessToken))
            .WithAutomaticReconnect(new ForeverRetryPolicy())
            .AddJsonProtocol(o => ContractJson.Configure(o.PayloadSerializerOptions))
            .Build();
        _connection.ServerTimeout = TimeSpan.FromSeconds(60);
        _connection.KeepAliveInterval = TimeSpan.FromSeconds(15);

        _connection.On<long[]>(HubNames.SelectElements, ids =>
        {
            try { _onSelect(ids ?? []); }
            catch (Exception ex) { _log.Error(ex, "SelectElements handler failed"); }
        });
        // Heatmap and budget events (spec 06 §12): handlers only hand off to the session, which marshals onto the host's thread.
        _connection.On<HeatmapDto>(HubNames.ApplyHeatmap, heatmap =>
        {
            try { onHeatmap?.Invoke(heatmap); }
            catch (Exception ex) { _log.Error(ex, "ApplyHeatmap handler failed"); }
        });
        _connection.On(HubNames.HeatmapCleared, () =>
        {
            try { onHeatmapCleared?.Invoke(); }
            catch (Exception ex) { _log.Error(ex, "HeatmapCleared handler failed"); }
        });
        _connection.On<BudgetAlertDto>(HubNames.BudgetAlert, alert =>
            _log.Info($"Budget alert: {alert.Status} at revision {alert.Revision}, total {alert.TotalCost:N2} vs budget {alert.Budget:N2}"));
        _connection.On(HubNames.ResyncRequested, () =>
        {
            _log.Info("Server requested a resync");
            RequestSnapshot();
        });
        _connection.Reconnecting += ex =>
        {
            _helloAccepted = false;
            _log.Warn($"Connection lost, reconnecting: {ex?.Message}");
            return Task.CompletedTask;
        };
        _connection.Reconnected += id =>
        {
            _log.Info($"Reconnected ({id}); sending a fresh snapshot");
            RequestSnapshot();
            return Task.CompletedTask;
        };
        _connection.Closed += ex =>
        {
            _helloAccepted = false;
            if (_stopping || _rejected) return Task.CompletedTask;
            _log.Warn($"Connection closed: {ex?.Message}; connecting again");
            _ = Task.Run(async () =>
            {
                if (await ConnectLoopAsync()) RequestSnapshot();
            });
            return Task.CompletedTask;
        };
    }

    /// <summary>The Hello this client sends before every snapshot.</summary>
    public ConnectorHello Hello => _hello;

    public HubConnectionState State => _connection.State;

    /// <summary>True when deltas may be pushed: connected, Hello accepted, and no snapshot outstanding.</summary>
    public bool IsReady
    {
        get
        {
            lock (_gate) return IsReadyCore;
        }
    }

    private bool IsReadyCore =>
        !_stopping && !_rejected && _helloAccepted
        && _connection.State == HubConnectionState.Connected
        && _sentSnapshotTicket >= _latestSnapshotTicket;

    /// <summary>
    /// Marks that a snapshot supersedes everything buffered; deltas stop until it is sent.
    /// Returns the ticket to pass to <see cref="SendSnapshotAsync"/>. Any thread.
    /// </summary>
    public long MarkSnapshotPending()
    {
        lock (_gate) return ++_latestSnapshotTicket;
    }

    /// <summary>Marks a snapshot pending and asks the session to build it on the host's thread.</summary>
    public void RequestSnapshot()
    {
        if (_stopping || _rejected) return;
        var ticket = MarkSnapshotPending();
        try { _requestSnapshot(ticket); }
        catch (Exception ex) { _log.Error(ex, "Requesting a snapshot failed"); }
    }

    /// <summary>Connects (retrying until stopped), then sends the initial snapshot. Background thread.</summary>
    public async Task StartAsync(IReadOnlyList<ElementDto> initialSnapshot, long ticket)
    {
        try
        {
            if (!await ConnectLoopAsync()) return;

            bool stale;
            lock (_gate) stale = ticket < _latestSnapshotTicket;
            if (stale) RequestSnapshot(); // a resync was asked for while connecting: send a fresh one
            else await SendSnapshotAsync(initialSnapshot, ticket);
        }
        catch (Exception ex)
        {
            _log.Error(ex, "Starting the live connection failed");
        }
    }

    /// <summary>Hello → PushSnapshot (sequence reset to 1). Background thread; never throws.</summary>
    public async Task SendSnapshotAsync(IReadOnlyList<ElementDto> elements, long ticket)
    {
        await _sendLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_stopping || _rejected) return;
            lock (_gate)
            {
                if (ticket < _latestSnapshotTicket)
                {
                    // A newer snapshot is already on its way; this one is stale.
                    _log.Info($"Skipping stale snapshot (ticket {ticket} < {_latestSnapshotTicket})");
                    return;
                }
            }
            if (_connection.State != HubConnectionState.Connected)
            {
                _log.Warn("Snapshot not sent: not connected (a new one follows the reconnect)");
                return;
            }

            var sw = Stopwatch.StartNew();
            var hello = await _connection.InvokeAsync<HelloResult>(HubNames.Hello, _hello, _stop.Token).ConfigureAwait(false);
            if (!hello.Accepted)
            {
                _rejected = true;
                var message = hello.Message ?? $"The server (schema {hello.ServerSchemaVersion}) rejected this connector (schema {_hello.SchemaVersion}).";
                _log.Error($"Hello rejected: {message}");
                _onRejected(message);
                return;
            }
            _helloAccepted = true;

            var snapshot = new ModelSnapshot(_hello.ProjectId, _hello.ModelKey, _sequence.ResetForSnapshot(), elements);
            var ack = await _connection.InvokeAsync<PushAck>(HubNames.PushSnapshot, snapshot, _stop.Token).ConfigureAwait(false);
            lock (_gate) _sentSnapshotTicket = Math.Max(_sentSnapshotTicket, ticket);
            _log.Info($"Snapshot sent: {elements.Count} elements, revision {ack.Revision}, {sw.ElapsedMilliseconds} ms");
        }
        catch (OperationCanceledException) when (_stopping)
        {
        }
        catch (Exception ex)
        {
            _log.Error(ex, "Sending snapshot failed");
            RetrySnapshotLater();
        }
        finally
        {
            _sendLock.Release();
        }
    }

    /// <summary>Called by <see cref="DeltaFlusher"/> every tick. Background thread; never throws.</summary>
    public async Task FlushAsync()
    {
        if (!IsReady || _buffer.IsEmpty) return;
        if (!await _sendLock.WaitAsync(0).ConfigureAwait(false)) return; // a push is in flight; next tick

        try
        {
            ChangeBatch batch;
            bool tooBig;
            lock (_gate)
            {
                if (!IsReadyCore) return;
                tooBig = _buffer.Count > SnapshotThreshold;
                batch = tooBig ? ChangeBatch.Empty : _buffer.SwapOut();
            }

            if (tooBig)
            {
                _log.Info($"More than {SnapshotThreshold} buffered changes; sending a snapshot instead");
                RequestSnapshot();
                return;
            }
            if (batch.IsEmpty) return;

            var delta = new ModelDelta(
                _hello.ProjectId,
                _hello.ModelKey,
                _sequence.Next(),
                batch.Upserts,
                batch.Removed,
                DeltaDescriber.Describe(batch.Counts),
                DateTimeOffset.UtcNow);

            var ack = await _connection.InvokeAsync<PushAck>(HubNames.PushDelta, delta, _stop.Token).ConfigureAwait(false);
            if (ack.ResyncRequired)
            {
                _log.Warn($"Server asked for a resync after delta {delta.Sequence}");
                RequestSnapshot();
            }
        }
        catch (OperationCanceledException) when (_stopping)
        {
        }
        catch (Exception ex)
        {
            // The batch is lost; a snapshot (now or after the reconnect) supersedes it.
            _log.Error(ex, "Sending delta failed");
            RequestSnapshot();
        }
        finally
        {
            _sendLock.Release();
        }
    }

    public async Task StopAsync()
    {
        if (_stopping) return;
        _stopping = true;
        try
        {
            _stop.Cancel();
            await _connection.StopAsync().ConfigureAwait(false);
            _log.Info("Disconnected");
        }
        catch (Exception ex)
        {
            _log.Error(ex, "Stopping the connection failed");
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        await _connection.DisposeAsync().ConfigureAwait(false);
        _stop.Dispose();
    }

    /// <summary>Initial connect (automatic reconnect only covers drops after a successful start).</summary>
    private async Task<bool> ConnectLoopAsync()
    {
        var delay = TimeSpan.FromSeconds(2);
        while (!_stopping)
        {
            try
            {
                if (_connection.State == HubConnectionState.Disconnected)
                {
                    await _connection.StartAsync(_stop.Token).ConfigureAwait(false);
                    _log.Info($"Connected to {_hello.ProjectId} as model '{_hello.ModelTitle}'");
                }
                return _connection.State == HubConnectionState.Connected;
            }
            catch (OperationCanceledException) when (_stopping)
            {
                return false;
            }
            catch (System.Net.Http.HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                // Missing, unknown or revoked device token: retrying won't help until the config changes.
                _rejected = true;
                const string message = "CostLive refused this connector's device token. Create one in CostLive → Settings → Devices and paste it into connector.json (\"deviceToken\").";
                _log.Error(message);
                _onRejected(message);
                return false;
            }
            catch (Exception ex)
            {
                _log.Warn($"Connect failed ({ex.Message}); retrying in {delay.TotalSeconds:0} s");
            }

            try { await Task.Delay(delay, _stop.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { return false; }
            delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 30));
        }
        return false;
    }

    private void RetrySnapshotLater()
    {
        if (_stopping || _rejected || _connection.State != HubConnectionState.Connected) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(5), _stop.Token).ConfigureAwait(false);
                RequestSnapshot();
            }
            catch (OperationCanceledException)
            {
            }
        });
    }

    /// <summary>Reconnect forever: 0, 2, 5, 10 s, then every 10 s (the API may be restarted).</summary>
    private sealed class ForeverRetryPolicy : IRetryPolicy
    {
        private static readonly TimeSpan[] Delays =
            [TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)];

        public TimeSpan? NextRetryDelay(RetryContext retryContext) =>
            Delays[(int)Math.Min(retryContext.PreviousRetryCount, Delays.Length - 1)];
    }
}
