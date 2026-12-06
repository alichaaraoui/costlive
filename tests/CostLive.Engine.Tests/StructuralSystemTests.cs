using CostLive.Contracts;
using CostLive.Engine;
using static CostLive.Engine.Tests.TestData;

namespace CostLive.Engine.Tests;

/// <summary>Spec 02 §18: the model priced as other structural systems.</summary>
public class StructuralSystemTests
{
    private static ElementDto At(ElementDto e, string level) => e with { Level = level };

    /// <summary>Three storeys of 10,000 SF: slab on grade, two elevated concrete decks, steel columns and beams, footings, a TPO roof.</summary>
    private static List<ElementDto> SteelOffice(int levels = 3)
    {
        var model = new List<ElementDto>
        {
            At(Element(Categories.Floors, "Slab on Grade 5\"", "Floor", area: 10_000), "Level 1"),
            Element(Categories.StructuralFoundation, "Footing", "Foundation", volume: 2_700),   // 100 CY
            Element(Categories.Roofs, "TPO Membrane", "Roof", area: 10_000),
        };
        for (var i = 2; i <= levels; i++)
        {
            model.Add(At(Element(Categories.Floors, "Concrete Deck", "Floor", area: 10_000), $"Level {i}"));
            model.Add(At(Element(Categories.StructuralColumns, "W12", "Structure::Steel", length: 100), $"Level {i}"));
            model.Add(At(Element(Categories.StructuralFraming, "W18", "Structure::Steel", length: 1_000), $"Level {i}"));
        }
        return model;
    }

    private static (List<PricedElement> Priced, ElementPricer Pricer) Price(IEnumerable<ElementDto> model, decimal location = 1.00m)
    {
        var pricer = new ElementPricer(Context(SampleLibrary.Items, SampleLibrary.Rules, location));
        return (model.Select(pricer.Price).OfType<PricedElement>().ToList(), pricer);
    }

    [Fact]
    public void Each_system_replaces_the_superstructure_over_the_supported_area()
    {
        var (priced, pricer) = Price(SteelOffice());
        var baseline = EstimateAggregator.Aggregate(priced, pricer);
        var result = StructuralSystems.Compare(priced, pricer);

        Assert.Equal(20_000, result.SupportedAreaSf);
        Assert.Equal(3, result.Levels);
        Assert.Equal(StructuralSystems.SteelComposite, result.ModelledSystem);
        Assert.Equal(baseline.TotalCost, result.ModelledTotal);

        // B10 lines as modelled: 2 decks × 10,000 SF × $22 × 1.03 waste, 2 × 100 LF × $185 × 1.02, 2 × 1,000 LF × $165 × 1.02.
        var structure = 2 * 10_000 * 22.00m * 1.03m + 2 * 100 * 185.00m * 1.02m + 2 * 1_000 * 165.00m * 1.02m;
        Assert.Equal(structure, result.ModelledStructureCost);

        // The matching system is the model itself; the others move by their sample rate relative to steel.
        var steel = result.Systems.Single(s => s.Code == StructuralSystems.SteelComposite);
        Assert.True(steel.IsModelled);
        Assert.Equal(structure, steel.StructureCost);
        Assert.Equal(0m, steel.FoundationDelta);
        Assert.Equal(baseline.TotalCost, steel.TotalCost);
        Assert.Equal(0m, steel.DeltaVsModel);
        Assert.Equal(baseline.Carbon!.TotalKgCo2e, steel.CarbonKgCo2e);
        Assert.Equal(Math.Round(structure / (20_000 * 40.00m), 4), result.CalibrationFactor);

        var timber = result.Systems.Single(s => s.Code == StructuralSystems.MassTimber);
        Assert.Equal(Math.Round(structure * 46m / 40m, 2), timber.StructureCost);
        Assert.Equal(baseline.DirectCost - structure + timber.StructureCost + timber.FoundationDelta, timber.TotalCost);   // no markups here
        Assert.Equal(timber.TotalCost - baseline.TotalCost, timber.DeltaVsModel);
    }

    [Fact]
    public void Lighter_frames_shrink_the_footings_and_heavier_ones_grow_them()
    {
        var (priced, pricer) = Price(SteelOffice());
        var result = StructuralSystems.Compare(priced, pricer);
        var footings = 100 * 650.00m * 1.03m;

        Assert.Equal(Math.Round(footings * -0.15m, 2), result.Systems.Single(s => s.Code == StructuralSystems.MassTimber).FoundationDelta);
        Assert.Equal(Math.Round(footings * 0.15m, 2), result.Systems.Single(s => s.Code == StructuralSystems.ConcreteFlatPlate).FoundationDelta);
    }

    [Fact]
    public void Systems_are_cheapest_first_and_mass_timber_has_less_carbon_than_concrete()
    {
        var (priced, pricer) = Price(SteelOffice());
        var result = StructuralSystems.Compare(priced, pricer);

        Assert.Equal(result.Systems.OrderBy(s => s.TotalCost).Select(s => s.Code), result.Systems.Select(s => s.Code));
        var timber = result.Systems.Single(s => s.Code == StructuralSystems.MassTimber);
        var concrete = result.Systems.Single(s => s.Code == StructuralSystems.ConcreteFlatPlate);
        Assert.True(timber.CarbonKgCo2e < concrete.CarbonKgCo2e);
        Assert.NotEmpty(timber.Notes);
    }

    [Fact]
    public void Without_a_matching_system_the_sample_rates_stand_with_the_location_factor()
    {
        var (priced, pricer) = Price(SteelOffice(), location: 0.92m);
        var noSteel = StructuralSystems.Sample.Where(s => s.Code != StructuralSystems.SteelComposite).ToArray();
        var result = StructuralSystems.Compare(priced, pricer, noSteel);

        Assert.Equal(1m, result.CalibrationFactor);
        var timber = result.Systems.Single(s => s.Code == StructuralSystems.MassTimber);
        Assert.False(timber.IsModelled);
        Assert.Equal(42.32m, timber.RatePerSf);           // 46.00 × 0.92
        Assert.Equal(846_400m, timber.StructureCost);     // 20,000 SF × 42.32
    }

    [Fact]
    public void Light_wood_frame_carries_a_caution_above_five_levels()
    {
        var (priced, pricer) = Price(SteelOffice(levels: 7));
        var result = StructuralSystems.Compare(priced, pricer);

        Assert.Equal(7, result.Levels);
        Assert.NotNull(result.Systems.Single(s => s.Code == StructuralSystems.LightWoodFrame).Caution);
        Assert.Null(result.Systems.Single(s => s.Code == StructuralSystems.SteelComposite).Caution);
    }

    [Fact]
    public void Joist_floors_on_glulam_posts_read_as_light_wood_frame()
    {
        var model = new[]
        {
            At(Element(Categories.Floors, "Slab on Grade", "Floor", area: 2_400), "Level 1"),
            At(Element(Categories.Floors, "I-Joist Subfloor", "Floor::Wood Framed", area: 2_400), "Level 2"),
            At(Element(Categories.StructuralColumns, "Column", "Structure::Wood", length: 40), "Level 1"),
            At(Element(Categories.StructuralFraming, "Beam", "Structure::Wood", length: 120), "Level 2"),
        };
        var (priced, pricer) = Price(model);
        Assert.Equal(StructuralSystems.LightWoodFrame, StructuralSystems.Compare(priced, pricer).ModelledSystem);
    }

    [Fact]
    public void A_single_storey_slab_has_no_frame_to_compare()
    {
        var (priced, pricer) = Price([Element(Categories.Floors, "Slab on Grade", "Floor", area: 5_000)]);
        var result = StructuralSystems.Compare(priced, pricer);

        Assert.Empty(result.Systems);
        Assert.Null(result.ModelledSystem);
        Assert.NotNull(result.Message);
    }

    [Fact]
    public void Secondary_design_option_elements_are_left_out()
    {
        var model = SteelOffice();
        model.Add(Element(Categories.Floors, "Concrete Deck", "Floor", area: 50_000, option: DesignOptionKind.Secondary));
        var (priced, pricer) = Price(model);
        Assert.Equal(20_000, StructuralSystems.Compare(priced, pricer).SupportedAreaSf);
    }
}
