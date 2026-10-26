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
}
