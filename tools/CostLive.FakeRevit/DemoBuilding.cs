using System.Globalization;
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

/// <summary>
/// The deterministic 4-story Demo Building of spec 07 §3 (759 elements). The M3 shell (the first 613 ids) is generated
/// first and keeps its ids; the M9 additions (curtain panels and mullions, the "East Facade" option, rooms, gross
/// areas, fixtures, casework, equipment, site) follow.
/// </summary>
public static class DemoBuilding
{
    public const long FirstElementId = 100000;
    public const string Phase = "New Construction";
    public const string RoofLevel = "Roof";
    public const int ElementCount = 759;
    public const int ShellElementCount = 613;
    public const double FloorAreaSf = 11_000;

    public const string OptionSet = "East Facade";
    public const string PrimaryOption = "Brick";
    public const string SecondaryOption = "Metal Panel";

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
        public const string CurtainPanel = "cw-panel";
        public const string Mullion = "mullion";
        public const string OptionWall = "option-wall";
        public const string Room = "room";
        public const string Area = "area";
        public const string Fixture = "fixture";
        public const string Casework = "casework";
        public const string Equipment = "equipment";
        public const string Generic = "generic";
        public const string Toposolid = "toposolid";
    }

    /// <summary>Compound layer material names (Revit default-style), matched by the sample layer rules (spec 02 appendix B).</summary>
    public static class Materials
    {
        public const string Brick = "Masonry - Brick";
        public const string Cmu = "Masonry - Concrete Masonry Units";
        public const string AirBarrier = "Air Barrier - Fluid Applied";
        public const string RigidInsulation = "Insulation - Rigid Polyiso";
        public const string MetalPanel = "Metal Panel - Insulated";
        public const string MetalStud = "Metal - Stud Layer";
        public const string Gypsum = "Gypsum Wall Board";
        public const string Sip = "SIP - Structural Insulated Panel";
        public const string Concrete = "Concrete - Cast-in-Place Concrete";
        public const string VaporRetarder = "Vapor Retarder";
        public const string Tpo = "Roofing - TPO";
        public const string StandingSeam = "Roofing - Standing Seam Metal";
        public const string MetalDeck = "Metal - Deck";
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

    /// <summary>Key of a level's east exterior wall (L2–L4): the primary "Brick" option of <see cref="OptionSet"/>.</summary>
    public static string EastWallKey(int level) => level switch
    {
        >= 2 and <= 4 => $"fake-{Slugs.ExteriorWall}-{10 + 2 * (level - 2) + 1}",
        _ => throw new ArgumentOutOfRangeException(nameof(level)),
    };

    public static List<ElementDto> Generate() => Generate(new IdAllocator());

    public static List<ElementDto> Generate(IdAllocator ids)
    {
        var b = new Builder(ids);

        // --- M3 shell (ids 100000–100612, unchanged) ---
        for (var i = 0; i < 20; i++) b.Footing(1);
        b.Slab(1);
        for (var l = 2; l <= 4; l++) b.Slab(l);
        b.Roof();

        b.CurtainWall(1, 1540, 110);
        b.BrickWall(1, 1540);
        b.BrickWall(1, 1400);
        b.BrickWall(1, 1400);
        for (var l = 2; l <= 4; l++) { b.MetalPanelWall(l); b.MetalPanelWall(l); }
        for (var l = 2; l <= 4; l++) { b.BrickWall(l, 1400, eastOption: true); b.BrickWall(l, 1400); }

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

        // --- M9 additions (ids 100613–100758) ---
        b.CurtainGrid(1);
        for (var l = 2; l <= 4; l++) b.MetalPanelOptionWall(l);
        for (var l = 1; l <= 4; l++) b.FitOut(l);
        b.Site();

        return b.Elements;
    }

    /// <summary>
    /// A new typical floor modelled on Level 4 (no penthouse SIP walls, no design option): slab, 4 exterior walls,
    /// 30 partitions + 2 shaft walls, ceilings, 22 doors, 30 windows, 20 columns, 40 beams, the 2 stairs and 2 railings
    /// of the flight from the level below, plus the office fit-out (4 rooms, gross area, 9 fixtures, 5 cabinets,
    /// 1 equipment item). 175 elements.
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
        b.FitOut(level);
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

    /// <summary>The 44 glazed panels and 26 mullions of a 110 × 14 ft curtain wall on <paramref name="level"/>.</summary>
    public static List<ElementDto> CurtainGrid(int level, IdAllocator ids)
    {
        var b = new Builder(ids);
        b.CurtainGrid(level);
        return b.Elements;
    }

    /// <summary>The element with a new area; its layers follow (spec 01 §7.1: layer area = element area).</summary>
    public static ElementDto WithArea(ElementDto e, double areaSf) => e with
    {
        Q = e.Q with { AreaSf = areaSf },
        Layers = e.Layers?.Select(l => l with { AreaSf = areaSf, VolumeCf = areaSf * l.ThicknessFt }).ToArray(),
    };

    /// <summary>Layers of a standing seam metal roof over <paramref name="areaSf"/> (script step 7).</summary>
    public static IReadOnlyList<LayerDto> StandingSeamRoofLayers(double areaSf) => Layers(areaSf,
        (LayerFunctions.Finish1, Materials.StandingSeam, 0.0417),
        (LayerFunctions.Insulation, Materials.RigidInsulation, 0.3333),
        (LayerFunctions.StructuralDeck, Materials.MetalDeck, 0.125));

    private static IReadOnlyList<LayerDto> Layers(double areaSf, params (string Function, string Material, double ThicknessFt)[] layers) =>
        layers.Select(l =>
        {
            var t = l.Function == LayerFunctions.Membrane ? 0 : l.ThicknessFt;
            return new LayerDto(l.Function, l.Material, t, areaSf, areaSf * t);
        }).ToArray();

    private static IReadOnlyList<LayerDto> BrickOnCmuLayers(double a) => Layers(a,
        (LayerFunctions.Finish1, Materials.Brick, 0.3),
        (LayerFunctions.Membrane, Materials.AirBarrier, 0),
        (LayerFunctions.Insulation, Materials.RigidInsulation, 0.1667),
        (LayerFunctions.Structure, Materials.Cmu, 0.6667));

    private static IReadOnlyList<LayerDto> MetalPanelLayers(double a) => Layers(a,
        (LayerFunctions.Finish1, Materials.MetalPanel, 0.1667),
        (LayerFunctions.Insulation, Materials.RigidInsulation, 0.1667),
        (LayerFunctions.Membrane, Materials.AirBarrier, 0),
        (LayerFunctions.Structure, Materials.MetalStud, 0.5),
        (LayerFunctions.Finish2, Materials.Gypsum, 0.0521));

    private static IReadOnlyList<LayerDto> PartitionLayers(double a) => Layers(a,
        (LayerFunctions.Finish1, Materials.Gypsum, 0.0521),
        (LayerFunctions.Structure, Materials.MetalStud, 0.3021),
        (LayerFunctions.Finish2, Materials.Gypsum, 0.0521));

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

    private sealed record RoomSpec(string Name, double Area, double Perimeter, string Floor, string Wall, string Base, string? Ceiling = null);

    private static readonly RoomSpec[] GroundFloorRooms =
    [
        new("Retail", 7_000, 340, "Sealed Concrete", "Paint", "Rubber Base", "Exposed Structure - Paint"),
        new("Lobby", 1_600, 160, "Porcelain Tile", "Paint", "Porcelain Tile Base"),
        new("Restrooms", 500, 90, "Porcelain Tile", "Ceramic Tile", "Porcelain Tile Base"),
        new("Corridor", 900, 200, "LVT", "Paint", "Rubber Base"),
    ];

    private static readonly RoomSpec[] OfficeFloorRooms =
    [
        new("Open Office", 7_400, 348, "Carpet Tile", "Paint", "Rubber Base"),
        new("Corridor", 1_200, 260, "LVT", "Paint", "Rubber Base"),
        new("Restrooms", 600, 100, "Porcelain Tile", "Ceramic Tile", "Porcelain Tile Base"),
        new("Conference", 800, 120, "Carpet Tile", "Vinyl Wallcovering", "Rubber Base"),   // no wall finish rule on purpose
    ];

    private sealed class Builder(IdAllocator ids)
    {
        public List<ElementDto> Elements { get; } = [];

        private void Add(string slug, string category, string family, string type, string level,
            Quantities q, IReadOnlyDictionary<string, string>? p = null, IReadOnlyList<LayerDto>? layers = null,
            string? option = null, DesignOptionKind kind = DesignOptionKind.Main)
        {
            var (key, id) = ids.Next(slug);
            Elements.Add(new ElementDto(key, id, category, family, type, level, Phase,
                IsDemolished: false, DesignOption: option, OptionKind: kind, q, p, layers,
                DesignOptionSet: option is null ? null : OptionSet));
        }

        public void Footing(int l) => Add(Slugs.Footing, Categories.StructuralFoundation,
            "Footing-Rectangular", "8x8x2", LevelName(l), new Quantities(VolumeCf: 128));

        public void Slab(int l)
        {
            if (l == 1)
                Add(Slugs.Slab, Categories.Floors, "Floor", "Slab on Grade 5in", LevelName(l), new Quantities(AreaSf: FloorAreaSf),
                    layers: Layers(FloorAreaSf, (LayerFunctions.Structure, Materials.Concrete, 0.4167), (LayerFunctions.Membrane, Materials.VaporRetarder, 0)));
            else
                Add(Slugs.Slab, Categories.Floors, "Floor", "Concrete Slab 8in", LevelName(l), new Quantities(AreaSf: FloorAreaSf),
                    layers: Layers(FloorAreaSf, (LayerFunctions.Structure, Materials.Concrete, 0.6667)));
        }

        public void Roof() => Add(Slugs.Roof, Categories.Roofs, "Basic Roof", "TPO Membrane Roof",
            RoofLevel, new Quantities(AreaSf: FloorAreaSf), layers: Layers(FloorAreaSf,
                (LayerFunctions.Finish1, Materials.Tpo, 0.005),
                (LayerFunctions.Insulation, Materials.RigidInsulation, 0.3333),
                (LayerFunctions.StructuralDeck, Materials.MetalDeck, 0.125)));

        public void CurtainWall(int l, double area, double length) => Add(Slugs.ExteriorWall, Categories.Walls,
            "Curtain Wall", "Ext - Storefront Curtain Wall", LevelName(l),
            new Quantities(AreaSf: area, LengthLf: length), ExteriorCurtain);

        public void BrickWall(int l, double area, bool eastOption = false) => Add(Slugs.ExteriorWall, Categories.Walls,
            "Basic Wall", "Ext - Brick on CMU", LevelName(l), new Quantities(AreaSf: area),
            l == 1 ? ExteriorBasic : Exterior, BrickOnCmuLayers(area),
            eastOption ? PrimaryOption : null, eastOption ? DesignOptionKind.Primary : DesignOptionKind.Main);

        public void MetalPanelWall(int l) => Add(Slugs.ExteriorWall, Categories.Walls,
            "Basic Wall", "Ext - Metal Panel on Stud", LevelName(l), new Quantities(AreaSf: 1540), Exterior, MetalPanelLayers(1540));

        /// <summary>The "Metal Panel" alternative to a level's east brick wall (secondary option, excluded from the total).</summary>
        public void MetalPanelOptionWall(int l) => Add(Slugs.OptionWall, Categories.Walls,
            "Basic Wall", "Ext - Metal Panel on Stud", LevelName(l), new Quantities(AreaSf: 1400), Exterior, MetalPanelLayers(1400),
            SecondaryOption, DesignOptionKind.Secondary);

        public void Partition(int l) => Add(Slugs.Partition, Categories.Walls, "Basic Wall",
            "Int - Gypsum Stud 4 7/8in", LevelName(l), new Quantities(AreaSf: 300, LengthLf: 25), Interior, PartitionLayers(300));

        public void ShaftWall(int l) => Add(Slugs.ShaftWall, Categories.Walls, "Basic Wall",
            "Int - CMU Shaft 8in", LevelName(l), new Quantities(AreaSf: 560), Interior,
            Layers(560, (LayerFunctions.Structure, Materials.Cmu, 0.6667)));

        public void SipWall(int l) => Add(Slugs.SipWall, Categories.Walls, "Basic Wall",
            "SIP Panel 6in", LevelName(l), new Quantities(AreaSf: 200),
            layers: Layers(200, (LayerFunctions.Structure, Materials.Sip, 0.5)));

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

        /// <summary>110 × 14 ft grid: 22 × 2 glazed 5 × 7 ft panels, 23 vertical and 3 horizontal mullions.</summary>
        public void CurtainGrid(int l)
        {
            var glass = new Dictionary<string, string> { [ParamKeys.Material] = "Glass" };
            for (var i = 0; i < 44; i++)
                Add(Slugs.CurtainPanel, Categories.CurtainWallPanels, "System Panel", "Glazed", LevelName(l), new Quantities(AreaSf: 35), glass);
            for (var i = 0; i < 23; i++)
                Add(Slugs.Mullion, Categories.CurtainWallMullions, "Rectangular Mullion", "2.5x5 rectangular", LevelName(l), new Quantities(LengthLf: 14));
            for (var i = 0; i < 3; i++)
                Add(Slugs.Mullion, Categories.CurtainWallMullions, "Rectangular Mullion", "2.5x5 rectangular", LevelName(l), new Quantities(LengthLf: 110));
        }

        /// <summary>Rooms with finishes, the level's gross area, fixtures, and (office floors) a kitchenette.</summary>
        public void FitOut(int l)
        {
            var ground = l == 1;
            var height = ground ? 12.0 : 9.5;
            foreach (var r in ground ? GroundFloorRooms : OfficeFloorRooms)
            {
                var p = new Dictionary<string, string>
                {
                    [ParamKeys.FloorFinish] = r.Floor,
                    [ParamKeys.WallFinish] = r.Wall,
                    [ParamKeys.BaseFinish] = r.Base,
                    [ParamKeys.HeightFt] = height.ToString("0.###", CultureInfo.InvariantCulture),
                };
                if (r.Ceiling is not null) p[ParamKeys.CeilingFinish] = r.Ceiling;
                Add(Slugs.Room, Categories.Rooms, "Room", r.Name, LevelName(l),
                    new Quantities(AreaSf: r.Area, VolumeCf: r.Area * height, LengthLf: r.Perimeter), p);
            }

            Add(Slugs.Area, Categories.Areas, "Area", LevelName(l), LevelName(l), new Quantities(AreaSf: FloorAreaSf),
                new Dictionary<string, string> { [ParamKeys.AreaScheme] = "Gross Building" });

            var fixtures = ground ? 3 : 4;
            for (var i = 0; i < fixtures; i++)
                Add(Slugs.Fixture, Categories.PlumbingFixtures, "Toilet-Commercial-Wall", "Wall-Hung 19in", LevelName(l), new Quantities());
            for (var i = 0; i < fixtures; i++)
                Add(Slugs.Fixture, Categories.PlumbingFixtures, "Lavatory-Countertop", "Undermount 20in", LevelName(l), new Quantities());
            if (ground) return;

            Add(Slugs.Fixture, Categories.PlumbingFixtures, "Sink-Kitchen-Single", "Stainless 25x22", LevelName(l), new Quantities());
            var laminate = new Dictionary<string, string> { [ParamKeys.Material] = "Plastic Laminate" };
            for (var i = 0; i < 3; i++)
                Add(Slugs.Casework, Categories.Casework, "Base Cabinet-2 Door", "Base 36in", LevelName(l), new Quantities(), laminate);
            for (var i = 0; i < 2; i++)
                Add(Slugs.Casework, Categories.Casework, "Upper Cabinet-2 Door", "Upper 36in", LevelName(l), new Quantities(), laminate);
            Add(Slugs.Equipment, Categories.SpecialtyEquipment, "Kitchenette Appliances", "Refrigerator + Dishwasher", LevelName(l), new Quantities());
        }

        /// <summary>Site: a toposolid (top face 300 × 250 ft, 3 ft thick) and a bike rack with no rule (unpriced on purpose).</summary>
        public void Site()
        {
            Add(Slugs.Toposolid, Categories.Toposolid, "Toposolid", "Site - Earth 3ft", LevelName(1),
                new Quantities(AreaSf: 75_000, VolumeCf: 225_000), new Dictionary<string, string> { [ParamKeys.Material] = "Earth" });
            Add(Slugs.Generic, Categories.GenericModel, "Bike Rack", "5 Bike", LevelName(1), new Quantities());
        }
    }
}
