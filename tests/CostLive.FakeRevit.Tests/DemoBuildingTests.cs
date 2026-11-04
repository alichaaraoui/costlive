using System.Text.Json;
using CostLive.Contracts;
using CostLive.Engine;
using CostLive.FakeRevit;

namespace CostLive.FakeRevit.Tests;

public class DemoBuildingTests
{
    /// <summary>
    /// Engine result for the base Demo Building with the sample library (spec 07 §5). M3 pinned $9,558,684.20; M9 adds
    /// assembly pricing, rooms, curtain panels and mullions, fixtures, casework, equipment and site, and lowers the plumbing
    /// allowance to $9/GSF now that fixtures are priced.
    /// </summary>
    public const decimal BaseTotal = 9_903_970.13m;
    public const decimal BaseDirect = 7_358_054.01m;

    /// <summary>Seeded Demo Building budget (spec 03 §3): base is Under, Level 5 (step 5) goes Over.</summary>
    public const decimal Budget = 10_500_000m;

    [Fact]
    public void Generator_is_deterministic()
    {
        var a = JsonSerializer.Serialize(DemoBuilding.Generate(), ContractJson.Options);
        var b = JsonSerializer.Serialize(DemoBuilding.Generate(), ContractJson.Options);
        Assert.Equal(a, b);
    }

    [Fact]
    public void Has_759_elements_with_unique_keys_and_sequential_ids()
    {
        var elements = DemoBuilding.Generate();

        Assert.Equal(DemoBuilding.ElementCount, elements.Count);
        Assert.Equal(759, elements.Select(e => e.Key).Distinct().Count());
        Assert.Equal(Enumerable.Range(0, 759).Select(i => 100000L + i), elements.Select(e => e.ElementId));
        Assert.All(elements, e =>
        {
            Assert.Matches(@"^fake-[a-z-]+-\d+$", e.Key);
            Assert.Equal("New Construction", e.Phase);
            Assert.False(e.IsDemolished);
            Assert.Contains(e.Level, new[] { "Level 1", "Level 2", "Level 3", "Level 4", "Roof" });
        });
    }

    [Fact]
    public void The_m3_shell_keeps_its_keys_and_ids()
    {
        var shell = DemoBuilding.Generate().Take(DemoBuilding.ShellElementCount).ToList();
        Assert.Equal("fake-footing-1", shell[0].Key);
        Assert.Equal(("fake-railing-6", 100612L), (shell[^1].Key, shell[^1].ElementId));
    }

    [Fact]
    public void Category_counts_match_the_spec_table()
    {
        var counts = DemoBuilding.Generate().GroupBy(e => e.Category).ToDictionary(g => g.Key, g => g.Count());

        Assert.Equal(20, counts[Categories.StructuralFoundation]);
        Assert.Equal(4, counts[Categories.Floors]);
        Assert.Equal(1, counts[Categories.Roofs]);
        Assert.Equal(16 + 120 + 8 + 3 + 3, counts[Categories.Walls]);
        Assert.Equal(8, counts[Categories.Ceilings]);
        Assert.Equal(80 + 8 + 3, counts[Categories.Doors]);
        Assert.Equal(90, counts[Categories.Windows]);
        Assert.Equal(80, counts[Categories.StructuralColumns]);
        Assert.Equal(160, counts[Categories.StructuralFraming]);
        Assert.Equal(6, counts[Categories.Stairs]);
        Assert.Equal(6, counts[Categories.Railings]);
        Assert.Equal(44, counts[Categories.CurtainWallPanels]);
        Assert.Equal(26, counts[Categories.CurtainWallMullions]);
        Assert.Equal(16, counts[Categories.Rooms]);
        Assert.Equal(4, counts[Categories.Areas]);
        Assert.Equal(6 + 3 * 9, counts[Categories.PlumbingFixtures]);
        Assert.Equal(15, counts[Categories.Casework]);
        Assert.Equal(3, counts[Categories.SpecialtyEquipment]);
        Assert.Equal(1, counts[Categories.Toposolid]);
        Assert.Equal(1, counts[Categories.GenericModel]);
        Assert.Equal(20, counts.Count);
    }

    [Fact]
    public void Type_counts_match_the_spec_table()
    {
        var types = DemoBuilding.Generate().GroupBy(e => (e.FamilyName, e.TypeName)).ToDictionary(g => g.Key, g => g.Count());

        Assert.Equal(1, types[("Curtain Wall", "Ext - Storefront Curtain Wall")]);
        Assert.Equal(3 + 6, types[("Basic Wall", "Ext - Brick on CMU")]);
        Assert.Equal(6 + 3, types[("Basic Wall", "Ext - Metal Panel on Stud")]);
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
        Assert.Equal(44, types[("System Panel", "Glazed")]);
        Assert.Equal(15, types[("Toilet-Commercial-Wall", "Wall-Hung 19in")]);
        Assert.Equal(1, types[("Bike Rack", "5 Bike")]);
    }

    [Fact]
    public void Walls_floors_and_roof_carry_compound_layers_except_the_curtain_wall()
    {
        var elements = DemoBuilding.Generate();

        Assert.All(elements.Where(e => e.Category is Categories.Walls or Categories.Floors or Categories.Roofs), e =>
        {
            if (e.FamilyName == "Curtain Wall") { Assert.Null(e.Layers); return; }
            Assert.NotEmpty(e.Layers!);
            Assert.All(e.Layers!, l => Assert.Equal(e.Q.AreaSf, l.AreaSf));
            Assert.All(e.Layers!, l => Assert.Equal(l.AreaSf * l.ThicknessFt, l.VolumeCf));
            Assert.All(e.Layers!.Where(l => l.Function == LayerFunctions.Membrane), l => Assert.Equal(0, l.ThicknessFt));
        });
        Assert.All(elements.Where(e => e.Category is not (Categories.Walls or Categories.Floors or Categories.Roofs)), e => Assert.Null(e.Layers));

        var brick = elements.First(e => e.TypeName == "Ext - Brick on CMU");
        Assert.Equal(
            [DemoBuilding.Materials.Brick, DemoBuilding.Materials.AirBarrier, DemoBuilding.Materials.RigidInsulation, DemoBuilding.Materials.Cmu],
            brick.Layers!.Select(l => l.Material));
    }

    [Fact]
    public void East_facade_option_set_has_a_primary_brick_and_a_secondary_metal_panel_option()
    {
        var elements = DemoBuilding.Generate();
        var byKey = elements.ToDictionary(e => e.Key);

        var options = elements.Where(e => e.DesignOption is not null).ToList();
        Assert.Equal(6, options.Count);
        Assert.All(options, e => Assert.Equal(DemoBuilding.OptionSet, e.DesignOptionSet));
        Assert.All(elements.Where(e => e.DesignOption is null), e => Assert.Equal(DesignOptionKind.Main, e.OptionKind));

        for (var level = 2; level <= 4; level++)
        {
            var east = byKey[DemoBuilding.EastWallKey(level)];
            Assert.Equal(("Ext - Brick on CMU", $"Level {level}", DesignOptionKind.Primary, "Brick"), (east.TypeName, east.Level, east.OptionKind, east.DesignOption));
        }
        var secondary = options.Where(e => e.OptionKind == DesignOptionKind.Secondary).ToList();
        Assert.Equal(3, secondary.Count);
        Assert.All(secondary, e => Assert.Equal(("Ext - Metal Panel on Stud", "Metal Panel", 1400.0), (e.TypeName, e.DesignOption, e.Q.AreaSf)));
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
            Assert.Null(wall.DesignOption);
        }
    }

    [Fact]
    public void Base_model_prices_to_the_pinned_total()
    {
        var estimate = EstimateAggregator.Estimate(DemoBuilding.Generate(), SampleLibrary.CreateContext(budget: Budget));

        // 759 generated − 16 rooms − 4 areas − 3 secondary-option walls = 736 included elements.
        Assert.Equal(736, estimate.ElementCount);
        Assert.Equal(44_000, estimate.GrossFloorAreaSf);
        Assert.Equal(732.0 / 736.0, estimate.PricedCoverage, 12);
        Assert.Equal(
            [("Basic Wall", "SIP Panel 6in", 3), ("Bike Rack", "5 Bike", 1)],
            estimate.Unpriced.Select(u => (u.FamilyName, u.TypeName, u.Count)));
        Assert.Equal("G2040.10", estimate.Unpriced[1].Suggestions![0].CostItemCode);
        Assert.Equal(["3 rooms have wall finish \"Vinyl Wallcovering\" with no finish rule"], estimate.Warnings);

        Assert.Equal(BaseDirect, estimate.DirectCost);
        Assert.Equal(BaseTotal, estimate.TotalCost);
        Assert.Equal(225.09m, estimate.CostPerSf);
        Assert.Equal(BudgetStatus.Under, estimate.BudgetStatus);
        Assert.Equal(new CostRangeDto(DesignStage.SchematicDesign, 8_418_374.61m, 11_938_245.59m, -0.15m, 0.2054m), estimate.Range);
        Assert.Equal(new CarbonDto(1_322_470.56m, 30.06m, true), estimate.Carbon);

        var sources = estimate.Divisions.SelectMany(d => d.Lines).GroupBy(l => l.Source).ToDictionary(g => g.Key!, g => g.Count());
        Assert.Equal(16, sources[LineSources.Assembly]);
        Assert.Equal(9, sources[LineSources.Room]);
        Assert.Equal(4, sources[LineSources.Allowance]);
    }

    [Fact]
    public void East_facade_metal_panel_option_costs_more_than_brick()
    {
        var estimate = EstimateAggregator.Estimate(DemoBuilding.Generate(), SampleLibrary.CreateContext(budget: Budget));

        var set = Assert.Single(estimate.OptionSets!);
        Assert.Equal("East Facade", set.Name);
        Assert.Equal(new OptionDto("Brick", true, BaseTotal, 0m, 3, []), set.Options[0] with { Divisions = [] });
        var metal = set.Options[1];
        Assert.Equal(("Metal Panel", false, 9_914_033.99m, 10_063.86m, 3), (metal.Name, metal.IsPrimary, metal.Total, metal.DeltaVsPrimary, metal.ElementCount));
        Assert.Equal([new DivisionDeltaDto("B20", "Exterior Enclosure", 7_476.84m)], metal.Divisions);
    }
}
