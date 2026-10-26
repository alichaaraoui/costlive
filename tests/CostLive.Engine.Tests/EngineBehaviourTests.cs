using System.Diagnostics;
using CostLive.Contracts;
using CostLive.Engine;
using static CostLive.Engine.Tests.TestData;

namespace CostLive.Engine.Tests;

public class EngineBehaviourTests
{
    [Fact]
    public void Sample_library_is_valid()
    {
        SampleLibrary.CreateContext().Validate();
        Assert.Equal(33, SampleLibrary.Items.Count);
        Assert.Equal(29, SampleLibrary.Rules.Count);
    }

    [Theory]
    [InlineData("Ext - Brick on CMU", "Exterior", "Basic", "B2010.30")]
    [InlineData("Int - CMU Shaft 8in", "Interior", "Basic", "C1010.20")]
    [InlineData("Ext - Metal Panel on Stud", "Exterior", "Basic", "B2010.40")]
    [InlineData("Int - Gypsum Stud 4 7/8in", "Interior", "Basic", "C1010.10")]
    [InlineData("Ext - Storefront Curtain Wall", "Exterior", "Curtain", "B2020.20")]
    [InlineData("Ext - Mystery Cladding", "Exterior", "Basic", "B2010.90")]
    public void Sample_rules_price_demo_wall_types_as_intended(string type, string function, string kind, string expected)
    {
        var matcher = new RuleMatcher(SampleLibrary.Rules);
        var wall = Element(Categories.Walls, type, parameters: [(ParamKeys.Function, function), (ParamKeys.WallKind, kind)]);

        Assert.Equal(expected, matcher.Match(wall)?.CostItemCode);
    }

    [Fact]
    public void Walls_without_keyword_or_function_have_no_fallback()
    {
        Assert.Null(new RuleMatcher(SampleLibrary.Rules).Match(Element(Categories.Walls, "SIP Panel 6in")));
    }

    [Fact]
    public void Storefront_double_door_prefers_lower_rule_id_on_tie()
    {
        var door = Element(Categories.Doors, "Storefront Double", "Storefront Door");
        Assert.Equal("B2030.10", new RuleMatcher(SampleLibrary.Rules).Match(door)?.CostItemCode);
    }

    [Fact]
    public void Matching_is_case_insensitive_and_trims_exact_type_names()
    {
        MappingRule rule = new(1, Categories.Walls, "X", QuantitySource.Area, 1000, TypeNameEquals: "  sip panel 6IN ");
        Assert.Equal(rule, new RuleMatcher([rule]).Match(Element(Categories.Walls, "SIP Panel 6in ")));
    }

    [Fact]
    public void Specificity_breaks_priority_ties()
    {
        MappingRule broad = new(1, Categories.Walls, "A", QuantitySource.Area, 100, TypeNameContains: "CMU");
        MappingRule narrow = new(2, Categories.Walls, "B", QuantitySource.Area, 100, TypeNameContains: "CMU",
            ParamKey: ParamKeys.Function, ParamValue: "interior");
        var wall = Element(Categories.Walls, "Int - CMU", parameters: (ParamKeys.Function, "Interior"));

        Assert.Equal(narrow, new RuleMatcher([broad, narrow]).Match(wall));
    }

    [Fact]
    public void Validation_reports_every_problem()
    {
        CostItem[] items =
        [
            new("A", "B2010", "a", CostUnit.SF, -1m, 1.5m),
            new("A", "B2010", "dup", CostUnit.SF, 1m),
            new("G", "D3000", "allowance", CostUnit.GSF, 1m),
        ];
        MappingRule[] rules =
        [
            new(1, Categories.Walls, "MISSING", QuantitySource.Area, 10),
            new(2, Categories.Walls, "G", QuantitySource.Area, 10),
            new(3, Categories.Walls, "A", QuantitySource.Area, 10, ParamKey: "Function"),
        ];
        var ctx = new PricingContext(items, rules, 0m, [new("Bad", 1.5m, 1)], null, null, false);

        var ex = Assert.Throws<PricingConfigException>(ctx.Validate);

        Assert.Contains(ex.Errors, e => e.Contains("Duplicate cost item code A"));
        Assert.Contains(ex.Errors, e => e.Contains("negative rate"));
        Assert.Contains(ex.Errors, e => e.Contains("waste"));
        Assert.Contains(ex.Errors, e => e.Contains("MISSING does not exist"));
        Assert.Contains(ex.Errors, e => e.Contains("GSF allowance"));
        Assert.Contains(ex.Errors, e => e.Contains("Rule 3: ParamKey and ParamValue"));
        Assert.Contains(ex.Errors, e => e.Contains("Location factor"));
        Assert.Contains(ex.Errors, e => e.Contains("Markup Bad"));
    }

    [Fact]
    public void Empty_model_gives_zero_estimate_with_full_coverage()
    {
        var estimate = EstimateAggregator.Estimate([], SampleLibrary.CreateContext(budget: 1_000_000m));

        Assert.Equal(0m, estimate.TotalCost);
        Assert.Null(estimate.CostPerSf);
        Assert.Equal(-1_000_000m, estimate.Variance);
        Assert.Equal(1.0, estimate.PricedCoverage);
        Assert.Empty(estimate.Divisions);
    }

    [Fact]
    public void Budget_variance_and_cost_per_sf()
    {
        var slab = new CostItem("S", "B1010", "Slab", CostUnit.SF, 10m);
        var ctx = Context([slab], [new(1, Categories.Floors, "S", QuantitySource.Area, 10)], budget: 15_000m);

        var estimate = EstimateAggregator.Estimate([Element(Categories.Floors, "Slab", "Floor", area: 1000)], ctx);

        Assert.Equal(10_000m, estimate.TotalCost);
        Assert.Equal(10.00m, estimate.CostPerSf);
        Assert.Equal(-5_000m, estimate.Variance);
    }

    [Fact]
    public void Divisions_sorted_by_code_and_top_drivers_capped_at_five()
    {
        var elements = new List<ElementDto>
        {
            Element(Categories.Roofs, "TPO Membrane Roof", "Basic Roof", area: 1000),
            Element(Categories.Floors, "Slab on Grade 5in", "Floor", area: 1000),
            Element(Categories.Floors, "Concrete Slab 8in", "Floor", area: 1000),
            Element(Categories.Doors, "36x84", "Single-Flush"),
            Element(Categories.Windows, "48x72", "Fixed"),
            Element(Categories.Ceilings, "ACT 2x2", "Compound Ceiling", area: 1000),
            Element(Categories.Stairs, "Cast-in-Place", "Assembled Stair"),
        };

        var estimate = EstimateAggregator.Estimate(elements, SampleLibrary.CreateContext());

        var codes = estimate.Divisions.Select(d => d.Code).ToList();
        Assert.Equal(codes.Order(StringComparer.Ordinal), codes);
        Assert.Equal(5, estimate.TopDrivers.Count);
        Assert.All(estimate.TopDrivers, l => Assert.False(l.IsAllowance));
        Assert.True(estimate.TopDrivers.Zip(estimate.TopDrivers.Skip(1)).All(p => p.First.Total >= p.Second.Total));
        Assert.Equal(estimate.DirectCost, estimate.Divisions.Sum(d => d.Total));
    }

    [Fact]
    public void Same_input_gives_identical_output()
    {
        var elements = Enumerable.Range(0, 200)
            .Select(i => Element(Categories.Walls, i % 2 == 0 ? "Ext - Brick on CMU" : "Int - Gypsum Stud", area: 100 + i,
                parameters: (ParamKeys.Function, i % 2 == 0 ? "Exterior" : "Interior")))
            .ToList();
        var ctx = SampleLibrary.CreateContext();

        var a = EstimateAggregator.Estimate(elements, ctx);
        var b = EstimateAggregator.Estimate(elements, ctx);

        Assert.Equal(
            System.Text.Json.JsonSerializer.Serialize(a, ContractJson.Options),
            System.Text.Json.JsonSerializer.Serialize(b, ContractJson.Options));
    }

    [Fact]
    public void Prices_twenty_thousand_elements_quickly()
    {
        string[] types = ["Ext - Brick on CMU", "Int - Gypsum Stud", "Ext - Metal Panel on Stud", "Int - CMU Shaft", "SIP Panel"];
        var elements = Enumerable.Range(0, 20_000)
            .Select(i => Element(Categories.Walls, types[i % types.Length], area: 50 + i % 300,
                parameters: (ParamKeys.Function, i % 2 == 0 ? "Exterior" : "Interior")))
            .ToList();
        var ctx = SampleLibrary.CreateContext();
        EstimateAggregator.Estimate(elements, ctx); // warm up (JIT)

        var bestMs = long.MaxValue;
        EstimateCore? estimate = null;
        for (var run = 0; run < 3; run++)
        {
            var sw = Stopwatch.StartNew();
            estimate = EstimateAggregator.Estimate(elements, ctx);
            bestMs = Math.Min(bestMs, sw.ElapsedMilliseconds);
        }

        Assert.Equal(20_000, estimate!.ElementCount);
#if DEBUG
        const int budgetMs = 250;   // spec 02 §9 target is 50 ms in Release
#else
        const int budgetMs = 50;
#endif
        Assert.True(bestMs < budgetMs, $"took {bestMs} ms");
    }

    [Fact]
    public void Repricing_fifty_changed_elements_is_fast()
    {
        var elements = Enumerable.Range(0, 20_000)
            .Select(i => Element(Categories.Walls, i % 2 == 0 ? "Ext - Brick on CMU" : "Int - Gypsum Stud", area: 50 + i % 300,
                parameters: (ParamKeys.Function, i % 2 == 0 ? "Exterior" : "Interior")))
            .ToList();
        var pricer = new ElementPricer(SampleLibrary.CreateContext());
        var cache = elements.ToDictionary(e => e.Key, e => pricer.Price(e)!);
        EstimateAggregator.Aggregate(cache.Values, pricer); // warm up (JIT)

        var bestMs = long.MaxValue;
        for (var run = 0; run < 3; run++)
        {
            var sw = Stopwatch.StartNew();
            foreach (var e in elements.Skip(run * 50).Take(50))
                cache[e.Key] = pricer.Price(e with { Q = e.Q with { AreaSf = e.Q.AreaSf + 1 } })!;
            EstimateAggregator.Aggregate(cache.Values, pricer);
            bestMs = Math.Min(bestMs, sw.ElapsedMilliseconds);
        }

#if DEBUG
        const int budgetMs = 100;   // spec 02 §9 target is 10 ms in Release
#else
        const int budgetMs = 10;
#endif
        Assert.True(bestMs < budgetMs, $"took {bestMs} ms");
    }
}
