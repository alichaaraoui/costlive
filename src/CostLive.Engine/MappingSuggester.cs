using System.Globalization;
using CostLive.Contracts;

namespace CostLive.Engine;

/// <summary>
/// Deterministic auto-mapping proposals for unpriced types (spec 02 §15): token overlap between the type's
/// family/type name + category and each cost item's description, restricted to units the category can be
/// priced in. No randomness, no external data.
/// </summary>
public sealed class MappingSuggester
{
    public const int MaxSuggestions = 3;
    public const double MinConfidence = 0.10;

    /// <summary>Words that describe the category, used as a weak signal (spec 02 §15 table).</summary>
    private static readonly Dictionary<string, string[]> CategoryWords = new(StringComparer.Ordinal)
    {
        [Categories.Walls] = ["wall", "partition"],
        [Categories.Floors] = ["floor", "slab"],
        [Categories.Roofs] = ["roof"],
        [Categories.Ceilings] = ["ceiling"],
        [Categories.Doors] = ["door"],
        [Categories.Windows] = ["window"],
        [Categories.StructuralColumns] = ["column"],
        [Categories.StructuralFraming] = ["beam"],
        [Categories.StructuralFoundation] = ["footing", "foundation"],
        [Categories.Stairs] = ["stair"],
        [Categories.Railings] = ["railing"],
        [Categories.CurtainWallPanels] = ["curtain", "panel"],
        [Categories.CurtainWallMullions] = ["mullion"],
        [Categories.Casework] = ["casework", "cabinet"],
        [Categories.PlumbingFixtures] = ["plumbing", "fixture"],
        [Categories.SpecialtyEquipment] = ["equipment"],
        [Categories.GenericModel] = [],
        [Categories.Toposolid] = ["site", "grading"],
    };

    /// <summary>Units each category can be priced in (its quantity sources, spec 01 §3 and §7.2).</summary>
    private static readonly Dictionary<string, CostUnit[]> CategoryUnits = new(StringComparer.Ordinal)
    {
        [Categories.Walls] = [CostUnit.SF],
        [Categories.Floors] = [CostUnit.SF, CostUnit.CY],
        [Categories.Roofs] = [CostUnit.SF, CostUnit.CY],
        [Categories.Ceilings] = [CostUnit.SF],
        [Categories.Doors] = [CostUnit.EA],
        [Categories.Windows] = [CostUnit.EA],
        [Categories.StructuralColumns] = [CostUnit.CY, CostUnit.LF],
        [Categories.StructuralFraming] = [CostUnit.CY, CostUnit.LF],
        [Categories.StructuralFoundation] = [CostUnit.CY],
        [Categories.Stairs] = [CostUnit.EA],
        [Categories.Railings] = [CostUnit.LF],
        [Categories.CurtainWallPanels] = [CostUnit.SF],
        [Categories.CurtainWallMullions] = [CostUnit.LF],
        [Categories.Casework] = [CostUnit.EA],
        [Categories.PlumbingFixtures] = [CostUnit.EA],
        [Categories.SpecialtyEquipment] = [CostUnit.EA],
        [Categories.GenericModel] = [CostUnit.EA],
        [Categories.Toposolid] = [CostUnit.SF, CostUnit.CY],
    };

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "basic", "ext", "int", "exterior", "interior", "type", "family", "generic", "default", "standard", "std",
        "and", "on", "of", "with", "in", "the", "to", "for", "new", "copy", "system",
    };

    private static readonly Dictionary<string, string> Synonyms = new(StringComparer.Ordinal)
    {
        ["gwb"] = "gypsum", ["gyp"] = "gypsum", ["drywall"] = "gypsum", ["act"] = "acoustic", ["conc"] = "concrete",
        ["alum"] = "aluminum", ["mtl"] = "metal", ["wc"] = "toilet", ["lav"] = "lavatory", ["glazing"] = "glass",
        ["glazed"] = "glass", ["cabinets"] = "cabinet", ["bike"] = "bicycle",
    };

    private readonly IReadOnlyList<(CostItem Item, HashSet<string> Tokens)> _items;

    public MappingSuggester(IEnumerable<CostItem> items)
    {
        _items = items
            .Where(i => i.Unit != CostUnit.GSF)
            .OrderBy(i => i.Code, StringComparer.Ordinal)
            .Select(i => (i, Tokens(i.Description).ToHashSet(StringComparer.Ordinal)))
            .ToArray();
    }

    /// <summary>Up to <see cref="MaxSuggestions"/> proposals, best first (confidence desc, then code).</summary>
    public IReadOnlyList<MappingSuggestionDto> Suggest(string category, string familyName, string typeName)
    {
        if (!CategoryUnits.TryGetValue(category, out var units)) return [];
        var categoryTokens = CategoryWords.GetValueOrDefault(category, []).ToHashSet(StringComparer.Ordinal);
        var nameText = $"{familyName} {typeName}";
        var nameTokens = Tokens(nameText).Where(t => !categoryTokens.Contains(t)).Distinct(StringComparer.Ordinal).ToList();

        var scored = new List<MappingSuggestionDto>();
        foreach (var (item, itemTokens) in _items)
        {
            if (!units.Contains(item.Unit)) continue;

            if (nameText.Contains(item.Code, StringComparison.OrdinalIgnoreCase))
            {
                scored.Add(new MappingSuggestionDto(item.Code, item.Description, 0.95, $"Type name contains code {item.Code}"));
                continue;
            }

            var nameHits = nameTokens.Where(itemTokens.Contains).ToList();
            var categoryHit = categoryTokens.Any(itemTokens.Contains);
            if (nameHits.Count == 0 && !categoryHit) continue;

            // 60% how much of the name the item explains, 25% how much of the item the element explains, 15% category.
            // Decimal arithmetic so the 2-decimal rounding is exact and platform-independent.
            var n = nameTokens.Count == 0 ? 0m : (decimal)nameHits.Count / nameTokens.Count;
            var explained = itemTokens.Count(t => nameTokens.Contains(t) || categoryTokens.Contains(t));
            var d = itemTokens.Count == 0 ? 0m : (decimal)explained / itemTokens.Count;
            var confidence = (double)Math.Round(0.60m * n + 0.25m * d + (categoryHit ? 0.15m : 0m), 2, MidpointRounding.AwayFromZero);
            if (confidence < MinConfidence) continue;

            var reason = nameHits.Count > 0
                ? $"Matches {string.Join(", ", nameHits.Select(h => $"\"{h}\""))}" + (categoryHit ? $" ({CategoryLabel(categoryTokens, itemTokens)})" : "")
                : $"Same kind of element ({CategoryLabel(categoryTokens, itemTokens)}), priced per {item.Unit}";
            scored.Add(new MappingSuggestionDto(item.Code, item.Description, confidence, reason));
        }

        return scored
            .OrderByDescending(s => s.Confidence)
            .ThenBy(s => s.CostItemCode, StringComparer.Ordinal)
            .Take(MaxSuggestions)
            .ToArray();
    }

    private static string CategoryLabel(HashSet<string> categoryTokens, HashSet<string> itemTokens) =>
        categoryTokens.Where(itemTokens.Contains).Order(StringComparer.Ordinal).FirstOrDefault() ?? "category";

    /// <summary>Lower-case words of 2+ letters; dimension tokens with digits are dropped; simple plural stripping.</summary>
    public static IEnumerable<string> Tokens(string text)
    {
        var word = new System.Text.StringBuilder();
        foreach (var ch in text.Append(' '))
        {
            if (char.IsLetterOrDigit(ch))
            {
                word.Append(char.ToLower(ch, CultureInfo.InvariantCulture));
                continue;
            }
            if (word.Length == 0) continue;
            var token = word.ToString();
            word.Clear();
            if (token.Length < 2 || token.Any(char.IsDigit)) continue;
            if (Synonyms.TryGetValue(token, out var synonym)) token = synonym;
            if (token.Length > 3 && token.EndsWith('s') && !token.EndsWith("ss", StringComparison.Ordinal)) token = token[..^1];
            if (StopWords.Contains(token)) continue;
            yield return token;
        }
    }
}
