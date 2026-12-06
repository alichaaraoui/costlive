using System.Collections.Specialized;
using System.Globalization;
using CostLive.Connector.Core.Rhino;
using CostLive.Contracts;
using Rhino;
using Rhino.DocObjects;

namespace CostLive.Connector.Rhino.Extraction;

/// <summary>What one Rhino object became: zero elements (not sent), one, or a mass with its derived parts.</summary>
public sealed record Extracted(IReadOnlyList<ElementDto> Elements, Bounds? BoundsFt)
{
    public static Extracted None { get; } = new([], null);
}

/// <summary>
/// RhinoObject → ElementDto(s) (spec 11 §3–§6): facts for Core's <see cref="Classifier"/>, quantities from
/// <see cref="GeometryMeasure"/>, masses through <see cref="MassDecomposer"/>. Rhino thread only.
/// </summary>
public sealed class ObjectExtractor(RhinoDoc doc, Classifier classifier)
{
    private static readonly HashSet<string> SheetCategories =
        [Categories.Walls, Categories.Floors, Categories.Roofs, Categories.Ceilings, Categories.CurtainWallPanels];

    private static readonly HashSet<string> LinearCategories =
        [Categories.StructuralColumns, Categories.StructuralFraming, Categories.StructuralFoundation];

    public UnitScale Scale { get; } = new(RhinoMath.UnitScale(doc.ModelUnitSystem, UnitSystem.Feet));

    /// <summary>Elements for one object; <see cref="Extracted.None"/> when it is not sent (§4.1) or can't be measured.</summary>
    public Extracted Extract(RhinoObject obj)
    {
        if (obj.IsDeleted || !GeometryMeasure.IsSendable(obj)) return Extracted.None;

        var measured = GeometryMeasure.Measure(obj, Scale);
        if (measured is null) return Extracted.None;

        var facts = Facts(obj, measured.IsClosedSolid);
        var c = classifier.Classify(facts);
        if (c is null) return Extracted.None;   // costlive.ignore or a hidden layer

        var key = obj.Id.ToString("D");
        var bounds = new Bounds(measured.BoxFt.Min.X, measured.BoxFt.Min.Y, measured.BoxFt.Min.Z,
            measured.BoxFt.Max.X, measured.BoxFt.Max.Y, measured.BoxFt.Max.Z);

        if (c.IsMass && GeometryMeasure.MassGeometry(obj, Scale, doc.ModelAbsoluteTolerance) is { } mass)
        {
            var decomposition = MassDecomposer.Decompose(key, c.TypeName, c.FamilyName, mass, MassSettings.From(facts), c.Params);
            return new Extracted(decomposition.All, bounds);
        }

        var category = c.IsMass ? Categories.GenericModel : c.Category;   // a mass that can't be sectioned still shows up
        var parameters = new Dictionary<string, string>(c.Params);
        var q = Quantities(category, measured, parameters);
        var element = new ElementDto(key, StableId.From(key), category, c.FamilyName, c.TypeName, c.Level,
            Phase: null, IsDemolished: false, DesignOption: null, OptionKind: DesignOptionKind.Main, q,
            parameters.Count == 0 ? null : parameters);
        return new Extracted([element], bounds);
    }

    /// <summary>Plain facts for the classifier: layer path root → leaf with visibility and user text, object user text, block, material.</summary>
    public ObjectFacts Facts(RhinoObject obj, bool isClosedSolid)
    {
        var path = new List<LayerFacts>();
        var layer = obj.Attributes.LayerIndex >= 0 && obj.Attributes.LayerIndex < doc.Layers.Count
            ? doc.Layers[obj.Attributes.LayerIndex]
            : null;
        while (layer is not null)
        {
            path.Insert(0, new LayerFacts(layer.Name, layer.IsVisible, ToDictionary(layer.GetUserStrings())));
            layer = layer.ParentLayerId == Guid.Empty ? null : doc.Layers.FindId(layer.ParentLayerId);
        }
        if (path.Count == 0) path.Add(new LayerFacts("Default"));

        var material = obj.GetMaterial(true)?.Name;
        return new ObjectFacts(
            path,
            ToDictionary(obj.Attributes.GetUserStrings()),
            (obj as InstanceObject)?.InstanceDefinition?.Name,
            isClosedSolid,
            string.IsNullOrWhiteSpace(material) ? null : material);
    }

    /// <summary>Quantities by category (spec 11 §5); door and window sizes go into params.</summary>
    private static Quantities Quantities(string category, Measured m, Dictionary<string, string> parameters)
    {
        if (category is Categories.Doors or Categories.Windows)
        {
            parameters[ParamKeys.WidthIn] = Num(m.WidthFt * 12);
            parameters[ParamKeys.HeightIn] = Num(m.HeightFt * 12);
            return new Quantities(Count: 1);
        }

        if (SheetCategories.Contains(category))
        {
            // A closed slab or wall: one face's area = volume / thickness. An open surface: its single-sided area.
            var area = m.IsClosedSolid && m.MinSideFt > 1e-6 ? m.VolumeCf / m.MinSideFt : m.SurfaceAreaSf;
            return new Quantities(AreaSf: Round(area), VolumeCf: Round(m.VolumeCf));
        }

        var length = LinearCategories.Contains(category) || category is Categories.Stairs or Categories.Railings or Categories.GenericModel
            ? m.LongestSideFt
            : 0;
        return new Quantities(AreaSf: Round(m.SurfaceAreaSf), VolumeCf: Round(m.VolumeCf), LengthLf: Round(length));
    }

    private static IReadOnlyDictionary<string, string>? ToDictionary(NameValueCollection? values)
    {
        if (values is null || values.Count == 0) return null;
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var k in values.AllKeys)
            if (k is not null && values[k] is { } v) d[k] = v;
        return d;
    }

    private static double Round(double v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    private static string Num(double v) => Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture);
}
