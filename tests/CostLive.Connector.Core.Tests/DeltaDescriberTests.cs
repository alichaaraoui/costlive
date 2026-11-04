using CostLive.Contracts;

namespace CostLive.Connector.Core.Tests;

public sealed class DeltaDescriberTests
{
    private static ChangeCount C(ChangeKind k, string cat, int n) => new(k, cat, n);

    [Fact]
    public void Spec_example()
    {
        var text = DeltaDescriber.Describe([C(ChangeKind.Added, Categories.Doors, 1), C(ChangeKind.Modified, Categories.Walls, 3)]);
        Assert.Equal("Modified 3 walls, added 1 door", text);
    }

    [Fact]
    public void Empty_input_reads_no_changes()
    {
        Assert.Equal(DeltaDescriber.NoChanges, DeltaDescriber.Describe([]));
        Assert.Equal(DeltaDescriber.NoChanges, DeltaDescriber.Describe([C(ChangeKind.Added, Categories.Walls, 0)]));
    }

    [Fact]
    public void Single_kind_is_capitalised()
    {
        Assert.Equal("Removed 10 windows", DeltaDescriber.Describe([C(ChangeKind.Removed, Categories.Windows, 10)]));
        Assert.Equal("Added 1 wall", DeltaDescriber.Describe([C(ChangeKind.Added, Categories.Walls, 1)]));
    }

    [Fact]
    public void Kinds_are_ordered_modified_added_removed_and_categories_by_catalog_order()
    {
        var text = DeltaDescriber.Describe(
        [
            C(ChangeKind.Removed, Categories.Railings, 2),
            C(ChangeKind.Added, Categories.Windows, 2),
            C(ChangeKind.Modified, Categories.Floors, 1),
            C(ChangeKind.Modified, Categories.Walls, 2),
            C(ChangeKind.Added, Categories.Doors, 1),
        ]);
        Assert.Equal("Modified 2 walls, 1 floor, added 1 door, 2 windows, removed 2 railings", text);
    }

    [Fact]
    public void Duplicate_entries_are_summed()
    {
        var text = DeltaDescriber.Describe([C(ChangeKind.Modified, Categories.Walls, 2), C(ChangeKind.Modified, Categories.Walls, 3)]);
        Assert.Equal("Modified 5 walls", text);
    }

    [Theory]
    [InlineData(Categories.Walls, "wall", "walls")]
    [InlineData(Categories.Floors, "floor", "floors")]
    [InlineData(Categories.Roofs, "roof", "roofs")]
    [InlineData(Categories.Ceilings, "ceiling", "ceilings")]
    [InlineData(Categories.Doors, "door", "doors")]
    [InlineData(Categories.Windows, "window", "windows")]
    [InlineData(Categories.StructuralColumns, "structural column", "structural columns")]
    [InlineData(Categories.StructuralFraming, "structural framing member", "structural framing members")]
    [InlineData(Categories.StructuralFoundation, "structural foundation", "structural foundations")]
    [InlineData(Categories.Stairs, "stair", "stairs")]
    [InlineData(Categories.Railings, "railing", "railings")]
    [InlineData("OST_Furniture", "element", "elements")]
    public void Every_category_has_singular_and_plural_names(string category, string one, string many)
    {
        Assert.Equal(one, DeltaDescriber.CategoryName(category, 1));
        Assert.Equal(many, DeltaDescriber.CategoryName(category, 2));
        Assert.Equal(many, DeltaDescriber.CategoryName(category, 0));
    }

    [Fact]
    public void Every_supported_category_has_a_friendly_name()
    {
        foreach (var category in Categories.Supported)
            Assert.NotEqual("element", DeltaDescriber.CategoryName(category, 1));
    }

    [Fact]
    public void Unknown_categories_are_merged_into_elements()
    {
        var text = DeltaDescriber.Describe(
            [C(ChangeKind.Modified, "OST_Furniture", 1), C(ChangeKind.Modified, "OST_Furniture_Systems", 2), C(ChangeKind.Modified, Categories.Walls, 1)]);
        Assert.Equal("Modified 1 wall, 3 elements", text);
    }

    [Fact]
    public void Describes_a_swapped_buffer()
    {
        var b = new ChangeBuffer();
        b.Upsert(TestElements.Make("w1"), ChangeKind.Modified);
        b.Upsert(TestElements.Make("w2"), ChangeKind.Modified);
        b.Upsert(TestElements.Make("w3"), ChangeKind.Modified);
        b.Upsert(TestElements.Make("d1", Categories.Doors), ChangeKind.Added);
        Assert.Equal("Modified 3 walls, added 1 door", DeltaDescriber.Describe(b.SwapOut().Counts));
    }
}
