using CostLive.Contracts;

namespace CostLive.FakeRevit;

/// <summary>
/// The Rhino massing session of spec 07 §7: grow the R1 mass by one floor, raise its glazing ratio, then lower it
/// again. A mass edit upserts the mass and its derived elements; derived keys that disappear go in <c>Removed</c>.
/// </summary>
public sealed class RhinoScript : IDriverScript
{
    public const int StepCount = 3;

    public static readonly IReadOnlyList<string> Descriptions =
    [
        "Raised the mass to 4 floors (52 ft)",
        "Changed glazing ratio to 50%",
        "Lowered the mass to 3 floors (39 ft)",
    ];

    private readonly IReadOnlyDictionary<string, ElementDto> _base;
    private BoxMass _mass = RhinoScheme.R1;
    private int _next = 1; // 1..3, or 4 = reset

    public RhinoScript(bool loop = false)
    {
        State = new ModelState(RhinoScheme.Generate());
        Loop = loop;
        _base = State.ByKey.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
    }

    public ModelState State { get; }
    public bool Loop { get; }
    public bool IsFinished => _next > StepCount && !Loop;

    public ScriptChange? Next()
    {
        if (IsFinished) return null;

        var change = _next switch
        {
            1 => Edit(1, _mass with { HeightFt = 52 }),
            2 => Edit(2, _mass with { GlazingRatio = 0.5 }),
            3 => Edit(3, _mass with { HeightFt = 39 }),
            _ => Reset(),
        };
        _next = _next > StepCount ? 1 : _next + 1;

        State.Apply(change.Upserts, change.Removed);
        return change;
    }

    /// <summary>Re-decomposes the mass; keys of the old decomposition that are gone are removed.</summary>
    private ScriptChange Edit(int step, BoxMass mass)
    {
        var before = RhinoScheme.Mass(_mass).Select(e => e.Key).ToHashSet(StringComparer.Ordinal);
        _mass = mass;
        var upserts = RhinoScheme.Mass(mass);
        var removed = before.Except(upserts.Select(e => e.Key)).Order(StringComparer.Ordinal).ToArray();
        return new ScriptChange(step.ToString(System.Globalization.CultureInfo.InvariantCulture), Descriptions[step - 1], upserts, removed);
    }

    /// <summary>Back to the base scheme (glazing 0.40) as one delta, then the script starts again.</summary>
    private ScriptChange Reset()
    {
        _mass = RhinoScheme.R1;
        var upserts = _base.Values
            .Where(b => !State.ByKey.TryGetValue(b.Key, out var current) || !ElementEquality.AreEqual(current, b))
            .ToArray();
        var removed = State.ByKey.Keys.Where(k => !_base.ContainsKey(k)).Order(StringComparer.Ordinal).ToArray();
        return new ScriptChange(Script.ResetLabel, Script.ResetDescription, upserts, removed);
    }
}
