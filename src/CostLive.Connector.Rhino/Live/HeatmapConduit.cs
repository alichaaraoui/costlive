using System.Drawing;
using System.Globalization;
using CostLive.Contracts;
using Rhino.Display;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace CostLive.Connector.Rhino.Live;

/// <summary>
/// Cost heatmap as a display conduit (spec 11 §8): each priced object is drawn shaded in its bucket colour on top of
/// the normal display. Object colours and the file are never changed, so there is nothing to clean up. Rhino thread.
/// </summary>
public sealed class HeatmapConduit : DisplayConduit
{
    private readonly Dictionary<Guid, DisplayMaterial> _materials = [];
    private readonly Dictionary<Guid, Mesh> _meshes = [];

    /// <summary>Shows <paramref name="colours"/> (object id → colour); replaces any earlier heatmap.</summary>
    public void Show(global::Rhino.RhinoDoc doc, IReadOnlyDictionary<Guid, Color> colours)
    {
        _materials.Clear();
        _meshes.Clear();
        foreach (var (id, colour) in colours)
        {
            var obj = doc.Objects.FindId(id);
            if (obj is null || MeshOf(obj) is not { } mesh) continue;
            _meshes[id] = mesh;
            _materials[id] = new DisplayMaterial(colour, 0.15);
        }
        Enabled = _meshes.Count > 0;
        doc.Views.Redraw();
    }

    public void Clear(global::Rhino.RhinoDoc doc)
    {
        Enabled = false;
        _materials.Clear();
        _meshes.Clear();
        doc.Views.Redraw();
    }

    protected override void CalculateBoundingBox(CalculateBoundingBoxEventArgs e)
    {
        foreach (var mesh in _meshes.Values) e.IncludeBoundingBox(mesh.GetBoundingBox(false));
    }

    protected override void PostDrawObjects(DrawEventArgs e)
    {
        foreach (var (id, mesh) in _meshes)
            e.Display.DrawMeshShaded(mesh, _materials[id]);
    }

    /// <summary>A display mesh for an object (blocks: their bounding box), or null.</summary>
    private static Mesh? MeshOf(RhinoObject obj)
    {
        switch (obj.Geometry)
        {
            case Mesh m:
                return m.DuplicateMesh();
            case InstanceReferenceGeometry:
                return Mesh.CreateFromBox(obj.Geometry.GetBoundingBox(true), 1, 1, 1);
            default:
                var brep = Extraction.GeometryMeasure.AsBrep(obj.Geometry);
                var parts = brep is null ? null : Mesh.CreateFromBrep(brep, MeshingParameters.FastRenderMesh);
                if (parts is null || parts.Length == 0) return null;
                var joined = new Mesh();
                foreach (var p in parts) joined.Append(p);
                return joined;
        }
    }

    /// <summary>Object id → colour from the server's buckets; a mass takes the colour of its most expensive part.</summary>
    public static Dictionary<Guid, Color> Colours(HeatmapDto heatmap, Func<long, Guid?> objectOf)
    {
        var colours = new Dictionary<Guid, Color>();
        var rank = new Dictionary<Guid, decimal>();
        foreach (var bucket in heatmap.Buckets)
        {
            if (ParseHex(bucket.Color) is not { } colour) continue;
            foreach (var elementId in bucket.ElementIds)
            {
                if (objectOf(elementId) is not { } id) continue;
                if (rank.TryGetValue(id, out var r) && r > bucket.To) continue;
                rank[id] = bucket.To;
                colours[id] = colour;
            }
        }
        return colours;
    }

    private static Color? ParseHex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        var s = hex.Trim().TrimStart('#');
        if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)) return null;
        return Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
    }
}
