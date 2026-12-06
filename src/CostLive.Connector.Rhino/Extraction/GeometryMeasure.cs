using CostLive.Connector.Core.Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace CostLive.Connector.Rhino.Extraction;

/// <summary>Plain numbers measured from one object's geometry, in feet (spec 11 §5).</summary>
public sealed record Measured(
    double SurfaceAreaSf,
    double VolumeCf,
    bool IsClosedSolid,
    double MinSideFt,
    double LongestSideFt,
    BoundingBox BoxFt,
    double WidthFt,
    double HeightFt);

/// <summary>
/// Geometry → numbers (spec 11 §5). Breps, extrusions, SubDs (as their Brep), meshes and block instances;
/// everything is converted to feet with the document's <see cref="UnitScale"/> before it leaves this class.
/// Rhino thread only.
/// </summary>
public static class GeometryMeasure
{
    /// <summary>Whether this object is something the connector sends (spec 11 §4.1).</summary>
    public static bool IsSendable(RhinoObject obj) => obj.ObjectType switch
    {
        ObjectType.Brep or ObjectType.Extrusion or ObjectType.SubD or ObjectType.Surface or ObjectType.InstanceReference => true,
        ObjectType.Mesh => obj.Geometry is Mesh { IsClosed: true },
        _ => false,
    };

    /// <summary>The object as a Brep, or null for meshes and blocks.</summary>
    public static Brep? AsBrep(GeometryBase? geometry) => geometry switch
    {
        Brep b => b,
        Extrusion e => e.ToBrep(splitKinkyFaces: true),
        SubD s => s.ToBrep(SubDToBrepOptions.Default),
        Surface s => s.ToBrep(),
        _ => null,
    };

    /// <summary>Area, volume and boxes in feet. Null when the geometry cannot be measured.</summary>
    public static Measured? Measure(RhinoObject obj, UnitScale scale)
    {
        if (obj is InstanceObject block) return MeasureBlock(block, scale);

        var geometry = obj.Geometry;
        double area, volume;
        bool closed;
        Plane? facePlane = null;
        switch (geometry)
        {
            case Mesh mesh:
                area = AreaMassProperties.Compute(mesh)?.Area ?? 0;
                closed = mesh.IsClosed;
                volume = closed ? Math.Abs(VolumeMassProperties.Compute(mesh)?.Volume ?? 0) : 0;
                break;
            default:
                var brep = AsBrep(geometry);
                if (brep is null) return null;
                area = AreaMassProperties.Compute(brep)?.Area ?? 0;
                closed = brep.IsSolid;
                volume = closed ? Math.Abs(VolumeMassProperties.Compute(brep)?.Volume ?? 0) : 0;
                facePlane = LargestPlanarFace(brep);
                break;
        }

        var (minSide, longest) = OrientedSides(geometry, facePlane);
        var box = geometry.GetBoundingBox(accurate: true);
        return new Measured(
            scale.ToSquareFeet(area),
            scale.ToCubicFeet(volume),
            closed,
            scale.ToFeet(minSide),
            scale.ToFeet(longest),
            ToFeet(box, scale),
            scale.ToFeet(Math.Max(box.Diagonal.X, box.Diagonal.Y)),
            scale.ToFeet(box.Diagonal.Z));
    }

    /// <summary>
    /// Mass geometry for <see cref="MassDecomposer"/> (spec 11 §6): plane sections, faces of a render mesh, volume,
    /// all in feet. Null when the object is not a closed Brep-like solid or closed mesh.
    /// </summary>
    public static MassGeometry? MassGeometry(RhinoObject obj, UnitScale scale, double tolerance)
    {
        var geometry = obj.Geometry;
        Mesh? mesh;
        Func<double, double> sectionAt;
        double volume;

        if (geometry is Mesh m)
        {
            if (!m.IsClosed) return null;
            mesh = m;
            volume = Math.Abs(VolumeMassProperties.Compute(m)?.Volume ?? 0);
            sectionAt = zFt => MeshSectionArea(m, zFt / scale.Length, tolerance) * scale.Area;
        }
        else
        {
            var brep = AsBrep(geometry);
            if (brep is null || !brep.IsSolid) return null;
            var meshes = Mesh.CreateFromBrep(brep, MeshingParameters.Default);
            if (meshes is null || meshes.Length == 0) return null;
            mesh = new Mesh();
            foreach (var part in meshes) mesh.Append(part);
            volume = Math.Abs(VolumeMassProperties.Compute(brep)?.Volume ?? 0);
            sectionAt = zFt => BrepSectionArea(brep, zFt / scale.Length, tolerance) * scale.Area;
        }

        var box = geometry.GetBoundingBox(accurate: true);
        return new MassGeometry(scale.ToFeet(box.Min.Z), scale.ToFeet(box.Max.Z), sectionAt, Faces(mesh, scale), scale.ToCubicFeet(volume));
    }

    /// <summary>Area of the horizontal section of a Brep at height <paramref name="z"/> (model units); holes subtract.</summary>
    private static double BrepSectionArea(Brep brep, double z, double tolerance)
    {
        var plane = new Plane(new Point3d(0, 0, z), Vector3d.ZAxis);
        if (!Intersection.BrepPlane(brep, plane, tolerance, out var curves, out _) || curves is null || curves.Length == 0)
            return 0;
        return PlanarArea(curves, tolerance);
    }

    private static double MeshSectionArea(Mesh mesh, double z, double tolerance)
    {
        var plane = new Plane(new Point3d(0, 0, z), Vector3d.ZAxis);
        var polylines = Intersection.MeshPlane(mesh, plane);
        if (polylines is null || polylines.Length == 0) return 0;
        return PlanarArea(polylines.Select(p => (Curve)p.ToNurbsCurve()).ToArray(), tolerance);
    }

    /// <summary>Area enclosed by section curves: planar Breps from the joined curves, so courtyards are holes.</summary>
    private static double PlanarArea(Curve[] curves, double tolerance)
    {
        var joined = Curve.JoinCurves(curves, tolerance * 2).Where(c => c.IsClosed).ToArray();
        if (joined.Length == 0) return 0;
        var regions = Brep.CreatePlanarBreps(joined, tolerance);
        return regions?.Sum(r => AreaMassProperties.Compute(r)?.Area ?? 0) ?? 0;
    }

    /// <summary>One <see cref="MassFace"/> per mesh face (quads split in two), area in SF, unit normal z.</summary>
    private static IReadOnlyList<MassFace> Faces(Mesh mesh, UnitScale scale)
    {
        var faces = new List<MassFace>(mesh.Faces.Count * 2);
        foreach (var f in mesh.Faces)
        {
            AddTriangle(mesh.Vertices[f.A], mesh.Vertices[f.B], mesh.Vertices[f.C]);
            if (f.IsQuad) AddTriangle(mesh.Vertices[f.A], mesh.Vertices[f.C], mesh.Vertices[f.D]);
        }
        return faces;

        void AddTriangle(Point3f a, Point3f b, Point3f c)
        {
            var cross = Vector3d.CrossProduct(new Vector3d(b - a), new Vector3d(c - a));
            var length = cross.Length;
            if (length <= 0) return;
            faces.Add(new MassFace(scale.ToSquareFeet(length / 2), cross.Z / length));
        }
    }

    private static Measured MeasureBlock(InstanceObject block, UnitScale scale)
    {
        var box = block.Geometry.GetBoundingBox(accurate: true);
        var d = box.Diagonal;
        return new Measured(0, 0, false, scale.ToFeet(Math.Min(d.X, Math.Min(d.Y, d.Z))),
            scale.ToFeet(Math.Max(d.X, Math.Max(d.Y, d.Z))), ToFeet(box, scale),
            scale.ToFeet(Math.Max(d.X, d.Y)), scale.ToFeet(d.Z));
    }

    /// <summary>
    /// Smallest and longest side of the tighter of two boxes: world-aligned, and aligned to the largest planar face
    /// (its normal is the thickness of a wall or slab drawn at any angle). Stands in for the minimum oriented box.
    /// </summary>
    private static (double MinSide, double Longest) OrientedSides(GeometryBase geometry, Plane? facePlane)
    {
        var world = geometry.GetBoundingBox(accurate: true).Diagonal;
        var best = world;
        if (facePlane is { } plane)
        {
            var local = geometry.GetBoundingBox(plane).Diagonal;
            if (local.X * local.Y * local.Z < best.X * best.Y * best.Z) best = local;
        }
        return (Math.Min(best.X, Math.Min(best.Y, best.Z)), Math.Max(best.X, Math.Max(best.Y, best.Z)));
    }

    private static Plane? LargestPlanarFace(Brep brep)
    {
        Plane? best = null;
        var bestArea = 0.0;
        foreach (var face in brep.Faces)
        {
            if (!face.TryGetPlane(out var plane, 1e-6)) continue;
            using var trimmed = face.DuplicateFace(duplicateMeshes: false);   // trims count, unlike the bare surface
            var area = AreaMassProperties.Compute(trimmed)?.Area ?? 0;
            if (area > bestArea) { bestArea = area; best = plane; }
        }
        return best;
    }

    private static BoundingBox ToFeet(BoundingBox box, UnitScale scale) =>
        new(box.Min.X * scale.Length, box.Min.Y * scale.Length, box.Min.Z * scale.Length,
            box.Max.X * scale.Length, box.Max.Y * scale.Length, box.Max.Z * scale.Length);
}
