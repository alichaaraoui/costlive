#! python3
"""
Builds the CostLive sample building in the active Rhino 8 document: a 4-storey office, 120 x 72 ft, 13 ft floor to
floor, modelled element by element on layers the "CostLive default" layer table classifies (spec 11 §4.2).

  Foundation::Footings      pad footings under every column, strip footing under the perimeter
  Floor::Slab on Grade      level 1 slab (the type name "Slab on Grade" picks the slab-on-grade rate)
  Floor::Concrete Deck      levels 2-4, with the stair and lift openings cut out
  Roof::TPO Membrane on Deck    the roof: deck, insulation and membrane as one element (so it is not floor area)
  Structure::Steel::Column  one column per grid point per storey (24 ft grid)
  Structure::Steel::Beam    girders on every grid line at every suspended level
                            (the parent path is the family, so the library's "family contains Steel" rules price them)
  Wall::Exterior Brick      brick end walls and ground floor podium, with window and door openings cut out
  Wall::Exterior Parapet    roof parapet
  Wall::Interior Core       concrete core around the stair, lifts and restrooms
  Wall::Interior Partition  office partitions
  Curtain Wall::Glazing     5 ft glass modules on the long facades, levels 2-4
  Window                    window blocks in the brick openings
  Door                      door blocks (storefront entrance, core doors, office doors)
  Stair                     two flights and a landing per storey
  Railing                   stair handrails
  Ceiling::Acoustic         suspended ceiling on every level
  Roof::Membrane            roof membrane and the rooftop plant room roof

Every object carries user text costlive.level. Run it with rhinocode or the ScriptEditor, in a document in feet.
Writes nothing outside the document; pass a path as the first argument to save the file.
"""
import sys
import System
import Rhino
from Rhino.Geometry import Box, Brep, Interval, Plane, Point3d, Vector3d, Transform, Polyline
from System.Drawing import Color

doc = Rhino.RhinoDoc.ActiveDoc
doc.ModelUnitSystem = Rhino.UnitSystem.Feet
TOL = doc.ModelAbsoluteTolerance

# ---- building dimensions (ft) ----
BAYS_X, BAYS_Y, BAY = 5, 3, 24.0
LEN_X, LEN_Y = BAYS_X * BAY, BAYS_Y * BAY          # 120 x 72
STOREYS, F2F = 4, 13.0
SLAB_T, WALL_T, PART_T, CORE_T = 0.67, 1.0, 0.42, 0.83
COL = 1.25
LEVELS = ["Level %d" % (i + 1) for i in range(STOREYS)] + ["Roof"]

# stair + core in the middle bay of the north side
CORE = (48.0, 48.0, 72.0, 72.0)    # x0, y0, x1, y1 (inside the exterior wall)
STAIR = (49.0, 58.0, 59.0, 71.0)   # stair shaft opening
LIFT = (61.0, 63.0, 71.0, 71.0)    # two lifts


def layer(path, color, material=None, transparency=0.0):
    """Index of the layer at path (created with its parents); gives it a render material."""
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
    m.Name = material or path.split("::")[-1]
    m.DiffuseColor = color
    m.Transparency = transparency
    if transparency > 0:
        m.Reflectivity = 0.3
    mi = doc.Materials.Add(m)
    l = doc.Layers[idx]
    l.RenderMaterialIndex = mi
    doc.Layers.Modify(l, idx, True)
    return idx


def attrs(layer_idx, level, name=None):
    a = Rhino.DocObjects.ObjectAttributes()
    a.LayerIndex = layer_idx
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


def extrude_x(points, width):
    """A closed solid: the closed polyline (in a plane x = const) swept width ft along +X."""
    curve = Polyline(points).ToNurbsCurve()
    srf = Rhino.Geometry.Surface.CreateExtrusion(curve, Vector3d(width, 0, 0))
    solid = srf.ToBrep().CapPlanarHoles(TOL)
    if solid.SolidOrientation == Rhino.Geometry.BrepSolidOrientation.Inward:
        solid.Flip()   # the sweep direction can leave the normals inside, which spoils boolean cuts
    return solid


def add(brep, layer_idx, level, name=None):
    return doc.Objects.AddBrep(brep, attrs(layer_idx, level, name))


# ---- clear what an earlier run left ----
ROOTS = {"Structure", "Foundation", "Slab", "Floor", "Column", "Beam", "Wall", "Curtain Wall", "Window", "Door", "Stair", "Railing",
         "Ceiling", "Roof"}
for l in list(doc.Layers):
    if not l.IsDeleted and l.FullPath.split("::")[0] in ROOTS:
        for o in doc.Objects.FindByLayer(l) or []:
            doc.Objects.Delete(o, True)
for name in ["Window - Punched 5x7", "Door - Storefront Double 6x8", "Door - Single Flush 3x7"]:
    d = doc.InstanceDefinitions.Find(name)
    if d is not None:
        doc.InstanceDefinitions.Delete(d.Index, True, True)

L_FOOT = layer("Foundation::Footings", Color.FromArgb(150, 150, 145), "Concrete - Footing")
L_SOG = layer("Floor::Slab on Grade", Color.FromArgb(185, 185, 180), "Concrete - Slab on grade")
L_FLOOR = layer("Floor::Concrete Deck", Color.FromArgb(200, 200, 195), "Concrete - Composite deck")
L_COL = layer("Structure::Steel::Column", Color.FromArgb(70, 90, 120), "Steel - Column")
L_BEAM = layer("Structure::Steel::Beam", Color.FromArgb(90, 110, 140), "Steel - Beam")
L_BRICK = layer("Wall::Exterior Brick", Color.FromArgb(160, 82, 60), "Brick - Running bond")
L_PARA = layer("Wall::Exterior Parapet", Color.FromArgb(150, 78, 58), "Brick - Parapet")
L_CORE = layer("Wall::Interior Core", Color.FromArgb(175, 175, 170), "Concrete - Core wall")
L_PART = layer("Wall::Interior Partition", Color.FromArgb(235, 232, 225), "Gypsum - Partition")
L_GLASS = layer("Curtain Wall::Glazing", Color.FromArgb(120, 170, 200), "Glass - Curtain wall", 0.55)
L_WIN = layer("Window", Color.FromArgb(60, 60, 65), "Aluminium - Window")
L_DOOR = layer("Door", Color.FromArgb(110, 80, 55), "Wood - Door")
L_STAIR = layer("Stair", Color.FromArgb(140, 140, 140), "Concrete - Stair")
L_RAIL = layer("Railing", Color.FromArgb(40, 40, 40), "Steel - Handrail")
L_CEIL = layer("Ceiling::Acoustic", Color.FromArgb(245, 245, 240), "ACT - Ceiling")
L_ROOF = layer("Roof::TPO Membrane on Deck", Color.FromArgb(80, 85, 90), "TPO - Roof membrane")


def z_of(i):
    return i * F2F


# ---- foundations ----
for ix in range(BAYS_X + 1):
    for iy in range(BAYS_Y + 1):
        x, y = ix * BAY, iy * BAY
        add(box(x - 3, y - 3, -3.0, x + 3, y + 3, -1.0), L_FOOT, "Level 1", "Pad footing %s%d" % ("ABCDEF"[ix], iy + 1))
for (x0, y0, x1, y1) in [(-1, -1, LEN_X + 1, 1), (-1, LEN_Y - 1, LEN_X + 1, LEN_Y + 1), (-1, 1, 1, LEN_Y - 1),
                         (LEN_X - 1, 1, LEN_X + 1, LEN_Y - 1)]:
    add(box(x0, y0, -2.0, x1, y1, 0.0), L_FOOT, "Level 1", "Strip footing")

# ---- slabs ----
add(box(0, 0, -SLAB_T, LEN_X, LEN_Y, 0), L_SOG, "Level 1", "Slab on grade")
shaft_holes = lambda z: [box(STAIR[0], STAIR[1], z - 1, STAIR[2], STAIR[3], z + 1),
                         box(LIFT[0], LIFT[1], z - 1, LIFT[2], LIFT[3], z + 1)]
for i in range(1, STOREYS):
    z = z_of(i)
    slab = box(0, 0, z - SLAB_T, LEN_X, LEN_Y, z)
    add(cut(slab, shaft_holes(z)), L_FLOOR, LEVELS[i], "Deck " + LEVELS[i])

# ---- columns and beams ----
for i in range(STOREYS):
    z0, z1 = z_of(i), z_of(i + 1) - SLAB_T - 1.5
    for ix in range(BAYS_X + 1):
        for iy in range(BAYS_Y + 1):
            x, y = ix * BAY, iy * BAY
            x = min(max(x, WALL_T + COL / 2), LEN_X - WALL_T - COL / 2)
            y = min(max(y, WALL_T + COL / 2), LEN_Y - WALL_T - COL / 2)
            add(box(x - COL / 2, y - COL / 2, z0, x + COL / 2, y + COL / 2, z1), L_COL, LEVELS[i],
                "Column %s%d" % ("ABCDEF"[ix], iy + 1))
for i in range(1, STOREYS + 1):
    zt = z_of(i) - SLAB_T
    zb = zt - 1.5
    inset = WALL_T + COL / 2
    for iy in range(BAYS_Y + 1):
        y = min(max(iy * BAY, inset), LEN_Y - inset)
        for ix in range(BAYS_X):
            add(box(ix * BAY + (inset if ix == 0 else 0), y - 0.4, zb, (ix + 1) * BAY - (inset if ix == BAYS_X - 1 else 0),
                    y + 0.4, zt), L_BEAM, LEVELS[i], "Girder")
    for ix in range(BAYS_X + 1):
        x = min(max(ix * BAY, inset), LEN_X - inset)
        for iy in range(BAYS_Y):
            add(box(x - 0.4, iy * BAY + (inset if iy == 0 else 0), zb, x + 0.4,
                    (iy + 1) * BAY - (inset if iy == BAYS_Y - 1 else 0), zt), L_BEAM, LEVELS[i], "Beam")


# ---- blocks: window, storefront door, single door (definitions at the origin, width along X, depth along Y) ----
def block(name, width, height, depth, frame, is_window):
    """A window (frame on four sides, glass) or door (frame on three sides, leaf); width along X, depth along Y."""
    bottom = frame if is_window else 0.0
    opening = box(frame, -1, bottom, width - frame, depth + 1, height - frame)
    if not is_window:
        opening = box(frame, -1, -1, width - frame, depth + 1, height - frame)
    frame_brep = cut(box(0, 0, 0, width, depth, height), [opening])
    infill = box(frame, depth / 2 - 0.05, bottom, width - frame, depth / 2 + 0.05, height - frame)
    a_frame = attrs(L_WIN if is_window else L_DOOR, "")
    a_infill = attrs(L_GLASS if is_window else L_DOOR, "")
    return doc.InstanceDefinitions.Add(name, "CostLive sample", Point3d.Origin, [frame_brep, infill], [a_frame, a_infill])


WIN_W, WIN_H = 5.0, 7.0
DEF_WIN = block("Window - Punched 5x7", WIN_W, WIN_H, 0.5, 0.25, True)
DEF_STORE = block("Door - Storefront Double 6x8", 6.0, 8.0, 0.5, 0.3, False)
DEF_DOOR = block("Door - Single Flush 3x7", 3.0, 7.0, 0.4, 0.15, False)


def place(definition, layer_idx, level, x, y, z, rotate_deg=0.0):
    xf = Transform.Translation(Vector3d(x, y, z))
    if rotate_deg:
        xf = xf * Transform.Rotation(System.Math.PI * rotate_deg / 180.0, Vector3d.ZAxis, Point3d.Origin)
    return doc.Objects.AddInstanceObject(definition, xf, attrs(layer_idx, level))


# ---- exterior: brick end walls with punched windows, brick podium on the long sides, curtain wall above ----
for i in range(STOREYS):
    z0, z1 = z_of(i), z_of(i + 1)
    lv = LEVELS[i]
    sill = z0 + 3.0
    # east and west end walls (along Y), 4 windows per bay
    for x0, x1 in [(0, WALL_T), (LEN_X - WALL_T, LEN_X)]:
        holes, spots = [], []
        for iy in range(BAYS_Y):
            for k in range(2):
                yc = iy * BAY + 7 + k * 10
                holes.append(box(x0 - 1, yc - WIN_W / 2, sill, x1 + 1, yc + WIN_W / 2, sill + WIN_H))
                spots.append(yc)
        add(cut(box(x0, 0, z0, x1, LEN_Y, z1), holes), L_BRICK, lv, "End wall " + lv)
        for yc in spots:
            # rotated 90 degrees: width runs along +Y, depth along -X, centred in the wall
            place(DEF_WIN, L_WIN, lv, (x0 + x1) / 2 + 0.25, yc - WIN_W / 2, sill, 90)
    # long facades (along X)
    for y0, y1, name in [(0, WALL_T, "South"), (LEN_Y - WALL_T, LEN_Y, "North")]:
        if i == 0:
            holes, doors, wins = [], [], []
            for ix in range(BAYS_X):
                for k in range(3):
                    xc = WALL_T + ix * BAY + 4 + k * 6.5
                    if name == "South" and ix == 2:
                        continue
                    holes.append(box(xc, y0 - 1, sill, xc + WIN_W, y1 + 1, sill + WIN_H))
                    wins.append(xc)
            if name == "South":
                for xc in (52.0, 62.0):
                    holes.append(box(xc, y0 - 1, z0, xc + 6, y1 + 1, z0 + 8))
                    doors.append(xc)
            add(cut(box(WALL_T, y0, z0, LEN_X - WALL_T, y1, z1), holes), L_BRICK, lv, name + " podium wall")
            for xc in wins:
                place(DEF_WIN, L_WIN, lv, xc, y0 + 0.25, sill)
            for xc in doors:
                place(DEF_STORE, L_DOOR, lv, xc, y0 + 0.25, z0)
        else:
            # curtain wall: 5 ft x one storey glass modules between slab edges, 2 in thick
            x = WALL_T
            while x < LEN_X - WALL_T - 0.01:
                w = min(5.0, LEN_X - WALL_T - x)
                yy = y0 + 0.4
                add(box(x + 0.04, yy, z0 + 0.04, x + w - 0.04, yy + 0.17, z1 - SLAB_T - 0.04), L_GLASS, lv,
                    "CW panel")
                x += w

# parapet and roof
zr = z_of(STOREYS)
for b in [box(0, 0, zr, LEN_X, WALL_T, zr + 3.5), box(0, LEN_Y - WALL_T, zr, LEN_X, LEN_Y, zr + 3.5),
          box(0, WALL_T, zr, WALL_T, LEN_Y - WALL_T, zr + 3.5), box(LEN_X - WALL_T, WALL_T, zr, LEN_X, LEN_Y - WALL_T, zr + 3.5)]:
    add(b, L_PARA, "Roof", "Parapet")
add(cut(box(0, 0, zr - SLAB_T, LEN_X, LEN_Y, zr + 0.33), shaft_holes(zr)), L_ROOF,
    "Roof", "Roof deck, insulation and membrane")
# rooftop plant room over the core
px0, py0, px1, py1 = CORE
add(cut(box(px0, py0 - 6, zr + 0.33, px1, py1 - WALL_T, zr + 12),
        [box(px0 + CORE_T, py0 - 6 + CORE_T, zr, px1 - CORE_T, py1 - WALL_T - CORE_T, zr + 11.4)]),
    L_CORE, "Roof", "Plant room walls")
add(box(px0 - 1, py0 - 7, zr + 12, px1 + 1, py1 - WALL_T + 0.5, zr + 12.7), L_ROOF, "Roof", "Plant room roof")

# ---- core, partitions, doors, ceilings, stairs on every storey ----
for i in range(STOREYS):
    z0, z1 = z_of(i), z_of(i + 1) - SLAB_T
    lv = LEVELS[i]
    cx0, cy0, cx1, cy1 = CORE
    cy1 -= WALL_T
    core_holes = [box(53, cy0 - 1, z0, 56, cy0 + CORE_T + 1, z0 + 7),       # stair door
                  box(62.5, cy0 - 1, z0, 65.5, cy0 + CORE_T + 1, z0 + 7)]   # lift lobby
    add(cut(box(cx0, cy0, z0, cx1, cy0 + CORE_T, z1), core_holes), L_CORE, lv, "Core wall south")
    add(box(cx0, cy0, z0, cx0 + CORE_T, cy1, z1), L_CORE, lv, "Core wall west")
    add(box(cx1 - CORE_T, cy0, z0, cx1, cy1, z1), L_CORE, lv, "Core wall east")
    add(box(60.0, cy0 + CORE_T, z0, 60.0 + CORE_T, cy1, z1), L_CORE, lv, "Core wall stair/lift")
    place(DEF_DOOR, L_DOOR, lv, 53, cy0 + 0.2, z0)
    place(DEF_DOOR, L_DOOR, lv, 62.5, cy0 + 0.2, z0)
    # restrooms west of the core, offices along the east bays
    add(box(36.0, 54.0, z0, 48.0, 54.0 + PART_T, z1 - 3.0), L_PART, lv, "Restroom wall")
    add(box(36.0, 54.0, z0, 36.0 + PART_T, LEN_Y - WALL_T, z1 - 3.0), L_PART, lv, "Restroom wall")
    for xp in (84.0, 96.0, 108.0):
        add(cut(box(xp, 50.0, z0, xp + PART_T, LEN_Y - WALL_T, z1 - 3.0), [box(xp - 1, 52.0, z0, xp + 1, 55.0, z0 + 7)]),
            L_PART, lv, "Office partition")
        place(DEF_DOOR, L_DOOR, lv, xp + 0.4, 52.0, z0, 90)
    add(box(72.0, 50.0, z0, LEN_X - WALL_T, 50.0 + PART_T, z1 - 3.0), L_PART, lv, "Corridor wall")
    # ceiling at 10 ft, an open surface (area = one side), around the shafts
    ceil = Brep.CreatePlanarBreps(Polyline([Point3d(WALL_T, WALL_T, z0 + 10), Point3d(LEN_X - WALL_T, WALL_T, z0 + 10),
                                            Point3d(LEN_X - WALL_T, LEN_Y - WALL_T, z0 + 10),
                                            Point3d(WALL_T, LEN_Y - WALL_T, z0 + 10),
                                            Point3d(WALL_T, WALL_T, z0 + 10)]).ToNurbsCurve(), TOL)[0]
    add(ceil, L_CEIL, lv, "Ceiling " + lv)
    # stair: two flights of 10 risers (7.8 in) and 11 in treads, turning at a landing on the north side
    sx0, sy0, sx1, sy1 = STAIR
    rise, tread, risers = F2F / 20.0, 11.0 / 12.0, 10
    run = risers * tread
    for flight, (xa, ya, sign) in enumerate([(sx0, sy0 + 0.5, 1), (sx0 + 5.5, sy0 + 0.5 + run, -1)]):
        zb = z0 + flight * risers * rise
        pts = [Point3d(xa, ya, zb)]
        for k in range(risers):
            pts.append(Point3d(xa, ya + sign * k * tread, zb + (k + 1) * rise))
            pts.append(Point3d(xa, ya + sign * (k + 1) * tread, zb + (k + 1) * rise))
        pts.append(Point3d(xa, ya + sign * run, zb + (risers - 1) * rise))
        pts.append(Point3d(xa, ya, zb))
        add(extrude_x(pts, 4.5), L_STAIR, lv, "Stair flight %d" % (flight + 1))
        # handrail 3 ft above the nosings on the open side
        rx = xa + (4.4 if sign > 0 else 0.0)
        rail = [Point3d(rx, ya, zb + 3.0), Point3d(rx, ya + sign * run, zb + 3.0 + risers * rise),
                Point3d(rx, ya + sign * run, zb + 3.15 + risers * rise), Point3d(rx, ya, zb + 3.15), Point3d(rx, ya, zb + 3.0)]
        add(extrude_x(rail, 0.1), L_RAIL, lv, "Handrail")
    add(box(sx0, sy0 + 0.5 + run, z0 + risers * rise - 0.5, sx1, sy1, z0 + risers * rise), L_STAIR, lv, "Stair landing")

doc.Views.Redraw()
if len(sys.argv) > 1:
    doc.SaveAs(sys.argv[1])
print("sample office built:", len(list(doc.Objects)), "objects")
