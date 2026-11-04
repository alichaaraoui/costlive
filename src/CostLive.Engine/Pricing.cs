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

public sealed record PricingContext(
    IReadOnlyList<CostItem> Items,
    IReadOnlyList<MappingRule> Rules,
    decimal LocationFactor,
    IReadOnlyList<Markup> Markups,
    decimal? Budget,
    double? GrossFloorAreaOverrideSf,
    bool IsSampleData,
    DesignStage Stage = DesignStage.SchematicDesign,
    decimal BudgetNearPercent = PricingContext.DefaultBudgetNearPercent)
{
    public const decimal DefaultBudgetNearPercent = 0.03m;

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

        if (rule.Category is Categories.Rooms or Categories.Areas)
            errors.Add($"Rule {rule.Id}: {rule.Category} elements are priced only by finish rules (rooms) or not at all (areas)");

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
