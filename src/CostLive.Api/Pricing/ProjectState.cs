using CostLive.Contracts;
using CostLive.Engine;

namespace CostLive.Api.Pricing;

/// <summary>
/// Live, in-memory state of one project: its elements, their priced results and the current estimate.
/// Mutate only while holding <see cref="Lock"/>.
/// </summary>
public sealed class ProjectState(Guid projectId, Guid organizationId, ElementPricer pricer, long revision)
{
    public Guid ProjectId { get; } = projectId;
    public Guid OrganizationId { get; } = organizationId;
    public SemaphoreSlim Lock { get; } = new(1, 1);

    public ElementPricer Pricer { get; private set; } = pricer;
    public long Revision { get; set; } = revision;
    public EstimateDto? Estimate { get; set; }
    public DateTimeOffset? LastSnapshotWrittenAt { get; set; }

    /// <summary>Last applied connector sequence per model (spec 01 §4).</summary>
    public Dictionary<Guid, long> Sequences { get; } = [];

    /// <summary>Elements by (model, Revit UniqueId).</summary>
    private readonly Dictionary<(Guid ModelId, string Key), ElementDto> _elements = [];

    /// <summary>Priced results for included elements only.</summary>
    private readonly Dictionary<(Guid ModelId, string Key), PricedElement> _priced = [];

    public int ElementCount => _elements.Count;

    public void Upsert(Guid modelId, ElementDto element)
    {
        var key = (modelId, element.Key);
        _elements[key] = element;
        var priced = Pricer.Price(element);
        if (priced is null) _priced.Remove(key);
        else _priced[key] = priced;
    }

    public bool Remove(Guid modelId, string elementKey)
    {
        _priced.Remove((modelId, elementKey));
        return _elements.Remove((modelId, elementKey));
    }

    public void ClearModel(Guid modelId)
    {
        foreach (var key in _elements.Keys.Where(k => k.ModelId == modelId).ToList())
        {
            _elements.Remove(key);
            _priced.Remove(key);
        }
    }

    /// <summary>Swap pricing configuration and re-price every element.</summary>
    public void Reprice(ElementPricer pricer)
    {
        Pricer = pricer;
        _priced.Clear();
        foreach (var (key, element) in _elements)
        {
            var priced = pricer.Price(element);
            if (priced is not null) _priced[key] = priced;
        }
    }

    public EstimateCore Aggregate() => EstimateAggregator.Aggregate(_priced.Values, Pricer);
}
