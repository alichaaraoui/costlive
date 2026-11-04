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
    /// <summary><c>HOST_AREA_COMPUTED</c>; rooms <c>Room.Area</c>; areas <c>Area.Area</c>.</summary>
    public double? AreaSf { get; init; }

    /// <summary><c>HOST_VOLUME_COMPUTED</c>; rooms <c>Room.Volume</c>.</summary>
    public double? VolumeCf { get; init; }

    /// <summary>
    /// Primary length source: walls <c>CURVE_ELEM_LENGTH</c>, columns <c>INSTANCE_LENGTH_PARAM</c>,
    /// framing <c>STRUCTURAL_FRAME_CUT_LENGTH</c>, railings sum of path curve lengths, mullions <c>CURVE_ELEM_LENGTH</c>.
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

    /// <summary>Compound-structure layers of walls, floors, roofs and ceilings, in Revit order (spec 01 §7.1).</summary>
    public IReadOnlyList<RawLayer>? Layers { get; init; }

    /// <summary>Material name of single-material families (panels, casework, fixtures, toposolid).</summary>
    public string? Material { get; init; }

    /// <summary>Rooms: <c>Room.Perimeter</c>, feet.</summary>
    public double? PerimeterLf { get; init; }

    /// <summary>Rooms: <c>Room.UnboundedHeight</c>, feet.</summary>
    public double? UnboundedHeightFt { get; init; }

    /// <summary>Rooms: <c>ROOM_FINISH_FLOOR</c>.</summary>
    public string? FloorFinish { get; init; }

    /// <summary>Rooms: <c>ROOM_FINISH_WALL</c>.</summary>
    public string? WallFinish { get; init; }

    /// <summary>Rooms: <c>ROOM_FINISH_CEILING</c>.</summary>
    public string? CeilingFinish { get; init; }

    /// <summary>Rooms: <c>ROOM_FINISH_BASE</c>.</summary>
    public string? BaseFinish { get; init; }

    /// <summary>Areas: area scheme name, e.g. "Gross Building".</summary>
    public string? AreaScheme { get; init; }
}

/// <summary>
/// One <c>CompoundStructureLayer</c>: <see cref="Function"/> is the <c>MaterialFunctionAssignment</c> name,
/// <see cref="Material"/> the material name (null when unassigned), <see cref="WidthFt"/> the layer width in feet.
/// </summary>
public sealed record RawLayer(string? Function, string? Material, double? WidthFt);

public sealed record ElementQuantities(
    Quantities Q,
    IReadOnlyDictionary<string, string>? Params,
    IReadOnlyList<LayerDto>? Layers = null);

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
        IReadOnlyList<LayerDto>? layers = null;
        switch (category)
        {
            case Categories.Walls:
                q = new Quantities(AreaSf: V(raw.AreaSf), VolumeCf: V(raw.VolumeCf), LengthLf: V(raw.LengthLf));
                AddKnown(p, ParamKeys.Function, raw.WallFunction, WallFunctions);
                AddKnown(p, ParamKeys.WallKind, raw.WallKind, WallKinds);
                AddBool(p, ParamKeys.Structural, raw.Structural);
                layers = BuildLayers(raw.Layers, q.AreaSf);
                break;
            case Categories.Floors:
                q = new Quantities(AreaSf: V(raw.AreaSf), VolumeCf: V(raw.VolumeCf));
                AddBool(p, ParamKeys.Structural, raw.Structural);
                layers = BuildLayers(raw.Layers, q.AreaSf);
                break;
            case Categories.Roofs:
                q = new Quantities(AreaSf: V(raw.AreaSf), VolumeCf: V(raw.VolumeCf));
                layers = BuildLayers(raw.Layers, q.AreaSf);
                break;
            case Categories.Ceilings:
                q = new Quantities(AreaSf: V(raw.AreaSf));
                layers = BuildLayers(raw.Layers, q.AreaSf);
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
            case Categories.CurtainWallMullions:
                q = new Quantities(LengthLf: V(raw.LengthLf));
                break;
            case Categories.CurtainWallPanels:
                q = new Quantities(AreaSf: V(raw.AreaSf));
                AddText(p, ParamKeys.Material, raw.Material);
                break;
            case Categories.Casework:
            case Categories.PlumbingFixtures:
            case Categories.SpecialtyEquipment:
            case Categories.GenericModel:
            case Categories.Toposolid:
                q = new Quantities(AreaSf: V(raw.AreaSf), VolumeCf: V(raw.VolumeCf));
                AddText(p, ParamKeys.Material, raw.Material);
                break;
            case Categories.Rooms:
                q = new Quantities(AreaSf: V(raw.AreaSf), VolumeCf: V(raw.VolumeCf), LengthLf: V(raw.PerimeterLf));
                AddText(p, ParamKeys.FloorFinish, raw.FloorFinish);
                AddText(p, ParamKeys.WallFinish, raw.WallFinish);
                AddText(p, ParamKeys.CeilingFinish, raw.CeilingFinish);
                AddText(p, ParamKeys.BaseFinish, raw.BaseFinish);
                AddNumber(p, ParamKeys.HeightFt, V(raw.UnboundedHeightFt));
                break;
            case Categories.Areas:
                q = new Quantities(AreaSf: V(raw.AreaSf));
                AddText(p, ParamKeys.AreaScheme, raw.AreaScheme);
                break;
            default: // Stairs and anything unknown: a count only.
                q = new Quantities();
                break;
        }

        return new ElementQuantities(q, p.Count == 0 ? null : p, layers);
    }

    /// <summary>
    /// Spec 01 §7.1: one <see cref="LayerDto"/> per layer with a known function, in Revit order. Every layer gets the
    /// element's area; volume = area × width. Membranes always have width and volume 0. No usable layers → null.
    /// </summary>
    public static IReadOnlyList<LayerDto>? BuildLayers(IReadOnlyList<RawLayer>? raw, double areaSf)
    {
        if (raw is null || raw.Count == 0) return null;
        var layers = new List<LayerDto>(raw.Count);
        foreach (var layer in raw)
        {
            var name = layer.Function?.Trim();
            var function = LayerFunctions.All.FirstOrDefault(f => string.Equals(f, name, StringComparison.OrdinalIgnoreCase));
            if (function is null) continue;
            var width = function == LayerFunctions.Membrane ? 0 : V(layer.WidthFt);
            var material = string.IsNullOrWhiteSpace(layer.Material) ? null : layer.Material.Trim();
            layers.Add(new LayerDto(function, material, width, areaSf, areaSf * width));
        }
        return layers.Count == 0 ? null : layers;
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

    private static void AddText(Dictionary<string, string> p, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value)) p[key] = value.Trim();
    }

    /// <summary>Positive numbers only, 3 decimals, invariant culture.</summary>
    private static void AddNumber(Dictionary<string, string> p, string key, double value)
    {
        if (value <= 0) return;
        p[key] = Math.Round(value, 3, MidpointRounding.AwayFromZero).ToString("0.###", CultureInfo.InvariantCulture);
    }

    private static void AddInches(Dictionary<string, string> p, string key, double? feet)
    {
        var ft = V(feet);
        if (ft <= 0) return;
        AddNumber(p, key, ft * 12.0);
    }
}
