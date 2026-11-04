using CostLive.Contracts;

namespace CostLive.Engine;

/// <summary>Cost heatmap for the connector (spec 02 §16.2, spec 06 §12): elements in 5 quantile buckets.</summary>
public static class HeatmapBuilder
{
    public const string MetricCost = "cost";
    public const string MetricCostPerSf = "costPerSf";
    public const int BucketCount = 5;

    /// <summary>Sequential palette, cheapest first (ColorBrewer YlOrRd, 5 classes).</summary>
    public static readonly IReadOnlyList<string> Palette = ["#FFFFB2", "#FECC5C", "#FD8D3C", "#F03B20", "#BD0026"];

    public static bool IsMetric(string metric) => metric is MetricCost or MetricCostPerSf;

    /// <summary>
    /// Per-element values: direct cost of included, priced building elements (rooms and areas are never colored);
    /// <c>costPerSf</c> uses the element's <c>AreaSf</c> and skips elements without area.
    /// </summary>
    public static IEnumerable<(long ElementId, decimal Value)> Values(IEnumerable<PricedElement> priced, string metric)
    {
        if (!IsMetric(metric)) throw new ArgumentException($"Unknown heatmap metric \"{metric}\"", nameof(metric));
        foreach (var p in priced)
        {
            if (!p.IsIncluded || p.Role != ElementRole.Element || p.Lines.Count == 0) continue;
            if (metric == MetricCost)
            {
                yield return (p.Element.ElementId, Money.Round(p.Cost));
            }
            else
            {
                var area = Money.FromQuantity(p.Element.Q.AreaSf);
                if (area > 0) yield return (p.Element.ElementId, Money.Round(p.Cost / area));
            }
        }
    }

    /// <summary>
    /// Quantile buckets by rank: an element's bucket is <c>⌊firstRankOfItsValue × 5 / n⌋</c>, so equal values always
    /// share a bucket. Empty buckets are omitted; colors stay tied to the bucket index.
    /// </summary>
    public static IReadOnlyList<HeatmapBucketDto> Buckets(IEnumerable<(long ElementId, decimal Value)> values)
    {
        var sorted = values.OrderBy(v => v.Value).ThenBy(v => v.ElementId).ToArray();
        if (sorted.Length == 0) return [];

        var groups = new List<(long Id, decimal Value)>[BucketCount];
        var firstRank = 0;
        for (var i = 0; i < sorted.Length; i++)
        {
            if (i > 0 && sorted[i].Value != sorted[i - 1].Value) firstRank = i;
            var bucket = (int)((long)firstRank * BucketCount / sorted.Length);
            (groups[bucket] ??= []).Add(sorted[i]);
        }

        var result = new List<HeatmapBucketDto>(BucketCount);
        for (var b = 0; b < BucketCount; b++)
        {
            if (groups[b] is not { Count: > 0 } g) continue;
            result.Add(new HeatmapBucketDto(Palette[b], g[0].Value, g[^1].Value, g.Select(x => x.Id).ToArray()));
        }
        return result;
    }

    public static HeatmapDto Build(Guid projectId, string metric, IEnumerable<PricedElement> priced) =>
        new(projectId, metric, Buckets(Values(priced, metric)));
}
