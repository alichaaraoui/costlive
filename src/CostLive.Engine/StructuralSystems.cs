using CostLive.Contracts;

namespace CostLive.Engine;

/// <summary>One structural system the comparison can price (spec 02 §18). Rates are SAMPLE system rates.</summary>
/// <param name="RatePerSf">Frame + floor and roof structure per SF of supported area, before the location factor.</param>
/// <param name="CarbonPerSf">Embodied carbon, kgCO2e (A1–A3) per SF of supported area.</param>
/// <param name="FoundationFactor">Multiplier on foundation lines: lighter frames need smaller footings.</param>
/// <param name="MaxLevels">Typical code limit on storeys for the system, or null for none that matters here.</param>
public sealed record StructuralSystem(
    string Code,
    string Name,
    decimal RatePerSf,
    decimal CarbonPerSf,
    decimal FoundationFactor,
    int? MaxLevels,
    IReadOnlyList<string> Notes);

/// <summary>
/// Spec 02 §18: prices the current model as other structural systems. Pure: the result depends only on the
/// priced elements and the pricing context.
/// </summary>
public static class StructuralSystems
{
    public const string SteelComposite = "SteelComposite";
    public const string MassTimber = "MassTimber";
    public const string ConcreteFlatPlate = "ConcreteFlatPlate";
    public const string LightWoodFrame = "LightWoodFrame";

    /// <summary>SAMPLE system rates (2026, location factor 1.00). Illustrative, not a quote.</summary>
    public static readonly IReadOnlyList<StructuralSystem> Sample =
    [
        new(SteelComposite, "Steel frame, composite deck", 40.00m, 18.0m, 1.00m, null,
        [
            "Wide-flange columns and beams, concrete on composite metal deck.",
            "Floor depth about 30 in with beams; long spans are easy.",
            "Needs sprayed or board fireproofing; included in the rate.",
            "Fast erection once steel arrives; mill lead times can run 8 to 12 weeks.",
        ]),
        new(MassTimber, "Mass timber, CLT on glulam", 46.00m, 10.0m, 0.85m, 18,
        [
            "Cross-laminated timber panels on glulam beams and columns.",
            "Floor depth about 26 in; spans best at 20 to 30 ft bays.",
            "Lighter building: footings about 15% smaller.",
            "Fire: char design plus gypsum encapsulation (Type IV-A/B), included in the rate.",
            "Prefabricated panels: frame time often 25% shorter than concrete.",
        ]),
        new(ConcreteFlatPlate, "Concrete flat plate", 36.00m, 28.0m, 1.15m, null,
        [
            "Post-tensioned or mild-reinforced flat slab on concrete columns.",
            "Thinnest floor, about 9 to 10 in: most floors for a height limit.",
            "Heaviest building: footings about 15% larger.",
            "Fire resistance built in; slower on site (forming, pouring, curing).",
            "Highest embodied carbon of the four.",
        ]),
        new(LightWoodFrame, "Light wood frame", 18.00m, 5.0m, 0.80m, 5,
        [
            "Dimension lumber or I-joist floors on wood stud bearing walls.",
            "Lowest cost and carbon; spans limited to about 16 to 20 ft.",
            "Type V construction: usually 4 to 5 storeys at most, 1-hour assemblies.",
            "Familiar to most residential crews.",
        ]),
    ];

    /// <summary>Compares the sample systems against the model's own structure.</summary>
    public static SystemComparisonDto Compare(IEnumerable<PricedElement> priced, ElementPricer pricer) =>
        Compare(priced, pricer, Sample);

    public static SystemComparisonDto Compare(
        IEnumerable<PricedElement> priced, ElementPricer pricer, IReadOnlyList<StructuralSystem> systems)
    {
        var included = priced.Where(p => p.IsIncluded).ToArray();
        var baseline = EstimateAggregator.Aggregate(included, pricer);
        var ctx = pricer.Context;

        var supportedArea = 0m;
        var structureCost = 0m;
        var structureCarbon = 0m;
        var foundationCost = 0m;
        var foundationCarbon = 0m;
        var frameKind = new Dictionary<string, decimal>(StringComparer.Ordinal);   // columns and beams decide first
        var floorKind = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var levels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var p in included)
        {
            if (p.Role != ElementRole.Element) continue;
            var e = p.Element;
            if (e.Category == Categories.Floors && !string.IsNullOrWhiteSpace(e.Level)) levels.Add(e.Level);

            var carriesFrame = false;
            foreach (var line in p.Lines)
            {
                var uniformat = line.Item.Uniformat;
                if (uniformat.StartsWith("B10", StringComparison.Ordinal))
                {
                    structureCost += line.Cost;
                    structureCarbon += line.CarbonKgCo2e ?? 0m;
                    var kind = KindOf(line.Item);
                    var byKind = e.Category is Categories.StructuralColumns or Categories.StructuralFraming ? frameKind : floorKind;
                    byKind[kind] = byKind.GetValueOrDefault(kind) + line.Cost;
                    carriesFrame = true;
                }
                else if (uniformat is "A1010" or "A1020")
                {
                    foundationCost += line.Cost;
                    foundationCarbon += line.CarbonKgCo2e ?? 0m;
                }
            }
            if (carriesFrame && e.Category is Categories.Floors or Categories.Roofs)
                supportedArea += Money.FromQuantity(e.Q.AreaSf);
        }

        var gfa = (decimal)baseline.GrossFloorAreaSf;
        var modelledStructure = Money.Round(structureCost);
        var modelled = ModelledKind(frameKind, floorKind);

        if (supportedArea <= 0m)
        {
            return new SystemComparisonDto(0, levels.Count, null, baseline.TotalCost, baseline.CostPerSf, modelledStructure,
                baseline.Carbon?.TotalKgCo2e, [], ctx.IsSampleData,
                "No elevated floors or structural roof in the model yet, so there is no frame to compare. " +
                "Model the upper floors (or a floor on a Floor layer above the ground) and this fills in.");
        }

        // Anchor to the model: the system the model reads as costs exactly what its own B10 lines cost, and the
        // others move by their sample rate (and carbon) relative to it. With no match, the sample rates stand.
        var match = systems.FirstOrDefault(s => s.Code == modelled);
        var costAnchor = match is null ? 1m : Anchor(modelledStructure, supportedArea * match.RatePerSf * ctx.LocationFactor);
        var carbonAnchor = match is null ? 1m : Anchor(structureCarbon, supportedArea * match.CarbonPerSf);

        var options = new List<SystemOptionDto>(systems.Count);
        foreach (var s in systems)
        {
            var isModelled = s.Code == modelled;
            var exactRate = s.RatePerSf * ctx.LocationFactor * costAnchor;
            var structure = isModelled ? modelledStructure : Money.Round(supportedArea * exactRate);
            var foundationDelta = isModelled ? 0m : Money.Round(foundationCost * (s.FoundationFactor - 1m));
            var direct = baseline.DirectCost - modelledStructure + structure + foundationDelta;
            var total = EstimateAggregator.ApplyMarkups(direct, ctx.EffectiveMarkups).Total;

            decimal? carbon = baseline.Carbon is { } c
                ? isModelled
                    ? c.TotalKgCo2e
                    : Money.Round(c.TotalKgCo2e - structureCarbon + supportedArea * s.CarbonPerSf * carbonAnchor
                                  + foundationCarbon * (s.FoundationFactor - 1m))
                : null;

            var caution = s.MaxLevels is { } max && levels.Count > max
                ? $"The model has {levels.Count} levels; {s.Name.ToLowerInvariant()} is usually limited to about {max}."
                : null;

            options.Add(new SystemOptionDto(
                s.Code, s.Name, isModelled, Money.Round(structure / supportedArea), structure, foundationDelta, total,
                gfa > 0 ? Money.Round(total / gfa) : null,
                total - baseline.TotalCost,
                carbon,
                carbon is { } kg && baseline.Carbon is { } bc ? kg - bc.TotalKgCo2e : null,
                s.Notes,
                caution));
        }

        return new SystemComparisonDto((double)supportedArea, levels.Count, modelled, baseline.TotalCost, baseline.CostPerSf,
            modelledStructure, baseline.Carbon?.TotalKgCo2e, options.OrderBy(o => o.TotalCost).ToArray(), ctx.IsSampleData,
            CalibrationFactor: Math.Round(costAnchor, 4, MidpointRounding.AwayFromZero));
    }

    /// <summary>Model cost ÷ sample cost at 10 decimals; 1 when either side is zero.</summary>
    private static decimal Anchor(decimal model, decimal sample) =>
        model > 0m && sample > 0m ? Money.Precise(model / sample) : 1m;

    /// <summary>
    /// The system the model looks like: joist floors make it light wood frame (posts and beams may be glulam);
    /// otherwise the costliest kind of column and beam, then of floor.
    /// </summary>
    private static string? ModelledKind(Dictionary<string, decimal> frame, Dictionary<string, decimal> floor)
    {
        string? Top(Dictionary<string, decimal> d) =>
            d.Count == 0 ? null : d.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).First().Key;
        var floorTop = Top(floor);
        if (floorTop == LightWoodFrame) return LightWoodFrame;
        return Top(frame) ?? floorTop;
    }

    /// <summary>Which system a superstructure line belongs to, from its description.</summary>
    internal static string KindOf(CostItem item)
    {
        var d = item.Description;
        bool Has(string word) => d.Contains(word, StringComparison.OrdinalIgnoreCase);
        if (Has("CLT") || Has("cross-laminated") || Has("mass timber")) return MassTimber;
        if (Has("joist") || Has("stud") || Has("lumber")) return LightWoodFrame;
        if (Has("glulam") || Has("timber") || Has("wood")) return MassTimber;
        if (Has("steel")) return SteelComposite;
        return ConcreteFlatPlate;
    }
}
