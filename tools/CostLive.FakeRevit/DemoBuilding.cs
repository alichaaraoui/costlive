using CostLive.Contracts;

namespace CostLive.FakeRevit;

/// <summary>Hands out element ids and per-slug key numbers. Keys are <c>fake-{slug}-{n}</c>.</summary>
public sealed class IdAllocator
{
    private readonly Dictionary<string, int> _slugCounters = new(StringComparer.Ordinal);

    public IdAllocator(long firstId = DemoBuilding.FirstElementId) => NextId = firstId;

    public long NextId { get; private set; }

    public (string Key, long Id) Next(string slug)
    {
        var n = _slugCounters.GetValueOrDefault(slug) + 1;
        _slugCounters[slug] = n;
        return ($"fake-{slug}-{n}", NextId++);
    }
}

/// <summary>The deterministic 4-story Demo Building of spec 07 §3 (613 elements).</summary>
public static class DemoBuilding
{
    public const long FirstElementId = 100000;
    public const string Phase = "New Construction";
    public const string RoofLevel = "Roof";
    public const int ElementCount = 613;
    public const double FloorAreaSf = 11_000;

    public static string LevelName(int level) => $"Level {level}";

    public static class Slugs
    {
        public const string Footing = "footing";
        public const string Slab = "slab";
        public const string Roof = "roof";
        public const string ExteriorWall = "ext-wall";
        public const string Partition = "partition";
        public const string ShaftWall = "shaft-wall";
        public const string SipWall = "sip-wall";
        public const string Ceiling = "ceiling";
        public const string Door = "door";
        public const string DoubleDoor = "double-door";
        public const string StorefrontDoor = "storefront-door";
        public const string Window = "window";
        public const string Column = "column";
        public const string Beam = "beam";
        public const string Stair = "stair";
        public const string Railing = "railing";
    }

    /// <summary>
    /// Key of a level's south exterior wall. Exterior walls are generated L1 south, L1 N/E/W,
    /// then N, S per level for L2–L4, then E, W per level for L2–L4.
    /// </summary>
    public static string SouthWallKey(int level) => level switch
    {
        1 => $"fake-{Slugs.ExteriorWall}-1",
        >= 2 and <= 4 => $"fake-{Slugs.ExteriorWall}-{4 + 2 * (level - 2) + 2}",
        _ => throw new ArgumentOutOfRangeException(nameof(level)),
    };

    public static List<ElementDto> Generate() => Generate(new IdAllocator());

    public static List<ElementDto> Generate(IdAllocator ids)
    {
        var b = new Builder(ids);

        for (var i = 0; i < 20; i++) b.Footing(1);
        b.Slab(1);
        for (var l = 2; l <= 4; l++) b.Slab(l);
        b.Roof();

        b.CurtainWall(1, 1540, 110);
        b.BrickWall(1, 1540);
        b.BrickWall(1, 1400);
        b.BrickWall(1, 1400);
        for (var l = 2; l <= 4; l++) { b.MetalPanelWall(l); b.MetalPanelWall(l); }
        for (var l = 2; l <= 4; l++) { b.BrickWall(l, 1400); b.BrickWall(l, 1400); }

        for (var l = 1; l <= 4; l++) for (var i = 0; i < 30; i++) b.Partition(l);
        for (var l = 1; l <= 4; l++) { b.ShaftWall(l); b.ShaftWall(l); }
        for (var i = 0; i < 3; i++) b.SipWall(4);
        for (var l = 1; l <= 4; l++) b.Ceilings(l);
        for (var l = 1; l <= 4; l++) for (var i = 0; i < 20; i++) b.SingleDoor(l);
        for (var l = 1; l <= 4; l++) { b.DoubleDoor(l); b.DoubleDoor(l); }
        for (var i = 0; i < 3; i++) b.StorefrontDoor(1);
        for (var l = 2; l <= 4; l++) for (var i = 0; i < 30; i++) b.Window(l);
        for (var l = 1; l <= 4; l++) for (var i = 0; i < 20; i++) b.Column(l);
        foreach (var level in new[] { LevelName(2), LevelName(3), LevelName(4), RoofLevel })
            for (var i = 0; i < 40; i++) b.Beam(level);
        for (var l = 1; l <= 3; l++) { b.Stair(l); b.Stair(l); }
        for (var l = 1; l <= 3; l++) { b.Railing(l); b.Railing(l); }

        return b.Elements;
    }

    /// <summary>
    /// A new typical floor modelled on Level 4 (no penthouse SIP walls): slab, 4 exterior walls,
    /// 30 partitions + 2 shaft walls, ceilings, 22 doors, 30 windows, 20 columns, 40 beams,
    /// plus the 2 stairs and 2 railings of the flight from the level below. 155 elements.
    /// </summary>
    public static List<ElementDto> TypicalFloor(int level, IdAllocator ids)
    {
        var b = new Builder(ids);
        b.Slab(level);
        b.MetalPanelWall(level);
        b.MetalPanelWall(level);
        b.BrickWall(level, 1400);
        b.BrickWall(level, 1400);
        for (var i = 0; i < 30; i++) b.Partition(level);
        b.ShaftWall(level);
        b.ShaftWall(level);
        b.Ceilings(level);
        for (var i = 0; i < 20; i++) b.SingleDoor(level);
        b.DoubleDoor(level);
        b.DoubleDoor(level);
        for (var i = 0; i < 30; i++) b.Window(level);
        for (var i = 0; i < 20; i++) b.Column(level);
        for (var i = 0; i < 40; i++) b.Beam(LevelName(level));
        b.Stair(level - 1);
        b.Stair(level - 1);
        b.Railing(level - 1);
        b.Railing(level - 1);
        return b.Elements;
    }

    public static ElementDto Partition(int level, IdAllocator ids)
    {
        var b = new Builder(ids);
        b.Partition(level);
        return b.Elements[0];
    }

    public static ElementDto SipWall(int level, IdAllocator ids)
    {
        var b = new Builder(ids);
        b.SipWall(level);
        return b.Elements[0];
    }

    private static readonly IReadOnlyDictionary<string, string> Exterior =
        new Dictionary<string, string> { [ParamKeys.Function] = "Exterior" };
    private static readonly IReadOnlyDictionary<string, string> ExteriorBasic =
        new Dictionary<string, string> { [ParamKeys.Function] = "Exterior", [ParamKeys.WallKind] = "Basic" };
    private static readonly IReadOnlyDictionary<string, string> ExteriorCurtain =
        new Dictionary<string, string> { [ParamKeys.Function] = "Exterior", [ParamKeys.WallKind] = "Curtain" };
    private static readonly IReadOnlyDictionary<string, string> Interior =
        new Dictionary<string, string> { [ParamKeys.Function] = "Interior" };
    private static readonly IReadOnlyDictionary<string, string> SingleDoorSize =
        new Dictionary<string, string> { [ParamKeys.WidthIn] = "36", [ParamKeys.HeightIn] = "84" };

    public static IReadOnlyDictionary<string, string> CurtainWallParams => ExteriorCurtain;

    private sealed class Builder(IdAllocator ids)
    {
        public List<ElementDto> Elements { get; } = [];

        private void Add(string slug, string category, string family, string type, string level,
            Quantities q, IReadOnlyDictionary<string, string>? p = null)
        {
            var (key, id) = ids.Next(slug);
            Elements.Add(new ElementDto(key, id, category, family, type, level, Phase,
                IsDemolished: false, DesignOption: null, OptionKind: DesignOptionKind.Main, q, p));
        }

        public void Footing(int l) => Add(Slugs.Footing, Categories.StructuralFoundation,
            "Footing-Rectangular", "8x8x2", LevelName(l), new Quantities(VolumeCf: 128));

        public void Slab(int l) => Add(Slugs.Slab, Categories.Floors, "Floor",
            l == 1 ? "Slab on Grade 5in" : "Concrete Slab 8in", LevelName(l), new Quantities(AreaSf: FloorAreaSf));

        public void Roof() => Add(Slugs.Roof, Categories.Roofs, "Basic Roof", "TPO Membrane Roof",
            RoofLevel, new Quantities(AreaSf: FloorAreaSf));

        public void CurtainWall(int l, double area, double length) => Add(Slugs.ExteriorWall, Categories.Walls,
            "Curtain Wall", "Ext - Storefront Curtain Wall", LevelName(l),
            new Quantities(AreaSf: area, LengthLf: length), ExteriorCurtain);

        public void BrickWall(int l, double area) => Add(Slugs.ExteriorWall, Categories.Walls,
            "Basic Wall", "Ext - Brick on CMU", LevelName(l), new Quantities(AreaSf: area),
            l == 1 ? ExteriorBasic : Exterior);

        public void MetalPanelWall(int l) => Add(Slugs.ExteriorWall, Categories.Walls,
            "Basic Wall", "Ext - Metal Panel on Stud", LevelName(l), new Quantities(AreaSf: 1540), Exterior);

        public void Partition(int l) => Add(Slugs.Partition, Categories.Walls, "Basic Wall",
            "Int - Gypsum Stud 4 7/8in", LevelName(l), new Quantities(AreaSf: 300, LengthLf: 25), Interior);

        public void ShaftWall(int l) => Add(Slugs.ShaftWall, Categories.Walls, "Basic Wall",
            "Int - CMU Shaft 8in", LevelName(l), new Quantities(AreaSf: 560), Interior);

        public void SipWall(int l) => Add(Slugs.SipWall, Categories.Walls, "Basic Wall",
            "SIP Panel 6in", LevelName(l), new Quantities(AreaSf: 200));

        public void Ceilings(int l)
        {
            Add(Slugs.Ceiling, Categories.Ceilings, "Compound Ceiling", "ACT 2x2", LevelName(l),
                new Quantities(AreaSf: 9000));
            Add(Slugs.Ceiling, Categories.Ceilings, "Compound Ceiling", "GWB Ceiling", LevelName(l),
                new Quantities(AreaSf: 1500));
        }

        public void SingleDoor(int l) => Add(Slugs.Door, Categories.Doors, "Single-Flush", "36x84",
            LevelName(l), new Quantities(Count: 1), SingleDoorSize);

        public void DoubleDoor(int l) => Add(Slugs.DoubleDoor, Categories.Doors, "Double-Flush",
            "Double 72x84", LevelName(l), new Quantities(Count: 1));

        public void StorefrontDoor(int l) => Add(Slugs.StorefrontDoor, Categories.Doors, "Storefront Door",
            "Storefront Double", LevelName(l), new Quantities(Count: 1));

        public void Window(int l) => Add(Slugs.Window, Categories.Windows, "Fixed", "48x72",
            LevelName(l), new Quantities(Count: 1));

        public void Column(int l) => Add(Slugs.Column, Categories.StructuralColumns,
            "Concrete-Rectangular-Column", "24x24", LevelName(l), new Quantities(VolumeCf: 56, LengthLf: 14));

        public void Beam(string level) => Add(Slugs.Beam, Categories.StructuralFraming,
            "Concrete-Rectangular Beam", "18x24", level, new Quantities(VolumeCf: 66, LengthLf: 22));

        public void Stair(int l) => Add(Slugs.Stair, Categories.Stairs, "Assembled Stair", "Cast-in-Place",
            LevelName(l), new Quantities(Count: 1));

        public void Railing(int l) => Add(Slugs.Railing, Categories.Railings, "Railing", "Handrail - Pipe",
            LevelName(l), new Quantities(LengthLf: 40));
    }
}
