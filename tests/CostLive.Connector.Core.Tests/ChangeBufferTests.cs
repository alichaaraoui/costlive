using CostLive.Contracts;

namespace CostLive.Connector.Core.Tests;

public sealed class ChangeBufferTests
{
    [Fact]
    public void New_buffer_is_empty_and_swaps_out_an_empty_batch()
    {
        var b = new ChangeBuffer();
        Assert.True(b.IsEmpty);
        Assert.Equal(0, b.Count);
        var batch = b.SwapOut();
        Assert.True(batch.IsEmpty);
        Assert.Empty(batch.Counts);
    }

    [Fact]
    public void Last_change_per_key_wins()
    {
        var b = new ChangeBuffer();
        b.Upsert(TestElements.Make("a", area: 1), ChangeKind.Modified);
        b.Upsert(TestElements.Make("a", area: 2), ChangeKind.Modified);
        b.Upsert(TestElements.Make("a", area: 3), ChangeKind.Modified);

        Assert.Equal(1, b.Count);
        var batch = b.SwapOut();
        var only = Assert.Single(batch.Upserts);
        Assert.Equal(3, only.Q.AreaSf);
        Assert.Empty(batch.Removed);
    }

    [Fact]
    public void Removal_after_upsert_wins()
    {
        var b = new ChangeBuffer();
        b.Upsert(TestElements.Make("a"), ChangeKind.Modified);
        b.Remove("a", Categories.Walls);

        var batch = b.SwapOut();
        Assert.Empty(batch.Upserts);
        Assert.Equal(["a"], batch.Removed);
        Assert.Equal([new ChangeCount(ChangeKind.Removed, Categories.Walls, 1)], batch.Counts);
    }

    [Fact]
    public void Upsert_after_removal_wins_for_undo()
    {
        var b = new ChangeBuffer();
        b.Remove("a", Categories.Walls);
        b.Upsert(TestElements.Make("a", area: 7), ChangeKind.Added);

        var batch = b.SwapOut();
        Assert.Empty(batch.Removed);
        Assert.Equal(7, Assert.Single(batch.Upserts).Q.AreaSf);
        Assert.Equal([new ChangeCount(ChangeKind.Added, Categories.Walls, 1)], batch.Counts);
    }

    [Fact]
    public void Added_then_modified_stays_added_in_the_counts()
    {
        var b = new ChangeBuffer();
        b.Upsert(TestElements.Make("d", Categories.Doors), ChangeKind.Added);
        b.Upsert(TestElements.Make("d", Categories.Doors), ChangeKind.Modified);

        Assert.Equal([new ChangeCount(ChangeKind.Added, Categories.Doors, 1)], b.SwapOut().Counts);
    }

    [Fact]
    public void Removed_then_modified_becomes_modified()
    {
        var b = new ChangeBuffer();
        b.Remove("a", Categories.Walls);
        b.Upsert(TestElements.Make("a"), ChangeKind.Modified);
        Assert.Equal([new ChangeCount(ChangeKind.Modified, Categories.Walls, 1)], b.SwapOut().Counts);
    }

    [Fact]
    public void Invalid_arguments_are_rejected()
    {
        var b = new ChangeBuffer();
        Assert.Throws<ArgumentException>(() => b.Upsert(TestElements.Make("a"), ChangeKind.Removed));
        Assert.Throws<ArgumentException>(() => b.Remove("", Categories.Walls));
        Assert.True(b.IsEmpty);
    }

    [Fact]
    public void Swap_out_empties_the_buffer_and_keys_appear_once_across_lists()
    {
        var b = new ChangeBuffer();
        b.Upsert(TestElements.Make("a"), ChangeKind.Modified);
        b.Upsert(TestElements.Make("b"), ChangeKind.Modified);
        b.Remove("b", Categories.Walls);
        b.Remove("c", Categories.Windows);
        b.Upsert(TestElements.Make("d", Categories.Doors), ChangeKind.Added);

        Assert.Equal(4, b.Count);
        var batch = b.SwapOut();
        Assert.True(b.IsEmpty);
        Assert.True(b.SwapOut().IsEmpty);

        var keys = batch.Upserts.Select(u => u.Key).Concat(batch.Removed).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.Equal(["a", "d"], batch.Upserts.Select(u => u.Key).Order());
        Assert.Equal(["b", "c"], batch.Removed.Order());

        Assert.Equivalent(new[]
        {
            new ChangeCount(ChangeKind.Modified, Categories.Walls, 1),
            new ChangeCount(ChangeKind.Removed, Categories.Walls, 1),
            new ChangeCount(ChangeKind.Removed, Categories.Windows, 1),
            new ChangeCount(ChangeKind.Added, Categories.Doors, 1),
        }, batch.Counts);
    }

    [Fact]
    public void Clear_drops_everything()
    {
        var b = new ChangeBuffer();
        b.Upsert(TestElements.Make("a"), ChangeKind.Modified);
        b.Remove("b", Categories.Walls);
        b.Clear();
        Assert.True(b.IsEmpty);
        Assert.True(b.SwapOut().IsEmpty);
    }

    [Fact]
    public void Count_tracks_distinct_keys_for_the_snapshot_threshold()
    {
        var b = new ChangeBuffer();
        for (var i = 0; i < 5_001; i++) b.Upsert(TestElements.Make($"k{i}"), ChangeKind.Added);
        for (var i = 0; i < 100; i++) b.Upsert(TestElements.Make($"k{i}"), ChangeKind.Modified);
        Assert.Equal(5_001, b.Count);
    }

    [Fact]
    public async Task Concurrent_writers_and_a_swapping_reader_lose_nothing()
    {
        var b = new ChangeBuffer();
        const int writers = 8, perWriter = 5_000;
        var seen = new HashSet<string>();
        var duplicates = 0;
        using var stop = new CancellationTokenSource();

        void Drain()
        {
            foreach (var u in b.SwapOut().Upserts)
                if (!seen.Add(u.Key)) duplicates++;
        }

        var reader = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                Drain();
                await Task.Yield();
            }
        });

        await Task.WhenAll(Enumerable.Range(0, writers).Select(w => Task.Run(() =>
        {
            for (var i = 0; i < perWriter; i++) b.Upsert(TestElements.Make($"w{w}-{i}"), ChangeKind.Added);
        })));

        stop.Cancel();
        await reader;
        Drain();

        Assert.Equal(0, duplicates);
        Assert.Equal(writers * perWriter, seen.Count);
    }
}
