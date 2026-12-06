using System.Text.Json;
using CostLive.Contracts;

namespace CostLive.Connector.Core.Rhino;

/// <summary>
/// One row of a layer table: a glob over a single layer name (or block name) → category (spec 11 §4.2).
/// <c>*</c> matches any run of characters, <c>?</c> one character; matching is case-insensitive and whole-name.
/// A rule whose category is <see cref="Categories.Mass"/> only applies to closed solids.
/// </summary>
public sealed record LayerRule(string Pattern, string Category, string? Function = null)
{
    /// <summary>True when <paramref name="name"/> matches <see cref="Pattern"/>.</summary>
    public bool Matches(string name) => Glob.IsMatch(Pattern, name);
}

/// <summary>A named layer table. The first rule (in table order) that matches a name wins.</summary>
public sealed record LayerPreset(string Name, IReadOnlyList<LayerRule> Rules)
{
    /// <summary>The first rule matching <paramref name="name"/>, or null.</summary>
    public LayerRule? Match(string name, bool isClosedSolid = true)
    {
        foreach (var rule in Rules)
        {
            if (rule.Category == Categories.Mass && !isClosedSolid) continue;
            if (rule.Matches(name)) return rule;
        }
        return null;
    }
}

/// <summary>Built-in layer tables and loading a firm's own table from JSON (spec 11 §4.2).</summary>
public static class LayerPresets
{
    public const string DefaultName = "CostLive default";
    public const string RevitDwgAiaName = "Revit DWG export (AIA)";

    /// <summary>Plain English layer names a designer types by hand.</summary>
    public static LayerPreset Default { get; } = new(DefaultName,
    [
        new("Wall*", Categories.Walls),
        new("Floor*", Categories.Floors),
        new("Slab*", Categories.Floors),
        new("Roof*", Categories.Roofs),
        new("Ceiling*", Categories.Ceilings),
        new("Glazing*", Categories.CurtainWallPanels),
        new("Curtain*", Categories.CurtainWallPanels),
        new("Door*", Categories.Doors),
        new("Window*", Categories.Windows),
        new("Column*", Categories.StructuralColumns),
        new("Beam*", Categories.StructuralFraming),
        new("Framing*", Categories.StructuralFraming),
        new("Foundation*", Categories.StructuralFoundation),
        new("Footing*", Categories.StructuralFoundation),
        new("Stair*", Categories.Stairs),
        new("Railing*", Categories.Railings),
        new("Mass*", Categories.Mass),
    ]);

    /// <summary>
    /// Layers of a model brought over from Revit through DWG export with Revit's default (AIA) export layer table.
    /// TODO: verify against a real Revit DWG export before release (spec 11 §11 Q3).
    /// </summary>
    public static LayerPreset RevitDwgAia { get; } = new(RevitDwgAiaName,
    [
        new("A-WALL*", Categories.Walls),
        new("A-FLOR-STRS*", Categories.Stairs), // before A-FLOR*: first match wins
        new("A-FLOR*", Categories.Floors),
        new("A-ROOF*", Categories.Roofs),
        new("A-DOOR*", Categories.Doors),
        new("A-GLAZ*", Categories.Windows),
        new("A-CLNG*", Categories.Ceilings),
        new("S-COLS*", Categories.StructuralColumns),
        new("S-BEAM*", Categories.StructuralFraming),
        new("S-FNDN*", Categories.StructuralFoundation),
    ]);

    public static IReadOnlyList<LayerPreset> BuiltIn { get; } = [Default, RevitDwgAia];

    /// <summary>The built-in preset with this name (case-insensitive), or null.</summary>
    public static LayerPreset? Find(string name) =>
        BuiltIn.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// Reads a firm's own table, e.g.
    /// <c>{"name":"Firm","rules":[{"pattern":"EXT-WALL*","category":"OST_Walls","function":"Exterior"}]}</c>.
    /// Categories may omit the <c>OST_</c> prefix. Throws <see cref="FormatException"/> when the JSON is invalid,
    /// a pattern is empty or a category is unknown.
    /// </summary>
    public static LayerPreset FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        PresetJson? doc;
        try
        {
            doc = JsonSerializer.Deserialize<PresetJson>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new FormatException($"Layer table is not valid JSON: {ex.Message}", ex);
        }
        if (doc is null || string.IsNullOrWhiteSpace(doc.Name))
            throw new FormatException("Layer table needs a \"name\".");
        if (doc.Rules is null || doc.Rules.Count == 0)
            throw new FormatException($"Layer table '{doc.Name}' has no \"rules\".");

        var rules = new List<LayerRule>(doc.Rules.Count);
        foreach (var r in doc.Rules)
        {
            if (string.IsNullOrWhiteSpace(r.Pattern))
                throw new FormatException($"Layer table '{doc.Name}': a rule has no \"pattern\".");
            var category = NormalizeCategory(r.Category)
                ?? throw new FormatException($"Layer table '{doc.Name}': unknown category '{r.Category}' for pattern '{r.Pattern}'.");
            var function = r.Function is null ? null : Classifier.NormalizeFunction(r.Function)
                ?? throw new FormatException($"Layer table '{doc.Name}': function must be Exterior or Interior, not '{r.Function}'.");
            rules.Add(new LayerRule(r.Pattern.Trim(), category, function));
        }
        return new LayerPreset(doc.Name.Trim(), rules);
    }

    /// <summary>The contract category for <c>OST_Walls</c>, <c>ost_walls</c> or <c>Walls</c>; null when unknown.</summary>
    public static string? NormalizeCategory(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        foreach (var c in Categories.Supported)
        {
            if (string.Equals(c, v, StringComparison.OrdinalIgnoreCase)) return c;
            if (string.Equals(c, "OST_" + v, StringComparison.OrdinalIgnoreCase)) return c;
        }
        return null;
    }

    private sealed record PresetJson(string? Name, List<RuleJson>? Rules);

    private sealed record RuleJson(string? Pattern, string? Category, string? Function);
}

/// <summary>Case-insensitive whole-string wildcard match (<c>*</c>, <c>?</c>), no regex.</summary>
internal static class Glob
{
    public static bool IsMatch(string pattern, string text)
    {
        int p = 0, t = 0, star = -1, mark = 0;
        while (t < text.Length)
        {
            if (p < pattern.Length && (pattern[p] == '?' || Same(pattern[p], text[t])))
            {
                p++;
                t++;
            }
            else if (p < pattern.Length && pattern[p] == '*')
            {
                star = p++;
                mark = t;
            }
            else if (star >= 0)
            {
                p = star + 1;
                t = ++mark;
            }
            else
            {
                return false;
            }
        }
        while (p < pattern.Length && pattern[p] == '*') p++;
        return p == pattern.Length;
    }

    private static bool Same(char a, char b) => char.ToUpperInvariant(a) == char.ToUpperInvariant(b);
}
