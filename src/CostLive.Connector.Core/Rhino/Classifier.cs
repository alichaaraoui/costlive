using CostLive.Contracts;

namespace CostLive.Connector.Core.Rhino;

/// <summary>User-text keys the Rhino connector reads (object and layer user text, spec 11 §4, §6).</summary>
public static class UserTextKeys
{
    public const string Category = "costlive.category";
    public const string Type = "costlive.type";
    public const string Level = "costlive.level";
    public const string Function = "costlive.function";
    public const string Ignore = "costlive.ignore";
    public const string FloorToFloorFt = "costlive.floorToFloorFt";
    public const string GlazingRatio = "costlive.glazingRatio";
    public const string BuildingType = "costlive.buildingType";
}

/// <summary>One layer of an object's layer path: its own name (not the full path), visibility and user text.</summary>
public sealed record LayerFacts(
    string Name,
    bool IsVisible = true,
    IReadOnlyDictionary<string, string>? UserText = null);

/// <summary>
/// Everything the classifier needs about one Rhino object, as plain values (no RhinoCommon types).
/// <paramref name="LayerPath"/> runs from the root layer to the object's own layer (the leaf).
/// </summary>
public sealed record ObjectFacts(
    IReadOnlyList<LayerFacts> LayerPath,
    IReadOnlyDictionary<string, string>? UserText = null,
    string? BlockName = null,
    bool IsClosedSolid = false,
    string? MaterialName = null)
{
    /// <summary>The object's own layer name, or "Default" when the path is empty.</summary>
    public string LeafLayerName => LayerPath.Count > 0 ? LayerPath[^1].Name : "Default";

    /// <summary>Object user text for <paramref name="key"/>, else the layer user text on the nearest layer up the path; null when none.</summary>
    public string? GetUserText(string key)
    {
        var own = Lookup(UserText, key);
        if (own is not null) return own;
        for (var i = LayerPath.Count - 1; i >= 0; i--)
        {
            var value = Lookup(LayerPath[i].UserText, key);
            if (value is not null) return value;
        }
        return null;
    }

    internal static string? Lookup(IReadOnlyDictionary<string, string>? text, string key)
    {
        if (text is null) return null;
        if (text.TryGetValue(key, out var exact)) return string.IsNullOrWhiteSpace(exact) ? null : exact.Trim();
        // Rhino user-text keys are typed by hand: accept any letter case.
        foreach (var (k, v) in text)
            if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
                return string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        return null;
    }
}

/// <summary>Which rule of spec 11 §4 decided the category.</summary>
public enum ClassificationRule
{
    ObjectUserText = 1,
    LayerUserText = 2,
    LayerTable = 3,
    BlockName = 4,
    MassLayer = 5,
    Unclassified = 6,
}

/// <summary>Why an object is not sent (spec 11 §4.1).</summary>
public enum SkipReason
{
    /// <summary>The object's layer or a parent layer has user text <c>costlive.ignore = true</c>.</summary>
    IgnoredLayer,

    /// <summary>The object's layer or a parent layer is off, and hidden layers are not included.</summary>
    HiddenLayer,
}

/// <summary>The classifier's answer for one object. <see cref="Params"/> holds Material and Function when known.</summary>
public sealed record Classification(
    string Category,
    string TypeName,
    string FamilyName,
    string? Level,
    IReadOnlyDictionary<string, string> Params,
    ClassificationRule Rule)
{
    public bool IsMass => Category == Categories.Mass;

    /// <summary>True for rule 6: sent as generic model, unpriced unless the user maps its layer name.</summary>
    public bool IsUnclassified => Rule == ClassificationRule.Unclassified;
}

/// <summary>
/// Layer path, block name and user text → category, type and params (spec 11 §4). First match wins:
/// 1 object user text, 2 layer user text (nearest layer up the path), 3 layer path vs. the layer table (deepest
/// layer first), 4 block name vs. the same table, 5 closed solid on a <c>Mass*</c> layer → <c>OST_Mass</c>,
/// 6 <c>OST_GenericModel</c>. Pure; safe on any thread.
/// </summary>
public sealed class Classifier
{
    public const string BlockFamily = "Block";
    public const string RhinoFamily = "Rhino";
    public const string Exterior = "Exterior";
    public const string Interior = "Interior";

    private static readonly LayerRule MassLayerRule = new("Mass*", Categories.Mass);

    public Classifier(LayerPreset? preset = null, bool includeHiddenLayers = false)
    {
        Preset = preset ?? LayerPresets.Default;
        IncludeHiddenLayers = includeHiddenLayers;
    }

    public LayerPreset Preset { get; }

    public bool IncludeHiddenLayers { get; }

    /// <summary>Why <paramref name="facts"/> is not sent, or null when it is.</summary>
    public SkipReason? GetSkipReason(ObjectFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        foreach (var layer in facts.LayerPath)
            if (IsTrue(ObjectFacts.Lookup(layer.UserText, UserTextKeys.Ignore))) return SkipReason.IgnoredLayer;
        if (!IncludeHiddenLayers && facts.LayerPath.Any(l => !l.IsVisible)) return SkipReason.HiddenLayer;
        return null;
    }

    /// <summary>Classifies one object, or returns null when it is skipped (see <see cref="GetSkipReason"/>).</summary>
    public Classification? Classify(ObjectFacts facts)
    {
        if (GetSkipReason(facts) is not null) return null;

        var (category, rule, function) = Decide(facts);

        var typeName = facts.GetUserText(UserTextKeys.Type)
            ?? (string.IsNullOrWhiteSpace(facts.BlockName) ? null : facts.BlockName.Trim())
            ?? facts.LeafLayerName;

        var parameters = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(facts.MaterialName)) parameters[ParamKeys.Material] = facts.MaterialName.Trim();
        function = NormalizeFunction(facts.GetUserText(UserTextKeys.Function)) ?? function ?? FunctionFromLayerNames(facts);
        if (function is not null) parameters[ParamKeys.Function] = function;

        return new Classification(category, typeName, FamilyName(facts), facts.GetUserText(UserTextKeys.Level), parameters, rule);
    }

    private (string Category, ClassificationRule Rule, string? Function) Decide(ObjectFacts facts)
    {
        // 1. Object user text.
        var own = LayerPresets.NormalizeCategory(ObjectFacts.Lookup(facts.UserText, UserTextKeys.Category));
        if (own is not null && Allowed(own, facts)) return (own, ClassificationRule.ObjectUserText, null);

        // 2. Layer user text on the object's layer or the nearest parent that has it.
        for (var i = facts.LayerPath.Count - 1; i >= 0; i--)
        {
            var onLayer = LayerPresets.NormalizeCategory(ObjectFacts.Lookup(facts.LayerPath[i].UserText, UserTextKeys.Category));
            if (onLayer is not null && Allowed(onLayer, facts)) return (onLayer, ClassificationRule.LayerUserText, null);
        }

        // 3. Layer path vs. the layer table, deepest layer first.
        for (var i = facts.LayerPath.Count - 1; i >= 0; i--)
        {
            var match = Preset.Match(facts.LayerPath[i].Name, facts.IsClosedSolid);
            if (match is not null) return (match.Category, ClassificationRule.LayerTable, match.Function);
        }

        // 4. Block definition name vs. the same table (doors, windows, furniture).
        if (!string.IsNullOrWhiteSpace(facts.BlockName))
        {
            var match = Preset.Match(facts.BlockName.Trim(), facts.IsClosedSolid);
            if (match is not null) return (match.Category, ClassificationRule.BlockName, match.Function);
        }

        // 5. Closed solid on a Mass* / Massing* layer, whatever the table says.
        if (facts.IsClosedSolid && facts.LayerPath.Any(l => MassLayerRule.Matches(l.Name)))
            return (Categories.Mass, ClassificationRule.MassLayer, null);

        // 6. Generic model; TypeName = layer leaf name, so the dashboard's mapping UI can price it.
        return (Categories.GenericModel, ClassificationRule.Unclassified, null);
    }

    /// <summary>A mass must be a closed solid (it is decomposed by volume); anything else is allowed.</summary>
    private static bool Allowed(string category, ObjectFacts facts) => category != Categories.Mass || facts.IsClosedSolid;

    /// <summary>"Block" for block instances, else the parent layer path ("Building::Walls"), else "Rhino".</summary>
    private static string FamilyName(ObjectFacts facts)
    {
        if (!string.IsNullOrWhiteSpace(facts.BlockName)) return BlockFamily;
        if (facts.LayerPath.Count <= 1) return RhinoFamily;
        return string.Join("::", facts.LayerPath.Take(facts.LayerPath.Count - 1).Select(l => l.Name));
    }

    /// <summary>"Exterior" / "Interior" from a layer-name token (Ext, Extr, Exterior, Int, Intr, Interior), deepest layer first.</summary>
    private static string? FunctionFromLayerNames(ObjectFacts facts)
    {
        for (var i = facts.LayerPath.Count - 1; i >= 0; i--)
        {
            var tokens = facts.LayerPath[i].Name.Split(
                (char[])[' ', '-', '_', '.', '(', ')', '/', ','], StringSplitOptions.RemoveEmptyEntries);
            foreach (var token in tokens)
            {
                var function = NormalizeFunction(token);
                if (function is not null) return function;
            }
        }
        return null;
    }

    /// <summary>"Exterior" or "Interior" (the Revit values) for common spellings; null otherwise.</summary>
    public static string? NormalizeFunction(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        "EXTERIOR" or "EXT" or "EXTR" => Exterior,
        "INTERIOR" or "INT" or "INTR" => Interior,
        _ => null,
    };

    private static bool IsTrue(string? value) =>
        value is not null && (value.Equals("true", StringComparison.OrdinalIgnoreCase) || value == "1"
            || value.Equals("yes", StringComparison.OrdinalIgnoreCase));
}
