using CostLive.Contracts;

namespace CostLive.FakeRevit;

/// <summary>Latest estimate seen (from WatchProject or EstimateUpdated); lets the driver wait for a revision.</summary>
public sealed class EstimateTracker
{
    private readonly object _gate = new();
    private readonly List<(long Revision, TaskCompletionSource<EstimateDto> Tcs)> _waiters = [];

    public EstimateDto? Latest { get; private set; }

    public void Update(EstimateDto estimate)
    {
        List<TaskCompletionSource<EstimateDto>> ready;
        lock (_gate)
        {
            if (Latest is not null && estimate.Revision < Latest.Revision) return;
            Latest = estimate;
            ready = _waiters.Where(w => w.Revision <= estimate.Revision).Select(w => w.Tcs).ToList();
            _waiters.RemoveAll(w => w.Revision <= estimate.Revision);
        }
        foreach (var tcs in ready) tcs.TrySetResult(estimate);
    }

    /// <summary>The first estimate with <c>Revision &gt;= revision</c>, or null after the timeout.</summary>
    public async Task<EstimateDto?> WaitForRevisionAsync(long revision, TimeSpan timeout, CancellationToken ct)
    {
        TaskCompletionSource<EstimateDto> tcs;
        lock (_gate)
        {
            if (Latest is not null && Latest.Revision >= revision) return Latest;
            tcs = new TaskCompletionSource<EstimateDto>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add((revision, tcs));
        }
        try
        {
            return await tcs.Task.WaitAsync(timeout, ct);
        }
        catch (TimeoutException)
        {
            lock (_gate) _waiters.RemoveAll(w => w.Tcs == tcs);
            return null;
        }
    }
}
