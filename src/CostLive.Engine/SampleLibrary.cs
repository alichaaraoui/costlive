using CostLive.Contracts;

namespace CostLive.Engine;

/// <summary>
/// SAMPLE cost library, rules and markups from spec 02 appendices A and B.
/// Illustrative rates and SAMPLE carbon factors only, not from any licensed cost database or EPD database.
/// </summary>
public static class SampleLibrary
{
    public const string Name = "Sample Library 2026";
    public const decimal CharlotteLocationFactor = 0.92m;

    public static IReadOnlyList<CostItem> Items { get; } =
    [
        new("A1010.10", "A1010", "Spread footings, cast-in-place", CostUnit.CY, 650.00m, 0.03m, 260m),
        new("A1030.10", "A1030", "Slab on grade, 5\"", CostUnit.SF, 9.50m, 0.03m, 4.0m),
        new("A1030.11", "A1030", "Slab on grade concrete, cast-in-place", CostUnit.CY, 600.00m, 0.03m, 240m),
        new("A1030.12", "A1030", "Vapor retarder under slab", CostUnit.SF, 0.85m, 0.05m, 0.15m),
        new("B1010.10", "B1010", "Elevated concrete slab", CostUnit.SF, 22.00m, 0.03m, 7.0m),
        new("B1010.11", "B1010", "Elevated slab concrete, formed and reinforced", CostUnit.CY, 875.00m, 0.03m, 300m),
        new("B1010.12", "B1010", "Composite floor deck, steel", CostUnit.SF, 5.25m, 0.03m, 3.6m),
        new("B1010.30", "B1010", "Concrete column", CostUnit.CY, 1150.00m, 0.03m, 320m),
        new("B1010.40", "B1010", "Steel column, wide flange", CostUnit.LF, 185.00m, 0.02m, 30m),
        new("B1010.50", "B1010", "Steel beam, wide flange", CostUnit.LF, 165.00m, 0.02m, 28m),
        new("B1010.60", "B1010", "Concrete beam", CostUnit.CY, 1050.00m, 0.03m, 300m),
        new("B1020.10", "B1020", "Roof deck, steel", CostUnit.SF, 4.50m, 0.03m, 3.2m),
        new("B2010.10", "B2010", "Exterior wall, cast-in-place concrete", CostUnit.SF, 45.00m, 0.03m, 18m),
        new("B2010.11", "B2010", "Cast-in-place concrete wall", CostUnit.CY, 950.00m, 0.03m, 290m),
        new("B2010.20", "B2010", "Exterior wall, CMU", CostUnit.SF, 28.50m, 0.05m, 9m),
        new("B2010.21", "B2010", "CMU backup wall, 8 in", CostUnit.SF, 14.00m, 0.05m, 7.5m),
        new("B2010.30", "B2010", "Exterior wall, brick veneer on backup", CostUnit.SF, 38.00m, 0.05m, 14m),
        new("B2010.31", "B2010", "Brick veneer, 4 in", CostUnit.SF, 20.00m, 0.05m, 5.0m),
        new("B2010.40", "B2010", "Exterior wall, metal panel on studs", CostUnit.SF, 42.00m, 0.05m, 12m),
        new("B2010.41", "B2010", "Metal panel cladding, insulated", CostUnit.SF, 26.00m, 0.05m, 6.5m),
        new("B2010.51", "B2010", "Rigid insulation, wall, 2 in", CostUnit.SF, 3.75m, 0.05m, 1.8m),
        new("B2010.61", "B2010", "Air and vapor barrier, fluid-applied", CostUnit.SF, 2.25m, 0.05m, 0.4m),
        new("B2010.71", "B2010", "Metal stud framing, exterior wall, 6 in", CostUnit.SF, 6.50m, 0.05m, 1.6m),
        new("B2010.72", "B2010", "Gypsum board, exterior wall inside face", CostUnit.SF, 3.25m, 0.08m, 0.9m),
        new("B2010.73", "B2010", "Mineral wool batt insulation, exterior wall", CostUnit.SF, 1.90m, 0.05m, 0.7m),
        new("B2010.90", "B2010", "Exterior wall, generic", CostUnit.SF, 35.00m, 0.05m),
        new("B2020.10", "B2020", "Window, fixed/operable, average", CostUnit.EA, 1250.00m, 0m, 180m),
        new("B2020.20", "B2020", "Curtain wall, aluminum and glass", CostUnit.SF, 95.00m, 0.02m, 30m),
        new("B2020.21", "B2020", "Curtain wall panel, glazed", CostUnit.SF, 52.00m, 0.02m, 22m),
        new("B2020.22", "B2020", "Curtain wall panel, spandrel", CostUnit.SF, 38.00m, 0.02m, 14m),
        new("B2020.23", "B2020", "Curtain wall mullion, aluminum", CostUnit.LF, 42.00m, 0.02m, 9m),
        new("B2020.24", "B2020", "Curtain wall perimeter, anchors and sealant", CostUnit.SF, 14.00m, 0.02m, 1.5m),
        new("B2020.29", "B2020", "Curtain wall panel, generic", CostUnit.SF, 45.00m, 0.02m),
        new("B2020.30", "B2020", "Storefront window", CostUnit.EA, 3800.00m, 0m, 420m),
        new("B2030.10", "B2030", "Exterior door, storefront", CostUnit.EA, 5200.00m, 0m, 350m),
        new("B3010.10", "B3010", "Roof, membrane (TPO/EPDM)", CostUnit.SF, 16.00m, 0.05m, 6m),
        new("B3010.11", "B3010", "Roof membrane, TPO", CostUnit.SF, 7.50m, 0.05m, 1.2m),
        new("B3010.20", "B3010", "Roof, standing seam metal", CostUnit.SF, 21.00m, 0.05m, 9m),
        new("B3010.21", "B3010", "Roof panels, standing seam metal", CostUnit.SF, 15.00m, 0.05m, 6.0m),
        new("B3010.51", "B3010", "Roof insulation, rigid polyiso", CostUnit.SF, 4.25m, 0.05m, 2.0m),
        new("B3010.90", "B3010", "Roof, generic", CostUnit.SF, 15.00m, 0.05m),
        new("C1010.10", "C1010", "Partition, gypsum on metal studs", CostUnit.SF, 14.00m, 0.08m, 3.2m),
        new("C1010.11", "C1010", "Metal stud framing, partition", CostUnit.SF, 5.00m, 0.05m, 1.2m),
        new("C1010.12", "C1010", "Gypsum board, partition face", CostUnit.SF, 3.25m, 0.08m, 0.9m),
        new("C1010.13", "C1010", "Mineral wool batt insulation, partition", CostUnit.SF, 1.75m, 0.05m, 0.6m),
        new("C1010.20", "C1010", "Partition, CMU", CostUnit.SF, 24.00m, 0.05m, 8m),
        new("C1010.21", "C1010", "CMU partition, 8 in", CostUnit.SF, 22.00m, 0.05m, 7.5m),
        new("C1010.90", "C1010", "Partition, generic", CostUnit.SF, 12.00m, 0.08m),
        new("C1020.10", "C1020", "Interior door, single", CostUnit.EA, 1850.00m, 0m, 75m),
        new("C1020.20", "C1020", "Interior door, double", CostUnit.EA, 3400.00m, 0m, 140m),
        new("C2010.10", "C2010", "Stair, per flight", CostUnit.EA, 14500.00m, 0m, 2500m),
        new("C2010.20", "C2010", "Railing", CostUnit.LF, 185.00m, 0m, 12m),
        new("C3010.10", "C3010", "Paint, walls, two coats", CostUnit.SF, 1.60m, 0m, 0.15m),
        new("C3010.20", "C3010", "Ceramic wall tile", CostUnit.SF, 18.00m, 0.08m, 2.8m),
        new("C3020.10", "C3020", "Carpet tile", CostUnit.SF, 6.50m, 0.05m, 2.6m),
        new("C3020.20", "C3020", "Porcelain floor tile", CostUnit.SF, 16.00m, 0.08m, 3.1m),
        new("C3020.30", "C3020", "Luxury vinyl tile", CostUnit.SF, 7.25m, 0.05m, 1.9m),
        new("C3020.40", "C3020", "Sealed concrete floor", CostUnit.SF, 1.75m, 0m, 0.1m),
        new("C3020.50", "C3020", "Rubber base, 4 in", CostUnit.LF, 4.25m, 0.05m, 0.4m),
        new("C3020.60", "C3020", "Porcelain tile base", CostUnit.LF, 14.00m, 0.08m, 0.8m),
        new("C3030.10", "C3030", "Ceiling, acoustic tile", CostUnit.SF, 7.50m, 0.08m, 1.6m),
        new("C3030.20", "C3030", "Ceiling, gypsum board", CostUnit.SF, 11.00m, 0.08m, 2.2m),
        new("C3030.30", "C3030", "Paint, exposed ceiling structure", CostUnit.SF, 2.10m, 0m, 0.2m),
        new("C3030.90", "C3030", "Ceiling, generic", CostUnit.SF, 8.00m, 0.08m),
        new("D2010.10", "D2010", "Water closet, wall-hung", CostUnit.EA, 1650.00m, 0m, 95m),
        new("D2010.20", "D2010", "Lavatory, countertop", CostUnit.EA, 1100.00m, 0m, 60m),
        new("D2010.30", "D2010", "Sink, stainless steel", CostUnit.EA, 1350.00m, 0m, 70m),
        new("D2010.90", "D2010", "Plumbing fixture, generic", CostUnit.EA, 1200.00m),
        new("D20.ALW", "D2000", "Plumbing allowance (piping and equipment; fixtures priced separately)", CostUnit.GSF, 9.00m),
        new("D30.ALW", "D3000", "HVAC allowance", CostUnit.GSF, 32.00m),
        new("D40.ALW", "D4000", "Fire protection allowance", CostUnit.GSF, 5.00m),
        new("D50.ALW", "D5000", "Electrical allowance", CostUnit.GSF, 28.00m),
        new("E1090.10", "E1090", "Specialty equipment, generic", CostUnit.EA, 4500.00m),
        new("E2010.10", "E2010", "Casework, base cabinet", CostUnit.EA, 1650.00m, 0m, 110m),
        new("E2010.20", "E2010", "Casework, upper cabinet", CostUnit.EA, 950.00m, 0m, 60m),
        new("E2010.90", "E2010", "Casework, generic", CostUnit.EA, 1200.00m),
        new("G1010.10", "G1010", "Site grading, fine grade", CostUnit.SF, 1.25m, 0m, 0.3m),
        new("G2040.10", "G2040", "Site furnishings, bicycle rack", CostUnit.EA, 1800.00m, 0m, 120m),

        // M19 residential wood frame (spec 02 appendix A): whole-assembly rates for a light wood frame house modelled in Rhino.
        new("B1010.20", "B1010", "Floor framing, wood I-joists with 3/4 in subfloor", CostUnit.SF, 14.50m, 0.08m, 2.4m),
        new("B1010.45", "B1010", "Wood column, glulam or heavy timber post", CostUnit.LF, 68.00m, 0.05m, 2.0m),
        new("B1010.55", "B1010", "Wood beam, glulam", CostUnit.LF, 92.00m, 0.05m, 3.5m),
        new("B2010.80", "B2010", "Exterior wall, 2x6 wood studs, sheathing, batt insulation, board-and-batten siding", CostUnit.SF, 36.00m, 0.08m, 4.5m),
        new("B2010.85", "B2010", "Exterior wall, natural stone veneer on backup", CostUnit.SF, 68.00m, 0.08m, 18m),
        new("B2020.40", "B2020", "Window, aluminum-clad wood, residential", CostUnit.EA, 1950.00m, 0m, 110m),
        new("B2020.45", "B2020", "Window, picture, aluminum-clad wood, large", CostUnit.EA, 4200.00m, 0m, 240m),
        new("B2030.20", "B2030", "Exterior door, wood entry", CostUnit.EA, 6500.00m, 0m, 180m),
        new("B2030.30", "B2030", "Garage door, insulated sectional", CostUnit.EA, 4800.00m, 0m, 320m),
        new("B2030.40", "B2030", "Exterior door, sliding glass, multi-panel", CostUnit.EA, 9500.00m, 0m, 410m),
        new("B3010.25", "B3010", "Roof, standing seam metal on wood rafters and sheathing", CostUnit.SF, 34.00m, 0.08m, 11m),
        new("B3010.30", "B3010", "Roof, architectural asphalt shingles on wood trusses", CostUnit.SF, 17.00m, 0.08m, 7m),
        new("C1010.30", "C1010", "Partition, gypsum on 2x4 wood studs", CostUnit.SF, 9.50m, 0.08m, 1.5m),
    ];

    private static MappingRule Layer(long id, string category, string material, string code, QuantitySource q = QuantitySource.Area,
        string? function = null, string? typeContains = null) =>
        new(id, category, code, q, 100, TypeNameContains: typeContains,
            ParamKey: function is null ? null : ParamKeys.Function, ParamValue: function, MaterialContains: material);

    private static MappingRule Finish(long id, RoomFinish finish, string contains, string code) =>
        new(id, Categories.Rooms, code, PricingContext.SourceFor(finish), 100, MaterialContains: contains, RoomFinish: finish);

    public static IReadOnlyList<MappingRule> Rules { get; } =
    [
        // Type rules (spec 02 appendix B, ids 1–29). Rule 1 prices the curtain wall host only: panels and mullions are priced separately.
        new(1, Categories.Walls, "B2020.24", QuantitySource.Area, 100, ParamKey: ParamKeys.WallKind, ParamValue: "Curtain"),
        new(2, Categories.Walls, "C1010.20", QuantitySource.Area, 100, TypeNameContains: "CMU", ParamKey: ParamKeys.Function, ParamValue: "Interior"),
        new(3, Categories.Walls, "B2010.30", QuantitySource.Area, 100, TypeNameContains: "Brick"),
        new(4, Categories.Walls, "B2010.20", QuantitySource.Area, 100, TypeNameContains: "CMU"),
        new(5, Categories.Walls, "B2010.40", QuantitySource.Area, 100, TypeNameContains: "Metal Panel"),
        new(6, Categories.Walls, "B2010.10", QuantitySource.Area, 100, TypeNameContains: "Concrete"),
        new(7, Categories.Walls, "C1010.10", QuantitySource.Area, 100, TypeNameContains: "Stud"),
        new(8, Categories.Walls, "B2010.90", QuantitySource.Area, 50, ParamKey: ParamKeys.Function, ParamValue: "Exterior"),
        new(9, Categories.Walls, "C1010.90", QuantitySource.Area, 50, ParamKey: ParamKeys.Function, ParamValue: "Interior"),
        new(10, Categories.Floors, "A1030.10", QuantitySource.Area, 100, TypeNameContains: "Slab on Grade"),
        new(11, Categories.Floors, "B1010.10", QuantitySource.Area, 10),
        new(12, Categories.Roofs, "B3010.20", QuantitySource.Area, 100, TypeNameContains: "Metal"),
        new(13, Categories.Roofs, "B3010.10", QuantitySource.Area, 100, TypeNameContains: "TPO"),
        new(14, Categories.Roofs, "B3010.90", QuantitySource.Area, 10),
        new(15, Categories.Ceilings, "C3030.10", QuantitySource.Area, 100, TypeNameContains: "ACT"),
        new(16, Categories.Ceilings, "C3030.20", QuantitySource.Area, 100, TypeNameContains: "GWB"),
        new(17, Categories.Ceilings, "C3030.90", QuantitySource.Area, 10),
        new(18, Categories.Doors, "B2030.10", QuantitySource.Count, 100, TypeNameContains: "Storefront"),
        new(19, Categories.Doors, "C1020.20", QuantitySource.Count, 100, TypeNameContains: "Double"),
        new(20, Categories.Doors, "C1020.10", QuantitySource.Count, 10),
        new(21, Categories.Windows, "B2020.30", QuantitySource.Count, 100, TypeNameContains: "Storefront"),
        new(22, Categories.Windows, "B2020.10", QuantitySource.Count, 10),
        new(23, Categories.StructuralColumns, "B1010.30", QuantitySource.Volume, 100, FamilyNameContains: "Concrete"),
        new(24, Categories.StructuralColumns, "B1010.40", QuantitySource.Length, 100, FamilyNameContains: "Steel"),
        new(25, Categories.StructuralFraming, "B1010.60", QuantitySource.Volume, 100, FamilyNameContains: "Concrete"),
        new(26, Categories.StructuralFraming, "B1010.50", QuantitySource.Length, 100, FamilyNameContains: "Steel"),
        new(27, Categories.StructuralFoundation, "A1010.10", QuantitySource.Volume, 10),
        new(28, Categories.Stairs, "C2010.10", QuantitySource.Count, 10),
        new(29, Categories.Railings, "C2010.20", QuantitySource.Length, 10),

        // Layer rules: walls (spec 02 §10.1). Function-specific where a material is used inside and outside.
        Layer(30, Categories.Walls, "Brick", "B2010.31"),
        Layer(31, Categories.Walls, "Metal Panel", "B2010.41"),
        Layer(32, Categories.Walls, "Air Barrier", "B2010.61"),
        Layer(33, Categories.Walls, "Vapor", "B2010.61"),
        Layer(34, Categories.Walls, "Rigid", "B2010.51"),
        Layer(35, Categories.Walls, "Masonry Units", "B2010.21", function: "Exterior"),
        Layer(36, Categories.Walls, "Masonry Units", "C1010.21", function: "Interior"),
        Layer(37, Categories.Walls, "Stud", "B2010.71", function: "Exterior"),
        Layer(38, Categories.Walls, "Stud", "C1010.11", function: "Interior"),
        Layer(39, Categories.Walls, "Gypsum", "B2010.72", function: "Exterior"),
        Layer(40, Categories.Walls, "Gypsum", "C1010.12", function: "Interior"),
        Layer(41, Categories.Walls, "Mineral Wool", "B2010.73", function: "Exterior"),
        Layer(42, Categories.Walls, "Mineral Wool", "C1010.13", function: "Interior"),
        Layer(43, Categories.Walls, "Cast-in-Place", "B2010.11", QuantitySource.Volume),

        // Layer rules: floors and roofs.
        Layer(44, Categories.Floors, "Cast-in-Place", "A1030.11", QuantitySource.Volume, typeContains: "Slab on Grade"),
        Layer(45, Categories.Floors, "Cast-in-Place", "B1010.11", QuantitySource.Volume),
        Layer(46, Categories.Floors, "Vapor", "A1030.12"),
        Layer(47, Categories.Floors, "Deck", "B1010.12"),
        Layer(48, Categories.Roofs, "TPO", "B3010.11"),
        Layer(49, Categories.Roofs, "Standing Seam", "B3010.21"),
        Layer(50, Categories.Roofs, "Rigid", "B3010.51"),
        Layer(51, Categories.Roofs, "Deck", "B1020.10"),
        Layer(52, Categories.Roofs, "Cast-in-Place", "B1010.11", QuantitySource.Volume),

        // Type rules for the M9 categories (spec 01 §7.2).
        new(53, Categories.CurtainWallPanels, "B2020.21", QuantitySource.Area, 100, TypeNameContains: "Glazed"),
        new(54, Categories.CurtainWallPanels, "B2020.22", QuantitySource.Area, 100, TypeNameContains: "Spandrel"),
        new(55, Categories.CurtainWallPanels, "B2020.29", QuantitySource.Area, 10),
        new(56, Categories.CurtainWallMullions, "B2020.23", QuantitySource.Length, 10),
        new(57, Categories.Casework, "E2010.10", QuantitySource.Count, 100, TypeNameContains: "Base"),
        new(58, Categories.Casework, "E2010.20", QuantitySource.Count, 100, TypeNameContains: "Upper"),
        new(59, Categories.Casework, "E2010.90", QuantitySource.Count, 10),
        new(60, Categories.PlumbingFixtures, "D2010.10", QuantitySource.Count, 100, FamilyNameContains: "Toilet"),
        new(61, Categories.PlumbingFixtures, "D2010.20", QuantitySource.Count, 100, FamilyNameContains: "Lavatory"),
        new(62, Categories.PlumbingFixtures, "D2010.30", QuantitySource.Count, 100, FamilyNameContains: "Sink"),
        new(63, Categories.PlumbingFixtures, "D2010.90", QuantitySource.Count, 10),
        new(64, Categories.SpecialtyEquipment, "E1090.10", QuantitySource.Count, 10),
        new(65, Categories.Toposolid, "G1010.10", QuantitySource.Area, 10),

        // Room finish rules (spec 02 §10.2): applied finishes only; modeled ceilings and assemblies price the rest.
        Finish(66, RoomFinish.Floor, "Carpet", "C3020.10"),
        Finish(67, RoomFinish.Floor, "Porcelain", "C3020.20"),
        Finish(68, RoomFinish.Floor, "LVT", "C3020.30"),
        Finish(69, RoomFinish.Floor, "Vinyl", "C3020.30"),
        Finish(70, RoomFinish.Floor, "Sealed Concrete", "C3020.40"),
        Finish(71, RoomFinish.Wall, "Paint", "C3010.10"),
        Finish(72, RoomFinish.Wall, "Tile", "C3010.20"),
        Finish(73, RoomFinish.Base, "Rubber", "C3020.50"),
        Finish(74, RoomFinish.Base, "Tile", "C3020.60"),
        Finish(75, RoomFinish.Ceiling, "Paint", "C3030.30"),

        // M19 keyword rules for the elements a Rhino mass is decomposed into (spec 11 §6). Whole-system items, since a
        // mass has no layers, mullions or curtain wall host: the glazing carries the complete curtain wall rate.
        new(76, Categories.Floors, "B1010.10", QuantitySource.Area, 100, TypeNameContains: "Mass slab"),
        new(77, Categories.Walls, "B2010.90", QuantitySource.Area, 100, TypeNameContains: "Mass facade"),
        new(78, Categories.CurtainWallPanels, "B2020.20", QuantitySource.Area, 100, TypeNameContains: "Mass glazing"),
        new(79, Categories.Roofs, "B3010.10", QuantitySource.Area, 100, TypeNameContains: "Mass roof"),

        // M19 residential wood frame (spec 02 appendix B). In Rhino the family is the parent layer path, so
        // "Wall::Wood Stud::Exterior Board and Batten" is family "Wall::Wood Stud". Two conditions outrank rule 7 ("Stud").
        new(80, Categories.Walls, "B2010.85", QuantitySource.Area, 100, TypeNameContains: "Stone"),
        new(81, Categories.Walls, "B2010.80", QuantitySource.Area, 100, FamilyNameContains: "Wood", ParamKey: ParamKeys.Function, ParamValue: "Exterior"),
        new(82, Categories.Walls, "C1010.30", QuantitySource.Area, 100, FamilyNameContains: "Wood", ParamKey: ParamKeys.Function, ParamValue: "Interior"),
        new(83, Categories.Floors, "B1010.20", QuantitySource.Area, 100, FamilyNameContains: "Wood"),
        new(84, Categories.StructuralColumns, "B1010.45", QuantitySource.Length, 100, FamilyNameContains: "Wood"),
        new(85, Categories.StructuralFraming, "B1010.55", QuantitySource.Length, 100, FamilyNameContains: "Wood"),
        new(86, Categories.Roofs, "B3010.25", QuantitySource.Area, 100, TypeNameContains: "Metal", FamilyNameContains: "Wood"),
        new(87, Categories.Roofs, "B3010.30", QuantitySource.Area, 100, TypeNameContains: "Shingle"),
        new(88, Categories.Windows, "B2020.45", QuantitySource.Count, 100, TypeNameContains: "Picture"),
        new(89, Categories.Windows, "B2020.40", QuantitySource.Count, 100, TypeNameContains: "Clad"),
        new(90, Categories.Doors, "B2030.20", QuantitySource.Count, 100, TypeNameContains: "Entry"),
        new(91, Categories.Doors, "B2030.30", QuantitySource.Count, 100, TypeNameContains: "Garage"),
        new(92, Categories.Doors, "B2030.40", QuantitySource.Count, 100, TypeNameContains: "Sliding"),
    ];

    public static IReadOnlyList<Markup> Markups { get; } =
    [
        new("General Conditions", 0.08m, 1),
        new("Contractor OH&P", 0.10m, 2),
        new("Design Contingency", 0.10m, 3),
        new("Escalation", 0.03m, 4),
    ];

    public static PricingContext CreateContext(
        decimal locationFactor = CharlotteLocationFactor,
        decimal? budget = null,
        double? gfaOverrideSf = null,
        DesignStage stage = DesignStage.SchematicDesign) =>
        new(Items, Rules, locationFactor, Markups, budget, gfaOverrideSf, IsSampleData: true, stage);
}
