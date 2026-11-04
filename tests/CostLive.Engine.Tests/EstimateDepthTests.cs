using System.Text.Json;
using CostLive.Contracts;
using CostLive.Engine;
using static CostLive.Engine.Tests.TestData;

namespace CostLive.Engine.Tests;

/// <summary>Spec 02 §10–16 worked examples (E11–E22). Every number is from the spec and must match exactly.</summary>
public class EstimateDepthTests
{
    private static PricingContext Sample(decimal location = 1.00m, decimal? budget = null, double? gfaOverride = null,
        DesignStage stage = DesignStage.SchematicDesign, IReadOnlyList<Markup>? markups = null) =>
        new(SampleLibrary.Items, SampleLibrary.Rules, location, markups ?? [], budget, gfaOverride, IsSampleData: true, stage);

    private static LayerDto[] BrickOnCmu(double area) =>
    [
        Layer(LayerFunctions.Finish1, "Masonry - Brick", 0.3, area),
        Layer(LayerFunctions.Membrane, "Air Barrier - Fluid Applied", 0, area),
        Layer(LayerFunctions.Insulation, "Insulation - Rigid Polyiso", 0.1667, area),
        Layer(LayerFunctions.Structure, "Masonry - Concrete Masonry Units", 0.6667, area),
    ];

    private static ElementDto BrickWall(double area, LayerDto[]? layers) =>
        Element(Categories.Walls, "Ext - Brick on CMU", area: area, layers: layers, parameters: (ParamKeys.Function, "Exterior"));

    private static IEnumerable<LineDto> Lines(EstimateCore e) => e.Divisions.SelectMany(d => d.Lines);

    // --- §10.1 assemblies ----------------------------------------------------------------------------

    [Fact]
    public void E11_compound_wall_is_priced_layer_by_layer()
    {
        var estimate = EstimateAggregator.Estimate([BrickWall(1000, BrickOnCmu(1000))], Sample());

        var lines = Lines(estimate).ToDictionary(l => l.CostItemCode);
        Assert.Equal(4, lines.Count);
        Assert.Equal(21_000.00m, lines["B2010.31"].Total);   // brick 1000 × 1.05 × 20.00
        Assert.Equal(2_362.50m, lines["B2010.61"].Total);    // air barrier 1000 × 1.05 × 2.25
        Assert.Equal(3_937.50m, lines["B2010.51"].Total);    // rigid 1000 × 1.05 × 3.75
        Assert.Equal(14_700.00m, lines["B2010.21"].Total);   // CMU backup 1000 × 1.05 × 14.00
        Assert.All(lines.Values, l => Assert.Equal(LineSources.Assembly, l.Source));
        Assert.All(lines.Values, l => Assert.Equal(1, l.ElementCount));
        Assert.Equal(42_000.00m, estimate.DirectCost);
        Assert.Equal(1.0, estimate.PricedCoverage);
    }

    [Fact]
    public void E12_an_unmatched_layer_falls_back_to_the_type_rule_but_an_unmatched_membrane_does_not()
    {
        var withStone = BrickOnCmu(1000).Append(Layer(LayerFunctions.Finish2, "Stone - Limestone", 0.1, 1000)).ToArray();
        var fallback = EstimateAggregator.Estimate([BrickWall(1000, withStone)], Sample());
        var line = Assert.Single(Lines(fallback));
        Assert.Equal(("B2010.30", 39_900.00m, LineSources.Type), (line.CostItemCode, line.Total, line.Source));

        var withWrap = BrickOnCmu(1000).Append(Layer(LayerFunctions.Membrane, "Building Wrap", 0, 1000)).ToArray();
        Assert.Equal(42_000.00m, EstimateAggregator.Estimate([BrickWall(1000, withWrap)], Sample()).DirectCost);

        // Only materialless layers, or only membranes: nothing required matched, so the type rule prices it.
        var hollow = new[] { Layer(LayerFunctions.Structure, null, 0.5, 1000), Layer(LayerFunctions.Membrane, "Air Barrier", 0, 1000) };
        Assert.Equal(39_900.00m, EstimateAggregator.Estimate([BrickWall(1000, hollow)], Sample()).DirectCost);
    }

    [Fact]
    public void E13_volume_layers_price_concrete_by_the_cubic_yard()
    {
        ElementDto[] floors =
        [
            Element(Categories.Floors, "Concrete Slab 8in", "Floor", area: 10_000,
                layers: [Layer(LayerFunctions.Structure, "Concrete - Cast-in-Place Concrete", 0.675, 10_000)]),
            Element(Categories.Floors, "Slab on Grade 5in", "Floor", area: 2_700,
                layers: [Layer(LayerFunctions.Structure, "Concrete - Cast-in-Place Concrete", 0.5, 2_700),
                         Layer(LayerFunctions.Membrane, "Vapor Retarder", 0, 2_700)]),
        ];

        var lines = Lines(EstimateAggregator.Estimate(floors, Sample())).ToDictionary(l => l.CostItemCode);

        Assert.Equal((250.00m, 225_312.50m), (lines["B1010.11"].Quantity, lines["B1010.11"].Total));   // 6,750 CF = 250 CY × 1.03 × 875
        Assert.Equal((50.00m, 30_900.00m), (lines["A1030.11"].Quantity, lines["A1030.11"].Total));     // 1,350 CF = 50 CY × 1.03 × 600
        Assert.Equal(2_409.75m, lines["A1030.12"].Total);                                               // 2,700 × 1.05 × 0.85
        Assert.Equal("CY", lines["B1010.11"].Unit);
    }

    // --- §10.2 rooms -----------------------------------------------------------------------------------

    [Fact]
    public void E14_room_finishes_price_floor_wall_and_base_and_warn_about_unmatched_ones()
    {
        var room = Element(Categories.Rooms, "Office", "Room", area: 1000, length: 130, parameters:
        [
            (ParamKeys.FloorFinish, "Carpet Tile"), (ParamKeys.WallFinish, " Paint "), (ParamKeys.BaseFinish, "Rubber Base"),
            (ParamKeys.CeilingFinish, "ACT 2x2"), (ParamKeys.HeightFt, "9.5"),
        ]);

        var estimate = EstimateAggregator.Estimate([room], Sample());

        var lines = Lines(estimate).ToDictionary(l => l.CostItemCode);
        Assert.Equal(6_825.00m, lines["C3020.10"].Total);                                   // 1000 × 1.05 × 6.50
        Assert.Equal((1_235.00m, 1_976.00m), (lines["C3010.10"].Quantity, lines["C3010.10"].Total)); // 130 × 9.5 = 1,235 SF × 1.60
        Assert.Equal((130.00m, 580.13m), (lines["C3020.50"].Quantity, lines["C3020.50"].Total));     // 130 × 1.05 × 4.25 = 580.125
        Assert.All(lines.Values, l => Assert.Equal(LineSources.Room, l.Source));
        Assert.Equal(9_381.13m, estimate.DirectCost);
        Assert.Equal(["1 room has ceiling finish \"ACT 2x2\" with no finish rule"], estimate.Warnings);

        // Rooms are never unpriced and don't count as elements.
        Assert.Empty(estimate.Unpriced);
        Assert.Equal(0, estimate.ElementCount);
        Assert.Equal(1.0, estimate.PricedCoverage);
    }

    [Fact]
    public void Room_without_finishes_or_height_adds_nothing_but_a_zero_area_warning_for_walls()
    {
        var bare = Element(Categories.Rooms, "Storage", "Room", area: 100, length: 40);
        var noHeight = Element(Categories.Rooms, "Storage", "Room", area: 100, length: 40, parameters: (ParamKeys.WallFinish, "Paint"));

        var estimate = EstimateAggregator.Estimate([bare, noHeight], Sample());

        Assert.Equal(0m, estimate.DirectCost);
        Assert.Empty(estimate.Unpriced);
        Assert.Equal(["1 OST_Rooms elements have zero Area"], estimate.Warnings);
    }

    // --- §11 GFA -----------------------------------------------------------------------------------------

    [Fact]
    public void E15_gross_areas_define_gfa_and_the_override_still_wins()
    {
        ElementDto[] model =
        [
            Element(Categories.Floors, "Concrete Slab 8in", "Floor", area: 11_000),
            Element(Categories.Floors, "Concrete Slab 8in", "Floor", area: 11_000),
            Element(Categories.Areas, "Level 1", "Area", area: 10_500, parameters: (ParamKeys.AreaScheme, "Gross Building")),
            Element(Categories.Areas, "Level 2", "Area", area: 10_600, parameters: (ParamKeys.AreaScheme, "Gross Building")),
            Element(Categories.Areas, "Level 2", "Area", area: 9_000, parameters: (ParamKeys.AreaScheme, "Rentable")),
        ];

        Assert.Equal(22_000, EstimateAggregator.Estimate(model.Take(2), Sample()).GrossFloorAreaSf);
        var withAreas = EstimateAggregator.Estimate(model, Sample());
        Assert.Equal(21_100, withAreas.GrossFloorAreaSf);
        Assert.Equal(2, withAreas.ElementCount);   // areas are not elements
        Assert.Empty(withAreas.Unpriced);
        Assert.Equal(25_000, EstimateAggregator.Estimate(model, Sample(gfaOverride: 25_000)).GrossFloorAreaSf);
    }

    // --- §12 carbon ----------------------------------------------------------------------------------------

    [Fact]
    public void E16_embodied_carbon_per_line_division_and_project()
    {
        var estimate = EstimateAggregator.Estimate([BrickWall(1000, BrickOnCmu(1000))], Sample(gfaOverride: 1000));

        var lines = Lines(estimate).ToDictionary(l => l.CostItemCode);
        Assert.Equal(5_250.00m, lines["B2010.31"].CarbonKgCo2e);   // 1000 × 1.05 × 5.0
        Assert.Equal(420.00m, lines["B2010.61"].CarbonKgCo2e);
        Assert.Equal(1_890.00m, lines["B2010.51"].CarbonKgCo2e);
        Assert.Equal(7_875.00m, lines["B2010.21"].CarbonKgCo2e);
        var b20 = estimate.Divisions.Single(d => d.Code == "B20");
        Assert.Equal(15_435.00m, b20.CarbonKgCo2e);
        Assert.Null(estimate.Divisions.Single(d => d.Code == "D30").CarbonKgCo2e);   // allowances have no factor

        Assert.Equal(new CarbonDto(15_435.00m, 15.44m, IsSampleData: true), estimate.Carbon);
    }

    [Fact]
    public void Carbon_is_null_when_no_item_has_a_factor()
    {
        var item = new CostItem("X", "B2010", "No factor", CostUnit.SF, 10m);
        var ctx = Context([item], [new(1, Categories.Walls, "X", QuantitySource.Area, 10)]);
        var estimate = EstimateAggregator.Estimate([Element(Categories.Walls, "W", area: 10)], ctx);

        Assert.Null(estimate.Carbon);
        Assert.Null(Lines(estimate).Single().CarbonKgCo2e);
    }

    // --- §13 range and budget status -----------------------------------------------------------------

    [Theory]
    [InlineData(DesignStage.Concept, 1.0, 800_000.00, 1_300_000.00, -0.20, 0.30)]
    [InlineData(DesignStage.SchematicDesign, 1.0, 850_000.00, 1_200_000.00, -0.15, 0.20)]
    [InlineData(DesignStage.SchematicDesign, 0.9, 850_000.00, 1_300_000.00, -0.15, 0.30)]
    [InlineData(DesignStage.DesignDevelopment, 1.0, 900_000.00, 1_150_000.00, -0.10, 0.15)]
    [InlineData(DesignStage.ConstructionDocuments, 0.75, 950_000.00, 1_350_000.00, -0.05, 0.35)]
    public void E17_range_by_design_stage_widened_by_unpriced_share(
        DesignStage stage, double coverage, double low, double high, double lowPct, double highPct)
    {
        var range = EstimateAggregator.Range(1_000_000m, stage, coverage);
        Assert.Equal(new CostRangeDto(stage, (decimal)low, (decimal)high, (decimal)lowPct, (decimal)highPct), range);
    }

    [Fact]
    public void E17_range_on_a_full_estimate_uses_its_total_and_coverage()
    {
        // E5's model at location 1.00 with the default markups: 9 partitions priced, 1 SIP wall unpriced.
        var elements = Enumerable.Range(0, 9)
            .Select(_ => Element(Categories.Walls, "Int - Gypsum Stud", area: 100, parameters: (ParamKeys.Function, "Interior")))
            .Append(Element(Categories.Walls, "SIP Panel 6in", area: 200))
            .ToList();

        var estimate = EstimateAggregator.Estimate(elements, Sample(markups: SampleLibrary.Markups));

        Assert.Equal(13_608.00m, estimate.DirectCost);   // 900 × 1.08 × 14.00
        Assert.Equal(18_316.42m, estimate.TotalCost);
        Assert.Equal(new CostRangeDto(DesignStage.SchematicDesign, 15_568.96m, 23_811.35m, -0.15m, 0.30m), estimate.Range);
    }

    [Theory]
    [InlineData(969_999.99, "Under")]
    [InlineData(970_000.00, "Near")]
    [InlineData(1_000_000.00, "Near")]
    [InlineData(1_000_000.01, "Over")]
    public void E18_budget_status_uses_the_near_band(double total, string expected)
    {
        Assert.Equal(Enum.Parse<BudgetStatus>(expected), EstimateAggregator.StatusFor((decimal)total, 1_000_000m, 0.03m));
    }

    [Fact]
    public void E18_no_budget_is_none_and_the_estimate_carries_the_status()
    {
        Assert.Equal(BudgetStatus.None, EstimateAggregator.StatusFor(5m, null, 0.03m));
        var wall = BrickWall(1000, null);   // 39,900.00 direct, no markups
        Assert.Equal(BudgetStatus.Over, EstimateAggregator.Estimate([wall], Sample(budget: 39_899.99m)).BudgetStatus);
        Assert.Equal(BudgetStatus.Near, EstimateAggregator.Estimate([wall], Sample(budget: 40_000m)).BudgetStatus);
        Assert.Equal(BudgetStatus.Under, EstimateAggregator.Estimate([wall], Sample(budget: 50_000m)).BudgetStatus);
    }

    // --- §14 design options ----------------------------------------------------------------------------

    [Fact]
    public void E19_option_sets_compare_each_option_against_the_primary()
    {
        ElementDto[] model =
        [
            Element(Categories.Walls, "Ext - Brick on CMU", area: 1000, option: DesignOptionKind.Primary, optionName: "Brick",
                optionSet: "East Facade", parameters: (ParamKeys.Function, "Exterior")),
            Element(Categories.Walls, "Ext - Metal Panel on Stud", area: 1000, option: DesignOptionKind.Secondary, optionName: "Metal Panel",
                optionSet: "East Facade", parameters: (ParamKeys.Function, "Exterior")),
        ];

        var estimate = EstimateAggregator.Estimate(model, Sample(markups: SampleLibrary.Markups));

        Assert.Equal(39_900.00m, estimate.DirectCost);      // the secondary option is excluded
        Assert.Equal(53_705.56m, estimate.TotalCost);
        Assert.Equal(1, estimate.ElementCount);

        var set = Assert.Single(estimate.OptionSets!);
        Assert.Equal("East Facade", set.Name);
        Assert.Equal(2, set.Options.Count);
        var brick = set.Options[0];
        Assert.Equal(new OptionDto("Brick", true, 53_705.56m, 0m, 1, []), brick with { Divisions = [] });
        Assert.Empty(brick.Divisions);
        var metal = set.Options[1];
        Assert.Equal(("Metal Panel", false, 59_358.78m, 5_653.22m, 1), (metal.Name, metal.IsPrimary, metal.Total, metal.DeltaVsPrimary, metal.ElementCount));
        Assert.Equal([new DivisionDeltaDto("B20", "Exterior Enclosure", 4_200.00m)], metal.Divisions);   // 44,100 − 39,900
    }

    [Fact]
    public void No_design_options_gives_an_empty_list()
    {
        Assert.Empty(EstimateAggregator.Estimate([BrickWall(10, null)], Sample()).OptionSets!);
    }

    // --- §15 suggestions -------------------------------------------------------------------------------

    [Fact]
    public void E20_suggestions_rank_items_by_token_overlap_within_the_categorys_units()
    {
        var estimate = EstimateAggregator.Estimate(
        [
            Element(Categories.Walls, "SIP Panel 6in", area: 200),
            Element(Categories.GenericModel, "5 Bike", "Bike Rack"),
        ], Sample());

        var sip = estimate.Unpriced.Single(u => u.TypeName == "SIP Panel 6in").Suggestions!;
        Assert.Equal(3, sip.Count);
        Assert.Equal(["B2020.29", "B2010.40", "B2020.21"], sip.Select(s => s.CostItemCode));
        Assert.Equal([0.62, 0.58, 0.58], sip.Select(s => s.Confidence));
        Assert.Equal("Matches \"panel\" (wall)", sip[0].Reason);

        var rack = Assert.Single(estimate.Unpriced.Single(u => u.TypeName == "5 Bike").Suggestions!);
        Assert.Equal(new MappingSuggestionDto("G2040.10", "Site furnishings, bicycle rack", 0.73, "Matches \"bicycle\", \"rack\""), rack);
    }

    [Fact]
    public void Suggestions_respect_units_codes_and_unknown_categories()
    {
        var suggester = new MappingSuggester(SampleLibrary.Items);

        // Doors are counted: only EA items, never SF door-ish items or GSF allowances.
        var door = suggester.Suggest(Categories.Doors, "Single-Flush", "Hollow Metal 36x84");
        Assert.NotEmpty(door);
        Assert.All(door, s => Assert.Equal(CostUnit.EA, SampleLibrary.Items.Single(i => i.Code == s.CostItemCode).Unit));

        var coded = suggester.Suggest(Categories.Walls, "Basic Wall", "B2010.41 Rainscreen");
        Assert.Equal(new MappingSuggestionDto("B2010.41", "Metal panel cladding, insulated", 0.95, "Type name contains code B2010.41"), coded[0]);

        Assert.Empty(suggester.Suggest("OST_Unknown", "X", "Y"));
        Assert.Equal(["gypsum", "board", "partition"], MappingSuggester.Tokens("GWB Boards / 5/8in Partitions"));
    }

    // --- §16 heatmap and incremental aggregation --------------------------------------------------------

    [Fact]
    public void E21_heatmap_buckets_by_rank_and_keeps_ties_together()
    {
        var values = new (long, decimal)[] { (10, 90m), (1, 10m), (2, 10m), (3, 20m), (4, 30m), (5, 40m), (6, 50m), (7, 60m), (8, 70m), (9, 80m) };

        var buckets = HeatmapBuilder.Buckets(values);

        Assert.Equal(HeatmapBuilder.Palette, buckets.Select(b => b.Color));
        Assert.Equal([[1L, 2L], [3L, 4L], [5L, 6L], [7L, 8L], [9L, 10L]], buckets.Select(b => b.ElementIds.ToArray()));
        Assert.Equal((10m, 10m), (buckets[0].From, buckets[0].To));
        Assert.Equal((80m, 90m), (buckets[4].From, buckets[4].To));

        var ties = HeatmapBuilder.Buckets([(1, 5m), (2, 5m), (3, 5m)]);
        var only = Assert.Single(ties);
        Assert.Equal(("#FFFFB2", 3), (only.Color, only.ElementIds.Count));
        Assert.Empty(HeatmapBuilder.Buckets([]));
    }

    [Fact]
    public void Heatmap_values_skip_rooms_unpriced_and_secondary_elements()
    {
        var pricer = new ElementPricer(Sample());
        var priced = new[]
        {
            BrickWall(100, null),                                                   // 3,990.00 → 39.90/SF
            Element(Categories.Walls, "SIP Panel 6in", area: 100),                  // unpriced
            Element(Categories.Rooms, "Office", "Room", area: 10, parameters: (ParamKeys.FloorFinish, "Carpet")),
            Element(Categories.Doors, "36x84", "Single-Flush"),                     // 1,850.00, no area
            Element(Categories.Walls, "Ext - Brick on CMU", area: 100, option: DesignOptionKind.Secondary),
        }.Select(pricer.Price).OfType<PricedElement>().ToArray();

        var cost = HeatmapBuilder.Values(priced, HeatmapBuilder.MetricCost).Select(v => v.Value).ToArray();
        var perSf = HeatmapBuilder.Values(priced, HeatmapBuilder.MetricCostPerSf).Select(v => v.Value).ToArray();

        Assert.Equal([3_990.00m, 1_850.00m], cost);
        Assert.Equal([39.90m], perSf);
        Assert.Throws<ArgumentException>(() => HeatmapBuilder.Values(priced, "carbon").ToArray());
    }

    [Fact]
    public void E22_incremental_adds_and_removes_equal_a_fresh_aggregate()
    {
        var ctx = Sample(budget: 500_000m, markups: SampleLibrary.Markups);
        var pricer = new ElementPricer(ctx);
        var model = new Dictionary<string, ElementDto>();
        var acc = new EstimateAccumulator(pricer);
        var priced = new Dictionary<string, PricedElement>();

        void Upsert(ElementDto e)
        {
            if (priced.Remove(e.Key, out var old)) acc.Remove(old);
            model[e.Key] = e;
            if (pricer.Price(e) is { } p) acc.Add(priced[e.Key] = p);
        }
        void Delete(string key)
        {
            if (priced.Remove(key, out var old)) acc.Remove(old);
            model.Remove(key);
        }

        var walls = Enumerable.Range(0, 40).Select(i => BrickWall(100 + i * 7.123, i % 3 == 0 ? null : BrickOnCmu(100 + i * 7.123))).ToList();
        foreach (var w in walls) Upsert(w);
        Upsert(Element(Categories.Walls, "SIP Panel 6in", area: 200));
        Upsert(Element(Categories.Rooms, "Office", "Room", area: 333.333, length: 77.7,
            parameters: [(ParamKeys.FloorFinish, "Carpet"), (ParamKeys.WallFinish, "Vinyl Wallcovering"), (ParamKeys.HeightFt, "9")]));
        Upsert(Element(Categories.Areas, "L1", "Area", area: 5_000, parameters: (ParamKeys.AreaScheme, "Gross Building")));
        Upsert(Element(Categories.Walls, "Ext - Metal Panel on Stud", area: 500, option: DesignOptionKind.Secondary,
            optionName: "B", optionSet: "S"));
        Upsert(Element(Categories.Walls, "Ext - Brick on CMU", area: 500, option: DesignOptionKind.Primary,
            optionName: "A", optionSet: "S"));
        for (var i = 0; i < 40; i += 2) Upsert(walls[i] with { Q = walls[i].Q with { AreaSf = walls[i].Q.AreaSf * 1.1 } });
        for (var i = 1; i < 40; i += 5) Delete(walls[i].Key);
        Upsert(walls[1]);

        var incremental = acc.Build();
        var fresh = EstimateAggregator.Estimate(model.Values, ctx);

        Assert.Equal(JsonSerializer.Serialize(fresh, ContractJson.Options), JsonSerializer.Serialize(incremental, ContractJson.Options));

        // Removing everything returns to the empty estimate exactly.
        foreach (var key in model.Keys.ToList()) Delete(key);
        Assert.Equal(JsonSerializer.Serialize(EstimateAggregator.Estimate([], ctx), ContractJson.Options),
            JsonSerializer.Serialize(acc.Build(), ContractJson.Options));
    }

    // --- validation ---------------------------------------------------------------------------------------

    [Fact]
    public void Layer_and_finish_rules_are_validated()
    {
        CostItem[] items = [new("SF", "B2010", "a", CostUnit.SF, 1m), new("LF", "C3020", "b", CostUnit.LF, 1m), new("EA", "E2010", "c", CostUnit.EA, 1m, CarbonFactor: -1m)];
        MappingRule[] rules =
        [
            new(1, Categories.Doors, "SF", QuantitySource.Area, 100, MaterialContains: "Brick"),
            new(2, Categories.Walls, "EA", QuantitySource.Count, 100, MaterialContains: "Brick"),
            new(3, Categories.Walls, "SF", QuantitySource.Area, 100, MaterialContains: "Brick", LayerFunction: "Cladding"),
            new(4, Categories.Walls, "SF", QuantitySource.Area, 100, LayerFunction: LayerFunctions.Finish1),
            new(5, Categories.Walls, "SF", QuantitySource.Area, 100, RoomFinish: RoomFinish.Floor),
            new(6, Categories.Rooms, "SF", QuantitySource.Area, 100, RoomFinish: RoomFinish.Base),
            new(7, Categories.Rooms, "SF", QuantitySource.Area, 10),
        ];
        var ctx = new PricingContext(items, rules, 1m, [], null, null, false, BudgetNearPercent: 1m);

        var errors = Assert.Throws<PricingConfigException>(ctx.Validate).Errors;

        Assert.Contains(errors, e => e.StartsWith("Rule 1: layer rules apply only to", StringComparison.Ordinal));
        Assert.Contains(errors, e => e == "Rule 2: layer rules must use quantity source Area or Volume");
        Assert.Contains(errors, e => e == "Rule 3: unknown layer function Cladding");
        Assert.Contains(errors, e => e == "Rule 4: a layer function needs MaterialContains");
        Assert.Contains(errors, e => e == "Rule 5: finish rules must use category OST_Rooms");
        Assert.Contains(errors, e => e == "Rule 6: Base finish rules must use quantity source Length");
        Assert.Contains(errors, e => e.StartsWith("Rule 7: OST_Rooms elements are priced only by finish rules", StringComparison.Ordinal));
        Assert.Contains(errors, e => e == "Cost item EA: negative carbon factor");
        Assert.Contains(errors, e => e == "Budget near percent must be in [0, 1)");
    }
}
