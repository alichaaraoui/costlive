using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CostLive.Contracts;

namespace CostLive.FakeRevit;

/// <summary>
/// Element ids for Rhino objects (spec 11 §3): the first 8 bytes of SHA-256 of the key (UTF-8),
/// read big-endian, kept to the low 53 bits (safe as a JavaScript number). Same as <c>StableId</c> in Connector.Core;
/// a local copy so the fake driver does not depend on Connector.Core.
/// </summary>
public static class RhinoIds
{
    public static long From(string key)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(key), hash);
        var id = BinaryPrimitives.ReadInt64BigEndian(hash) & ((1L << 53) - 1);
        return id == 0 ? 1 : id;
    }
}

/// <summary>An axis-aligned box mass on a <c>Massing</c> layer, with the user-text parameters of spec 11 §6.</summary>
public sealed record BoxMass(string Id, double WidthFt, double DepthFt, double HeightFt,
    double FloorToFloorFt = RhinoScheme.DefaultFloorToFloorFt, double GlazingRatio = RhinoScheme.DefaultGlazingRatio)
{
    public int Floors => (int)Math.Floor(HeightFt / FloorToFloorFt + 1e-9);
    public double FootprintSf => WidthFt * DepthFt;
    public double VerticalFaceSf => 2 * (WidthFt + DepthFt) * HeightFt;
}

/// <summary>
/// The Rhino massing scheme of spec 07 §7: the R1 mass of spec 11 §6 (100 × 60 × 39 ft, f2f 13) sent as one
/// <c>OST_Mass</c> element plus its derived floors, facade, glazing and roof, and two unclassified site objects
/// sent as <c>OST_GenericModel</c> (type = layer leaf, family = parent layer path).
/// </summary>
public static class RhinoScheme
{
    public const string ModelKey = "fake-rhino-massing";
    public const string ModelTitle = "Massing.3dm";
    public const string RhinoVersion = "rhino-8.22";

    public const double DefaultFloorToFloorFt = 13;
    public const double DefaultGlazingRatio = 0.40;

    public const string MassLayer = "Massing";
    public const string MassFamily = "Rhino";   // a top-level layer has no parent path

    public const string MassSlab = "Mass slab";
    public const string MassFacade = "Mass facade";
    public const string MassGlazing = "Mass glazing";
    public const string MassRoof = "Mass roof";

    /// <summary>The R1 mass (Rhino object id in "D" format).</summary>
    public static BoxMass R1 { get; } = new("8d3c5a41-2f6e-4b7a-9c10-5e2f7a3b9d01", 100, 60, 39);

    /// <summary>Unclassified objects: (object id, layer path, area SF).</summary>
    public static IReadOnlyList<(string Id, string LayerPath, double AreaSf)> SiteObjects { get; } =
    [
        ("1f7b2c90-6a4d-4e1b-8f35-0c9d2e4a7b11", "Site::Paving", 4_200),
        ("5a0e9d3b-7c21-4f8a-b6e4-2d1c8f9a3e22", "Site::Planting::Lawn", 2_600),
    ];

    public const int ElementCount = 1 + 3 + 3 + 2;   // mass, 3 floors, facade/glazing/roof, 2 site objects

    public static string FloorKey(string massId, int n) => $"{massId}#floor-{n}";
    public static string FacadeKey(string massId) => $"{massId}#facade";
    public static string GlazingKey(string massId) => $"{massId}#glazing";
    public static string RoofKey(string massId) => $"{massId}#roof";

    /// <summary>The base scheme: the R1 mass and its derived elements, then the site objects.</summary>
    public static List<ElementDto> Generate() => [.. Mass(R1), .. SiteObjects.Select(o => Unclassified(o.Id, o.LayerPath, o.AreaSf))];

    /// <summary>
    /// A mass as spec 11 §6 sends it: the <c>OST_Mass</c> element (Σ floor areas, solid volume, never priced) followed by
    /// <c>#floor-0..n-1</c>, <c>#facade</c>, <c>#glazing</c> and <c>#roof</c>. Areas are rounded to 0.01 SF.
    /// </summary>
    public static List<ElementDto> Mass(BoxMass m)
    {
        var floors = m.Floors;
        var vertical = m.VerticalFaceSf;
        var massParams = new Dictionary<string, string>
        {
            [ParamKeys.FloorToFloorFt] = Num(m.FloorToFloorFt),
            [ParamKeys.GlazingRatio] = Num(m.GlazingRatio),
        };

        var elements = new List<ElementDto>
        {
            Element(m.Id, Categories.Mass, MassFamily, MassLayer, null,
                new Quantities(AreaSf: Round(floors * m.FootprintSf), VolumeCf: Round(m.FootprintSf * m.HeightFt)), massParams),
        };
        for (var n = 0; n < floors; n++)
            elements.Add(Element(FloorKey(m.Id, n), Categories.Floors, MassLayer, MassSlab, $"Level {n + 1}",
                new Quantities(AreaSf: Round(m.FootprintSf))));
        elements.Add(Element(FacadeKey(m.Id), Categories.Walls, MassLayer, MassFacade, null,
            new Quantities(AreaSf: Round(vertical * (1 - m.GlazingRatio))),
            new Dictionary<string, string> { [ParamKeys.Function] = "Exterior" }));
        elements.Add(Element(GlazingKey(m.Id), Categories.CurtainWallPanels, MassLayer, MassGlazing, null,
            new Quantities(AreaSf: Round(vertical * m.GlazingRatio))));
        elements.Add(Element(RoofKey(m.Id), Categories.Roofs, MassLayer, MassRoof, null,
            new Quantities(AreaSf: Round(m.FootprintSf))));
        return elements;
    }

    /// <summary>An object no layer rule matched: <c>OST_GenericModel</c>, type = layer leaf, family = parent path.</summary>
    public static ElementDto Unclassified(string id, string layerPath, double areaSf)
    {
        var cut = layerPath.LastIndexOf("::", StringComparison.Ordinal);
        var leaf = cut < 0 ? layerPath : layerPath[(cut + 2)..];
        var parent = cut < 0 ? MassFamily : layerPath[..cut];
        return Element(id, Categories.GenericModel, parent, leaf, null, new Quantities(AreaSf: areaSf));
    }

    private static ElementDto Element(string key, string category, string family, string type, string? level,
        Quantities q, IReadOnlyDictionary<string, string>? p = null) =>
        new(key, RhinoIds.From(key), category, family, type, level, Phase: null, IsDemolished: false,
            DesignOption: null, OptionKind: DesignOptionKind.Main, q, p);

    private static double Round(double v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
    private static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
