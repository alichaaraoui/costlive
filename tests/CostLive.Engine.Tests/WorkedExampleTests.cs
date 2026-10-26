using CostLive.Contracts;
using CostLive.Engine;
using static CostLive.Engine.Tests.TestData;

namespace CostLive.Engine.Tests;

/// <summary>Spec 02 §8. Every number here is from the spec and must match exactly.</summary>
public class WorkedExampleTests
{
    private static readonly CostItem CmuWall = new("B2010.20", "B2010", "Exterior wall, CMU", CostUnit.SF, 28.50m, 0.05m);

    [Fact]
    public void E1_line_total_applies_waste_rate_and_location()
    {
        var ctx = Context([CmuWall], [new(1, Categories.Walls, "B2010.20", QuantitySource.Area, 100)], location: 0.95m);

        var estimate = EstimateAggregator.Estimate([Element(Categories.Walls, "Ext - CMU 8in", area: 1000)], ctx);

        var line = Assert.Single(estimate.Divisions.SelectMany(d => d.Lines));
        Assert.Equal(28_428.75m, line.Total);
        Assert.Equal(27.08m, line.UnitRate);
        Assert.Equal(1000.00m, line.Quantity);
        Assert.Equal(28_428.75m, estimate.DirectCost);
    }

    [Fact]
    public void E2_volume_converts_cubic_feet_to_cubic_yards()
    {
        var column = new CostItem("B1010.30", "B1010", "Concrete column", CostUnit.CY, 1150m, 0.03m);
        var ctx = Context([column], [new(1, Categories.StructuralColumns, "B1010.30", QuantitySource.Volume, 100)]);

        var estimate = EstimateAggregator.Estimate(
            [Element(Categories.StructuralColumns, "24x24", "Concrete-Rectangular-Column", volume: 2700)], ctx);

        var line = Assert.Single(estimate.Divisions.SelectMany(d => d.Lines));
        Assert.Equal(100.00m, line.Quantity);
        Assert.Equal(118_450.00m, line.Total);
    }

    [Fact]
    public void E3_markups_compound_in_sort_order()
    {
        var item = new CostItem("X", "B2010", "Flat", CostUnit.EA, 100_000m);
        Markup[] markups =
        [
            new("Escalation", 0.03m, 4),
            new("General Conditions", 0.08m, 1),
            new("Design Contingency", 0.10m, 3),
            new("Contractor OH&P", 0.10m, 2),
        ];
        var ctx = Context([item], [new(1, Categories.Doors, "X", QuantitySource.Count, 10)], markups: markups);

        var estimate = EstimateAggregator.Estimate([Element(Categories.Doors, "Door")], ctx);

        Assert.Equal(100_000.00m, estimate.DirectCost);
        Assert.Equal(
            ["General Conditions", "Contractor OH&P", "Design Contingency", "Escalation"],
            estimate.Markups.Select(m => m.Name));
        Assert.Equal([8_000.00m, 10_800.00m, 11_880.00m, 3_920.40m], estimate.Markups.Select(m => m.Amount));
        Assert.Equal(134_600.40m, estimate.TotalCost);
    }

    [Fact]
    public void E4_priority_then_specificity_then_lowest_id()
    {
        CostItem[] items =
        [
            new("BRICK", "B2010", "Brick", CostUnit.SF, 1m),
            new("CMU", "B2010", "CMU", CostUnit.SF, 1m),
            new("EXT", "B2010", "Generic exterior", CostUnit.SF, 1m),
            new("EXACT", "B2010", "Exact", CostUnit.SF, 1m),
        ];
        var wall = Element(Categories.Walls, "Ext - Brick on CMU", area: 10, parameters: (ParamKeys.Function, "Exterior"));
        MappingRule r1 = new(1, Categories.Walls, "BRICK", QuantitySource.Area, 100, TypeNameContains: "Brick");
        MappingRule r2 = new(2, Categories.Walls, "CMU", QuantitySource.Area, 100, TypeNameContains: "CMU");
        MappingRule r3 = new(3, Categories.Walls, "EXT", QuantitySource.Area, 50, ParamKey: ParamKeys.Function, ParamValue: "Exterior");
        MappingRule r4 = new(4, Categories.Walls, "EXACT", QuantitySource.Area, 1000, TypeNameEquals: "Ext - Brick on CMU");

        Assert.Equal(r1, new RuleMatcher([r3, r2, r1]).Match(wall));
        Assert.Equal(r4, new RuleMatcher([r3, r2, r1, r4]).Match(wall));
        Context(items, [r1, r2, r3, r4]).Validate();
    }

    [Fact]
    public void E5_unmatched_types_are_listed_as_unpriced()
    {
        var ctx = SampleLibrary.CreateContext(locationFactor: 1m);
        var elements = Enumerable.Range(0, 9)
            .Select(_ => Element(Categories.Walls, "Int - Gypsum Stud", area: 100, parameters: (ParamKeys.Function, "Interior")))
            .Append(Element(Categories.Walls, "SIP Panel 6in", area: 200))
            .ToList();

        var estimate = EstimateAggregator.Estimate(elements, ctx);

        var unpriced = Assert.Single(estimate.Unpriced);
        Assert.Equal("SIP Panel 6in", unpriced.TypeName);
        Assert.Equal(1, unpriced.Count);
        Assert.Equal(0.9, estimate.PricedCoverage, precision: 10);
        Assert.Equal(10, estimate.ElementCount);
    }

    [Fact]
    public void E6_demolished_and_secondary_option_elements_are_excluded()
    {
        var slab = new CostItem("B1010.10", "B1010", "Slab", CostUnit.SF, 22m);
        var ctx = Context([slab], [new(1, Categories.Floors, "B1010.10", QuantitySource.Area, 10)]);
        ElementDto[] floors =
        [
            Element(Categories.Floors, "Slab", "Floor", area: 1000),
            Element(Categories.Floors, "Slab", "Floor", area: 500, demolished: true),
            Element(Categories.Floors, "Slab", "Floor", area: 700, option: DesignOptionKind.Secondary),
            Element(Categories.Floors, "Slab", "Floor", area: 300, option: DesignOptionKind.Primary),
        ];

        var estimate = EstimateAggregator.Estimate(floors, ctx);

        Assert.Equal(1300, estimate.GrossFloorAreaSf);
        Assert.Equal(2, estimate.ElementCount);
        Assert.Equal(28_600.00m, estimate.DirectCost);
    }

    [Fact]
    public void E7_quantities_and_totals_round_half_away_from_zero()
    {
        var item = new CostItem("P", "C1010", "Partition", CostUnit.SF, 10.00m);
        var ctx = Context([item], [new(1, Categories.Walls, "P", QuantitySource.Area, 10)]);

        var estimate = EstimateAggregator.Estimate([Element(Categories.Walls, "W", area: 333.333)], ctx);

        var line = Assert.Single(estimate.Divisions.SelectMany(d => d.Lines));
        Assert.Equal(333.33m, line.Quantity);
        Assert.Equal(3_333.33m, line.Total);
    }

    [Fact]
    public void E8_allowances_are_priced_on_gross_floor_area()
    {
        var hvac = new CostItem("D30.ALW", "D3000", "HVAC allowance", CostUnit.GSF, 32.00m);
        var ctx = Context([hvac], [], location: 0.92m, gfaOverride: 44_000);

        var estimate = EstimateAggregator.Estimate([], ctx);

        var division = Assert.Single(estimate.Divisions);
        Assert.Equal("D30", division.Code);
        Assert.Equal("HVAC", division.Name);
        var line = Assert.Single(division.Lines);
        Assert.True(line.IsAllowance);
        Assert.Empty(line.ElementIds);
        Assert.Equal(1_295_360.00m, line.Total);
        Assert.Empty(estimate.TopDrivers);
    }

    [Fact]
    public void E9_zero_quantity_is_priced_at_zero_with_a_warning()
    {
        var ctx = Context([CmuWall], [new(1, Categories.Walls, "B2010.20", QuantitySource.Area, 100)]);

        var estimate = EstimateAggregator.Estimate([Element(Categories.Walls, "Ext - CMU", area: 0)], ctx);

        Assert.Equal(0m, estimate.DirectCost);
        Assert.Equal(1.0, estimate.PricedCoverage);
        Assert.Equal(["1 OST_Walls elements have zero Area"], estimate.Warnings);
    }

    [Fact]
    public void E10_rule_unit_mismatch_is_rejected()
    {
        var door = new CostItem("C1020.10", "C1020", "Door", CostUnit.EA, 1850m);
        var ctx = Context([door], [new(7, Categories.Walls, "C1020.10", QuantitySource.Area, 100)]);

        var ex = Assert.Throws<PricingConfigException>(ctx.Validate);
        var error = Assert.Single(ex.Errors);
        Assert.Contains("Rule 7", error);
        Assert.Contains("SF", error);
        Assert.Contains("EA", error);
    }
}
