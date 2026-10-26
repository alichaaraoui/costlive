using CostLive.Contracts;

namespace CostLive.Connector.Core.Tests;

internal static class TestElements
{
    public static ElementDto Make(string key, string category = Categories.Walls, double area = 100, long id = 1) =>
        new(key, id, category, "Basic Wall", "Generic 8\"", "Level 1", "New Construction", false, null,
            DesignOptionKind.Main, new Quantities(AreaSf: area));
}
