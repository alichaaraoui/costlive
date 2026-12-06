using CostLive.Connector.Core.Rhino;

namespace CostLive.Connector.Core.Tests.Rhino;

public sealed class UnitScaleTests
{
    [Fact]
    public void Meters_to_feet_square_feet_and_cubic_feet()
    {
        var m = UnitScale.Meters;
        Assert.Equal(3.280839895, m.ToFeet(1), 9);
        Assert.Equal(10.763910417, m.ToSquareFeet(1), 9);
        Assert.Equal(35.314666721, m.ToCubicFeet(1), 9);
    }

    [Fact]
    public void Millimeters_to_feet_square_feet_and_cubic_feet()
    {
        var mm = UnitScale.Millimeters;
        Assert.Equal(1, mm.ToFeet(304.8), 12);
        Assert.Equal(1, mm.ToSquareFeet(304.8 * 304.8), 9);
        Assert.Equal(35.314666721, mm.ToCubicFeet(1e9), 6); // 1 m³
    }

    [Fact]
    public void Built_from_a_linear_factor()
    {
        var s = new UnitScale(2);
        Assert.Equal(2, s.Length);
        Assert.Equal(4, s.Area);
        Assert.Equal(8, s.Volume);
        Assert.Equal(1, UnitScale.Feet.Volume);
        Assert.Equal(1.0 / 144, UnitScale.Inches.Area, 12);
    }
}
