using CostLive.Connector.Core.Rhino;
using CostLive.Contracts;

namespace CostLive.Connector.Core.Tests.Rhino;

public sealed class LayerPresetsTests
{
    [Theory]
    [InlineData("Walls", Categories.Walls)]
    [InlineData("wall - ext", Categories.Walls)]
    [InlineData("Floors", Categories.Floors)]
    [InlineData("Slab L2", Categories.Floors)]
    [InlineData("Roof", Categories.Roofs)]
    [InlineData("Glazing", Categories.CurtainWallPanels)]
    [InlineData("Curtain wall", Categories.CurtainWallPanels)]
    [InlineData("Columns", Categories.StructuralColumns)]
    [InlineData("Beams", Categories.StructuralFraming)]
    [InlineData("Framing", Categories.StructuralFraming)]
    [InlineData("Stairs", Categories.Stairs)]
    [InlineData("Massing", Categories.Mass)]
    public void Default_preset(string layer, string category) =>
        Assert.Equal(category, LayerPresets.Default.Match(layer)?.Category);

    [Theory]
    [InlineData("A-WALL", Categories.Walls)]
    [InlineData("a-wall-extr", Categories.Walls)]
    [InlineData("A-FLOR", Categories.Floors)]
    [InlineData("A-FLOR-STRS", Categories.Stairs)]
    [InlineData("A-ROOF", Categories.Roofs)]
    [InlineData("A-DOOR", Categories.Doors)]
    [InlineData("A-GLAZ", Categories.Windows)]
    [InlineData("A-CLNG", Categories.Ceilings)]
    [InlineData("S-COLS", Categories.StructuralColumns)]
    [InlineData("S-BEAM", Categories.StructuralFraming)]
    [InlineData("S-FNDN", Categories.StructuralFoundation)]
    public void Revit_dwg_aia_preset(string layer, string category) =>
        Assert.Equal(category, LayerPresets.RevitDwgAia.Match(layer)?.Category);

    [Theory]
    [InlineData("Trees")]
    [InlineData("Swall")] // whole-name match: "Wall*" doesn't match inside a word
    [InlineData("")]
    public void No_match(string layer) => Assert.Null(LayerPresets.Default.Match(layer));

    [Fact]
    public void Mass_rule_needs_a_closed_solid() =>
        Assert.Null(LayerPresets.Default.Match("Mass", isClosedSolid: false));

    [Fact]
    public void Built_ins_found_by_name() =>
        Assert.Same(LayerPresets.RevitDwgAia, LayerPresets.Find("revit dwg export (aia)"));

    [Fact]
    public void Firm_table_from_json()
    {
        var preset = LayerPresets.FromJson("""
            {
              // firms keep this in connector config
              "name": "Firm X",
              "rules": [
                { "pattern": "EXT-WALL*", "category": "Walls", "function": "ext" },
                { "pattern": "SL-??", "category": "OST_Floors" },
              ]
            }
            """);

        Assert.Equal("Firm X", preset.Name);
        var wall = preset.Match("ext-wall-brick");
        Assert.Equal(new LayerRule("EXT-WALL*", Categories.Walls, "Exterior"), wall);
        Assert.Equal(Categories.Floors, preset.Match("SL-02")?.Category);
        Assert.Null(preset.Match("SL-123"));
    }

    [Theory]
    [InlineData("""{"name":"X","rules":[{"pattern":"A*","category":"OST_Nope"}]}""")]
    [InlineData("""{"name":"X","rules":[{"pattern":"","category":"Walls"}]}""")]
    [InlineData("""{"name":"X","rules":[{"pattern":"A*","category":"Walls","function":"Sideways"}]}""")]
    [InlineData("""{"name":"X","rules":[]}""")]
    [InlineData("""{"rules":[{"pattern":"A*","category":"Walls"}]}""")]
    [InlineData("not json")]
    public void Bad_firm_table_throws(string json) =>
        Assert.Throws<FormatException>(() => LayerPresets.FromJson(json));
}
