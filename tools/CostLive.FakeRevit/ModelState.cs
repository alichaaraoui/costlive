using CostLive.Contracts;

namespace CostLive.FakeRevit;

/// <summary>The driver's copy of the model, by element key.</summary>
public sealed class ModelState
{
    private readonly Dictionary<string, ElementDto> _byKey = new(StringComparer.Ordinal);

    public ModelState(IEnumerable<ElementDto> elements)
    {
        foreach (var e in elements) _byKey.Add(e.Key, e);
    }

    public IReadOnlyDictionary<string, ElementDto> ByKey => _byKey;
    public int Count => _byKey.Count;

    /// <summary>All elements in element-id order (stable snapshot order).</summary>
    public List<ElementDto> Elements() => _byKey.Values.OrderBy(e => e.ElementId).ToList();

    public void Apply(IEnumerable<ElementDto> upserts, IEnumerable<string> removed)
    {
        foreach (var key in removed) _byKey.Remove(key);
        foreach (var e in upserts) _byKey[e.Key] = e;
    }
}

/// <summary>Value equality for elements, including the parameter dictionary contents.</summary>
public static class ElementEquality
{
    public static bool AreEqual(ElementDto a, ElementDto b) =>
        a with { Params = null, Layers = null } == b with { Params = null, Layers = null }
        && ParamsEqual(a.Params, b.Params)
        && LayersEqual(a.Layers, b.Layers);

    private static bool LayersEqual(IReadOnlyList<LayerDto>? a, IReadOnlyList<LayerDto>? b)
    {
        if (a is null || a.Count == 0) return b is null || b.Count == 0;
        return b is not null && a.SequenceEqual(b);
    }

    private static bool ParamsEqual(IReadOnlyDictionary<string, string>? a, IReadOnlyDictionary<string, string>? b)
    {
        if (a is null || a.Count == 0) return b is null || b.Count == 0;
        if (b is null || a.Count != b.Count) return false;
        foreach (var (k, v) in a)
            if (!b.TryGetValue(k, out var other) || other != v) return false;
        return true;
    }
}
