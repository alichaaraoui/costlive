using System.Globalization;
using CostLive.Contracts;

namespace CostLive.Connector.Core.Rhino;

/// <summary>One face of a mass's render mesh (or Brep face): its area in SF and the z part of its unit normal.</summary>
public sealed record MassFace(double AreaSf, double NormalZ);

/// <summary>
/// Plain geometry facts about a closed solid, already in feet (apply <see cref="UnitScale"/> first).
/// <paramref name="SectionAreaSfAt"/> returns the area of the horizontal plane section at a height (0 if none).
/// </summary>
public sealed record MassGeometry(
    double ZMinFt,
    double ZMaxFt,
    Func<double, double> SectionAreaSfAt,
    IReadOnlyList<MassFace> Faces,
    double VolumeCf);

/// <summary>Mass parameters from user text (spec 11 §6). Out-of-range values fall back to the defaults.</summary>
public sealed record MassSettings(
    double FloorToFloorFt = MassSettings.DefaultFloorToFloorFt,
    double GlazingRatio = MassSettings.DefaultGlazingRatio,
    string? BuildingType = null)
{
    public const double DefaultFloorToFloorFt = 13;
    public const double DefaultGlazingRatio = 0.40;

    public static MassSettings Default { get; } = new();

    /// <summary>
    /// Reads <c>costlive.floorToFloorFt</c>, <c>costlive.glazingRatio</c> and <c>costlive.buildingType</c> from the
    /// object's user text, else its layers' (invariant culture). A floor-to-floor ≤ 0 or unparsable uses 13; a glazing
    /// ratio outside 0–1 or unparsable uses 0.40.
    /// </summary>
    public static MassSettings From(ObjectFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var f2f = Parse(facts.GetUserText(UserTextKeys.FloorToFloorFt));
        var glazing = Parse(facts.GetUserText(UserTextKeys.GlazingRatio));
        return new MassSettings(
            f2f is > 0 ? f2f.Value : DefaultFloorToFloorFt,
            glazing is >= 0 and <= 1 ? glazing.Value : DefaultGlazingRatio,
            facts.GetUserText(UserTextKeys.BuildingType));
    }

    private static double? Parse(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
}

/// <summary>A mass sent as one <c>OST_Mass</c> element plus its derived, priced elements.</summary>
public sealed record MassDecomposition(ElementDto Mass, IReadOnlyList<ElementDto> Derived)
{
    /// <summary>The mass first, then the derived elements: what goes in the snapshot or delta.</summary>
    public IReadOnlyList<ElementDto> All => [Mass, .. Derived];

    /// <summary>Keys of the derived elements (remember them to find removals on the next edit).</summary>
    public IReadOnlyList<string> DerivedKeys => Derived.Select(e => e.Key).ToList();
}

/// <summary>Two boxes that may count the same floor area twice (spec 11 §6, R3).</summary>
public sealed record PossibleDoubleCount(string FloorKey, string MassKey)
{
    public string Message => "possible double count";
}

/// <summary>Axis-aligned bounding box in feet.</summary>
public sealed record Bounds(double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ);

/// <summary>An extracted element with its bounding box, for <see cref="MassDecomposer.FindPossibleDoubleCounts"/>.</summary>
public sealed record BoundedElement(string Key, string Category, Bounds Bounds);

/// <summary>
/// Turns a building mass into derived elements the existing engine prices (spec 11 §6): one slab per level, facade,
/// glazing and roof. Pure; safe on any thread.
/// </summary>
public static class MassDecomposer
{
    public const string SlabType = "Mass slab";
    public const string FacadeType = "Mass facade";
    public const string GlazingType = "Mass glazing";
    public const string RoofType = "Mass roof";

    /// <summary>|normal z| below this: a vertical (facade) face.</summary>
    public const double VerticalMaxAbsNormalZ = 0.3;

    /// <summary>normal z above this: an up-facing (roof) face.</summary>
    public const double RoofMinNormalZ = 0.7;

    /// <summary>
    /// Sections are cut this far above each level, so the cut at the mass's base doesn't fall on its bottom face
    /// and a setback exactly at a level gives the upper footprint.
    /// </summary>
    public const double SectionOffsetFt = 0.01;

    private const double HeightTolerance = 1e-6;

    /// <summary>Key of derived floor <paramref name="n"/> (0-based) of mass <paramref name="massKey"/>.</summary>
    public static string FloorKey(string massKey, int n) => $"{massKey}#floor-{n.ToString(CultureInfo.InvariantCulture)}";

    public static string FacadeKey(string massKey) => massKey + "#facade";

    public static string GlazingKey(string massKey) => massKey + "#glazing";

    public static string RoofKey(string massKey) => massKey + "#roof";

    /// <summary>The mass key a derived key belongs to (<c>{id}#floor-2</c> → <c>{id}</c>); the key itself otherwise.</summary>
    public static string MassKeyOf(string key)
    {
        var hash = key.IndexOf('#', StringComparison.Ordinal);
        return hash < 0 ? key : key[..hash];
    }

    /// <summary>
    /// Number of levels: floor(height / floor-to-floor), at least 1 for any mass with height (a 10 ft pavilion is
    /// one storey, not zero).
    /// </summary>
    public static int FloorCount(double heightFt, double floorToFloorFt)
    {
        if (!(heightFt > HeightTolerance) || !(floorToFloorFt > 0)) return 0;
        return Math.Max(1, (int)Math.Floor(heightFt / floorToFloorFt + HeightTolerance));
    }

    /// <summary>
    /// Decomposes a mass. The <c>OST_Mass</c> element carries AreaSf = Σ floor areas, VolumeCf and the mass params;
    /// derived elements with zero quantity are left out. <paramref name="params"/> (e.g. Material from the classifier)
    /// are copied onto the mass element.
    /// </summary>
    public static MassDecomposition Decompose(
        string key,
        string typeName,
        string familyName,
        MassGeometry geometry,
        MassSettings? settings = null,
        IReadOnlyDictionary<string, string>? @params = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(geometry);
        settings ??= MassSettings.Default;

        var derived = new List<ElementDto>();
        var gfa = 0.0;
        var floors = FloorCount(geometry.ZMaxFt - geometry.ZMinFt, settings.FloorToFloorFt);
        for (var n = 0; n < floors; n++)
        {
            var area = geometry.SectionAreaSfAt(geometry.ZMinFt + n * settings.FloorToFloorFt + SectionOffsetFt);
            if (!(area > 0)) continue;
            gfa += area;
            derived.Add(Derived(FloorKey(key, n), Categories.Floors, SlabType, familyName,
                $"Level {(n + 1).ToString(CultureInfo.InvariantCulture)}", area, null));
        }

        var vertical = geometry.Faces.Where(f => Math.Abs(f.NormalZ) < VerticalMaxAbsNormalZ).Sum(f => f.AreaSf);
        var roof = geometry.Faces.Where(f => f.NormalZ > RoofMinNormalZ).Sum(f => f.AreaSf);
        var facade = vertical * (1 - settings.GlazingRatio);
        var glazing = vertical * settings.GlazingRatio;

        if (facade > 0)
            derived.Add(Derived(FacadeKey(key), Categories.Walls, FacadeType, familyName, null, facade,
                new Dictionary<string, string> { [ParamKeys.Function] = Classifier.Exterior }));
        if (glazing > 0)
            derived.Add(Derived(GlazingKey(key), Categories.CurtainWallPanels, GlazingType, familyName, null, glazing, null));
        if (roof > 0)
            derived.Add(Derived(RoofKey(key), Categories.Roofs, RoofType, familyName, null, roof, null));

        var massParams = new Dictionary<string, string>(StringComparer.Ordinal);
        if (@params is not null)
            foreach (var (k, v) in @params) massParams[k] = v;
        massParams[ParamKeys.FloorToFloorFt] = settings.FloorToFloorFt.ToString(CultureInfo.InvariantCulture);
        massParams[ParamKeys.GlazingRatio] = settings.GlazingRatio.ToString(CultureInfo.InvariantCulture);
        if (!string.IsNullOrWhiteSpace(settings.BuildingType)) massParams[ParamKeys.BuildingType] = settings.BuildingType;

        var mass = new ElementDto(key, StableId.From(key), Categories.Mass, familyName, typeName, null, null, false, null,
            DesignOptionKind.Main, new Quantities(AreaSf: gfa, VolumeCf: Math.Max(0, geometry.VolumeCf)), massParams);
        return new MassDecomposition(mass, derived);
    }

    /// <summary>
    /// Derived keys present before an edit and gone after it (fewer floors, glazing set to 0): send them in
    /// <c>ModelDelta.Removed</c>. Ordinal comparison, in the order of <paramref name="previous"/>.
    /// </summary>
    public static IReadOnlyList<string> RemovedKeys(IEnumerable<string> previous, IEnumerable<string> current)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);
        var now = new HashSet<string>(current, StringComparer.Ordinal);
        return previous.Where(k => !now.Contains(k)).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// R3: non-mass <c>OST_Floors</c> elements whose box lies inside a mass's height range and overlaps its plan box.
    /// Both still count; the panel warns "possible double count". Derived mass floors (keys with '#') are ignored.
    /// </summary>
    public static IReadOnlyList<PossibleDoubleCount> FindPossibleDoubleCounts(IEnumerable<BoundedElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);
        var list = elements.ToList();
        var masses = list.Where(e => e.Category == Categories.Mass).ToList();
        var floors = list.Where(e => e.Category == Categories.Floors && !e.Key.Contains('#', StringComparison.Ordinal));

        var found = new List<PossibleDoubleCount>();
        foreach (var floor in floors)
        {
            foreach (var mass in masses)
            {
                if (Inside(floor.Bounds, mass.Bounds))
                {
                    found.Add(new PossibleDoubleCount(floor.Key, mass.Key));
                    break;
                }
            }
        }
        return found;
    }

    private static bool Inside(Bounds floor, Bounds mass)
    {
        const double tol = 0.01;
        var planOverlap = floor.MinX < mass.MaxX - tol && floor.MaxX > mass.MinX + tol
            && floor.MinY < mass.MaxY - tol && floor.MaxY > mass.MinY + tol;
        var withinHeight = floor.MinZ >= mass.MinZ - tol && floor.MaxZ <= mass.MaxZ + tol;
        return planOverlap && withinHeight;
    }

    private static ElementDto Derived(string key, string category, string typeName, string familyName, string? level,
        double areaSf, IReadOnlyDictionary<string, string>? @params) =>
        new(key, StableId.From(key), category, familyName, typeName, level, null, false, null, DesignOptionKind.Main,
            new Quantities(AreaSf: areaSf), @params);
}
