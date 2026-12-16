using CostLive.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Pricing;

/// <summary>Published index growth since a cost index date (spec 02 §17 market basis, spec 12 §5.1 v1).</summary>
public sealed record MarketIndexGrowth(decimal KnownFactor, DateOnly KnownThrough);

/// <summary>
/// LP4 v1: blends the construction labor index (ECI) and the nonresidential materials index (PPI) with one labor
/// share, the same share the metro location factors use. The engine gets the result as plain numbers.
/// </summary>
public static class MarketEscalation
{
    public const string Flat = "flat";
    public const string Market = "market";
    public const decimal LaborShare = 0.40m;
    public const string LaborSeries = "CIU2012300000000I";
    public const string MaterialSeries = "WPUIP2312301";
    public static readonly string[] Series = [LaborSeries, MaterialSeries];

    /// <summary>Loads the two series and computes <see cref="Compute"/>; null when the data does not cover the index date.</summary>
    public static async Task<MarketIndexGrowth?> ComputeAsync(CostLiveDbContext db, DateOnly costIndexDate, DateOnly midpoint, CancellationToken ct)
    {
        var values = await db.CostIndexValues.AsNoTracking().Where(v => Series.Contains(v.SeriesId)).ToListAsync(ct);
        return Compute(values, costIndexDate, midpoint);
    }

    /// <summary>
    /// Growth from <paramref name="costIndexDate"/> to the latest month every series has (capped at the midpoint):
    /// <c>share × labor ratio + (1 − share) × material ratio</c>, ratios and result rounded to 6 places.
    /// Null when a series is missing or has no value at or before the index date.
    /// </summary>
    public static MarketIndexGrowth? Compute(IReadOnlyCollection<CostIndexValue> values, DateOnly costIndexDate, DateOnly midpoint)
    {
        var bySeries = values.GroupBy(v => v.SeriesId).ToDictionary(g => g.Key, g => g.OrderBy(v => v.Period).ToList());
        if (!Series.All(bySeries.ContainsKey)) return null;

        var latestCommon = Series.Min(s => bySeries[s][^1].Period);
        var through = midpoint < latestCommon ? midpoint : latestCommon;
        if (through <= costIndexDate) return new MarketIndexGrowth(1m, costIndexDate);

        decimal? Ratio(string series)
        {
            var start = ValueAt(bySeries[series], costIndexDate);
            var end = ValueAt(bySeries[series], through);
            return start is > 0 && end is { } e ? Math.Round(e / start.Value, 6, MidpointRounding.AwayFromZero) : null;
        }

        if (Ratio(LaborSeries) is not { } labor || Ratio(MaterialSeries) is not { } material) return null;
        var factor = Math.Round(LaborShare * labor + (1m - LaborShare) * material, 6, MidpointRounding.AwayFromZero);
        return new MarketIndexGrowth(factor, through);
    }

    /// <summary>The latest published value at or before <paramref name="date"/> (spec 12 §4.2).</summary>
    private static decimal? ValueAt(List<CostIndexValue> ordered, DateOnly date)
    {
        decimal? value = null;
        foreach (var v in ordered)
        {
            if (v.Period > date) break;
            value = v.Value;
        }
        return value;
    }
}
