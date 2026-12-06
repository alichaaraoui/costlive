using CostLive.Connector.Core.Rhino;
using CostLive.Contracts;

namespace CostLive.Connector.Core.Tests.Rhino;

public sealed class ClassifierTests
{
    private static readonly Classifier Default = new();

    private static LayerFacts Layer(string name, bool visible = true, params (string Key, string Value)[] text) =>
        new(name, visible, text.Length == 0 ? null : text.ToDictionary(t => t.Key, t => t.Value));

    private static Dictionary<string, string> Text(params (string Key, string Value)[] text) =>
        text.ToDictionary(t => t.Key, t => t.Value);

    private static ObjectFacts On(params string[] layers) => new(layers.Select(l => Layer(l)).ToList());

    [Fact]
    public void Rule1_object_user_text_beats_layer_user_text()
    {
        var facts = new ObjectFacts(
            [Layer("Building"), Layer("Walls", text: (UserTextKeys.Category, "OST_Floors"))],
            Text((UserTextKeys.Category, "OST_Roofs"), (UserTextKeys.Type, "Green roof")));

        var c = Default.Classify(facts)!;

        Assert.Equal(Categories.Roofs, c.Category);
        Assert.Equal("Green roof", c.TypeName);
        Assert.Equal(ClassificationRule.ObjectUserText, c.Rule);
    }

    [Fact]
    public void Rule2_layer_user_text_beats_layer_table_and_uses_nearest_layer_up_the_path()
    {
        var facts = new ObjectFacts(
        [
            Layer("Building", text: (UserTextKeys.Category, "Roofs")),
            Layer("Podium", text: (UserTextKeys.Category, "Floors")),
            Layer("Walls"), // the table would say walls
        ]);

        var c = Default.Classify(facts)!;

        Assert.Equal(Categories.Floors, c.Category);
        Assert.Equal(ClassificationRule.LayerUserText, c.Rule);
        Assert.Equal("Walls", c.TypeName);
    }

    [Fact]
    public void Rule3_layer_table_deepest_layer_first_beats_block_name()
    {
        var facts = new ObjectFacts([Layer("Walls"), Layer("Roof")], BlockName: "Door 36x84");

        var c = Default.Classify(facts)!;

        Assert.Equal(Categories.Roofs, c.Category);
        Assert.Equal(ClassificationRule.LayerTable, c.Rule);
        Assert.Equal("Door 36x84", c.TypeName); // block name is still the type
        Assert.Equal(Classifier.BlockFamily, c.FamilyName);
    }

    [Fact]
    public void Rule3_falls_back_to_a_parent_layer()
    {
        var c = Default.Classify(On("Building", "Walls", "Ext - Brick"))!;

        Assert.Equal(Categories.Walls, c.Category);
        Assert.Equal("Ext - Brick", c.TypeName);
        Assert.Equal("Building::Walls", c.FamilyName);
        Assert.Equal("Exterior", c.Params[ParamKeys.Function]);
    }

    [Fact]
    public void Rule4_block_name_beats_mass_layer()
    {
        var facts = new ObjectFacts([Layer("Massing")], BlockName: "Window 4x6", IsClosedSolid: false);

        var c = Default.Classify(facts)!;

        Assert.Equal(Categories.Windows, c.Category);
        Assert.Equal(ClassificationRule.BlockName, c.Rule);
    }

    [Fact]
    public void Rule5_closed_solid_on_mass_layer_with_any_preset()
    {
        var aia = new Classifier(LayerPresets.RevitDwgAia); // the AIA table has no Mass rule
        var facts = new ObjectFacts([Layer("Scheme B"), Layer("Massing Tower")], IsClosedSolid: true);

        var c = aia.Classify(facts)!;

        Assert.Equal(Categories.Mass, c.Category);
        Assert.Equal(ClassificationRule.MassLayer, c.Rule);
        Assert.True(c.IsMass);
    }

    [Fact]
    public void Open_surface_on_mass_layer_is_not_a_mass()
    {
        var c = Default.Classify(new ObjectFacts([Layer("Massing")], IsClosedSolid: false))!;

        Assert.Equal(Categories.GenericModel, c.Category);
        Assert.Equal(ClassificationRule.Unclassified, c.Rule);
    }

    [Fact]
    public void Mass_user_text_on_an_open_surface_falls_through()
    {
        var facts = new ObjectFacts([Layer("Walls")], Text((UserTextKeys.Category, "OST_Mass")), IsClosedSolid: false);
        Assert.Equal(Categories.Walls, Default.Classify(facts)!.Category);
    }

    [Fact]
    public void Rule6_generic_model_typed_by_layer_leaf()
    {
        var c = Default.Classify(new ObjectFacts([Layer("Site"), Layer("Trees")], MaterialName: "Oak"))!;

        Assert.Equal(Categories.GenericModel, c.Category);
        Assert.Equal("Trees", c.TypeName);
        Assert.Equal("Site", c.FamilyName);
        Assert.Equal("Oak", c.Params[ParamKeys.Material]);
        Assert.True(c.IsUnclassified);
    }

    [Fact]
    public void Single_layer_family_is_rhino_and_level_from_user_text()
    {
        var facts = new ObjectFacts([Layer("Slabs")], Text((UserTextKeys.Level, "Level 3"), ("COSTLIVE.FUNCTION", "interior")));

        var c = Default.Classify(facts)!;

        Assert.Equal(Classifier.RhinoFamily, c.FamilyName);
        Assert.Equal("Level 3", c.Level);
        Assert.Equal("Interior", c.Params[ParamKeys.Function]);
    }

    [Fact]
    public void Unknown_user_text_category_is_ignored()
    {
        var facts = new ObjectFacts([Layer("Walls")], Text((UserTextKeys.Category, "Spaceship")));
        Assert.Equal(ClassificationRule.LayerTable, Default.Classify(facts)!.Rule);
    }

    [Fact]
    public void Aia_preset_classifies_a_dwg_export()
    {
        var aia = new Classifier(LayerPresets.RevitDwgAia);

        var wall = aia.Classify(On("A-WALL-EXTR"))!;
        Assert.Equal(Categories.Walls, wall.Category);
        Assert.Equal("Exterior", wall.Params[ParamKeys.Function]);
        Assert.Equal(Categories.Stairs, aia.Classify(On("A-FLOR-STRS"))!.Category);
        Assert.Equal(Categories.GenericModel, aia.Classify(On("Walls"))!.Category); // default names don't apply
    }

    [Fact]
    public void Ignore_on_a_parent_layer_skips()
    {
        var facts = new ObjectFacts([Layer("Old schemes", text: (UserTextKeys.Ignore, "True")), Layer("Walls")],
            Text((UserTextKeys.Category, "OST_Walls")));

        Assert.Equal(SkipReason.IgnoredLayer, Default.GetSkipReason(facts));
        Assert.Null(Default.Classify(facts));
    }

    [Fact]
    public void Hidden_layer_skipped_unless_included()
    {
        var facts = new ObjectFacts([Layer("Scheme A", visible: false), Layer("Walls")]);

        Assert.Equal(SkipReason.HiddenLayer, Default.GetSkipReason(facts));
        Assert.Null(Default.Classify(facts));

        var withHidden = new Classifier(includeHiddenLayers: true);
        Assert.Null(withHidden.GetSkipReason(facts));
        Assert.Equal(Categories.Walls, withHidden.Classify(facts)!.Category);
    }

    [Fact]
    public void Ignore_wins_even_when_hidden_layers_are_included()
    {
        var facts = new ObjectFacts([Layer("Walls", visible: false, (UserTextKeys.Ignore, "true"))]);
        Assert.Equal(SkipReason.IgnoredLayer, new Classifier(includeHiddenLayers: true).GetSkipReason(facts));
    }

    [Fact]
    public void Firm_preset_function_is_applied()
    {
        var firm = new Classifier(LayerPresets.FromJson(
            """{"name":"Firm","rules":[{"pattern":"CLAD*","category":"Walls","function":"Exterior"}]}"""));

        var c = firm.Classify(On("CLAD-01"))!;

        Assert.Equal(Categories.Walls, c.Category);
        Assert.Equal("Exterior", c.Params[ParamKeys.Function]);
    }
}
