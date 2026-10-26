using System.Text.Json;
using CostLive.Contracts;
using CostLive.Engine;
using CostLive.FakeRevit;

namespace CostLive.FakeRevit.Tests;

public class DemoBuildingTests
{
    /// <summary>Engine result for the base Demo Building with the sample library (spec 07 §5).</summary>
    public const decimal BaseTotal = 9_558_684.20m;
    public const decimal BaseDirect = 7_101_527.33m;

    [Fact]
    public void Generator_is_deterministic()
    {
        var a = JsonSerializer.Serialize(DemoBuilding.Generate(), ContractJson.Options);
        var b = JsonSerializer.Serialize(DemoBuilding.Generate(), ContractJson.Options);
        Assert.Equal(a, b);
    }

    [Fact]
    public void Has_613_elements_with_unique_keys_and_sequential_ids()
    {
        var elements = DemoBuilding.Generate();

        Assert.Equal(613, elements.Count);
        Assert.Equal(613, elements.Select(e => e.Key).Distinct().Count());
        Assert.Equal(Enumerable.Range(0, 613).Select(i => 100000L + i), elements.Select(e => e.ElementId));
        Assert.All(elements, e =>
        {
            Assert.Matches(@"^fake-[a-z-]+-\d+$", e.Key);
            Assert.Equal("New Construction", e.Phase);
            Assert.False(e.IsDemolished);
            Assert.Equal(DesignOptionKind.Main, e.OptionKind);
            Assert.Contains(e.Level, new[] { "Level 1", "Level 2", "Level 3", "Level 4", "Roof" });
        });
    }

    [Fact]
    public void Category_counts_match_the_spec_table()
    {
        var counts = DemoBuilding.Generate().GroupBy(e => e.Category).ToDictionary(g => g.Key, g => g.Count());

        Assert.Equal(20, counts[Categories.StructuralFoundation]);
        Assert.Equal(4, counts[Categories.Floors]);
        Assert.Equal(1, counts[Categories.Roofs]);
        Assert.Equal(16 + 120 + 8 + 3, counts[Categories.Walls]);
        Assert.Equal(8, counts[Categories.Ceilings]);
        Assert.Equal(80 + 8 + 3, counts[Categories.Doors]);
        Assert.Equal(90, counts[Categories.Windows]);
        Assert.Equal(80, counts[Categories.StructuralColumns]);
        Assert.Equal(160, counts[Categories.StructuralFraming]);
        Assert.Equal(6, counts[Categories.Stairs]);
        Assert.Equal(6, counts[Categories.Railings]);
        Assert.Equal(11, counts.Count);
    }

    [Fact]
    public void Type_counts_match_the_spec_table()
    {
        var types = DemoBuilding.Generate().GroupBy(e => (e.FamilyName, e.TypeName)).ToDictionary(g => g.Key, g => g.Count());

        Assert.Equal(1, types[("Curtain Wall", "Ext - Storefront Curtain Wall")]);
        Assert.Equal(3 + 6, types[("Basic Wall", "Ext - Brick on CMU")]);
        Assert.Equal(6, types[("Basic Wall", "Ext - Metal Panel on Stud")]);
        Assert.Equal(120, types[("Basic Wall", "Int - Gypsum Stud 4 7/8in")]);
        Assert.Equal(8, types[("Basic Wall", "Int - CMU Shaft 8in")]);
        Assert.Equal(3, types[("Basic Wall", "SIP Panel 6in")]);
        Assert.Equal(4, types[("Compound Ceiling", "ACT 2x2")]);
        Assert.Equal(4, types[("Compound Ceiling", "GWB Ceiling")]);
        Assert.Equal(1, types[("Floor", "Slab on Grade 5in")]);
        Assert.Equal(3, types[("Floor", "Concrete Slab 8in")]);
        Assert.Equal(80, types[("Single-Flush", "36x84")]);
        Assert.Equal(8, types[("Double-Flush", "Double 72x84")]);
        Assert.Equal(3, types[("Storefront Door", "Storefront Double")]);
    }

    [Fact]
    public void South_wall_keys_point_at_south_walls()
    {
        var byKey = DemoBuilding.Generate().ToDictionary(e => e.Key);

        Assert.Equal("Ext - Storefront Curtain Wall", byKey[DemoBuilding.SouthWallKey(1)].TypeName);
        for (var level = 2; level <= 4; level++)
        {
            var wall = byKey[DemoBuilding.SouthWallKey(level)];
            Assert.Equal($"Level {level}", wall.Level);
            Assert.Equal("Ext - Metal Panel on Stud", wall.TypeName);
        }
    }

    [Fact]
    public void Base_model_prices_to_the_pinned_total()
    {
        var estimate = EstimateAggregator.Estimate(DemoBuilding.Generate(), SampleLibrary.CreateContext());

        Assert.Equal(613, estimate.ElementCount);
        Assert.Equal(44_000, estimate.GrossFloorAreaSf);
        Assert.Equal(610.0 / 613.0, estimate.PricedCoverage, 12);
        var unpriced = Assert.Single(estimate.Unpriced);
        Assert.Equal(("Basic Wall", "SIP Panel 6in", 3), (unpriced.FamilyName, unpriced.TypeName, unpriced.Count));
        Assert.Empty(estimate.Warnings);

        Assert.Equal(BaseDirect, estimate.DirectCost);
        Assert.Equal(BaseTotal, estimate.TotalCost);
        Assert.Equal(217.24m, estimate.CostPerSf);
    }
}
