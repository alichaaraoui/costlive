using CostLive.Contracts;

namespace CostLive.Api.Tests;

/// <summary>Small deterministic building for API tests (the full Demo Building lives in the fake driver).</summary>
internal static class TestBuilding
{
    public static ElementDto Wall(int n, string type = "Ext - Brick on CMU", string? function = "Exterior", double area = 1400) =>
        new($"wall-{n}", 1000 + n, Categories.Walls, "Basic Wall", type, "Level 1", "New Construction", false, null,
            DesignOptionKind.Main, new Quantities(AreaSf: area, LengthLf: 100),
            function is null ? null : new Dictionary<string, string> { [ParamKeys.Function] = function });

    public static IReadOnlyList<ElementDto> Elements()
    {
        var list = new List<ElementDto>();
        for (var i = 0; i < 4; i++) list.Add(Wall(i));
        for (var i = 0; i < 10; i++) list.Add(Wall(100 + i, "Int - Gypsum Stud 4 7/8in", "Interior", 300));
        list.Add(Wall(900, "SIP Panel 6in", function: null, area: 200));
        for (var i = 0; i < 2; i++)
            list.Add(new ElementDto($"floor-{i}", 2000 + i, Categories.Floors, "Floor", i == 0 ? "Slab on Grade 5in" : "Concrete Slab 8in",
                $"Level {i + 1}", "New Construction", false, null, DesignOptionKind.Main, new Quantities(AreaSf: 11_000)));
        list.Add(new ElementDto("roof-0", 3000, Categories.Roofs, "Basic Roof", "TPO Membrane Roof", "Roof", "New Construction",
            false, null, DesignOptionKind.Main, new Quantities(AreaSf: 11_000)));
        for (var i = 0; i < 20; i++)
            list.Add(new ElementDto($"door-{i}", 4000 + i, Categories.Doors, "Single-Flush", "36x84", "Level 1", "New Construction",
                false, null, DesignOptionKind.Main, new Quantities()));
        return list;
    }
}
