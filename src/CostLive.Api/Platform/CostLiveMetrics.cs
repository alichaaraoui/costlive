using System.Diagnostics;
using System.Diagnostics.Metrics;
using CostLive.Api.Live;

namespace CostLive.Api.Platform;

/// <summary>Custom metrics on meter <c>CostLive.Api</c> and the activity source for CostLive spans (spec 08 §8).</summary>
public sealed class CostLiveMetrics
{
    public const string MeterName = "CostLive.Api";
    public static readonly ActivitySource ActivitySource = new(MeterName);

    private readonly Counter<long> _deltas;
    private readonly Counter<long> _snapshots;
    private readonly Histogram<double> _pricing;
    private readonly Histogram<double> _broadcastLag;

    public CostLiveMetrics(IMeterFactory meterFactory, ConnectionRegistry registry)
    {
        var meter = meterFactory.Create(MeterName);
        _deltas = meter.CreateCounter<long>("costlive.deltas.applied", "{delta}",
            "Model deltas applied (rate = deltas per second)");
        _snapshots = meter.CreateCounter<long>("costlive.snapshots.applied", "{snapshot}", "Model snapshots applied");
        _pricing = meter.CreateHistogram<double>("costlive.pricing.duration", "ms",
            "Time to apply a push or pricing change: re-price, aggregate and persist, excluding broadcast coalescing",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [5, 10, 25, 50, 100, 150, 250, 500, 1000, 3000, 10000] });
        _broadcastLag = meter.CreateHistogram<double>("costlive.broadcast.lag", "ms",
            "From estimate computed to EstimateUpdated handed to SignalR (includes coalescing delay)",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [1, 5, 10, 25, 50, 100, 250, 500, 1000, 5000] });
        meter.CreateObservableUpDownCounter("costlive.connectors.connected", () => (long)registry.ConnectorCount,
            "{connector}", "Connector connections with an accepted Hello on this instance");
    }

    public void DeltaApplied(string outcome, double milliseconds)
    {
        var tag = new KeyValuePair<string, object?>("outcome", outcome);
        _deltas.Add(1, tag);
        _pricing.Record(milliseconds, new KeyValuePair<string, object?>("kind", "delta"), tag);
    }

    public void SnapshotApplied(string outcome, double milliseconds)
    {
        var tag = new KeyValuePair<string, object?>("outcome", outcome);
        _snapshots.Add(1, tag);
        _pricing.Record(milliseconds, new KeyValuePair<string, object?>("kind", "snapshot"), tag);
    }

    public void BroadcastLag(double milliseconds) => _broadcastLag.Record(Math.Max(0, milliseconds));
}
