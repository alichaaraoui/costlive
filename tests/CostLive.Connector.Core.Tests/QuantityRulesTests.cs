using System.Globalization;
using CostLive.Contracts;

namespace CostLive.Connector.Core.Tests;

public sealed class QuantityRulesTests
{
    private static readonly RawElementValues Everything = new()
    {
        AreaSf = 120.5,
        VolumeCf = 80.25,
        LengthLf = 15,
        FallbackLengthLf = 9,
        WallFunction = "Exterior",
        WallKind = "Basic",
        Structural = true,
        WidthFt = 3,
        HeightFt = 7,
    };

    [Fact]
    public void Walls_take_area_volume_length_and_params()
    {
        var r = QuantityRules.Build(Categories.Walls, Everything);

        Assert.Equal(new Quantities(120.5, 80.25, 15, 1), r.Q);
        Assert.NotNull(r.Params);
        Assert.Equal("Exterior", r.Params![ParamKeys.Function]);
        Assert.Equal("Basic", r.Params[ParamKeys.WallKind]);
        Assert.Equal("true", r.Params[ParamKeys.Structural]);
        Assert.Equal(3, r.Params.Count);
    }

    [Theory]
    [InlineData("Exterior")]
    [InlineData("Interior")]
    [InlineData("Foundation")]
    [InlineData("Retaining")]
    [InlineData("Soffit")]
    [InlineData("CoreShaft")]
    public void Every_wall_function_from_spec_01_passes_through_exactly(string function)
    {
        var r = QuantityRules.Build(Categories.Walls, new RawElementValues { WallFunction = function });
        Assert.Equal(function, r.Params![ParamKeys.Function]);
    }

    [Theory]
    [InlineData("Basic")]
    [InlineData("Curtain")]
    [InlineData("Stacked")]
    public void Every_wall_kind_from_spec_01_passes_through_exactly(string kind)
    {
        var r = QuantityRules.Build(Categories.Walls, new RawElementValues { WallKind = kind });
        Assert.Equal(kind, r.Params![ParamKeys.WallKind]);
    }

    [Theory]
    [InlineData("exterior", "Exterior")]
    [InlineData(" coreshaft ", "CoreShaft")]
    public void Wall_function_is_normalised_to_spec_casing(string raw, string expected)
    {
        var r = QuantityRules.Build(Categories.Walls, new RawElementValues { WallFunction = raw });
        Assert.Equal(expected, r.Params![ParamKeys.Function]);
    }

    [Theory]
    [InlineData("Unknown")]
    [InlineData("")]
    [InlineData("Party")]
    public void Unknown_wall_kind_or_function_is_omitted(string value)
    {
        var r = QuantityRules.Build(Categories.Walls, new RawElementValues { WallKind = value, WallFunction = value });
        Assert.Null(r.Params);
    }

    [Fact]
    public void Wall_structural_false_is_written()
    {
        var r = QuantityRules.Build(Categories.Walls, new RawElementValues { Structural = false });
        Assert.Equal("false", r.Params![ParamKeys.Structural]);
    }

    [Theory]
    [InlineData(Categories.Walls)]
    [InlineData(Categories.Floors)]
    [InlineData(Categories.Roofs)]
    [InlineData(Categories.Ceilings)]
    [InlineData(Categories.Doors)]
    [InlineData(Categories.Windows)]
    [InlineData(Categories.StructuralColumns)]
    [InlineData(Categories.StructuralFraming)]
    [InlineData(Categories.StructuralFoundation)]
    [InlineData(Categories.Stairs)]
    [InlineData(Categories.Railings)]
    public void Missing_values_yield_zero_quantities_count_one_and_no_params(string category)
    {
        var r = QuantityRules.Build(category, new RawElementValues());
        Assert.Equal(new Quantities(0, 0, 0, 1), r.Q);
        Assert.Null(r.Params);
    }

    [Fact]
    public void Floors_take_area_volume_and_structural_only()
    {
        var r = QuantityRules.Build(Categories.Floors, Everything);
        Assert.Equal(new Quantities(120.5, 80.25, 0, 1), r.Q);
        Assert.Equal(new Dictionary<string, string> { [ParamKeys.Structural] = "true" }, r.Params);
    }

    [Fact]
    public void Roofs_take_area_and_volume_without_params()
    {
        var r = QuantityRules.Build(Categories.Roofs, Everything);
        Assert.Equal(new Quantities(120.5, 80.25, 0, 1), r.Q);
        Assert.Null(r.Params);
    }

    [Fact]
    public void Ceilings_take_area_only()
    {
        var r = QuantityRules.Build(Categories.Ceilings, Everything);
        Assert.Equal(new Quantities(120.5, 0, 0, 1), r.Q);
        Assert.Null(r.Params);
    }

    [Theory]
    [InlineData(Categories.Doors)]
    [InlineData(Categories.Windows)]
    public void Doors_and_windows_are_counted_with_size_in_inches(string category)
    {
        var r = QuantityRules.Build(category, Everything);
        Assert.Equal(new Quantities(0, 0, 0, 1), r.Q);
        Assert.Equal("36", r.Params![ParamKeys.WidthIn]);
        Assert.Equal("84", r.Params[ParamKeys.HeightIn]);
        Assert.Equal(2, r.Params.Count);
    }

    [Theory]
    [InlineData(2.6666666666666665, "32")]   // 2'-8"
    [InlineData(2.9166666666666665, "35")]   // 2'-11"
    [InlineData(3.0104166666666665, "36.125")]
    [InlineData(0.0, null)]
    [InlineData(-1.0, null)]
    public void Door_width_feet_to_inches_is_rounded_and_invariant(double feet, string? expected)
    {
        var r = QuantityRules.Build(Categories.Doors, new RawElementValues { WidthFt = feet });
        if (expected is null) Assert.Null(r.Params);
        else Assert.Equal(expected, r.Params![ParamKeys.WidthIn]);
    }

    [Fact]
    public void Door_size_uses_invariant_culture_even_under_a_comma_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            var r = QuantityRules.Build(Categories.Windows, new RawElementValues { WidthFt = 3.0104166666666665 });
            Assert.Equal("36.125", r.Params![ParamKeys.WidthIn]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData(Categories.StructuralColumns)]
    [InlineData(Categories.StructuralFraming)]
    public void Columns_and_framing_take_volume_and_primary_length(string category)
    {
        var r = QuantityRules.Build(category, Everything);
        Assert.Equal(new Quantities(0, 80.25, 15, 1), r.Q);
        Assert.Null(r.Params);
    }

    [Theory]
    [InlineData(Categories.StructuralColumns, null)]
    [InlineData(Categories.StructuralColumns, 0.0)]
    [InlineData(Categories.StructuralFraming, null)]
    [InlineData(Categories.StructuralFraming, 0.0)]
    public void Columns_and_framing_fall_back_when_primary_length_is_missing_or_zero(string category, double? primary)
    {
        var r = QuantityRules.Build(category, new RawElementValues { LengthLf = primary, FallbackLengthLf = 12 });
        Assert.Equal(12, r.Q.LengthLf);
    }

    [Fact]
    public void Walls_do_not_use_the_fallback_length()
    {
        var r = QuantityRules.Build(Categories.Walls, new RawElementValues { FallbackLengthLf = 12 });
        Assert.Equal(0, r.Q.LengthLf);
    }

    [Fact]
    public void Foundations_take_volume_only()
    {
        var r = QuantityRules.Build(Categories.StructuralFoundation, Everything);
        Assert.Equal(new Quantities(0, 80.25, 0, 1), r.Q);
    }

    [Fact]
    public void Stairs_are_a_count_only()
    {
        var r = QuantityRules.Build(Categories.Stairs, Everything);
        Assert.Equal(new Quantities(0, 0, 0, 1), r.Q);
        Assert.Null(r.Params);
    }

    [Fact]
    public void Railings_take_length_only()
    {
        var r = QuantityRules.Build(Categories.Railings, Everything);
        Assert.Equal(new Quantities(0, 0, 15, 1), r.Q);
        Assert.Null(r.Params);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-5.0)]
    public void Non_finite_or_negative_quantities_become_zero(double bad)
    {
        var r = QuantityRules.Build(Categories.Walls, new RawElementValues { AreaSf = bad, VolumeCf = bad, LengthLf = bad });
        Assert.Equal(new Quantities(0, 0, 0, 1), r.Q);
    }

    [Fact]
    public void Unknown_category_is_a_count_without_params()
    {
        var r = QuantityRules.Build("OST_Furniture", Everything);
        Assert.Equal(new Quantities(0, 0, 0, 1), r.Q);
        Assert.Null(r.Params);
        Assert.False(QuantityRules.IsSupported("OST_Furniture"));
        Assert.True(QuantityRules.IsSupported(Categories.Walls));
    }

    // --- M9: layers and new categories (spec 01 §7.1–7.2, spec 06 §4) ---------------------------------

    [Theory]
    [InlineData(Categories.Walls)]
    [InlineData(Categories.Floors)]
    [InlineData(Categories.Roofs)]
    [InlineData(Categories.Ceilings)]
    public void Compound_layers_get_the_element_area_and_area_times_width_volume(string category)
    {
        var raw = new RawElementValues
        {
            AreaSf = 200,
            Layers =
            [
                new RawLayer("Finish1", " Masonry - Brick ", 0.3),
                new RawLayer("Membrane", "Air Barrier", 0.01),
                new RawLayer("structure", "Masonry - Concrete Masonry Units", 0.5),
                new RawLayer("Finish2", "", 0.05),
            ],
        };

        var layers = QuantityRules.Build(category, raw).Layers!;

        Assert.Equal(
        [
            new LayerDto(LayerFunctions.Finish1, "Masonry - Brick", 0.3, 200, 60),
            new LayerDto(LayerFunctions.Membrane, "Air Barrier", 0, 200, 0),
            new LayerDto(LayerFunctions.Structure, "Masonry - Concrete Masonry Units", 0.5, 200, 100),
            new LayerDto(LayerFunctions.Finish2, null, 0.05, 200, 10),
        ], layers);
    }

    [Fact]
    public void Layers_with_unknown_functions_are_dropped_and_none_left_means_null()
    {
        var raw = new RawElementValues { AreaSf = 10, Layers = [new RawLayer("None", "Paint", 0.01), new RawLayer(null, "X", 1)] };
        Assert.Null(QuantityRules.Build(Categories.Walls, raw).Layers);
        Assert.Null(QuantityRules.Build(Categories.Walls, new RawElementValues { Layers = [] }).Layers);
        Assert.Null(QuantityRules.Build(Categories.Doors, new RawElementValues { Layers = [new RawLayer("Structure", "Wood", 0.1)] }).Layers);
    }

    [Fact]
    public void Curtain_panels_take_area_and_material_and_mullions_take_length()
    {
        var panel = QuantityRules.Build(Categories.CurtainWallPanels, new RawElementValues { AreaSf = 35, LengthLf = 9, Material = "Glass" });
        Assert.Equal(new Quantities(AreaSf: 35), panel.Q);
        Assert.Equal(new Dictionary<string, string> { [ParamKeys.Material] = "Glass" }, panel.Params);

        var mullion = QuantityRules.Build(Categories.CurtainWallMullions, new RawElementValues { AreaSf = 3, LengthLf = 14, Material = "Aluminum" });
        Assert.Equal(new Quantities(LengthLf: 14), mullion.Q);
        Assert.Null(mullion.Params);
    }

    [Theory]
    [InlineData(Categories.Casework)]
    [InlineData(Categories.PlumbingFixtures)]
    [InlineData(Categories.SpecialtyEquipment)]
    [InlineData(Categories.GenericModel)]
    [InlineData(Categories.Toposolid)]
    public void Family_categories_count_one_with_optional_area_volume_and_material(string category)
    {
        var r = QuantityRules.Build(category, new RawElementValues { AreaSf = 12, VolumeCf = 6, LengthLf = 4, Material = "Laminate" });
        Assert.Equal(new Quantities(AreaSf: 12, VolumeCf: 6), r.Q);
        Assert.Equal("Laminate", r.Params![ParamKeys.Material]);

        var bare = QuantityRules.Build(category, new RawElementValues { Material = "  " });
        Assert.Equal(new Quantities(), bare.Q);
        Assert.Null(bare.Params);
    }

    [Fact]
    public void Rooms_take_area_perimeter_volume_trimmed_finishes_and_height()
    {
        var r = QuantityRules.Build(Categories.Rooms, new RawElementValues
        {
            AreaSf = 400, PerimeterLf = 84, VolumeCf = 3800, UnboundedHeightFt = 9.50001,
            FloorFinish = " Carpet Tile ", WallFinish = "Paint", CeilingFinish = "", BaseFinish = "Rubber Base",
        });

        Assert.Equal(new Quantities(AreaSf: 400, VolumeCf: 3800, LengthLf: 84), r.Q);
        Assert.Equal(new Dictionary<string, string>
        {
            [ParamKeys.FloorFinish] = "Carpet Tile",
            [ParamKeys.WallFinish] = "Paint",
            [ParamKeys.BaseFinish] = "Rubber Base",
            [ParamKeys.HeightFt] = "9.5",
        }, r.Params);
    }

    [Fact]
    public void Room_height_is_invariant_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            var r = QuantityRules.Build(Categories.Rooms, new RawElementValues { UnboundedHeightFt = 12.25 });
            Assert.Equal("12.25", r.Params![ParamKeys.HeightFt]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Areas_take_area_and_scheme()
    {
        var r = QuantityRules.Build(Categories.Areas, new RawElementValues { AreaSf = 11_000, AreaScheme = "Gross Building" });
        Assert.Equal(new Quantities(AreaSf: 11_000), r.Q);
        Assert.Equal(new Dictionary<string, string> { [ParamKeys.AreaScheme] = "Gross Building" }, r.Params);
    }
}
