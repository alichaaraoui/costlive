using CostLive.Contracts;

namespace CostLive.Engine;

/// <summary>
/// SAMPLE cost library, rules and markups from spec 02 appendices A and B.
/// Illustrative rates only, not from any licensed source.
/// </summary>
public static class SampleLibrary
{
    public const string Name = "Sample Library 2026";
    public const decimal CharlotteLocationFactor = 0.92m;

    public static IReadOnlyList<CostItem> Items { get; } =
    [
        new("A1010.10", "A1010", "Spread footings, cast-in-place", CostUnit.CY, 650.00m, 0.03m),
        new("A1030.10", "A1030", "Slab on grade, 5\"", CostUnit.SF, 9.50m, 0.03m),
        new("B1010.10", "B1010", "Elevated concrete slab", CostUnit.SF, 22.00m, 0.03m),
        new("B1010.30", "B1010", "Concrete column", CostUnit.CY, 1150.00m, 0.03m),
        new("B1010.40", "B1010", "Steel column, wide flange", CostUnit.LF, 185.00m, 0.02m),
        new("B1010.50", "B1010", "Steel beam, wide flange", CostUnit.LF, 165.00m, 0.02m),
        new("B1010.60", "B1010", "Concrete beam", CostUnit.CY, 1050.00m, 0.03m),
        new("B2010.10", "B2010", "Exterior wall, cast-in-place concrete", CostUnit.SF, 45.00m, 0.03m),
        new("B2010.20", "B2010", "Exterior wall, CMU", CostUnit.SF, 28.50m, 0.05m),
        new("B2010.30", "B2010", "Exterior wall, brick veneer on backup", CostUnit.SF, 38.00m, 0.05m),
        new("B2010.40", "B2010", "Exterior wall, metal panel on studs", CostUnit.SF, 42.00m, 0.05m),
        new("B2010.90", "B2010", "Exterior wall, generic", CostUnit.SF, 35.00m, 0.05m),
        new("B2020.10", "B2020", "Window, fixed/operable, average", CostUnit.EA, 1250.00m),
        new("B2020.20", "B2020", "Curtain wall, aluminum and glass", CostUnit.SF, 95.00m, 0.02m),
        new("B2020.30", "B2020", "Storefront window", CostUnit.EA, 3800.00m),
        new("B2030.10", "B2030", "Exterior door, storefront", CostUnit.EA, 5200.00m),
        new("B3010.10", "B3010", "Roof, membrane (TPO/EPDM)", CostUnit.SF, 16.00m, 0.05m),
        new("B3010.20", "B3010", "Roof, standing seam metal", CostUnit.SF, 21.00m, 0.05m),
        new("B3010.90", "B3010", "Roof, generic", CostUnit.SF, 15.00m, 0.05m),
        new("C1010.10", "C1010", "Partition, gypsum on metal studs", CostUnit.SF, 14.00m, 0.08m),
        new("C1010.20", "C1010", "Partition, CMU", CostUnit.SF, 24.00m, 0.05m),
        new("C1010.90", "C1010", "Partition, generic", CostUnit.SF, 12.00m, 0.08m),
        new("C1020.10", "C1020", "Interior door, single", CostUnit.EA, 1850.00m),
        new("C1020.20", "C1020", "Interior door, double", CostUnit.EA, 3400.00m),
        new("C2010.10", "C2010", "Stair, per flight", CostUnit.EA, 14500.00m),
        new("C2010.20", "C2010", "Railing", CostUnit.LF, 185.00m),
        new("C3030.10", "C3030", "Ceiling, acoustic tile", CostUnit.SF, 7.50m, 0.08m),
        new("C3030.20", "C3030", "Ceiling, gypsum board", CostUnit.SF, 11.00m, 0.08m),
        new("C3030.90", "C3030", "Ceiling, generic", CostUnit.SF, 8.00m, 0.08m),
        new("D20.ALW", "D2000", "Plumbing allowance", CostUnit.GSF, 14.00m),
        new("D30.ALW", "D3000", "HVAC allowance", CostUnit.GSF, 32.00m),
        new("D40.ALW", "D4000", "Fire protection allowance", CostUnit.GSF, 5.00m),
        new("D50.ALW", "D5000", "Electrical allowance", CostUnit.GSF, 28.00m),
    ];

    public static IReadOnlyList<MappingRule> Rules { get; } =
    [
        new(1, Categories.Walls, "B2020.20", QuantitySource.Area, 100, ParamKey: ParamKeys.WallKind, ParamValue: "Curtain"),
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
        double? gfaOverrideSf = null) =>
        new(Items, Rules, locationFactor, Markups, budget, gfaOverrideSf, IsSampleData: true);
}
