using CostLive.Contracts;
using CostLive.Engine;
using static CostLive.Engine.Tests.TestData;

namespace CostLive.Engine.Tests;

/// <summary>M19: <c>OST_Mass</c> elements and the sample <c>Mass *</c> rules (spec 02 §2, §11, appendix B; spec 11 §6).</summary>
public class RhinoMassTests
{
    private static PricingContext Sample(DesignStage stage = DesignStage.SchematicDesign, double? gfaOverride = null) =>
        new(SampleLibrary.Items, SampleLibrary.Rules, 1.00m, [], null, gfaOverride, IsSampleData: true, stage);

    private static ElementDto Mass(double floorAreaSf = 18_000, double volumeCf = 234_000,
        DesignOptionKind option = DesignOptionKind.Main) =>
        Element(Categories.Mass, "Massing", "Rhino", area: floorAreaSf, volume: volumeCf, option: option,
            parameters: [(ParamKeys.FloorToFloorFt, "13"), (ParamKeys.GlazingRatio, "0.4")]);

    /// <summary>Spec 11 §6 test R1: 100 × 60 × 39 ft box, floor-to-floor 13, glazing ratio 0.40.</summary>
    private static ElementDto[] R1() =>
    [
        Mass(),
        Element(Categories.Floors, "Mass slab", "Rhino", area: 6_000),
        Element(Categories.Floors, "Mass slab", "Rhino", area: 6_000),
        Element(Categories.Floors, "Mass slab", "Rhino", area: 6_000),
        Element(Categories.Walls, "Mass facade", "Rhino", area: 7_488, parameters: (ParamKeys.Function, "Exterior")),
        Element(Categories.CurtainWallPanels, "Mass glazing", "Rhino", area: 4_992),
        Element(Categories.Roofs, "Mass roof", "Rhino", area: 6_000),
    ];

    [Fact]
    public void Mass_role_is_never_priced_and_never_unpriced()
    {
        Assert.Equal(ElementRole.Mass, ElementPricer.RoleOf(Categories.Mass));
        var priced = new ElementPricer(Sample()).Price(Mass())!;
        Assert.Empty(priced.Lines);
        Assert.True(priced.IsPriced);
    }

    [Fact]
    public void R1_mass_prices_through_its_derived_elements()
    {
        var estimate = EstimateAggregator.Estimate(R1(), Sample());

        Assert.Equal(18_000, estimate.GrossFloorAreaSf);          // 3 derived floors × 6,000; the mass adds nothing
        Assert.Equal(6, estimate.ElementCount);                    // the mass is not an element
        Assert.Equal(1.0, estimate.PricedCoverage);
        Assert.Empty(estimate.Unpriced);

        var lines = estimate.Divisions.SelectMany(d => d.Lines).ToDictionary(l => l.CostItemCode);
        Assert.Equal(407_880.00m, lines["B1010.10"].Total);     // slab 18,000 × 1.03 × 22.00
        Assert.Equal(275_184.00m, lines["B2010.90"].Total);     // facade 7,488 × 1.05 × 35.00
        Assert.Equal(483_724.80m, lines["B2020.20"].Total);     // glazing 4,992 × 1.02 × 95.00
        Assert.Equal(100_800.00m, lines["B3010.10"].Total);     // roof 6,000 × 1.05 × 16.00
        Assert.Equal(1_332_000.00m, lines.Values.Where(l => l.Unit == "GSF").Sum(l => l.Total));   // 74.00/GSF × 18,000
        Assert.Equal(2_599_588.80m, estimate.DirectCost);
        Assert.All(lines.Values.Where(l => l.Unit != "GSF"), l => Assert.Equal(LineSources.Type, l.Source));
    }

    [Theory]
    [InlineData(Categories.Floors, "Mass slab", null, "B1010.10")]
    [InlineData(Categories.Walls, "Mass facade", "Exterior", "B2010.90")]
    [InlineData(Categories.CurtainWallPanels, "Mass glazing", null, "B2020.20")]
    [InlineData(Categories.Roofs, "Mass roof", null, "B3010.10")]
    public void Mass_types_match_their_keyword_rules(string category, string type, string? function, string expected)
    {
        var matcher = new RuleMatcher(SampleLibrary.Rules);
        var element = function is null
            ? Element(category, type, "Rhino", area: 100)
            : Element(category, type, "Rhino", area: 100, parameters: (ParamKeys.Function, function));
        var rule = matcher.Match(element)!;
        Assert.Equal((expected, 100), (rule.CostItemCode, rule.Priority));
    }

    [Fact]
    public void A_mass_alone_adds_nothing()
    {
        var estimate = EstimateAggregator.Estimate([Mass()], Sample());
        Assert.Equal(0, estimate.GrossFloorAreaSf);
        Assert.Equal(0, estimate.ElementCount);
        Assert.Equal(1.0, estimate.PricedCoverage);
        Assert.Empty(estimate.Unpriced);
        Assert.Equal(0m, estimate.DirectCost);
        Assert.Empty(estimate.Warnings);
    }

    [Fact]
    public void Mass_in_a_design_option_is_not_an_option_element()
    {
        var estimate = EstimateAggregator.Estimate([Mass(option: DesignOptionKind.Secondary)], Sample());
        Assert.Empty(estimate.OptionSets!);
    }

    [Fact]
    public void Concept_stage_widens_the_range_of_a_massing_estimate()
    {
        var estimate = EstimateAggregator.Estimate(R1(), Sample(DesignStage.Concept));
        Assert.Equal((DesignStage.Concept, -0.20m, 0.30m), (estimate.Range!.Stage, estimate.Range.LowPercent, estimate.Range.HighPercent));
    }

    [Fact]
    public void Heatmap_never_colours_the_mass()
    {
        var pricer = new ElementPricer(Sample());
        var model = R1();
        var values = HeatmapBuilder.Values(model.Select(e => pricer.Price(e)!), HeatmapBuilder.MetricCost).ToList();
        Assert.Equal(6, values.Count);
        Assert.DoesNotContain(values, v => v.ElementId == model[0].ElementId);
    }

    [Fact]
    public void Rules_on_masses_are_rejected()
    {
        var rules = SampleLibrary.Rules.Append(new MappingRule(999, Categories.Mass, "B1010.10", QuantitySource.Area, 100)).ToArray();
        var ex = Assert.Throws<PricingConfigException>(() =>
            new PricingContext(SampleLibrary.Items, rules, 1.00m, [], null, null, IsSampleData: true).Validate());
        Assert.Contains(ex.Errors, e => e.Contains("Rule 999") && e.Contains(Categories.Mass));
    }
}
