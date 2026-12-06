using System.Diagnostics;
using CostLive.Contracts;

namespace CostLive.Connector.Core.Live;

/// <summary>
/// The host-independent half of one tracked document connected to the server (spec 06 §3, spec 11 §7):
/// change buffer + sequence + <see cref="LiveClient"/> + <see cref="DeltaFlusher"/>. The host's change tracker writes
/// into <see cref="Buffer"/>; everything that needs the host API goes through <see cref="ILiveHost"/>, always via
/// <see cref="ILiveHost.Post"/>. Callbacks from the client arrive on background threads.
/// </summary>
public sealed class LiveSession
{
    /// <summary>Max ids honoured from one SelectElements call (the hub caps RequestSelect at 5,000).</summary>
    public const int MaxSelect = 5_000;

    private readonly ILiveHost _host;
    private readonly IConnectorLog _log;
    private readonly SequenceCounter _sequence = new();
    private readonly LiveClient _client;
    private readonly DeltaFlusher _flusher;
    private volatile bool _stopped;

    public LiveSession(LiveSessionOptions options, ILiveHost host, IConnectorLog? log = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(host);
        Options = options;
        _host = host;
        _log = log ?? NullConnectorLog.Instance;

        _client = new LiveClient(options.HubUrl, options.ToHello(), Buffer, _sequence, BuildAndSendSnapshot, Select,
            OnRejected, ApplyHeatmap, ClearHeatmap, options.DeviceToken, _log);
        _flusher = new DeltaFlusher(_client, _log);
    }

    public LiveSessionOptions Options { get; }

    /// <summary>The coalescing buffer the host's change tracker records into.</summary>
    public ChangeBuffer Buffer { get; } = new();

    /// <summary>The underlying connection (state, readiness).</summary>
    public LiveClient Client => _client;

    public bool IsStopped => _stopped;

    /// <summary>
    /// Starts flushing and connects in the background, then sends <paramref name="initialSnapshot"/>. Call once,
    /// after extracting the first snapshot on the host's thread (and resetting the tracker cache to it).
    /// </summary>
    public void Start(IReadOnlyList<ElementDto> initialSnapshot)
    {
        ArgumentNullException.ThrowIfNull(initialSnapshot);
        if (_stopped) return;
        var ticket = _client.MarkSnapshotPending();
        _flusher.Start();
        _ = Task.Run(() => _client.StartAsync(initialSnapshot, ticket));
    }

    /// <summary>Resync button / server request: a fresh snapshot replaces everything. Any thread.</summary>
    public void RequestResync()
    {
        if (_stopped) return;
        _client.RequestSnapshot();
    }

    /// <summary>Stops flushing and closes the connection without blocking the calling (host) thread.</summary>
    public void Stop()
    {
        if (_stopped) return;
        _stopped = true;
        _flusher.Dispose();
        Buffer.Clear();
        _ = Task.Run(async () =>
        {
            try { await _client.DisposeAsync().ConfigureAwait(false); }
            catch (Exception ex) { _log.Error(ex, "Disposing the live client failed"); }
        });
        _log.Info($"Stopped tracking '{Options.ModelTitle}'");
    }

    /// <summary>Called by the client on a background thread; extraction happens on the host's thread.</summary>
    private void BuildAndSendSnapshot(long ticket)
    {
        if (_stopped) return;
        _host.Post(() =>
        {
            if (_stopped) return;

            var sw = Stopwatch.StartNew();
            var elements = _host.ExtractSnapshot();
            if (elements is null) return;
            // The snapshot supersedes everything buffered so far (deltas are paused while it's pending).
            Buffer.Clear();
            _log.Info($"Resync: extracted {elements.Count} elements in {sw.ElapsedMilliseconds} ms");

            _ = Task.Run(() => _client.SendSnapshotAsync(elements, ticket));
        });
    }

    /// <summary>SelectElements from the dashboard (spec 06 §6, spec 11 §8). Background thread → host thread.</summary>
    private void Select(long[] requested)
    {
        if (_stopped || requested.Length == 0) return;
        var wanted = requested.Distinct().Take(MaxSelect).ToArray();
        _host.Post(() =>
        {
            if (!_stopped) _host.Select(wanted);
        });
    }

    /// <summary>ApplyHeatmap from the server. Background thread → host thread.</summary>
    private void ApplyHeatmap(HeatmapDto heatmap)
    {
        if (_stopped) return;
        _host.Post(() =>
        {
            if (!_stopped) _host.ApplyHeatmap(heatmap);
        });
    }

    /// <summary>HeatmapCleared from the server. Background thread → host thread.</summary>
    private void ClearHeatmap()
    {
        if (_stopped) return;
        // Not gated on _stopped: clearing is cleanup (same as the Revit connector before the move).
        _host.Post(_host.ClearHeatmap);
    }

    private void OnRejected(string message) => _host.Post(() => _host.OnRejected(message));
}
