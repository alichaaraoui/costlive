#! python3
"""
Builds the CostLive wood frame sample in the active Rhino 8 document: a modern farmhouse of about 6,000 SF, an
original design (not a copy of any built house). A two-storey gabled main house with a black standing seam roof,
a tall great room wing with picture windows and exposed glulam beams, a stone chimney, a covered front porch on
timber posts, a mudroom link and a three-car garage. Light wood frame throughout.

Layers, as the "CostLive default" layer table and the sample library rules 80-92 read them (spec 02 appendix B):
the leaf layer is the type, the parent path is the family, so "Wall::Wood Stud::Exterior Board and Batten" is a
wall of family "Wall::Wood Stud", function Exterior.

  Foundation::Concrete Stem Wall          stem walls under every exterior wall
  Foundation::Concrete Footing            continuous footings under the stem walls
  Foundation::Porch Slab                  porch slab (on grade, not floor area)
  Floor::Slab on Grade                    ground floor slabs
  Floor::Wood Framed::I-Joist Subfloor    level 2 floor framing, with the stair opening
  Wall::Wood Stud::Exterior Board and Batten
  Wall::Wood Stud::Interior Partition
  Wall::Masonry::Exterior Stone Chimney
  Structure::Wood::Column                 porch posts
  Structure::Wood::Beam                   porch beam, great room beams
  Roof::Wood Framed::Standing Seam Metal  house, wing, link and porch roofs (one element per roof plane)
  Roof::Wood Framed::Asphalt Shingle      garage roof
  Ceiling::GWB                            gypsum board ceilings
  Window, Door                            blocks; the block name is the type ("Window - Clad Wood Casement 3x6")
  Stair, Railing

Every object carries user text costlive.level. Run it with rhinocode or the ScriptEditor in a document in feet.
Pass a path as the first argument to save the file.
"""
import sys
import math
import System
import Rhino
from Rhino.Geometry import Box, Brep, Interval, Plane, Point3d, Vector3d, Transform, Polyline
from System.Drawing import Color

doc = Rhino.RhinoDoc.ActiveDoc
doc.ModelUnitSystem = Rhino.UnitSystem.Feet
TOL = doc.ModelAbsoluteTolerance

T = 0.5          # exterior wall, 2x6 studs + sheathing + siding + gypsum
PT = 0.375       # interior partition, 2x4 + gypsum both faces
F2F = 10.0       # level 1 floor to level 2 floor framing
L2 = 11.0        # level 2 finished floor
EAVE = 21.0      # main house wall top


# ---------------------------------------------------------------- helpers
def layer(path, color, transparency=0.0):
    """Index of the layer at path (parents created as needed), with a render material of the same colour."""
    idx = doc.Layers.FindByFullPath(path, -1)
    if idx >= 0:
        return idx
    parent = System.Guid.Empty
    parts = path.split("::")
    for depth in range(len(parts)):
        full = "::".join(parts[: depth + 1])
        found = doc.Layers.FindByFullPath(full, -1)
        if found < 0:
            l = Rhino.DocObjects.Layer()
            l.Name = parts[depth]
            l.Color = color
            if parent != System.Guid.Empty:
                l.ParentLayerId = parent
            found = doc.Layers.Add(l)
        parent = doc.Layers[found].Id
        idx = found
    m = Rhino.DocObjects.Material()
    m.Name = path.replace("::", " - ")
    m.DiffuseColor = color
    m.Transparency = transparency
    l = doc.Layers[idx]
    l.RenderMaterialIndex = doc.Materials.Add(m)
    doc.Layers.Modify(l, idx, True)
    return idx


def attrs(layer_idx, level, name=None):
    a = Rhino.DocObjects.ObjectAttributes()
    a.LayerIndex = layer_idx
    if level:
        a.SetUserString("costlive.level", level)
    if name:
        a.Name = name
    return a


def box(x0, y0, z0, x1, y1, z1):
    return Box(Plane.WorldXY, Interval(min(x0, x1), max(x0, x1)), Interval(min(y0, y1), max(y0, y1)),
               Interval(min(z0, z1), max(z0, z1))).ToBrep()


def cut(brep, holes):
    if not holes:
        return brep
    r = Brep.CreateBooleanDifference([brep], holes, TOL)
    return r[0] if r and len(r) == 1 else brep


def prism(profile, axis, start, length):
    """A closed solid: a closed (u, z) profile placed at axis = start and swept length ft along +axis ('x' or 'y')."""
    if axis == "x":
        pts = [Point3d(start, u, z) for u, z in profile]
        direction = Vector3d(length, 0, 0)
    else:
        pts = [Point3d(u, start, z) for u, z in profile]
        direction = Vector3d(0, length, 0)
    pts.append(pts[0])
    srf = Rhino.Geometry.Surface.CreateExtrusion(Polyline(pts).ToNurbsCurve(), direction)
    solid = srf.ToBrep().CapPlanarHoles(TOL)
    if solid.SolidOrientation == Rhino.Geometry.BrepSolidOrientation.Inward:
        solid.Flip()   # the sweep direction can leave the normals inside, which spoils boolean cuts
    return solid


def add(brep, layer_idx, level, name=None):
    if brep is None:
        raise ValueError("no geometry for " + (name or "?"))
    return doc.Objects.AddBrep(brep, attrs(layer_idx, level, name))


# ---------------------------------------------------------------- clear an earlier run
ROOTS = {"Foundation", "Floor", "Wall", "Structure", "Roof", "Ceiling", "Window", "Door", "Stair", "Railing", "Detail"}
for l in list(doc.Layers):
    if not l.IsDeleted and l.FullPath.split("::")[0] in ROOTS:
        for o in doc.Objects.FindByLayer(l) or []:
            doc.Objects.Delete(o, True)
for d in list(doc.InstanceDefinitions):
    if d is not None and not d.IsDeleted and (d.Name.startswith("Window - ") or d.Name.startswith("Door - ")):
        doc.InstanceDefinitions.Delete(d.Index, True, True)

WHITE = Color.FromArgb(244, 243, 238)
BLACK = Color.FromArgb(32, 32, 34)
WOOD = Color.FromArgb(156, 110, 68)
L_STEM = layer("Foundation::Concrete Stem Wall", Color.FromArgb(150, 150, 146))
L_FOOT = layer("Foundation::Concrete Footing", Color.FromArgb(135, 135, 130))
L_PORCHSLAB = layer("Foundation::Porch Slab", Color.FromArgb(175, 172, 165))
L_SOG = layer("Floor::Slab on Grade", Color.FromArgb(185, 183, 176))
L_JOIST = layer("Floor::Wood Framed::I-Joist Subfloor", Color.FromArgb(205, 175, 130))
L_EXT = layer("Wall::Wood Stud::Exterior Board and Batten", WHITE)
L_INT = layer("Wall::Wood Stud::Interior Partition", Color.FromArgb(236, 233, 226))
L_STONE = layer("Wall::Masonry::Exterior Stone Chimney", Color.FromArgb(142, 132, 118))
L_POST = layer("Structure::Wood::Column", WOOD)
L_BEAM = layer("Structure::Wood::Beam", WOOD)
L_METAL = layer("Roof::Wood Framed::Standing Seam Metal", BLACK)
L_SHINGLE = layer("Roof::Wood Framed::Asphalt Shingle", Color.FromArgb(58, 58, 60))
L_CEIL = layer("Ceiling::GWB", Color.FromArgb(250, 250, 248))
L_WIN = layer("Window", BLACK)
L_DOOR = layer("Door", Color.FromArgb(120, 84, 52))
L_STAIR = layer("Stair", Color.FromArgb(170, 128, 84))
L_RAIL = layer("Railing", BLACK)
L_GLASS = layer("Detail::Glass", Color.FromArgb(150, 185, 205), 0.6)   # only inside blocks, never priced on its own
L_GDOOR = layer("Detail::Garage Door Panel", Color.FromArgb(150, 108, 66))


# ---------------------------------------------------------------- window and door blocks
def block(name, width, height, depth, frame, kind, bars=0):
    """kind 'window': frame on four sides + glass; 'glass door': frame on three sides + glass;
    'door' / 'garage': frame on three sides + solid leaf. bars = vertical muntins. Width along X, depth along Y."""
    is_window = kind == "window"
    bottom = frame if is_window else 0.0
    opening = box(frame, -1, bottom if is_window else -1, width - frame, depth + 1, height - frame)
    parts = [cut(box(0, 0, 0, width, depth, height), [opening])]
    frame_layer = L_DOOR if kind in ("door",) else L_WIN
    part_attrs = [attrs(frame_layer, None)]
    infill = box(frame, depth / 2 - 0.04, bottom, width - frame, depth / 2 + 0.04, height - frame)
    parts.append(infill)
    infill_layer = {"window": L_GLASS, "glass door": L_GLASS, "door": L_DOOR, "garage": L_GDOOR}[kind]
    part_attrs.append(attrs(infill_layer, None))
    for k in range(1, bars + 1):
        x = width * k / (bars + 1)
        parts.append(box(x - 0.06, depth / 2 - 0.1, bottom, x + 0.06, depth / 2 + 0.1, height - frame))
        part_attrs.append(attrs(L_WIN, None))
    return doc.InstanceDefinitions.Add(name, "CostLive sample", Point3d.Origin, parts, part_attrs)


DEFS = {
    "case36": (block("Window - Clad Wood Casement 3x6", 3.0, 6.0, 0.35, 0.22, "window", 0), 3.0, 6.0),
    "case37": (block("Window - Clad Wood Casement 3x7", 3.0, 7.0, 0.35, 0.22, "window", 0), 3.0, 7.0),
    "dbl65": (block("Window - Clad Wood Double Casement 6x5", 6.0, 5.0, 0.35, 0.22, "window", 1), 6.0, 5.0),
    "pic612": (block("Window - Picture Fixed 6x12", 6.0, 12.0, 0.35, 0.25, "window", 1), 6.0, 12.0),
    "entry": (block("Door - Wood Entry Pivot 4x9", 4.0, 9.0, 0.45, 0.25, "door"), 4.0, 9.0),
    "slide12": (block("Door - Sliding Glass 12x9", 12.0, 9.0, 0.45, 0.25, "glass door", 2), 12.0, 9.0),
    "slide16": (block("Door - Sliding Glass 16x9", 16.0, 9.0, 0.45, 0.25, "glass door", 3), 16.0, 9.0),
    "garage": (block("Door - Garage Sectional 9x8", 9.0, 8.0, 0.4, 0.3, "garage"), 9.0, 8.0),
    "mud": (block("Door - Exterior Half Lite 3x7", 3.0, 7.0, 0.4, 0.2, "glass door"), 3.0, 7.0),
    "int": (block("Door - Interior Panel 2.8x7", 2.8, 7.0, 0.3, 0.15, "door"), 2.8, 7.0),
}


def place(key, level, x, y, z, along_y=False):
    """A block whose width runs along +X (or +Y when along_y), centred in the wall thickness at (x, y)."""
    definition, _, _ = DEFS[key]
    layer_idx = L_DOOR if key in ("entry", "slide12", "slide16", "garage", "mud", "int") else L_WIN
    xf = Transform.Translation(Vector3d(x, y, z))
    if along_y:
        xf = xf * Transform.Rotation(math.pi / 2, Vector3d.ZAxis, Point3d.Origin)
    doc.Objects.AddInstanceObject(definition, xf, attrs(layer_idx, level))


def wall_x(x0, x1, y_outer, inward, z0, z1, openings, level, layer_idx=None, thick=T, name="Exterior wall"):
    """A wall running along X; its outer face at y_outer, thickness toward inward (+1 / -1).
    openings: (key, x_start, sill) blocks cut and placed."""
    y_in = y_outer + inward * thick
    holes = []
    for key, xs, sill in openings:
        _, w, h = DEFS[key]
        holes.append(box(xs, y_outer - inward, z0 + sill, xs + w, y_in + inward, z0 + sill + h))
    add(cut(box(x0, y_outer, z0, x1, y_in, z1), holes), layer_idx if layer_idx is not None else L_EXT, level, name)
    for key, xs, sill in openings:
        d = 0.35 if key.startswith(("case", "dbl", "pic")) else (0.3 if key == "int" else 0.45 if key != "garage" else 0.4)
        yc = (y_outer + y_in) / 2 - d / 2
        place(key, level, xs, yc, z0 + sill)


def wall_y(y0, y1, x_outer, inward, z0, z1, openings, level, layer_idx=None, thick=T, name="Exterior wall"):
    """A wall running along Y; outer face at x_outer, thickness toward inward. openings: (key, y_start, sill)."""
    x_in = x_outer + inward * thick
    holes = []
    for key, ys, sill in openings:
        _, w, h = DEFS[key]
        holes.append(box(x_outer - inward, ys, z0 + sill, x_in + inward, ys + w, z0 + sill + h))
    add(cut(box(x_outer, y0, z0, x_in, y1, z1), holes), layer_idx if layer_idx is not None else L_EXT, level, name)
    for key, ys, sill in openings:
        d = 0.35 if key.startswith(("case", "dbl", "pic")) else (0.3 if key == "int" else 0.45 if key != "garage" else 0.4)
        xc = (x_outer + x_in) / 2 + d / 2   # rotated 90 degrees: block depth runs along -X
        place(key, level, xc, ys, z0 + sill, along_y=True)


def gable_wall_x_end(x_outer, inward, y0, y1, z0, z_eave, z_ridge, openings, level, layer_idx=L_EXT):
    """A gable end wall in a plane x = const (ridge along X): pentagon profile in (y, z), with openings (key, y, sill)."""
    ym = (y0 + y1) / 2
    profile = [(y0, z0), (y1, z0), (y1, z_eave), (ym, z_ridge), (y0, z_eave)]
    start = x_outer if inward > 0 else x_outer - T
    solid = prism(profile, "x", start, T)
    x_in = x_outer + inward * T
    holes = []
    for key, ys, sill in openings:
        _, w, h = DEFS[key]
        holes.append(box(x_outer - inward, ys, z0 + sill, x_in + inward, ys + w, z0 + sill + h))
    add(cut(solid, holes), layer_idx, level, "Gable wall")
    for key, ys, sill in openings:
        place(key, level, (x_outer + x_in) / 2 + 0.175, ys, z0 + sill, along_y=True)


def gable_wall_y_end(y_outer, inward, x0, x1, z0, z_eave, z_ridge, openings, level):
    """A gable end wall in a plane y = const (ridge along Y): pentagon profile in (x, z), openings (key, x, sill)."""
    xm = (x0 + x1) / 2
    profile = [(x0, z0), (x1, z0), (x1, z_eave), (xm, z_ridge), (x0, z_eave)]
    start = y_outer if inward > 0 else y_outer - T
    solid = prism(profile, "y", start, T)
    y_in = y_outer + inward * T
    holes = []
    for key, xs, sill in openings:
        _, w, h = DEFS[key]
        holes.append(box(xs, y_outer - inward, z0 + sill, xs + w, y_in + inward, z0 + sill + h))
    add(cut(solid, holes), L_EXT, level, "Gable wall")
    for key, xs, sill in openings:
        place(key, level, xs, (y_outer + y_in) / 2 - 0.175, z0 + sill)


def gable_roof_along_x(x0, x1, y0, y1, z_eave, pitch, layer_idx, level, overhang=1.5, thick=0.85):
    """Two roof planes, ridge along X over y0..y1, underside through the outer wall tops; one element per plane."""
    half = (y1 - y0) / 2
    ridge = z_eave + half * pitch
    tv = thick * math.sqrt(1 + pitch * pitch)
    ym = y0 + half
    south = [(y0 - overhang, z_eave - overhang * pitch), (ym, ridge), (ym, ridge + tv), (y0 - overhang, z_eave - overhang * pitch + tv)]
    north = [(y1 + overhang, z_eave - overhang * pitch), (ym, ridge), (ym, ridge + tv), (y1 + overhang, z_eave - overhang * pitch + tv)]
    add(prism(south, "x", x0, x1 - x0), layer_idx, level, "Roof plane")
    add(prism(north, "x", x0, x1 - x0), layer_idx, level, "Roof plane")
    return ridge


def gable_roof_along_y(y0, y1, x0, x1, z_eave, pitch, layer_idx, level, overhang=1.5, thick=0.85):
    half = (x1 - x0) / 2
    ridge = z_eave + half * pitch
    tv = thick * math.sqrt(1 + pitch * pitch)
    xm = x0 + half
    west = [(x0 - overhang, z_eave - overhang * pitch), (xm, ridge), (xm, ridge + tv), (x0 - overhang, z_eave - overhang * pitch + tv)]
    east = [(x1 + overhang, z_eave - overhang * pitch), (xm, ridge), (xm, ridge + tv), (x1 + overhang, z_eave - overhang * pitch + tv)]
    add(prism(west, "y", y0, y1 - y0), layer_idx, level, "Roof plane")
    add(prism(east, "y", y0, y1 - y0), layer_idx, level, "Roof plane")
    return ridge


def foundation(x0, y0, x1, y1, sides="nsew"):
    """Stem walls and footings under the perimeter of a rectangle (sides: n s e w)."""
    runs = {"s": (x0, y0, x1, y0 + T), "n": (x0, y1 - T, x1, y1), "w": (x0, y0, x0 + T, y1), "e": (x1 - T, y0, x1, y1)}
    for s in sides:
        a, b, c, d = runs[s]
        add(box(a, b, -3.0, c, d, 0.0), L_STEM, "Level 1", "Stem wall")
        add(box(a - 0.75, b - 0.75, -4.0, c + 0.75, d + 0.75, -3.0) if s in "ns" else
            box(a - 0.75, b + 0.75 if b > y0 else b - 0.75, -4.0, c + 0.75, d - 0.75 if d < y1 else d + 0.75, -3.0),
            L_FOOT, "Level 1", "Footing")


def ceiling(x0, y0, x1, y1, z, level):
    c = Polyline([Point3d(x0, y0, z), Point3d(x1, y0, z), Point3d(x1, y1, z), Point3d(x0, y1, z), Point3d(x0, y0, z)])
    add(Brep.CreatePlanarBreps(c.ToNurbsCurve(), TOL)[0], L_CEIL, level, "Ceiling")


# ================================================================ main house: 80 x 30, two storeys, 12:12
MX0, MX1, MY0, MY1 = 0.0, 80.0, 0.0, 30.0
foundation(MX0, MY0, MX1, MY1)
add(box(MX0, MY0, -0.33, MX1, MY1, 0.0), L_SOG, "Level 1", "Slab on grade, house")
STAIR = (34.0, 25.0, 48.0, 29.5)
add(cut(box(MX0 + T, MY0 + T, F2F, MX1 - T, MY1 - T, L2),
        [box(STAIR[0], STAIR[1], F2F - 1, STAIR[2], STAIR[3], L2 + 1)]), L_JOIST, "Level 2", "Level 2 floor framing")

# level 1 exterior walls (the porch shelters x 30..78 of the south face)
wall_x(MX0, MX1, MY0, +1, 0.0, F2F, [("case37", 34, 2.0), ("case37", 40, 2.0), ("entry", 50, 0.0),
                                      ("case37", 58, 2.0), ("case37", 64, 2.0), ("case37", 70, 2.0)], "Level 1")
wall_x(MX0, MX1, MY1, -1, 0.0, F2F, [("dbl65", 6, 3.5), ("dbl65", 16, 3.5), ("dbl65", 26, 3.5),
                                      ("slide12", 50, 0.0), ("case37", 66, 2.0), ("case37", 72, 2.0)], "Level 1")
wall_y(MY0 + T, MY1 - T, MX0, +1, 0.0, F2F, [("case37", 6, 2.0), ("case37", 21, 2.0)], "Level 1")
wall_y(MY0 + T, MY1 - T, MX1, -1, 0.0, F2F, [("case37", 3, 2.0), ("mud", 13.5, 0.0)], "Level 1")
# level 2 exterior walls up to the eave, gable ends to the ridge
L2_S = [("case36", x, 2.5) for x in (6, 14, 22, 34, 40, 50.5, 58, 64, 72)]
L2_N = [("case36", x, 2.5) for x in (8, 18, 28, 40, 52, 62, 72)]
wall_x(MX0 + T, MX1 - T, MY0, +1, F2F, EAVE, L2_S, "Level 2")
wall_x(MX0 + T, MX1 - T, MY1, -1, F2F, EAVE, L2_N, "Level 2")
gable_wall_x_end(MX0, +1, MY0, MY1, F2F, EAVE, EAVE + 15.0, [("case36", 6, 2.5), ("case36", 21, 2.5), ("case36", 13.5, 13.0)], "Level 2")
gable_wall_x_end(MX1, -1, MY0, MY1, F2F, EAVE, EAVE + 15.0, [("case36", 6, 2.5), ("case36", 21, 2.5), ("case36", 13.5, 13.0)], "Level 2")
gable_roof_along_x(MX0 - 1.0, MX1 + 1.0, MY0, MY1, EAVE, 1.0, L_METAL, "Roof")

# level 1 interior: office, powder room, pantry, stair wall
wall_y(MY0 + T, 14.0, 66.0, +1, 0.0, 9.9, [("int", 9.0, 0.0)], "Level 1", L_INT, PT, "Office wall")
wall_x(66.0, MX1 - T, 14.0, +1, 0.0, 9.9, [], "Level 1", L_INT, PT, "Office wall")
wall_y(20.0, MY1 - T, 8.0, +1, 0.0, 9.9, [], "Level 1", L_INT, PT, "Powder room wall")
wall_x(MX0 + T, 8.0, 20.0, +1, 0.0, 9.9, [("int", 2.0, 0.0)], "Level 1", L_INT, PT, "Powder room wall")
wall_y(20.0, MY1 - T, 58.0, +1, 0.0, 9.9, [("int", 1.0, 0.0)], "Level 1", L_INT, PT, "Pantry wall")
wall_x(STAIR[0], STAIR[2], 24.6, +1, 0.0, 9.9, [], "Level 1", L_INT, PT, "Stair wall")
ceiling(MX0 + T, MY0 + T, MX1 - T, MY1 - T, 9.9, "Level 1")

# level 2 interior: corridor y 12..16, four bedrooms, stair landing
wall_x(MX0 + T, MX1 - T, 12.0, +1, L2, 20.9, [("int", x, 0.0) for x in (8.0, 28.0, 50.0, 70.0)], "Level 2", L_INT, PT, "Corridor wall")
wall_x(MX0 + T, STAIR[0] - 4, 16.0, +1, L2, 20.9, [("int", x, 0.0) for x in (6.0, 20.0)], "Level 2", L_INT, PT, "Corridor wall")
wall_x(STAIR[2] + 2, MX1 - T, 16.0, +1, L2, 20.9, [("int", x, 0.0) for x in (54.0, 70.0)], "Level 2", L_INT, PT, "Corridor wall")
for x in (20.0, 40.0, 60.0):
    wall_y(MY0 + T, 12.0, x, +1, L2, 20.9, [], "Level 2", L_INT, PT, "Bedroom wall")
for x in (16.0, 30.0, 48.0, 64.0):
    wall_y(16.4, MY1 - T, x, +1, L2, 20.9, [], "Level 2", L_INT, PT, "Bedroom wall")
ceiling(MX0 + T, MY0 + T, MX1 - T, MY1 - T, 20.9, "Level 2")

# stair: one straight run of 17 risers along the north wall, with a guard rail at the level 2 opening
risers, rise, tread = 17, L2 / 17.0, 10.0 / 12.0
pts = [(STAIR[0], 0.0)]
for k in range(risers):
    pts.append((STAIR[0] + k * tread, (k + 1) * rise))
    pts.append((STAIR[0] + (k + 1) * tread, (k + 1) * rise))
pts.append((STAIR[0] + risers * tread, (risers - 1) * rise - 0.8))
pts.append((STAIR[0] + 0.8, -0.0))
add(prism(pts, "y", STAIR[1] + 0.5, 3.75), L_STAIR, "Level 1", "Main stair")
add(box(STAIR[0], STAIR[1] - 0.08, L2, STAIR[2], STAIR[1] + 0.08, L2 + 3.5), L_RAIL, "Level 2", "Guard rail")

# ================================================================ great room wing: 26 x 40, eave 12, 10:12
WX0, WX1, WY0, WY1 = 0.0, 26.0, -40.0, 0.0
W_EAVE, W_PITCH = 12.0, 10.0 / 12.0
foundation(WX0, WY0, WX1, WY1, "swe")
add(box(WX0, WY0, -0.33, WX1, WY1, 0.0), L_SOG, "Level 1", "Slab on grade, great room")
wall_y(WY0 + T, WY1, WX0, +1, 0.0, W_EAVE, [("dbl65", -36.0, 3.5), ("dbl65", -10.0, 3.5)], "Level 1")
wall_y(WY0 + T, WY1, WX1, -1, 0.0, W_EAVE, [("slide16", -30.0, 0.0), ("case37", -9.0, 2.0)], "Level 1")
w_ridge = W_EAVE + 13.0 * W_PITCH
gable_wall_y_end(WY0, +1, WX0, WX1, 0.0, W_EAVE, w_ridge, [("pic612", 3.5, 1.0), ("pic612", 10.0, 1.0), ("pic612", 16.5, 1.0)], "Level 1")
gable_roof_along_y(WY0 - 1.0, WY1, WX0, WX1, W_EAVE, W_PITCH, L_METAL, "Roof")
for y in (-35.0, -27.0, -19.0, -11.0, -3.0):
    add(box(WX0 + T, y - 0.29, W_EAVE - 1.0, WX1 - T, y + 0.29, W_EAVE + 0.25), L_BEAM, "Level 1", "Exposed glulam tie")
# stone chimney on the west wall, through the roof
add(box(-4.0, -23.0, 0.0, 0.0, -16.0, w_ridge + 4.0), L_STONE, "Level 1", "Stone chimney")
add(box(-4.5, -23.5, -4.0, 0.5, -15.5, 0.0), L_FOOT, "Level 1", "Chimney footing")

# ================================================================ covered front porch: x 30..78, 8 ft deep
PX0, PX1, PY0 = 30.0, 78.0, -8.0
add(box(PX0, PY0, -0.5, PX1, 0.0, -0.1), L_PORCHSLAB, "Level 1", "Porch slab")
for x in (30.0, 42.0, 54.0, 66.0, 77.33):
    add(box(x, PY0 + 0.25, -0.1, x + 0.67, PY0 + 0.92, 8.6), L_POST, "Level 1", "Porch post 8x8")
add(box(PX0 - 0.5, PY0 + 0.17, 8.6, PX1 + 0.5, PY0 + 1.0, 9.85), L_BEAM, "Level 1", "Porch glulam beam")
p_pitch = 3.0 / 12.0
p_top = 9.85 + (PY0 + 1.0 - PY0 + 1.0) * 0.0
porch = [(0.0, F2F + 0.6), (PY0 - 1.0, F2F + 0.6 - 9.0 * p_pitch), (PY0 - 1.0, F2F + 0.6 - 9.0 * p_pitch + 0.5), (0.0, F2F + 1.1)]
add(prism(porch, "x", PX0 - 1.0, PX1 - PX0 + 2.0), L_METAL, "Roof", "Porch roof")

# ================================================================ mudroom link: x 80..94, y 8..22, eave 9, 12:12
foundation(80.0, 8.0, 94.0, 22.0, "ns")
add(box(80.0, 8.0, -0.33, 94.0, 22.0, 0.0), L_SOG, "Level 1", "Slab on grade, mudroom")
wall_x(80.0, 94.0, 8.0, +1, 0.0, 9.0, [("mud", 85.5, 0.0)], "Level 1", name="Mudroom wall")
wall_x(80.0, 94.0, 22.0, -1, 0.0, 9.0, [("case36", 85.5, 2.5)], "Level 1", name="Mudroom wall")
gable_roof_along_x(80.0, 94.0, 8.0, 22.0, 9.0, 1.0, L_METAL, "Roof", overhang=1.0)
ceiling(80.0, 8.0 + T, 94.0, 22.0 - T, 8.9, "Level 1")

# ================================================================ three-car garage: x 94..128, y 2..26, eave 10, 8:12
GX0, GX1, GY0, GY1 = 94.0, 128.0, 2.0, 26.0
foundation(GX0, GY0, GX1, GY1)
add(box(GX0, GY0, -0.33, GX1, GY1, 0.0), L_SOG, "Level 1", "Slab on grade, garage")
wall_x(GX0, GX1, GY0, +1, 0.0, 10.0, [("garage", 97.0, 0.0), ("garage", 107.5, 0.0), ("garage", 118.0, 0.0)], "Level 1")
wall_x(GX0, GX1, GY1, -1, 0.0, 10.0, [("dbl65", 108.0, 3.5)], "Level 1")
g_ridge = 10.0 + 12.0 * (8.0 / 12.0)
gable_wall_x_end(GX0, +1, GY0 + T, GY1 - T, 0.0, 10.0, g_ridge, [("int", 16.0, 0.0)], "Level 1")
gable_wall_x_end(GX1, -1, GY0 + T, GY1 - T, 0.0, 10.0, g_ridge, [("case36", 12.5, 2.5)], "Level 1")
gable_roof_along_x(GX0 - 1.0, GX1 + 1.0, GY0, GY1, 10.0, 8.0 / 12.0, L_SHINGLE, "Roof")
ceiling(GX0 + T, GY0 + T, GX1 - T, GY1 - T, 9.9, "Level 1")

doc.Views.Redraw()
if len(sys.argv) > 1:
    doc.SaveAs(sys.argv[1])
print("sample farmhouse built:", len(list(doc.Objects)), "objects")
