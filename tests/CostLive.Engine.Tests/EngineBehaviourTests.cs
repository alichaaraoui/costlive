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
        Assert.Equal(78, SampleLibrary.Items.Count);
        Assert.Equal(75, SampleLibrary.Rules.Count);
        Assert.Equal(SampleLibrary.Rules.Count, SampleLibrary.Rules.Select(r => r.Id).Distinct().Count());
    }

    [Theory]
    [InlineData("Ext - Brick on CMU", "Exterior", "Basic", "B2010.30")]
    [InlineData("Int - CMU Shaft 8in", "Interior", "Basic", "C1010.20")]
    [InlineData("Ext - Metal Panel on Stud", "Exterior", "Basic", "B2010.40")]
    [InlineData("Int - Gypsum Stud 4 7/8in", "Interior", "Basic", "C1010.10")]
    [InlineData("Ext - Storefront Curtain Wall", "Exterior", "Curtain", "B2020.24")]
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
        Assert.True(bestMs < OnThisMachine(budgetMs), $"took {bestMs} ms");
    }

    [Fact]
    public void Repricing_fifty_changed_elements_is_fast()
    {
        var elements = Enumerable.Range(0, 20_000)
            .Select(i => Element(Categories.Walls, i % 2 == 0 ? "Ext - Brick on CMU" : "Int - Gypsum Stud", area: 50 + i % 300,
                parameters: (ParamKeys.Function, i % 2 == 0 ? "Exterior" : "Interior")))
            .ToList();

        var bestMs = MeasureDeltas(elements, deltaSize: 50, runs: 3);

#if DEBUG
        const int budgetMs = 100;   // spec 02 §9 target is 10 ms in Release
#else
        const int budgetMs = 10;
#endif
        Assert.True(bestMs < OnThisMachine(budgetMs), $"took {bestMs} ms");
    }

    [Fact]
    public void Two_hundred_thousand_elements_take_a_hundred_element_delta_quickly()
    {
        // Assembly walls (4 lines each), type-priced walls, floors, doors, rooms and one unpriced type.
        var elements = new List<ElementDto>(200_000);
        for (var i = 0; i < 200_000; i++)
        {
            elements.Add((i % 10) switch
            {
                0 or 1 or 2 => Element(Categories.Walls, "Ext - Brick on CMU", area: 100 + i % 50, layers: BrickOnCmu(100 + i % 50),
                    parameters: (ParamKeys.Function, "Exterior")),
                3 or 4 or 5 => Element(Categories.Walls, "Int - Gypsum Stud", area: 50 + i % 300, parameters: (ParamKeys.Function, "Interior")),
                6 => Element(Categories.Floors, "Concrete Slab 8in", "Floor", area: 1000),
                7 => Element(Categories.Doors, "36x84", "Single-Flush"),
                8 => Element(Categories.Rooms, "Office", "Room", area: 400, length: 80,
                    parameters: [(ParamKeys.FloorFinish, "Carpet Tile"), (ParamKeys.WallFinish, "Paint"), (ParamKeys.HeightFt, "9")]),
                _ => Element(Categories.Walls, "SIP Panel 6in", area: 200),
            });
        }

        var bestMs = MeasureDeltas(elements, deltaSize: 100, runs: 5);

#if DEBUG
        const int budgetMs = 250;   // spec 02 §9 target is 50 ms in Release
#else
        const int budgetMs = 50;
#endif
        Assert.True(bestMs < OnThisMachine(budgetMs), $"took {bestMs} ms");
    }

    // Spec 02 §9 targets are for a dev laptop. Shared CI runners (2 vCPU, noisy neighbours) measured
    // 56 ms and 76 ms against the 50 ms target, so CI gets 3× headroom: still catches a real regression.
    private static int OnThisMachine(int budgetMs) =>
        Environment.GetEnvironmentVariable("CI") == "true" ? budgetMs * 3 : budgetMs;

    private static LayerDto[] BrickOnCmu(double area) =>
    [
        Layer(LayerFunctions.Finish1, "Masonry - Brick", 0.3, area),
        Layer(LayerFunctions.Membrane, "Air Barrier - Fluid Applied", 0, area),
        Layer(LayerFunctions.Insulation, "Insulation - Rigid Polyiso", 0.1667, area),
        Layer(LayerFunctions.Structure, "Masonry - Concrete Masonry Units", 0.6667, area),
    ];

    /// <summary>Incremental path used by the API (spec 02 §16): remove old, add re-priced, build. Best of <paramref name="runs"/>.</summary>
    private static long MeasureDeltas(List<ElementDto> elements, int deltaSize, int runs)
    {
        var pricer = new ElementPricer(SampleLibrary.CreateContext());
        var cache = elements.ToDictionary(e => e.Key, e => pricer.Price(e)!);
        var acc = new EstimateAccumulator(pricer);
        foreach (var p in cache.Values) acc.Add(p);
        acc.Build(); // warm up (JIT)

        var bestMs = long.MaxValue;
        for (var run = 0; run < runs; run++)
        {
            var sw = Stopwatch.StartNew();
            foreach (var e in elements.Skip(run * deltaSize).Take(deltaSize))
            {
                acc.Remove(cache[e.Key]);
                var changed = e with { Q = e.Q with { AreaSf = e.Q.AreaSf + 1 } };
                acc.Add(cache[e.Key] = pricer.Price(changed)!);
            }
            var estimate = acc.Build();
            bestMs = Math.Min(bestMs, sw.ElapsedMilliseconds);
            Assert.True(estimate.TotalCost > 0);
        }
        return bestMs;
    }
}
