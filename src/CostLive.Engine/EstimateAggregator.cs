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
    IReadOnlyList<string> Warnings,
    CostRangeDto? Range = null,
    BudgetStatus BudgetStatus = BudgetStatus.None,
    CarbonDto? Carbon = null,
    IReadOnlyList<OptionSetDto>? OptionSets = null,
    string? LibraryName = null,
    DateOnly? CostIndexDate = null)
{
    public EstimateDto ToDto(Guid projectId, long revision, DateTimeOffset computedAt, ChangeSummary? lastChange) =>
        new(projectId, revision, computedAt, IsSampleData, DirectCost, Markups, TotalCost, GrossFloorAreaSf,
            CostPerSf, Budget, Variance, PricedCoverage, ElementCount, Divisions, TopDrivers, Unpriced, Warnings, lastChange,
            Range, BudgetStatus, Carbon, OptionSets, LibraryName, CostIndexDate);
}

/// <summary>Turns priced elements into an estimate (spec 02 §6). Thin wrapper over <see cref="EstimateAccumulator"/>.</summary>
public static class EstimateAggregator
{
    /// <param name="priced">Output of <see cref="ElementPricer.Price"/> for each element (nulls already dropped).</param>
    public static EstimateCore Aggregate(IEnumerable<PricedElement> priced, ElementPricer pricer)
    {
        var acc = new EstimateAccumulator(pricer);
        foreach (var p in priced) acc.Add(p);
        return acc.Build();
    }

    /// <summary>Convenience: price and aggregate in one call (demolished elements are dropped).</summary>
    public static EstimateCore Estimate(IEnumerable<ElementDto> elements, PricingContext context)
    {
        var pricer = new ElementPricer(context);
        var acc = new EstimateAccumulator(pricer);
        foreach (var e in elements)
            if (pricer.Price(e) is { } p) acc.Add(p);
        return acc.Build();
    }

    /// <summary>Compounding markups in sort order (spec 02 §6 step 5).</summary>
    public static (IReadOnlyList<MarkupLine> Lines, decimal Total) ApplyMarkups(decimal direct, IEnumerable<Markup> markups)
    {
        var lines = new List<MarkupLine>();
        var running = direct;
        foreach (var m in markups.OrderBy(m => m.SortOrder))
        {
            var amount = Money.Round(running * m.Percent);
            lines.Add(new MarkupLine(m.Name, m.Percent, amount));
            running += amount;
        }
        return (lines, running);
    }

    /// <summary>AACE-style accuracy bands by design stage (spec 02 §13), as fractions of the total.</summary>
    public static (decimal Low, decimal High) StageBand(DesignStage stage) => stage switch
    {
        DesignStage.Concept => (-0.20m, 0.30m),
        DesignStage.SchematicDesign => (-0.15m, 0.20m),
        DesignStage.DesignDevelopment => (-0.10m, 0.15m),
        DesignStage.ConstructionDocuments => (-0.05m, 0.10m),
        _ => throw new ArgumentOutOfRangeException(nameof(stage)),
    };

    /// <summary>Spec 02 §13: stage band, with High widened by the unpriced share of elements.</summary>
    public static CostRangeDto Range(decimal total, DesignStage stage, double pricedCoverage)
    {
        var (low, high) = StageBand(stage);
        var uncovered = Math.Round((decimal)Math.Clamp(1.0 - pricedCoverage, 0.0, 1.0), 4, MidpointRounding.AwayFromZero);
        var highPercent = high + uncovered;
        return new CostRangeDto(stage, Money.Round(total * (1m + low)), Money.Round(total * (1m + highPercent)), low, highPercent);
    }

    /// <summary>Spec 02 §13: Over above budget, Near within <paramref name="nearPercent"/> of it, else Under.</summary>
    public static BudgetStatus StatusFor(decimal total, decimal? budget, decimal nearPercent)
    {
        if (budget is not { } b) return BudgetStatus.None;
        if (total > b) return BudgetStatus.Over;
        return b - total <= b * nearPercent ? BudgetStatus.Near : BudgetStatus.Under;
    }
}

/// <summary>
/// Running totals for one estimate (spec 02 §16). <see cref="Add"/> and <see cref="Remove"/> are O(lines of the
/// element); <see cref="Build"/> touches only lines and groups, never every element. Per-element values are fixed at
/// 10 decimals, so any order of adds and removes gives the same result as aggregating from scratch.
/// Not thread-safe: the API mutates it under the project lock.
/// </summary>
public sealed class EstimateAccumulator(ElementPricer pricer)
{
    private const int MaxWarnings = 20;
    private const int TopDriverCount = 5;
    private const string UnnamedOptionSet = "Design Options";

    private readonly Dictionary<string, LineAcc> _lines = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Category, string Family, string Type), UnpricedAcc> _unpriced = [];
    private readonly Dictionary<(string Category, QuantitySource Source), int> _zeroQuantity = [];
    private readonly Dictionary<(RoomFinish Finish, string Value), int> _missingFinishes = [];
    private readonly SortedDictionary<string, SortedDictionary<string, OptionAcc>> _optionSets = new(StringComparer.Ordinal);
    private readonly Dictionary<(string, string, string), IReadOnlyList<MappingSuggestionDto>> _suggestions = [];

    private decimal _floorAreaSf;
    private decimal _grossAreaSf;
    private int _grossAreaCount;
    private int _elementCount;
    private int _pricedCount;

    public ElementPricer Pricer { get; } = pricer;

    public void Add(PricedElement priced) => Apply(priced, +1);

    /// <summary>Removes exactly what <see cref="Add"/> added for the same <see cref="PricedElement"/>.</summary>
    public void Remove(PricedElement priced) => Apply(priced, -1);

    private void Apply(PricedElement p, int sign)
    {
        var e = p.Element;
        if (e.DesignOption is not null && p.Role is not (ElementRole.Area or ElementRole.Mass)) ApplyOption(p, sign);
        if (!p.IsIncluded) return;

        switch (p.Role)
        {
            case ElementRole.Area:
                if (e.Params is { } ap && ap.TryGetValue(ParamKeys.AreaScheme, out var scheme)
                    && scheme.Contains("Gross", StringComparison.OrdinalIgnoreCase))
                {
                    _grossAreaSf += sign * Money.Precise(Money.FromQuantity(e.Q.AreaSf));
                    _grossAreaCount += sign;
                }
                return;

            case ElementRole.Mass:
                return;   // spec 02 §2: the derived elements carry cost and GFA

            case ElementRole.Room:
                ApplyLines(p, sign);
                if (p.MissingFinishes is { } missing)
                    foreach (var m in missing) Bump(_missingFinishes, (m.Finish, m.Value), sign);
                return;
        }

        _elementCount += sign;
        if (e.Category == Categories.Floors) _floorAreaSf += sign * Money.Precise(Money.FromQuantity(e.Q.AreaSf));

        if (!p.IsPriced)
        {
            var key = (e.Category, e.FamilyName, e.TypeName);
            if (!_unpriced.TryGetValue(key, out var group)) _unpriced[key] = group = new UnpricedAcc();
            group.Apply(e.ElementId, sign);
            if (group.Ids.Count == 0) _unpriced.Remove(key);
            return;
        }

        _pricedCount += sign;
        ApplyLines(p, sign);
    }

    private void ApplyLines(PricedElement p, int sign)
    {
        var e = p.Element;
        HashSet<QuantitySource>? zeroSources = null;
        foreach (var line in p.Lines)
        {
            var code = line.Item.Code;
            if (!_lines.TryGetValue(code, out var acc)) _lines[code] = acc = new LineAcc(line.Item);
            acc.Apply(line, e.ElementId, sign);
            if (acc.IsEmpty) _lines.Remove(code);
            if (line.Quantity == 0m) (zeroSources ??= []).Add(line.Rule.Quantity);
        }

        // One zero-quantity count per element and (category, source), however many of its lines are zero.
        if (zeroSources is not null)
            foreach (var source in zeroSources) Bump(_zeroQuantity, (e.Category, source), sign);
    }

    private void ApplyOption(PricedElement p, int sign)
    {
        var e = p.Element;
        var setName = string.IsNullOrWhiteSpace(e.DesignOptionSet) ? UnnamedOptionSet : e.DesignOptionSet!;
        if (!_optionSets.TryGetValue(setName, out var options)) _optionSets[setName] = options = new SortedDictionary<string, OptionAcc>(StringComparer.Ordinal);
        if (!options.TryGetValue(e.DesignOption!, out var option)) options[e.DesignOption!] = option = new OptionAcc();

        option.ElementCount += sign;
        if (e.OptionKind == DesignOptionKind.Primary) option.PrimaryCount += sign;
        foreach (var line in p.Lines) option.ApplyLine(line, sign);

        if (option.ElementCount == 0) options.Remove(e.DesignOption!);
        if (options.Count == 0) _optionSets.Remove(setName);
    }

    private static void Bump<TKey>(Dictionary<TKey, int> counts, TKey key, int sign) where TKey : notnull
    {
        var n = counts.GetValueOrDefault(key) + sign;
        if (n == 0) counts.Remove(key);
        else counts[key] = n;
    }

    public EstimateCore Build()
    {
        var ctx = Pricer.Context;
        var gfaDecimal = ctx.GrossFloorAreaOverrideSf is { } overrideSf
            ? Money.FromQuantity(overrideSf)
            : _grossAreaCount > 0 ? _grossAreaSf : _floorAreaSf;
        var gfa = (double)gfaDecimal;

        var lines = new List<(string Division, LineDto Line)>(_lines.Count + Pricer.Allowances.Count);
        foreach (var acc in _lines.Values)
            lines.Add((UniformatDivisions.CodeFor(acc.Item.Uniformat), acc.ToDto(ctx.LocationFactor)));

        if (gfaDecimal > 0)
        {
            foreach (var item in Pricer.Allowances)
            {
                var withWaste = gfaDecimal * (1m + item.WasteFactor);
                decimal? allowanceCarbon = item.CarbonFactor is { } f ? Money.Round(withWaste * f) : null;
                lines.Add((UniformatDivisions.CodeFor(item.Uniformat), new LineDto(
                    item.Code, item.Description, item.Unit.ToString(), Money.Round(gfaDecimal),
                    Money.Round(item.Rate * ctx.LocationFactor), Money.Round(withWaste * item.Rate * ctx.LocationFactor),
                    0, [], IsAllowance: true, allowanceCarbon, LineSources.Allowance)));
            }
        }

        var divisions = lines
            .GroupBy(l => l.Division, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                var divisionLines = g.Select(l => l.Line)
                    .OrderByDescending(l => l.Total)
                    .ThenBy(l => l.CostItemCode, StringComparer.Ordinal)
                    .ToArray();
                return new DivisionDto(g.Key, UniformatDivisions.NameFor(g.Key), divisionLines.Sum(l => l.Total), divisionLines,
                    SumCarbon(divisionLines.Select(l => l.CarbonKgCo2e)));
            })
            .ToArray();

        var direct = divisions.Sum(d => d.Total);
        var (markups, total) = EstimateAggregator.ApplyMarkups(direct, ctx.EffectiveMarkups);

        var topDrivers = lines
            .Select(l => l.Line)
            .Where(l => !l.IsAllowance)
            .OrderByDescending(l => l.Total)
            .ThenBy(l => l.CostItemCode, StringComparer.Ordinal)
            .Take(TopDriverCount)
            .ToArray();

        var unpriced = _unpriced
            .Select(kv => kv.Value.ToDto(kv.Key, SuggestionsFor(kv.Key)))
            .OrderByDescending(u => u.Count)
            .ThenBy(u => u.Category, StringComparer.Ordinal)
            .ThenBy(u => u.FamilyName, StringComparer.Ordinal)
            .ThenBy(u => u.TypeName, StringComparer.Ordinal)
            .ToArray();

        var warnings = _zeroQuantity
            .OrderBy(kv => kv.Key.Category, StringComparer.Ordinal)
            .ThenBy(kv => kv.Key.Source)
            .Select(kv => $"{kv.Value} {kv.Key.Category} elements have zero {kv.Key.Source}")
            .Concat(_missingFinishes
                .OrderBy(kv => kv.Key.Finish)
                .ThenBy(kv => kv.Key.Value, StringComparer.Ordinal)
                .Select(kv => $"{kv.Value} {(kv.Value == 1 ? "room has" : "rooms have")} {kv.Key.Finish.ToString().ToLowerInvariant()} finish \"{kv.Key.Value}\" with no finish rule"))
            .Take(MaxWarnings)
            .ToArray();

        var coverage = _elementCount == 0 ? 1.0 : (double)_pricedCount / _elementCount;

        var carbonTotal = SumCarbon(divisions.Select(d => d.CarbonKgCo2e));
        var carbon = carbonTotal is { } kg
            ? new CarbonDto(kg, gfaDecimal > 0 ? Money.Round(kg / gfaDecimal) : null, ctx.IsSampleData)
            : null;

        return new EstimateCore(
            ctx.IsSampleData,
            direct,
            markups,
            total,
            gfa,
            gfaDecimal > 0 ? Money.Round(total / gfaDecimal) : null,
            ctx.Budget,
            ctx.Budget is null ? null : total - ctx.Budget,
            coverage,
            _elementCount,
            divisions,
            topDrivers,
            unpriced,
            warnings,
            EstimateAggregator.Range(total, ctx.Stage, coverage),
            EstimateAggregator.StatusFor(total, ctx.Budget, ctx.BudgetNearPercent),
            carbon,
            BuildOptionSets(direct, total, ctx),
            ctx.LibraryName,
            ctx.CostIndexDate);
    }

    private static decimal? SumCarbon(IEnumerable<decimal?> values)
    {
        decimal? sum = null;
        foreach (var v in values)
            if (v is { } x) sum = (sum ?? 0m) + x;
        return sum;
    }

    private IReadOnlyList<MappingSuggestionDto> SuggestionsFor((string Category, string Family, string Type) key)
    {
        if (!_suggestions.TryGetValue(key, out var list))
            _suggestions[key] = list = Pricer.Suggester.Suggest(key.Category, key.Family, key.Type);
        return list;
    }

    /// <summary>
    /// Spec 02 §14: each option's estimate if it replaced the primary option. Per-division option costs are the
    /// option's lines rounded to cents; the option total re-applies the markups to the adjusted direct cost.
    /// </summary>
    private IReadOnlyList<OptionSetDto> BuildOptionSets(decimal direct, decimal total, PricingContext ctx)
    {
        if (_optionSets.Count == 0) return [];
        var result = new List<OptionSetDto>(_optionSets.Count);
        foreach (var (setName, options) in _optionSets)
        {
            var primaryName = options.FirstOrDefault(o => o.Value.PrimaryCount > 0).Key;
            var primaryDivisions = primaryName is null ? [] : options[primaryName].DivisionTotals();

            var dtos = new List<OptionDto>(options.Count);
            foreach (var (name, option) in options.OrderBy(o => o.Key == primaryName ? 0 : 1).ThenBy(o => o.Key, StringComparer.Ordinal))
            {
                var isPrimary = name == primaryName;
                var divisions = option.DivisionTotals();
                var deltas = divisions.Keys.Union(primaryDivisions.Keys)
                    .Order(StringComparer.Ordinal)
                    .Select(code => new DivisionDeltaDto(code, UniformatDivisions.NameFor(code),
                        divisions.GetValueOrDefault(code) - primaryDivisions.GetValueOrDefault(code)))
                    .Where(d => d.Delta != 0m)
                    .ToArray();
                var optionTotal = isPrimary
                    ? total
                    : EstimateAggregator.ApplyMarkups(direct + deltas.Sum(d => d.Delta), ctx.EffectiveMarkups).Total;
                dtos.Add(new OptionDto(name, isPrimary, optionTotal, optionTotal - total, option.ElementCount, deltas));
            }
            result.Add(new OptionSetDto(setName, dtos));
        }
        return result;
    }

    private sealed class LineAcc(CostItem item)
    {
        public CostItem Item { get; } = item;
        private decimal _quantity;
        private decimal _cost;
        private decimal _carbon;
        private int _carbonLines;
        private readonly int[] _sources = new int[3];   // Type, Assembly, Room
        private readonly Dictionary<long, int> _refs = [];
        private readonly SortedSet<long> _ids = [];
        private LineDto? _dto;

        public bool IsEmpty => _refs.Count == 0;

        public void Apply(PricedLine line, long elementId, int sign)
        {
            _dto = null;
            _quantity += sign * line.Quantity;
            _cost += sign * line.Cost;
            if (line.CarbonKgCo2e is { } c)
            {
                _carbon += sign * c;
                _carbonLines += sign;
            }
            _sources[SourceIndex(line.Source)] += sign;

            var n = _refs.GetValueOrDefault(elementId) + sign;
            if (n <= 0)
            {
                _refs.Remove(elementId);
                _ids.Remove(elementId);
            }
            else
            {
                if (n == 1 && sign > 0) _ids.Add(elementId);
                _refs[elementId] = n;
            }
        }

        private static int SourceIndex(string source) => source switch
        {
            LineSources.Assembly => 1,
            LineSources.Room => 2,
            _ => 0,
        };

        /// <summary>Lines mixing sources report the one with the most contributions (ties: Type, Assembly, Room).</summary>
        private string Source()
        {
            var best = 0;
            for (var i = 1; i < _sources.Length; i++)
                if (_sources[i] > _sources[best]) best = i;
            return best switch { 1 => LineSources.Assembly, 2 => LineSources.Room, _ => LineSources.Type };
        }

        public LineDto ToDto(decimal locationFactor)
        {
            if (_dto is not null) return _dto;
            var ids = new long[_ids.Count];
            _ids.CopyTo(ids);
            _dto = new LineDto(
                Item.Code,
                Item.Description,
                Item.Unit.ToString(),
                Money.Round(_quantity),
                Money.Round(Item.Rate * locationFactor),
                Money.Round(_cost),
                ids.Length,
                ids,
                IsAllowance: false,
                _carbonLines > 0 ? Money.Round(_carbon) : null,
                Source());
            return _dto;
        }
    }

    private sealed class UnpricedAcc
    {
        public SortedSet<long> Ids { get; } = [];
        private UnpricedTypeDto? _dto;

        public void Apply(long elementId, int sign)
        {
            _dto = null;
            if (sign > 0) Ids.Add(elementId);
            else Ids.Remove(elementId);
        }

        public UnpricedTypeDto ToDto((string Category, string Family, string Type) key, IReadOnlyList<MappingSuggestionDto> suggestions)
        {
            if (_dto is not null) return _dto;
            var ids = new long[Ids.Count];
            Ids.CopyTo(ids);
            return _dto = new UnpricedTypeDto(key.Category, key.Family, key.Type, ids.Length, ids, suggestions);
        }
    }

    private sealed class OptionAcc
    {
        public int ElementCount;
        public int PrimaryCount;
        private readonly Dictionary<string, (string Division, decimal Cost, int Lines)> _byCode = new(StringComparer.Ordinal);

        public void ApplyLine(PricedLine line, int sign)
        {
            var code = line.Item.Code;
            var (_, cost, n) = _byCode.GetValueOrDefault(code);
            n += sign;
            if (n == 0) _byCode.Remove(code);
            else _byCode[code] = (UniformatDivisions.CodeFor(line.Item.Uniformat), cost + sign * line.Cost, n);
        }

        public Dictionary<string, decimal> DivisionTotals()
        {
            var totals = new Dictionary<string, decimal>(StringComparer.Ordinal);
            foreach (var (division, cost, _) in _byCode.Values)
                totals[division] = totals.GetValueOrDefault(division) + Money.Round(cost);
            return totals;
        }
    }
}
