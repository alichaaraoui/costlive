using CostLive.Contracts;
using CostLive.Engine;
using static CostLive.Engine.Tests.TestData;

namespace CostLive.Engine.Tests;

/// <summary>
/// M19: the sample residential wood frame rules 80–92 (spec 02 appendix B), as a Rhino model names its elements:
/// the family is the parent layer path ("Wall::Wood Stud"), the type is the leaf layer or block name.
/// </summary>
public class WoodFrameRuleTests
{
    [Theory]
    [InlineData(Categories.Walls, "Exterior Board and Batten", "Wall::Wood Stud", "Exterior", "B2010.80")]
    [InlineData(Categories.Walls, "Interior Partition", "Wall::Wood Stud", "Interior", "C1010.30")]
    [InlineData(Categories.Walls, "Exterior Stone Chimney", "Wall::Masonry", "Exterior", "B2010.85")]
    [InlineData(Categories.Floors, "I-Joist Subfloor", "Floor::Wood Framed", null, "B1010.20")]
    [InlineData(Categories.Floors, "Slab on Grade", "Floor", null, "A1030.10")]
    [InlineData(Categories.StructuralColumns, "Column", "Structure::Wood", null, "B1010.45")]
    [InlineData(Categories.StructuralFraming, "Beam", "Structure::Wood", null, "B1010.55")]
    [InlineData(Categories.Roofs, "Standing Seam Metal", "Roof::Wood Framed", null, "B3010.25")]
    [InlineData(Categories.Roofs, "Asphalt Shingle", "Roof::Wood Framed", null, "B3010.30")]
    [InlineData(Categories.Windows, "Window - Clad Wood Casement 3x6", "Block", null, "B2020.40")]
    [InlineData(Categories.Windows, "Window - Picture Fixed 8x8", "Block", null, "B2020.45")]
    [InlineData(Categories.Doors, "Door - Wood Entry Pivot 4x9", "Block", null, "B2030.20")]
    [InlineData(Categories.Doors, "Door - Garage Sectional 9x8", "Block", null, "B2030.30")]
    [InlineData(Categories.Doors, "Door - Sliding Glass 12x8", "Block", null, "B2030.40")]
    public void Wood_frame_elements_match_their_rules(string category, string type, string family, string? function, string expected)
    {
        var matcher = new RuleMatcher(SampleLibrary.Rules);
        var element = function is null
            ? Element(category, type, family, area: 100, length: 10)
            : Element(category, type, family, area: 100, parameters: (ParamKeys.Function, function));
        Assert.Equal(expected, matcher.Match(element)!.CostItemCode);
    }

    [Fact]
    public void A_wood_stud_exterior_wall_is_not_priced_as_a_metal_stud_partition()
    {
        // Rule 7 ("Stud" → C1010.10) also matches this type; the family + function rule is more specific.
        var wall = Element(Categories.Walls, "Exterior 2x6 Stud", "Wall::Wood Stud", area: 100, parameters: (ParamKeys.Function, "Exterior"));
        Assert.Equal("B2010.80", new RuleMatcher(SampleLibrary.Rules).Match(wall)!.CostItemCode);
    }

    [Fact]
    public void A_metal_roof_outside_a_wood_family_keeps_the_plain_standing_seam_rate()
    {
        var roof = Element(Categories.Roofs, "Standing Seam Metal", "Roof", area: 100);
        Assert.Equal("B3010.20", new RuleMatcher(SampleLibrary.Rules).Match(roof)!.CostItemCode);
    }
}
