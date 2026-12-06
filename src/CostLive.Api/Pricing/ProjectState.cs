using CostLive.Contracts;
using CostLive.Engine;

namespace CostLive.Api.Pricing;

/// <summary>
/// Live, in-memory state of one project: its elements, their priced results, running totals and the current estimate.
/// A delta updates <see cref="EstimateAccumulator"/> per changed element, so aggregation never re-walks the model
/// (spec 02 §16). Mutate only while holding <see cref="Lock"/>.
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

    /// <summary>Priced results for non-demolished elements (secondary options included, for option comparison).</summary>
    private readonly Dictionary<(Guid ModelId, string Key), PricedElement> _priced = [];

    private EstimateAccumulator _totals = new(pricer);

    public int ElementCount => _elements.Count;

    public void Upsert(Guid modelId, ElementDto element)
    {
        var key = (modelId, element.Key);
        _elements[key] = element;
        if (_priced.Remove(key, out var old)) _totals.Remove(old);
        var priced = Pricer.Price(element);
        if (priced is null) return;
        _priced[key] = priced;
        _totals.Add(priced);
    }

    public bool Remove(Guid modelId, string elementKey)
    {
        var key = (modelId, elementKey);
        if (_priced.Remove(key, out var old)) _totals.Remove(old);
        return _elements.Remove(key);
    }

    public void ClearModel(Guid modelId)
    {
        foreach (var key in _elements.Keys.Where(k => k.ModelId == modelId).ToList())
            Remove(key.ModelId, key.Key);
    }

    /// <summary>Swap pricing configuration and re-price every element.</summary>
    public void Reprice(ElementPricer pricer)
    {
        Pricer = pricer;
        _priced.Clear();
        _totals = new EstimateAccumulator(pricer);
        foreach (var (key, element) in _elements)
        {
            var priced = pricer.Price(element);
            if (priced is null) continue;
            _priced[key] = priced;
            _totals.Add(priced);
        }
    }

    public EstimateCore Aggregate() => _totals.Build();

    /// <summary>Spec 02 §16.2: element costs of the current model in 5 buckets.</summary>
    public HeatmapDto Heatmap(string metric) => HeatmapBuilder.Build(ProjectId, metric, _priced.Values);

    /// <summary>Spec 02 §18: the current model priced as other structural systems.</summary>
    public SystemComparisonDto Systems() => StructuralSystems.Compare(_priced.Values, Pricer);
}
