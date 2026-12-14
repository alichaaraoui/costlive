using CostLive.Contracts;

namespace CostLive.Connector.Core;

/// <summary>
/// Value comparison of two extracted elements. Records compare their dictionary and list members by reference, so
/// two extractions of an unchanged element are never <c>==</c>; this compares them by content instead. A host change
/// that leaves every sent field equal (a heatmap colour, a hidden element, a moved tag) is not a cost change.
/// </summary>
public static class ElementContent
{
    /// <summary>True when the two elements would price and display the same.</summary>
    public static bool Same(ElementDto? a, ElementDto? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return false;
        return a with { Params = null, Layers = null } == b with { Params = null, Layers = null }
               && SameParams(a.Params, b.Params)
               && SameLayers(a.Layers, b.Layers);
    }

    private static bool SameParams(IReadOnlyDictionary<string, string>? a, IReadOnlyDictionary<string, string>? b)
    {
        var countA = a?.Count ?? 0;
        if (countA != (b?.Count ?? 0)) return false;
        if (countA == 0) return true;
        foreach (var (key, value) in a!)
            if (!b!.TryGetValue(key, out var other) || !string.Equals(value, other, StringComparison.Ordinal)) return false;
        return true;
    }

    private static bool SameLayers(IReadOnlyList<LayerDto>? a, IReadOnlyList<LayerDto>? b)
    {
        var countA = a?.Count ?? 0;
        if (countA != (b?.Count ?? 0)) return false;
        for (var i = 0; i < countA; i++)
            if (a![i] != b![i]) return false;
        return true;
    }
}
