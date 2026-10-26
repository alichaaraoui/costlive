using CostLive.Connector.Revit.Live;
using CostLive.Connector.Revit.Logging;

namespace CostLive.Connector.Revit.Tracking;

/// <summary>
/// Background timer that pushes buffered changes every 300 ms (spec 06 §5).
/// Runs on thread-pool threads and never touches the Revit API: the buffer already holds DTOs.
/// </summary>
public sealed class DeltaFlusher : IDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(300);

    private readonly LiveClient _client;
    private readonly Timer _timer;
    private int _busy;
    private volatile bool _disposed;

    public DeltaFlusher(LiveClient client)
    {
        _client = client;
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
            FileLog.Error(ex, "Flush failed");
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
