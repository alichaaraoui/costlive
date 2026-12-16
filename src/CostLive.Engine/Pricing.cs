using CostLive.Contracts;

namespace CostLive.Engine;

public enum CostUnit { SF, CY, LF, EA, GSF }

public enum QuantitySource { Area, Volume, Length, Count }

/// <summary>Which room finish parameter a finish rule prices (spec 02 §10).</summary>
public enum RoomFinish { Floor, Wall, Ceiling, Base }

/// <param name="CarbonFactor">Embodied carbon, kgCO2e (A1–A3) per <see cref="Unit"/>; null when unknown (spec 02 §12).</param>
public sealed record CostItem(
    string Code,
    string Uniformat,
    string Description,
    CostUnit Unit,
    decimal Rate,
    decimal WasteFactor = 0m,
    decimal? CarbonFactor = null);

/// <summary>
/// One mapping rule. Three kinds share the record (spec 02 §3, §10, §11):
/// <list type="bullet">
/// <item><b>Type rule</b>: <see cref="MaterialContains"/> and <see cref="RoomFinish"/> null; prices the whole element.</item>
/// <item><b>Layer rule</b>: <see cref="MaterialContains"/> set, <see cref="RoomFinish"/> null; prices one compound-structure layer.</item>
/// <item><b>Finish rule</b>: <see cref="RoomFinish"/> set, category <c>OST_Rooms</c>; prices one room finish
/// (<see cref="MaterialContains"/> then matches the finish parameter text; null matches any non-empty finish).</item>
/// </list>
/// Element conditions (type, family, param) apply to every kind.
/// </summary>
public sealed record MappingRule(
    long Id,
    string Category,
    string CostItemCode,
    QuantitySource Quantity,
    int Priority,
    string? TypeNameEquals = null,
    string? TypeNameContains = null,
    string? FamilyNameContains = null,
    string? ParamKey = null,
    string? ParamValue = null,
    string? MaterialContains = null,
    string? LayerFunction = null,
    RoomFinish? RoomFinish = null)
{
    public bool IsFinishRule => RoomFinish is not null;
    public bool IsLayerRule => RoomFinish is null && MaterialContains is not null;
    public bool IsTypeRule => RoomFinish is null && MaterialContains is null;

    /// <summary>Number of non-null conditions; a key/value pair counts as one.</summary>
    public int Specificity =>
        (TypeNameEquals is null ? 0 : 1) +
        (TypeNameContains is null ? 0 : 1) +
        (FamilyNameContains is null ? 0 : 1) +
        (ParamKey is null ? 0 : 1) +
        (MaterialContains is null ? 0 : 1) +
        (LayerFunction is null ? 0 : 1);
}

public sealed record Markup(string Name, decimal Percent, int SortOrder);   // 0.08 = 8%

/// <summary>
/// Project escalation setting (spec 02 §17): escalate rates from the library version's cost index date to the
/// midpoint of construction at <see cref="AnnualRate"/> per year. Dates are inputs; the engine never reads a clock.
/// Market basis (LP4): <see cref="KnownFactor"/> is the published index growth from the cost index date to
/// <see cref="KnownThrough"/>; only the months after it are forecast at <see cref="AnnualRate"/>.
/// </summary>
public sealed record Escalation(DateOnly MidpointDate, decimal AnnualRate, decimal? KnownFactor = null, DateOnly? KnownThrough = null)
{
    /// <summary>Name of the markup the computed escalation replaces (or appends when absent).</summary>
    public const string MarkupName = "Escalation";

    /// <summary>
    /// Flat basis: <c>(1 + r)^n × (1 + r × d / 365) − 1</c> from the index date to the midpoint, with <c>n</c> whole
    /// 365-day years and <c>d</c> the remaining days. Market basis: <c>KnownFactor × (1 + g) − 1</c> with <c>g</c> the
    /// same growth from <see cref="KnownThrough"/> to the midpoint. Decimal throughout, rounded to 4 decimals once.
    /// A midpoint on or before the index date escalates by 0.
    /// </summary>
    public decimal PercentFrom(DateOnly costIndexDate)
    {
        if (MidpointDate.DayNumber <= costIndexDate.DayNumber) return 0m;
        var factor = KnownFactor is { } known && KnownThrough is { } through
            ? known * Growth(through, MidpointDate, AnnualRate)
            : Growth(costIndexDate, MidpointDate, AnnualRate);
        return Math.Round(factor - 1m, 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>Growth factor (≥ 1) from one date to a later one at an annual rate; 1 when <paramref name="to"/> is not later.</summary>
    private static decimal Growth(DateOnly from, DateOnly to, decimal annualRate)
    {
        var days = to.DayNumber - from.DayNumber;
        if (days <= 0) return 1m;
        var factor = 1m;
        for (var i = 0; i < days / 365; i++) factor *= 1m + annualRate;
        return factor * (1m + annualRate * (days % 365) / 365m);
    }
}

public sealed record PricingContext(
    IReadOnlyList<CostItem> Items,
    IReadOnlyList<MappingRule> Rules,
    decimal LocationFactor,
    IReadOnlyList<Markup> Markups,
    decimal? Budget,
    double? GrossFloorAreaOverrideSf,
    bool IsSampleData,
    DesignStage Stage = DesignStage.SchematicDesign,
    decimal BudgetNearPercent = PricingContext.DefaultBudgetNearPercent,
    DateOnly? CostIndexDate = null,
    Escalation? Escalation = null,
    string? LibraryName = null)
{
    public const decimal DefaultBudgetNearPercent = 0.03m;

    /// <summary>
    /// Markups as priced (spec 02 §17): with an <see cref="Escalation"/> and a <see cref="CostIndexDate"/>, the markup
    /// named <c>Escalation</c> takes the computed percent (appended last when the project has none). Otherwise <see cref="Markups"/>.
    /// </summary>
    public IReadOnlyList<Markup> EffectiveMarkups
    {
        get
        {
            if (Escalation is null || CostIndexDate is not { } indexDate) return Markups;
            var percent = Escalation.PercentFrom(indexDate);
            var replaced = false;
            var result = new List<Markup>(Markups.Count + 1);
            foreach (var m in Markups)
            {
                if (string.Equals(m.Name.Trim(), Escalation.MarkupName, StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(m with { Percent = percent });
                    replaced = true;
                }
                else result.Add(m);
            }
            if (!replaced)
                result.Add(new Markup(Escalation.MarkupName, percent, Markups.Count == 0 ? 0 : Markups.Max(m => m.SortOrder) + 1));
            return result;
        }
    }

    /// <summary>Categories whose elements can be priced layer by layer (spec 02 §10).</summary>
    public static readonly IReadOnlyList<string> AssemblyCategories =
        [Categories.Walls, Categories.Floors, Categories.Roofs, Categories.Ceilings];

    public static CostUnit UnitFor(QuantitySource source) => source switch
    {
        QuantitySource.Area => CostUnit.SF,
        QuantitySource.Volume => CostUnit.CY,
        QuantitySource.Length => CostUnit.LF,
        QuantitySource.Count => CostUnit.EA,
        _ => throw new ArgumentOutOfRangeException(nameof(source)),
    };

    /// <summary>Quantity source a finish rule must use: floor/wall/ceiling by area, base by length.</summary>
    public static QuantitySource SourceFor(RoomFinish finish) =>
        finish == RoomFinish.Base ? QuantitySource.Length : QuantitySource.Area;

    /// <summary>Throws <see cref="PricingConfigException"/> listing every problem (spec 02 §1).</summary>
    public void Validate()
    {
        var errors = new List<string>();

        foreach (var dup in Items.GroupBy(i => i.Code).Where(g => g.Count() > 1))
            errors.Add($"Duplicate cost item code {dup.Key}");

        var byCode = Items.GroupBy(i => i.Code).ToDictionary(g => g.Key, g => g.First());
        foreach (var item in Items)
        {
            if (item.Rate < 0) errors.Add($"Cost item {item.Code}: negative rate");
            if (item.WasteFactor < 0 || item.WasteFactor >= 1) errors.Add($"Cost item {item.Code}: waste must be in [0, 1)");
            if (item.CarbonFactor < 0) errors.Add($"Cost item {item.Code}: negative carbon factor");
        }

        foreach (var rule in Rules)
        {
            if ((rule.ParamKey is null) != (rule.ParamValue is null))
                errors.Add($"Rule {rule.Id}: ParamKey and ParamValue must both be set or both be empty");

            ValidateKind(rule, errors);

            if (!byCode.TryGetValue(rule.CostItemCode, out var item))
            {
                errors.Add($"Rule {rule.Id}: cost item {rule.CostItemCode} does not exist");
                continue;
            }
            if (item.Unit == CostUnit.GSF)
            {
                errors.Add($"Rule {rule.Id}: {item.Code} is a GSF allowance and cannot be mapped");
                continue;
            }
            var expected = UnitFor(rule.Quantity);
            if (item.Unit != expected)
                errors.Add($"Rule {rule.Id}: quantity source {rule.Quantity} requires unit {expected} but {item.Code} is {item.Unit}");
        }

        if (LocationFactor <= 0) errors.Add("Location factor must be greater than 0");
        foreach (var m in Markups.Where(m => m.Percent < 0 || m.Percent > 1))
            errors.Add($"Markup {m.Name}: percent must be in [0, 1]");
        if (BudgetNearPercent < 0 || BudgetNearPercent >= 1) errors.Add("Budget near percent must be in [0, 1)");
        if (Escalation is { AnnualRate: < 0 or >= 1 }) errors.Add("Escalation rate must be in [0, 1)");
        if (Escalation is { KnownFactor: <= 0 }) errors.Add("Escalation known factor must be > 0");
        if (EffectiveMarkups.Any(m => m.Percent > 1)) errors.Add("Computed escalation must not exceed 100%");

        if (errors.Count > 0) throw new PricingConfigException(errors);
    }

    private static void ValidateKind(MappingRule rule, List<string> errors)
    {
        if (rule.IsFinishRule)
        {
            if (rule.Category != Categories.Rooms)
                errors.Add($"Rule {rule.Id}: finish rules must use category {Categories.Rooms}");
            if (rule.LayerFunction is not null)
                errors.Add($"Rule {rule.Id}: finish rules cannot have a layer function");
            var source = SourceFor(rule.RoomFinish!.Value);
            if (rule.Quantity != source)
                errors.Add($"Rule {rule.Id}: {rule.RoomFinish} finish rules must use quantity source {source}");
            return;
        }

        if (rule.Category is Categories.Rooms or Categories.Areas or Categories.Mass)
            errors.Add($"Rule {rule.Id}: {rule.Category} elements are priced only by finish rules (rooms) or not at all (areas, masses)");

        if (rule.IsLayerRule)
        {
            if (!AssemblyCategories.Contains(rule.Category))
                errors.Add($"Rule {rule.Id}: layer rules apply only to {string.Join(", ", AssemblyCategories)}");
            if (rule.Quantity is not (QuantitySource.Area or QuantitySource.Volume))
                errors.Add($"Rule {rule.Id}: layer rules must use quantity source Area or Volume");
            if (rule.LayerFunction is not null && !LayerFunctions.All.Contains(rule.LayerFunction))
                errors.Add($"Rule {rule.Id}: unknown layer function {rule.LayerFunction}");
        }
        else if (rule.LayerFunction is not null)
        {
            errors.Add($"Rule {rule.Id}: a layer function needs MaterialContains");
        }
    }
}

public sealed class PricingConfigException(IReadOnlyList<string> errors)
    : Exception("Invalid pricing configuration: " + string.Join("; ", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}

internal static class Money
{
    /// <summary>Scale of per-element quantities, costs and carbon before they are summed (spec 02 §5).</summary>
    public const int PreciseDecimals = 10;

    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Fixes a per-element value at 10 decimals so sums are exact and order-independent: adding and later
    /// subtracting an element restores the accumulator bit for bit (spec 02 §16).
    /// </summary>
    public static decimal Precise(decimal value) => Math.Round(value, PreciseDecimals, MidpointRounding.AwayFromZero);

    /// <summary>Converts a Revit quantity to decimal; NaN and infinity become 0.</summary>
    public static decimal FromQuantity(double value) =>
        double.IsFinite(value) ? (decimal)value : 0m;
}
