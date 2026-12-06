namespace CostLive.Connector.Core.Live;

/// <summary>
/// Background timer that pushes buffered changes every 300 ms (spec 06 §5, spec 11 §7).
/// Runs on thread-pool threads and never touches the host API: the buffer already holds DTOs.
/// </summary>
public sealed class DeltaFlusher : IDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(300);

    private readonly LiveClient _client;
    private readonly IConnectorLog _log;
    private readonly Timer _timer;
    private int _busy;
    private volatile bool _disposed;

    public DeltaFlusher(LiveClient client, IConnectorLog log)
    {
        _client = client;
        _log = log;
        _timer = new Timer(_ => Tick(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public void Start() => _timer.Change(Interval, Interval);

    private void Tick()
    {
        if (_disposed || Interlocked.Exchange(ref _busy, 1) == 1) return; // previous tick still sending
        _ = RunAsync();
    }

    private async Task RunAsync()
    {
        try
        {
            await _client.FlushAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log.Error(ex, "Flush failed");
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
    }
}
