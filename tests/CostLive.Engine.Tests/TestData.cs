using CostLive.Contracts;
using CostLive.Engine;

namespace CostLive.Engine.Tests;

internal static class TestData
{
    private static long _nextId = 1000;

    public static ElementDto Element(
        string category,
        string typeName,
        string familyName = "Basic Wall",
        double area = 0,
        double volume = 0,
        double length = 0,
        int count = 1,
        bool demolished = false,
        DesignOptionKind option = DesignOptionKind.Main,
        params (string Key, string Value)[] parameters)
    {
        var id = Interlocked.Increment(ref _nextId);
        return new ElementDto(
            Key: $"key-{id}",
            ElementId: id,
            Category: category,
            FamilyName: familyName,
            TypeName: typeName,
            Level: "Level 1",
            Phase: "New Construction",
            IsDemolished: demolished,
            DesignOption: option == DesignOptionKind.Main ? null : "Option",
            OptionKind: option,
            Q: new Quantities(area, volume, length, count),
            Params: parameters.Length == 0 ? null : parameters.ToDictionary(p => p.Key, p => p.Value));
    }

    public static PricingContext Context(
        IReadOnlyList<CostItem> items,
        IReadOnlyList<MappingRule> rules,
        decimal location = 1.00m,
        IReadOnlyList<Markup>? markups = null,
        decimal? budget = null,
        double? gfaOverride = null) =>
        new(items, rules, location, markups ?? [], budget, gfaOverride, IsSampleData: false);
}
