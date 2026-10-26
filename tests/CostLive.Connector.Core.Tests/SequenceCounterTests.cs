using System.Collections.Concurrent;

namespace CostLive.Connector.Core.Tests;

public sealed class SequenceCounterTests
{
    [Fact]
    public void Snapshot_is_one_and_deltas_follow()
    {
        var s = new SequenceCounter();
        Assert.Equal(0, s.Current);
        Assert.Equal(1, s.ResetForSnapshot());
        Assert.Equal(2, s.Next());
        Assert.Equal(3, s.Next());
        Assert.Equal(3, s.Current);
    }

    [Fact]
    public void Reset_on_snapshot_restarts_at_one()
    {
        var s = new SequenceCounter();
        s.ResetForSnapshot();
        for (var i = 0; i < 10; i++) s.Next();
        Assert.Equal(1, s.ResetForSnapshot());
        Assert.Equal(1, s.Current);
        Assert.Equal(2, s.Next());
    }

    [Fact]
    public async Task Concurrent_next_hands_out_unique_consecutive_values()
    {
        var s = new SequenceCounter();
        s.ResetForSnapshot();
        var values = new ConcurrentBag<long>();
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 1_000; i++) values.Add(s.Next());
        })));

        Assert.Equal(8_000, values.Distinct().Count());
        Assert.Equal(2, values.Min());
        Assert.Equal(8_001, values.Max());
    }
}
