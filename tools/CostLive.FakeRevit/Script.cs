using CostLive.Contracts;

namespace CostLive.FakeRevit;

/// <summary>One model change, before it gets a sequence number. <see cref="Label"/> is "1".."8" or "reset".</summary>
public sealed record ScriptChange(
    string Label,
    string Description,
    IReadOnlyList<ElementDto> Upserts,
    IReadOnlyList<string> Removed);

/// <summary>A scripted design session the driver plays one change at a time (Demo Building or the Rhino scheme).</summary>
public interface IDriverScript
{
    ModelState State { get; }
    bool Loop { get; }
    bool IsFinished { get; }

    /// <summary>The next change (already applied to <see cref="State"/>), or null when the script is finished.</summary>
    ScriptChange? Next();
}

/// <summary>
/// The scripted design session of spec 07 §4. Each <see cref="Next"/> mutates <see cref="State"/>
/// and returns the change that was applied.
/// </summary>
public sealed class Script : IDriverScript
{
    public const int StepCount = 8;
    public const string ResetLabel = "reset";
    public const string ResetDescription = "Reset to base model";

    public static readonly IReadOnlyList<string> Descriptions =
    [
        "Added interior partition on Level 2",
        "Swapped Level 2 south facade to curtain wall",
        "Deleted 6 windows on Level 4",
        "Extended Level 3 slab by 1,200 SF",
        "Added Level 5 (copy of Level 4)",
        "Removed Level 5",
        "Changed roof to standing seam metal",
        "Added 4 SIP Panel walls on Level 1",
    ];

    private readonly IdAllocator _ids;
    private readonly IReadOnlyDictionary<string, ElementDto> _base;
    private List<string> _level5Keys = [];
    private int _next = 1; // 1..8, or 9 = reset

    public Script(ModelState state, IdAllocator ids, bool loop)
    {
        State = state;
        _ids = ids;
        Loop = loop;
        _base = state.ByKey.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
    }

    /// <summary>A script over a freshly generated Demo Building.</summary>
    public static Script ForDemoBuilding(bool loop = false)
    {
        var ids = new IdAllocator();
        return new Script(new ModelState(DemoBuilding.Generate(ids)), ids, loop);
    }

    public ModelState State { get; }
    public bool Loop { get; }
    public bool IsFinished => _next > StepCount && !Loop;

    /// <summary>The next change, or null when the script is finished (only without --loop).</summary>
    public ScriptChange? Next()
    {
        if (IsFinished) return null;

        var change = _next switch
        {
            1 => Step1(),
            2 => Step2(),
            3 => Step3(),
            4 => Step4(),
            5 => Step5(),
            6 => Step6(),
            7 => Step7(),
            8 => Step8(),
            _ => Reset(),
        };
        _next = _next > StepCount ? 1 : _next + 1;

        State.Apply(change.Upserts, change.Removed);
        return change;
    }

    private ScriptChange Change(int step, IReadOnlyList<ElementDto>? upserts = null, IReadOnlyList<string>? removed = null) =>
        new(step.ToString(System.Globalization.CultureInfo.InvariantCulture), Descriptions[step - 1], upserts ?? [], removed ?? []);

    private ScriptChange Step1() => Change(1, [DemoBuilding.Partition(2, _ids)]);

    private ScriptChange Step2()
    {
        // Revit creates the curtain grid with the wall: the host plus its 44 panels and 26 mullions (spec 07 §4).
        var wall = State.ByKey[DemoBuilding.SouthWallKey(2)];
        var curtain = wall with
        {
            FamilyName = "Curtain Wall",
            TypeName = "Ext - Storefront Curtain Wall",
            Q = wall.Q with { LengthLf = 110 },
            Params = DemoBuilding.CurtainWallParams,
            Layers = null,
        };
        return Change(2, [curtain, .. DemoBuilding.CurtainGrid(2, _ids)]);
    }

    private ScriptChange Step3()
    {
        var level4 = DemoBuilding.LevelName(4);
        var windows = State.ByKey.Values
            .Where(e => e.Category == Categories.Windows && e.Level == level4)
            .OrderBy(e => e.ElementId)
            .Take(6)
            .Select(e => e.Key)
            .ToArray();
        return Change(3, removed: windows);
    }

    private ScriptChange Step4()
    {
        var level3 = DemoBuilding.LevelName(3);
        var slab = State.ByKey.Values.Single(e => e.Category == Categories.Floors && e.Level == level3);
        return Change(4, [DemoBuilding.WithArea(slab, 12_200)]);
    }

    private ScriptChange Step5()
    {
        var floor = DemoBuilding.TypicalFloor(5, _ids);
        _level5Keys = floor.Select(e => e.Key).ToList();
        return Change(5, floor);
    }

    private ScriptChange Step6()
    {
        var removed = _level5Keys;
        _level5Keys = [];
        return Change(6, removed: removed);
    }

    private ScriptChange Step7()
    {
        var roof = State.ByKey.Values.Single(e => e.Category == Categories.Roofs);
        return Change(7, [roof with { TypeName = "Standing Seam Metal Roof", Layers = DemoBuilding.StandingSeamRoofLayers(roof.Q.AreaSf) }]);
    }

    private ScriptChange Step8() =>
        Change(8, Enumerable.Range(0, 4).Select(_ => DemoBuilding.SipWall(1, _ids)).ToArray());

    /// <summary>Everything that differs from the base model, as one delta.</summary>
    private ScriptChange Reset()
    {
        var upserts = _base.Values
            .Where(b => !State.ByKey.TryGetValue(b.Key, out var current) || !ElementEquality.AreEqual(current, b))
            .OrderBy(e => e.ElementId)
            .ToArray();
        var removed = State.ByKey.Values
            .Where(e => !_base.ContainsKey(e.Key))
            .OrderBy(e => e.ElementId)
            .Select(e => e.Key)
            .ToArray();
        return new ScriptChange(ResetLabel, ResetDescription, upserts, removed);
    }
}
