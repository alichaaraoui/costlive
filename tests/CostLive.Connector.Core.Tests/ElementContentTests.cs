using CostLive.Contracts;

namespace CostLive.Connector.Core.Tests;

public sealed class ElementContentTests
{
    private static ElementDto Wall(Dictionary<string, string>? p = null, List<LayerDto>? layers = null, double area = 100) =>
        TestElements.Make("w1", area: area) with { Params = p, Layers = layers };

    [Fact]
    public void Two_extractions_of_an_unchanged_element_are_the_same()
    {
        // New dictionary and list instances each time, as the extractor builds them.
        var a = Wall(new() { ["Fire Rating"] = "1 HR" }, [new LayerDto(LayerFunctions.Structure, "CMU", 0.67, 100, 67)]);
        var b = Wall(new() { ["Fire Rating"] = "1 HR" }, [new LayerDto(LayerFunctions.Structure, "CMU", 0.67, 100, 67)]);
        Assert.NotEqual(a, b); // record equality compares the collections by reference
        Assert.True(ElementContent.Same(a, b));
    }

    [Fact]
    public void Null_and_empty_collections_are_the_same()
    {
        Assert.True(ElementContent.Same(Wall(), Wall(new(), [])));
    }

    [Theory]
    [InlineData("quantity")]
    [InlineData("param")]
    [InlineData("layer")]
    [InlineData("type")]
    public void Any_priced_difference_is_a_change(string what)
    {
        var a = Wall(new() { ["Fire Rating"] = "1 HR" }, [new LayerDto(LayerFunctions.Structure, "CMU", 0.67, 100, 67)]);
        var b = what switch
        {
            "quantity" => a with { Q = new Quantities(AreaSf: 120) },
            "param" => a with { Params = new Dictionary<string, string> { ["Fire Rating"] = "2 HR" } },
            "layer" => a with { Layers = [new LayerDto(LayerFunctions.Structure, "Concrete", 0.67, 100, 67)] },
            _ => a with { TypeName = "Generic 12\"" },
        };
        Assert.False(ElementContent.Same(a, b));
    }

    [Fact]
    public void Null_is_only_the_same_as_null()
    {
        Assert.True(ElementContent.Same(null, null));
        Assert.False(ElementContent.Same(Wall(), null));
    }
}
