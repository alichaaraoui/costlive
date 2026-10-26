using System.Globalization;
using CostLive.Contracts;

namespace CostLive.Connector.Core;

/// <summary>
/// Raw values read from a Revit element (spec 06 §4). Every field is optional: the extractor fills
/// what it could read and leaves the rest null. Lengths, areas and volumes are Revit internal units
/// (feet, SF, CF); door/window sizes are feet as Revit stores them.
/// </summary>
public sealed record RawElementValues
{
    /// <summary><c>HOST_AREA_COMPUTED</c>.</summary>
    public double? AreaSf { get; init; }

    /// <summary><c>HOST_VOLUME_COMPUTED</c>.</summary>
    public double? VolumeCf { get; init; }

    /// <summary>
    /// Primary length source: walls <c>CURVE_ELEM_LENGTH</c>, columns <c>INSTANCE_LENGTH_PARAM</c>,
    /// framing <c>STRUCTURAL_FRAME_CUT_LENGTH</c>, railings sum of path curve lengths.
    /// </summary>
    public double? LengthLf { get; init; }

    /// <summary>Used when <see cref="LengthLf"/> is missing or 0: columns bounding-box height, framing <c>INSTANCE_LENGTH_PARAM</c>.</summary>
    public double? FallbackLengthLf { get; init; }

    /// <summary>Wall type function enum name (<c>WallFunction.ToString()</c>), e.g. "Exterior".</summary>
    public string? WallFunction { get; init; }

    /// <summary>Wall kind enum name (<c>WallKind.ToString()</c>), e.g. "Basic".</summary>
    public string? WallKind { get; init; }

    /// <summary>Walls <c>WALL_STRUCTURAL_SIGNIFICANT</c>, floors <c>FLOOR_PARAM_IS_STRUCTURAL</c>.</summary>
    public bool? Structural { get; init; }

    /// <summary>Door/window type <c>FAMILY_WIDTH_PARAM</c>, feet.</summary>
    public double? WidthFt { get; init; }

    /// <summary>Door/window type <c>FAMILY_HEIGHT_PARAM</c>, feet.</summary>
    public double? HeightFt { get; init; }
}

public sealed record ElementQuantities(Quantities Q, IReadOnlyDictionary<string, string>? Params);

/// <summary>Per-category quantity rules (spec 06 §4). Pure: no Revit types.</summary>
public static class QuantityRules
{
    /// <summary>Wall function values allowed in <c>Params["Function"]</c> (spec 01 §3).</summary>
    public static readonly IReadOnlyList<string> WallFunctions =
        ["Exterior", "Interior", "Foundation", "Retaining", "Soffit", "CoreShaft"];

    /// <summary>Wall kind values allowed in <c>Params["WallKind"]</c> (spec 01 §3).</summary>
    public static readonly IReadOnlyList<string> WallKinds = ["Basic", "Curtain", "Stacked"];

    public static bool IsSupported(string category) => Categories.Supported.Contains(category);

    public static ElementQuantities Build(string category, RawElementValues raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var p = new Dictionary<string, string>();

        Quantities q;
        switch (category)
        {
            case Categories.Walls:
                q = new Quantities(AreaSf: V(raw.AreaSf), VolumeCf: V(raw.VolumeCf), LengthLf: V(raw.LengthLf));
                AddKnown(p, ParamKeys.Function, raw.WallFunction, WallFunctions);
                AddKnown(p, ParamKeys.WallKind, raw.WallKind, WallKinds);
                AddBool(p, ParamKeys.Structural, raw.Structural);
                break;
            case Categories.Floors:
                q = new Quantities(AreaSf: V(raw.AreaSf), VolumeCf: V(raw.VolumeCf));
                AddBool(p, ParamKeys.Structural, raw.Structural);
                break;
            case Categories.Roofs:
                q = new Quantities(AreaSf: V(raw.AreaSf), VolumeCf: V(raw.VolumeCf));
                break;
            case Categories.Ceilings:
                q = new Quantities(AreaSf: V(raw.AreaSf));
                break;
            case Categories.Doors:
            case Categories.Windows:
                q = new Quantities();
                AddInches(p, ParamKeys.WidthIn, raw.WidthFt);
                AddInches(p, ParamKeys.HeightIn, raw.HeightFt);
                break;
            case Categories.StructuralColumns:
            case Categories.StructuralFraming:
                q = new Quantities(VolumeCf: V(raw.VolumeCf), LengthLf: LengthWithFallback(raw));
                break;
            case Categories.StructuralFoundation:
                q = new Quantities(VolumeCf: V(raw.VolumeCf));
                break;
            case Categories.Railings:
                q = new Quantities(LengthLf: V(raw.LengthLf));
                break;
            default: // Stairs and anything unknown: a count only.
                q = new Quantities();
                break;
        }

        return new ElementQuantities(q, p.Count == 0 ? null : p);
    }

    /// <summary>Missing, non-finite or negative values become 0.</summary>
    private static double V(double? value) =>
        value is { } v && double.IsFinite(v) && v > 0 ? v : 0;

    private static double LengthWithFallback(RawElementValues raw)
    {
        var primary = V(raw.LengthLf);
        return primary > 0 ? primary : V(raw.FallbackLengthLf);
    }

    private static void AddKnown(Dictionary<string, string> p, string key, string? value, IReadOnlyList<string> allowed)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        var match = allowed.FirstOrDefault(a => string.Equals(a, value.Trim(), StringComparison.OrdinalIgnoreCase));
        if (match is not null) p[key] = match;
    }

    private static void AddBool(Dictionary<string, string> p, string key, bool? value)
    {
        if (value is { } b) p[key] = b ? "true" : "false";
    }

    private static void AddInches(Dictionary<string, string> p, string key, double? feet)
    {
        var ft = V(feet);
        if (ft <= 0) return;
        var inches = Math.Round(ft * 12.0, 3, MidpointRounding.AwayFromZero);
        p[key] = inches.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
