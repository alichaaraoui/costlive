namespace CostLive.Engine;

public enum CostUnit { SF, CY, LF, EA, GSF }

public enum QuantitySource { Area, Volume, Length, Count }

public sealed record CostItem(
    string Code,
    string Uniformat,
    string Description,
    CostUnit Unit,
    decimal Rate,
    decimal WasteFactor = 0m);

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
    string? ParamValue = null)
{
    /// <summary>Number of non-null conditions; a key/value pair counts as one.</summary>
    public int Specificity =>
        (TypeNameEquals is null ? 0 : 1) +
        (TypeNameContains is null ? 0 : 1) +
        (FamilyNameContains is null ? 0 : 1) +
        (ParamKey is null ? 0 : 1);
}

public sealed record Markup(string Name, decimal Percent, int SortOrder);

public sealed record PricingContext(
    IReadOnlyList<CostItem> Items,
    IReadOnlyList<MappingRule> Rules,
    decimal LocationFactor,
    IReadOnlyList<Markup> Markups,
    decimal? Budget,
    double? GrossFloorAreaOverrideSf,
    bool IsSampleData)
{
    public static CostUnit UnitFor(QuantitySource source) => source switch
    {
        QuantitySource.Area => CostUnit.SF,
        QuantitySource.Volume => CostUnit.CY,
        QuantitySource.Length => CostUnit.LF,
        QuantitySource.Count => CostUnit.EA,
        _ => throw new ArgumentOutOfRangeException(nameof(source)),
    };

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
        }

        foreach (var rule in Rules)
        {
            if ((rule.ParamKey is null) != (rule.ParamValue is null))
                errors.Add($"Rule {rule.Id}: ParamKey and ParamValue must both be set or both be empty");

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

        if (errors.Count > 0) throw new PricingConfigException(errors);
    }
}

public sealed class PricingConfigException(IReadOnlyList<string> errors)
    : Exception("Invalid pricing configuration: " + string.Join("; ", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}

internal static class Money
{
    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>Converts a Revit quantity to decimal; NaN and infinity become 0.</summary>
    public static decimal FromQuantity(double value) =>
        double.IsFinite(value) ? (decimal)value : 0m;
}
