using CostLive.Contracts;

namespace CostLive.FakeRevit;

/// <summary>
/// Burst mode (spec 07 §6): each change scales the <c>AreaSf</c> of 1–20 random existing walls
/// by a factor in [0.9, 1.1]. Seeded, so a burst is reproducible.
/// </summary>
public sealed class BurstGenerator(ModelState state, int seed = 7)
{
    private readonly Random _random = new(seed);
    private int _count;

    public ModelState State { get; } = state;

    public ScriptChange Next()
    {
        var walls = State.ByKey.Values
            .Where(e => e.Category == Categories.Walls)
            .OrderBy(e => e.ElementId)
            .ToArray();
        var take = Math.Min(walls.Length, _random.Next(1, 21));

        // Partial Fisher–Yates: the first `take` entries become a random sample without repeats.
        for (var i = 0; i < take; i++)
        {
            var j = _random.Next(i, walls.Length);
            (walls[i], walls[j]) = (walls[j], walls[i]);
        }

        var upserts = walls.Take(take)
            .Select(w => w with { Q = w.Q with { AreaSf = Math.Round(w.Q.AreaSf * (0.9 + 0.2 * _random.NextDouble()), 2) } })
            .ToArray();

        _count++;
        var change = new ScriptChange($"burst {_count}", $"Burst {_count}: resized {take} walls", upserts, []);
        State.Apply(change.Upserts, change.Removed);
        return change;
    }
}
