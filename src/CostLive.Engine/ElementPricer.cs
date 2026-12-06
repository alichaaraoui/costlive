using System.Globalization;
using CostLive.Contracts;

namespace CostLive.Engine;

/// <summary>What an element contributes to the estimate (spec 02 §2, §10, §11).</summary>
public enum ElementRole
{
    /// <summary>A building element: priced by a type rule or by its layers; counts toward coverage.</summary>
    Element,
    /// <summary>An <c>OST_Rooms</c> element: priced only by finish rules; never unpriced, not in coverage.</summary>
    Room,
    /// <summary>An <c>OST_Areas</c> element: never priced; gross-scheme areas define GFA.</summary>
    Area,
    /// <summary>
    /// An <c>OST_Mass</c> element (Rhino, spec 11 §6): never priced, never unpriced, not in coverage and not in GFA.
    /// Its derived floors, facade, glazing and roof are ordinary elements and carry the cost and the GFA.
    /// </summary>
    Mass,
}

/// <summary>
/// One priced quantity of an element. <see cref="Quantity"/>, <see cref="Cost"/> and <see cref="CarbonKgCo2e"/>
/// are fixed at 10 decimals (spec 02 §16) so sums are exact.
/// </summary>
public sealed record PricedLine(
    CostItem Item,
    MappingRule Rule,
    string Source,
    decimal Quantity,
    decimal Cost,
    decimal? CarbonKgCo2e);

/// <summary>A room finish value no finish rule matched (spec 02 §10.2).</summary>
public sealed record MissingFinish(RoomFinish Finish, string Value);

/// <summary>
/// Result of pricing one non-demolished element. <see cref="IsIncluded"/> is false for secondary design
/// option elements: they are priced for option comparison (spec 02 §14) but excluded from the main estimate.
/// </summary>
public sealed record PricedElement(
    ElementDto Element,
    ElementRole Role,
    bool IsIncluded,
    IReadOnlyList<PricedLine> Lines,
    IReadOnlyList<MissingFinish>? MissingFinishes = null)
{
    /// <summary>Rooms, areas and masses are never "unpriced"; elements are priced when at least one line applies.</summary>
    public bool IsPriced => Role != ElementRole.Element || Lines.Count > 0;

    public string? Source => Lines.Count == 0 ? null : Lines[0].Source;

    /// <summary>Sum of line costs at 10 decimals (direct cost, location factor applied, no markups).</summary>
    public decimal Cost
    {
        get
        {
            var sum = 0m;
            foreach (var l in Lines) sum += l.Cost;
            return sum;
        }
    }
}

/// <summary>Prices single elements against a validated context (spec 02 §2, §4, §5, §10).</summary>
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
        Suggester = new MappingSuggester(context.Items);
    }

    public PricingContext Context { get; }
    public IReadOnlyList<CostItem> Allowances { get; }
    public MappingSuggester Suggester { get; }

    public CostItem? FindItem(string code) => _items.GetValueOrDefault(code);

    /// <summary>Included in the main estimate: not demolished and not in a secondary design option.</summary>
    public static bool IsIncluded(ElementDto element) =>
        !element.IsDemolished && element.OptionKind != DesignOptionKind.Secondary;

    public static ElementRole RoleOf(string category) => category switch
    {
        Categories.Rooms => ElementRole.Room,
        Categories.Areas => ElementRole.Area,
        Categories.Mass => ElementRole.Mass,
        _ => ElementRole.Element,
    };

    /// <summary>Returns null for demolished elements. Secondary-option elements come back with <c>IsIncluded = false</c>.</summary>
    public PricedElement? Price(ElementDto element)
    {
        if (element.IsDemolished) return null;
        var included = element.OptionKind != DesignOptionKind.Secondary;
        var role = RoleOf(element.Category);

        switch (role)
        {
            case ElementRole.Area or ElementRole.Mass:
                return new PricedElement(element, role, included, []);
            case ElementRole.Room:
                return PriceRoom(element, included);
        }

        if (TryPriceAssembly(element) is { } layers)
            return new PricedElement(element, role, included, layers);

        var rule = _matcher.Match(element);
        if (rule is null) return new PricedElement(element, role, included, []);

        var quantity = QuantityOf(element.Q, rule.Quantity);
        return new PricedElement(element, role, included, [Line(rule, LineSources.Type, quantity)]);
    }

    /// <summary>
    /// Spec 02 §10.1: price layer by layer when at least one non-membrane layer has a material and every
    /// non-membrane layer with a material matches a layer rule. Membranes are priced when a rule matches
    /// and skipped otherwise; layers without a material are skipped. Null means "use the type rules".
    /// </summary>
    private IReadOnlyList<PricedLine>? TryPriceAssembly(ElementDto element)
    {
        if (element.Layers is not { Count: > 0 } layers || !_matcher.HasLayerRules(element.Category)) return null;
        if (!PricingContext.AssemblyCategories.Contains(element.Category)) return null;

        var lines = new List<PricedLine>(layers.Count);
        var anyRequired = false;
        foreach (var layer in layers)
        {
            if (string.IsNullOrWhiteSpace(layer.Material)) continue;
            var membrane = string.Equals(layer.Function, LayerFunctions.Membrane, StringComparison.OrdinalIgnoreCase);
            var rule = _matcher.MatchLayer(element, layer);
            if (rule is null)
            {
                if (membrane) continue;
                return null;
            }
            if (!membrane) anyRequired = true;
            var quantity = rule.Quantity == QuantitySource.Volume
                ? Money.FromQuantity(layer.VolumeCf) / 27m
                : Money.FromQuantity(layer.AreaSf);
            lines.Add(Line(rule, LineSources.Assembly, quantity));
        }
        return anyRequired ? lines : null;
    }

    private static readonly (RoomFinish Finish, string Key)[] FinishParams =
    [
        (RoomFinish.Floor, ParamKeys.FloorFinish),
        (RoomFinish.Wall, ParamKeys.WallFinish),
        (RoomFinish.Ceiling, ParamKeys.CeilingFinish),
        (RoomFinish.Base, ParamKeys.BaseFinish),
    ];

    /// <summary>Spec 02 §10.2: floor and ceiling by room area, wall by perimeter × height, base by perimeter.</summary>
    private PricedElement PriceRoom(ElementDto room, bool included)
    {
        var lines = new List<PricedLine>(4);
        List<MissingFinish>? missing = null;
        if (room.Params is { } p)
        {
            foreach (var (finish, key) in FinishParams)
            {
                if (!p.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw)) continue;
                var value = raw.Trim();
                var rule = _matcher.MatchFinish(room, finish, value);
                if (rule is null)
                {
                    (missing ??= []).Add(new MissingFinish(finish, value));
                    continue;
                }
                lines.Add(Line(rule, LineSources.Room, FinishQuantity(room, finish)));
            }
        }
        return new PricedElement(room, ElementRole.Room, included, lines, missing);
    }

    public static decimal FinishQuantity(ElementDto room, RoomFinish finish) => finish switch
    {
        RoomFinish.Floor or RoomFinish.Ceiling => Money.FromQuantity(room.Q.AreaSf),
        RoomFinish.Wall => Money.FromQuantity(room.Q.LengthLf) * Money.FromQuantity(HeightFt(room)),
        RoomFinish.Base => Money.FromQuantity(room.Q.LengthLf),
        _ => throw new ArgumentOutOfRangeException(nameof(finish)),
    };

    private static double HeightFt(ElementDto room) =>
        room.Params is { } p && p.TryGetValue(ParamKeys.HeightFt, out var s)
        && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var h) && h > 0
            ? h
            : 0;

    private PricedLine Line(MappingRule rule, string source, decimal quantity)
    {
        var item = _items[rule.CostItemCode];
        var withWaste = quantity * (1m + item.WasteFactor);
        var cost = Money.Precise(withWaste * item.Rate * Context.LocationFactor);
        decimal? carbon = item.CarbonFactor is { } f ? Money.Precise(withWaste * f) : null;
        return new PricedLine(item, rule, source, Money.Precise(quantity), cost, carbon);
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
