using CostLive.Contracts;

namespace CostLive.Engine;

/// <summary>Everything in <see cref="EstimateDto"/> except the fields the API owns.</summary>
public sealed record EstimateCore(
    bool IsSampleData,
    decimal DirectCost,
    IReadOnlyList<MarkupLine> Markups,
    decimal TotalCost,
    double GrossFloorAreaSf,
    decimal? CostPerSf,
    decimal? Budget,
    decimal? Variance,
    double PricedCoverage,
    int ElementCount,
    IReadOnlyList<DivisionDto> Divisions,
    IReadOnlyList<LineDto> TopDrivers,
    IReadOnlyList<UnpricedTypeDto> Unpriced,
    IReadOnlyList<string> Warnings)
{
    public EstimateDto ToDto(Guid projectId, long revision, DateTimeOffset computedAt, ChangeSummary? lastChange) =>
        new(projectId, revision, computedAt, IsSampleData, DirectCost, Markups, TotalCost, GrossFloorAreaSf,
            CostPerSf, Budget, Variance, PricedCoverage, ElementCount, Divisions, TopDrivers, Unpriced, Warnings, lastChange);
}

/// <summary>Turns priced elements into an estimate (spec 02 §6).</summary>
public static class EstimateAggregator
{
    private const int MaxWarnings = 20;
    private const int TopDriverCount = 5;

    /// <param name="priced">One entry per included element (output of <see cref="ElementPricer.Price"/>).</param>
    public static EstimateCore Aggregate(IEnumerable<PricedElement> priced, ElementPricer pricer)
    {
        var ctx = pricer.Context;

        // Single pass over the elements; everything after this loop works on small collections.
        var lineAcc = new Dictionary<string, LineAccumulator>(StringComparer.Ordinal);
        var unpricedAcc = new Dictionary<(string, string, string), List<long>>();
        var zeroQty = new Dictionary<(string, QuantitySource), int>();
        double floorArea = 0;
        int elementCount = 0, pricedCount = 0;

        foreach (var p in priced)
        {
            elementCount++;
            var e = p.Element;
            if (e.Category == Categories.Floors && double.IsFinite(e.Q.AreaSf)) floorArea += e.Q.AreaSf;

            if (!p.IsPriced)
            {
                var key = (e.Category, e.FamilyName, e.TypeName);
                if (!unpricedAcc.TryGetValue(key, out var ids)) unpricedAcc[key] = ids = [];
                ids.Add(e.ElementId);
                continue;
            }

            pricedCount++;
            if (!lineAcc.TryGetValue(p.Item!.Code, out var acc)) lineAcc[p.Item.Code] = acc = new LineAccumulator(p.Item);
            acc.Quantity += p.Quantity;
            acc.Cost += p.CostUnrounded;
            acc.ElementIds.Add(e.ElementId);

            if (p.Quantity == 0m)
            {
                var zk = (e.Category, p.Rule!.Quantity);
                zeroQty[zk] = zeroQty.GetValueOrDefault(zk) + 1;
            }
        }

        var gfa = ctx.GrossFloorAreaOverrideSf ?? floorArea;

        var lines = new List<(CostItem Item, LineDto Line)>(lineAcc.Count + pricer.Allowances.Count);
        foreach (var acc in lineAcc.Values)
        {
            lines.Add((acc.Item, new LineDto(
                acc.Item.Code,
                acc.Item.Description,
                acc.Item.Unit.ToString(),
                Money.Round(acc.Quantity),
                Money.Round(acc.Item.Rate * ctx.LocationFactor),
                Money.Round(acc.Cost),
                acc.ElementIds.Count,
                acc.ElementIds,
                IsAllowance: false)));
        }

        if (gfa > 0)
        {
            var gfaDecimal = Money.FromQuantity(gfa);
            foreach (var item in pricer.Allowances)
            {
                var cost = gfaDecimal * (1m + item.WasteFactor) * item.Rate * ctx.LocationFactor;
                lines.Add((item, new LineDto(
                    item.Code, item.Description, item.Unit.ToString(), Money.Round(gfaDecimal),
                    Money.Round(item.Rate * ctx.LocationFactor), Money.Round(cost), 0, [], IsAllowance: true)));
            }
        }

        var divisions = lines
            .GroupBy(l => UniformatDivisions.CodeFor(l.Item.Uniformat))
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                var divisionLines = g.Select(l => l.Line)
                    .OrderByDescending(l => l.Total)
                    .ThenBy(l => l.CostItemCode, StringComparer.Ordinal)
                    .ToArray();
                return new DivisionDto(g.Key, UniformatDivisions.NameFor(g.Key), divisionLines.Sum(l => l.Total), divisionLines);
            })
            .ToArray();

        var direct = divisions.Sum(d => d.Total);

        var markups = new List<MarkupLine>();
        var running = direct;
        foreach (var m in ctx.Markups.OrderBy(m => m.SortOrder))
        {
            var amount = Money.Round(running * m.Percent);
            markups.Add(new MarkupLine(m.Name, m.Percent, amount));
            running += amount;
        }
        var total = direct + markups.Sum(m => m.Amount);

        var topDrivers = lines
            .Select(l => l.Line)
            .Where(l => !l.IsAllowance)
            .OrderByDescending(l => l.Total)
            .ThenBy(l => l.CostItemCode, StringComparer.Ordinal)
            .Take(TopDriverCount)
            .ToArray();

        var unpriced = unpricedAcc
            .Select(kv => new UnpricedTypeDto(kv.Key.Item1, kv.Key.Item2, kv.Key.Item3, kv.Value.Count, kv.Value))
            .OrderByDescending(u => u.Count)
            .ThenBy(u => u.Category, StringComparer.Ordinal)
            .ThenBy(u => u.FamilyName, StringComparer.Ordinal)
            .ThenBy(u => u.TypeName, StringComparer.Ordinal)
            .ToArray();

        var warnings = zeroQty
            .OrderBy(kv => kv.Key.Item1, StringComparer.Ordinal)
            .ThenBy(kv => kv.Key.Item2)
            .Select(kv => $"{kv.Value} {kv.Key.Item1} elements have zero {kv.Key.Item2}")
            .Take(MaxWarnings)
            .ToArray();

        var coverage = elementCount == 0 ? 1.0 : (double)pricedCount / elementCount;

        return new EstimateCore(
            ctx.IsSampleData,
            direct,
            markups,
            total,
            gfa,
            gfa > 0 ? Money.Round(total / Money.FromQuantity(gfa)) : null,
            ctx.Budget,
            ctx.Budget is null ? null : total - ctx.Budget,
            coverage,
            elementCount,
            divisions,
            topDrivers,
            unpriced,
            warnings);
    }

    private sealed class LineAccumulator(CostItem item)
    {
        public CostItem Item { get; } = item;
        public decimal Quantity;
        public decimal Cost;
        public readonly List<long> ElementIds = [];
    }

    /// <summary>Convenience: price and aggregate in one call (excluded elements are dropped).</summary>
    public static EstimateCore Estimate(IEnumerable<ElementDto> elements, PricingContext context)
    {
        var pricer = new ElementPricer(context);
        return Aggregate(elements.Select(pricer.Price).OfType<PricedElement>().ToList(), pricer);
    }
}
