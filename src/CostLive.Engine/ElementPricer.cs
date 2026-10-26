using CostLive.Contracts;

namespace CostLive.Engine;

/// <summary>Result of pricing one included element. <see cref="Item"/> is null when unpriced.</summary>
public sealed record PricedElement(
    ElementDto Element,
    MappingRule? Rule,
    CostItem? Item,
    decimal Quantity,
    decimal CostUnrounded)
{
    public bool IsPriced => Item is not null;
}

/// <summary>Prices single elements against a validated context (spec 02 §2, §4, §5).</summary>
public sealed class ElementPricer
{
    private readonly Dictionary<string, CostItem> _items;
    private readonly RuleMatcher _matcher;

    public ElementPricer(PricingContext context)
    {
        context.Validate();
        Context = context;
        _items = context.Items.ToDictionary(i => i.Code, StringComparer.Ordinal);
        _matcher = new RuleMatcher(context.Rules);
        Allowances = context.Items.Where(i => i.Unit == CostUnit.GSF).ToArray();
    }

    public PricingContext Context { get; }
    public IReadOnlyList<CostItem> Allowances { get; }

    public CostItem? FindItem(string code) => _items.GetValueOrDefault(code);

    public static bool IsIncluded(ElementDto element) =>
        !element.IsDemolished && element.OptionKind != DesignOptionKind.Secondary;

    /// <summary>Returns null for excluded elements (demolished or in a secondary design option).</summary>
    public PricedElement? Price(ElementDto element)
    {
        if (!IsIncluded(element)) return null;

        var rule = _matcher.Match(element);
        if (rule is null) return new PricedElement(element, null, null, 0m, 0m);

        var item = _items[rule.CostItemCode];
        var quantity = QuantityOf(element.Q, rule.Quantity);
        var cost = quantity * (1m + item.WasteFactor) * item.Rate * Context.LocationFactor;
        return new PricedElement(element, rule, item, quantity, cost);
    }

    public static decimal QuantityOf(Quantities q, QuantitySource source) => source switch
    {
        QuantitySource.Area => Money.FromQuantity(q.AreaSf),
        QuantitySource.Volume => Money.FromQuantity(q.VolumeCf) / 27m,
        QuantitySource.Length => Money.FromQuantity(q.LengthLf),
        QuantitySource.Count => q.Count,
        _ => throw new ArgumentOutOfRangeException(nameof(source)),
    };
}
