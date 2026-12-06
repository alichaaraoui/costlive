# Spec 07: Fake Revit driver

`tools/CostLive.FakeRevit`, a `net10.0` console app that behaves exactly like the connector over SignalR. It lets everything except the connector be built and demoed on macOS. Uses `CostLive.Contracts` and `Microsoft.AspNetCore.SignalR.Client`.

## 1. CLI

```
dotnet run --project tools/CostLive.FakeRevit -- [options]
  --server <url>      default http://localhost:5080
  --project <guid>    default 00000000-0000-0000-0000-00000000b001 (seeded Demo Building)
  --interval <sec>    seconds between scripted steps, default 4
  --loop              repeat the script forever (steps 5/6 keep the model from growing)
  --burst <n>         after the snapshot, send n random small deltas as fast as acks return, then exit
  --drop-seq          skip one sequence number at step 3 to exercise resync
  --once              snapshot only, then exit
  --token <token>     access token: a device token (cld_…) from Settings → Devices, or a JWT
                      default: dev sign-in (POST /api/dev/sign-in) as --as; Development API only
  --as <email>        dev sign-in user, default architect@costlive.local (Demo Firm architect)
  --host <revit|rhino>  default revit; rhino plays the Rhino massing scheme (§7) instead of the Demo Building
```

M11: the token is the SignalR access token (spec 04 §6). Without `--token` the driver signs in through the API's dev sign-in and fetches a fresh token after 6 hours (`DriverAuth`), so `--loop` runs keep reconnecting. Against an OIDC API, pass a device token.

## 2. Behaviour

1. Connect with automatic reconnect. On every (re)connect: `Hello` (`ConnectorVersion = "fake-0.1.0"`, `RevitVersion = "fake"`, `ModelKey = "fake-demo-building"`, `ModelTitle = "Demo Building.rvt"`), then a full `PushSnapshot` with `Sequence = 1`.
2. Run the script (§4), one step per interval, each as a `PushDelta` with the next sequence.
3. Handle `SelectElements(ids)`: print `SELECT 12 elements: 100204, 100205, …` (first 10 ids).
4. Handle `ResyncRequested`: send a full snapshot with the next sequence, then continue the script.
5. Print one line per ack: `step 3  rev 7  total $9,512,340  (−$46,344)  Deleted 6 windows on Level 4`. The total comes from the `EstimateUpdated` event the driver also subscribes to.
6. Ctrl+C disconnects cleanly.
7. Handle `ApplyHeatmap(HeatmapDto)`: print `HEATMAP cost: 612 elements in 5 buckets  #FFFFB2 $0–$1,702 (130)  #FECC5C …` (per-SF metric: `$12.34/SF`). `HeatmapCleared` prints `HEATMAP cleared`.
8. Handle `BudgetAlert(BudgetAlertDto)`: print `BUDGET Over at rev 12: total $12,426,669 vs budget $10,500,000 (+$1,926,669)`. The driver also watches the project, so it receives each alert twice (connector and project group).


## 3. Demo Building (deterministic)

4-story mixed-use, footprint 110 ft × 100 ft, 14 ft floor to floor, GFA 44,000 SF. Element keys `fake-{slug}-{n}`, element ids from 100000 upward in generation order. Same output every run. 759 elements: the M3 shell (ids 100000–100612, unchanged since M3) followed by the M9 additions (ids 100613–100758).

**M3 shell**

| Elements | Category | Family / Type | Qty each | Params | Layers (outside/top first) |
|---|---|---|---|---|---|
| 20 footings | OST_StructuralFoundation | `Footing-Rectangular` / `8x8x2` | VolumeCf 128 | | |
| L1 slab | OST_Floors | `Floor` / `Slab on Grade 5in` | AreaSf 11,000 | | concrete 0.4167 ft, vapor retarder (membrane) |
| L2–L4 slabs | OST_Floors | `Floor` / `Concrete Slab 8in` | AreaSf 11,000 | | concrete 0.6667 ft |
| Roof | OST_Roofs | `Basic Roof` / `TPO Membrane Roof` | AreaSf 11,000 | | TPO (Finish1, 0.005), rigid polyiso 0.3333, metal deck (StructuralDeck) 0.125 |
| L1 south wall | OST_Walls | `Curtain Wall` / `Ext - Storefront Curtain Wall` | AreaSf 1,540, LengthLf 110 | Function=Exterior, WallKind=Curtain | none |
| L1 N/E/W walls | OST_Walls | `Basic Wall` / `Ext - Brick on CMU` | 1,540 / 1,400 / 1,400 SF | Function=Exterior, WallKind=Basic | brick 0.3, air barrier (membrane), rigid polyiso 0.1667, CMU 0.6667 |
| L2–L4 N/S walls | OST_Walls | `Basic Wall` / `Ext - Metal Panel on Stud` | 1,540 SF | Function=Exterior | metal panel 0.1667, rigid polyiso 0.1667, air barrier, metal stud 0.5, gypsum 0.0521 |
| L2–L4 E/W walls | OST_Walls | `Basic Wall` / `Ext - Brick on CMU` | 1,400 SF | Function=Exterior; the **east** walls are option `Brick` (Primary) of set `East Facade` | as L1 brick |
| 30 partitions per level | OST_Walls | `Basic Wall` / `Int - Gypsum Stud 4 7/8in` | 300 SF, 25 LF | Function=Interior | gypsum 0.0521, metal stud 0.3021, gypsum 0.0521 |
| 2 shaft walls per level | OST_Walls | `Basic Wall` / `Int - CMU Shaft 8in` | 560 SF | Function=Interior | CMU 0.6667 |
| 3 penthouse walls on L4 | OST_Walls | `Basic Wall` / `SIP Panel 6in` | 200 SF | **none** | `SIP - Structural Insulated Panel` (no rule: unpriced on purpose) |
| Ceilings per level | OST_Ceilings | `Compound Ceiling` / `ACT 2x2` 9,000 SF; `GWB Ceiling` 1,500 SF | | | none |
| 20 single doors per level | OST_Doors | `Single-Flush` / `36x84` | Count 1 | WidthIn 36, HeightIn 84 | |
| 2 double doors per level | OST_Doors | `Double-Flush` / `Double 72x84` | Count 1 | | |
| 3 doors on L1 | OST_Doors | `Storefront Door` / `Storefront Double` | Count 1 | | |
| 30 windows per level L2–L4 | OST_Windows | `Fixed` / `48x72` | Count 1 | | |
| 20 columns per level | OST_StructuralColumns | `Concrete-Rectangular-Column` / `24x24` | VolumeCf 56, LengthLf 14 | | |
| 40 beams per level L2–Roof | OST_StructuralFraming | `Concrete-Rectangular Beam` / `18x24` | VolumeCf 66, LengthLf 22 | | |
| 6 stairs (2 per floor transition) | OST_Stairs | `Assembled Stair` / `Cast-in-Place` | Count 1 | | |
| 6 railings | OST_StairsRailing | `Railing` / `Handrail - Pipe` | LengthLf 40 | | |

Layer material names (`DemoBuilding.Materials`): `Masonry - Brick`, `Masonry - Concrete Masonry Units`, `Air Barrier - Fluid Applied`, `Insulation - Rigid Polyiso`, `Metal Panel - Insulated`, `Metal - Stud Layer`, `Gypsum Wall Board`, `Concrete - Cast-in-Place Concrete`, `Vapor Retarder`, `Roofing - TPO`, `Roofing - Standing Seam Metal`, `Metal - Deck`. Every layer's `AreaSf` is the element's area, `VolumeCf` = area × thickness.

**M9 additions** (in this order)

| Elements | Category | Family / Type | Qty each | Params |
|---|---|---|---|---|
| 44 panels of the L1 curtain wall (22 × 2, 5 × 7 ft) | OST_CurtainWallPanels | `System Panel` / `Glazed` | AreaSf 35 | Material=Glass |
| 26 mullions of the L1 curtain wall | OST_CurtainWallMullions | `Rectangular Mullion` / `2.5x5 rectangular` | 23 × LengthLf 14, 3 × LengthLf 110 | |
| 3 east walls L2–L4, option `Metal Panel` (**Secondary**) of set `East Facade` | OST_Walls | `Basic Wall` / `Ext - Metal Panel on Stud` | 1,400 SF | Function=Exterior, metal panel layers |
| 4 rooms per level | OST_Rooms | `Room` / room name | see below | finishes, HeightFt 12 (L1) / 9.5 (L2–L4) |
| 1 gross area per level | OST_Areas | `Area` / `Level n` | AreaSf 11,000 | AreaScheme=Gross Building |
| 3 (L1) / 4 (L2–L4) water closets | OST_PlumbingFixtures | `Toilet-Commercial-Wall` / `Wall-Hung 19in` | Count 1 | |
| 3 (L1) / 4 (L2–L4) lavatories | OST_PlumbingFixtures | `Lavatory-Countertop` / `Undermount 20in` | Count 1 | |
| 1 sink per level L2–L4 | OST_PlumbingFixtures | `Sink-Kitchen-Single` / `Stainless 25x22` | Count 1 | |
| 3 base + 2 upper cabinets per level L2–L4 | OST_Casework | `Base Cabinet-2 Door` / `Base 36in`; `Upper Cabinet-2 Door` / `Upper 36in` | Count 1 | Material=Plastic Laminate |
| 1 per level L2–L4 | OST_SpecialityEquipment | `Kitchenette Appliances` / `Refrigerator + Dishwasher` | Count 1 | |
| Site | OST_Toposolid | `Toposolid` / `Site - Earth 3ft` | AreaSf 75,000, VolumeCf 225,000 | Material=Earth |
| Bike rack on L1 | OST_GenericModel | `Bike Rack` / `5 Bike` | Count 1 | none (no rule: unpriced, shows a suggestion) |

Rooms (AreaSf / perimeter LF; floor, wall, base finish):

| Level | Room | Area | Perimeter | Floor | Wall | Base | Ceiling |
|---|---|---|---|---|---|---|---|
| L1 | Retail | 7,000 | 340 | Sealed Concrete | Paint | Rubber Base | Exposed Structure - Paint |
| L1 | Lobby | 1,600 | 160 | Porcelain Tile | Paint | Porcelain Tile Base | |
| L1 | Restrooms | 500 | 90 | Porcelain Tile | Ceramic Tile | Porcelain Tile Base | |
| L1 | Corridor | 900 | 200 | LVT | Paint | Rubber Base | |
| L2–L4 | Open Office | 7,400 | 348 | Carpet Tile | Paint | Rubber Base | |
| L2–L4 | Corridor | 1,200 | 260 | LVT | Paint | Rubber Base | |
| L2–L4 | Restrooms | 600 | 100 | Porcelain Tile | Ceramic Tile | Porcelain Tile Base | |
| L2–L4 | Conference | 800 | 120 | Carpet Tile | **Vinyl Wallcovering** (no rule: warning on purpose) | Rubber Base | |

Room `VolumeCf` = area × height. All elements: `Phase = "New Construction"`, `IsDemolished = false`, `Level = "Level 1"…"Level 4"` / `"Roof"`; `OptionKind = Main` except the six `East Facade` walls.

## 4. Script

| Step | Description (sent as `ModelDelta.Description`) | Change |
|---|---|---|
| 1 | `Added interior partition on Level 2` | +1 gypsum stud wall, 300 SF |
| 2 | `Swapped Level 2 south facade to curtain wall` | L2 south wall → `Curtain Wall` / `Ext - Storefront Curtain Wall`, WallKind=Curtain, no layers, LengthLf 110; +44 panels and 26 mullions on Level 2 (71 upserts) |
| 3 | `Deleted 6 windows on Level 4` | remove 6 windows |
| 4 | `Extended Level 3 slab by 1,200 SF` | L3 slab AreaSf 12,200 (layers follow); GFA stays 44,000 because the gross areas didn't change |
| 5 | `Added Level 5 (copy of Level 4)` | +1 slab, +4 exterior walls, +32 interior walls, ceilings, 22 doors, 30 windows, 20 columns, 40 beams, +2 stairs, +2 railings, +4 rooms, +1 gross area, +9 fixtures, +5 cabinets, +1 equipment (175 new keys; no design option) |
| 6 | `Removed Level 5` | remove every key added in step 5 |
| 7 | `Changed roof to standing seam metal` | roof type → `Standing Seam Metal Roof`, layers standing seam 0.0417 / rigid 0.3333 / deck 0.125 |
| 8 | `Added 4 SIP Panel walls on Level 1` | +4 unpriced walls |

Without `--loop`, the driver stays connected after step 8 (still answering `SelectElements`) until Ctrl+C. With `--loop`, after step 8 the driver reverts steps 8, 7, 4, 3, 2, 1 as one delta (`Reset to base model`: 9 upserts, 75 removals) and starts again at step 1.

## 5. Expected numbers (sanity checks)

With the sample library, Charlotte factor 0.92 and default markups, the base model (after the snapshot) is **$9,903,970.13 total (direct $7,358,054.01), $225.09/SF**, 759 elements sent, 736 counted (rooms, areas and the 3 secondary-option walls don't count), coverage 732/736 = 99.5% (3 SIP walls and the bike rack unpriced), 1 warning (`3 rooms have wall finish "Vinyl Wallcovering" with no finish rule`), status Under the seeded $10.5M budget, SD range $8,418,374.61 – $11,938,245.59, SAMPLE carbon 1,322,470.56 kgCO2e (30.06 kg/SF). `East Facade`: `Metal Panel` is +$10,063.86 (B20 +$7,476.84) over `Brick`.

Step totals (no `--loop`): 1 $9,908,528.40 · 2 $9,987,712.48 · 3 $9,978,425.05 · 4 $10,011,494.54 · 5 **$12,426,668.77 (Over)** · 6 $10,011,494.54 · 7 $10,118,764.32 · 8 $10,118,764.32.

History: M3 pinned $9,558,684.20 / $217.24/SF (613 elements). M9 raised it: assemblies, room finishes, curtain panels and mullions, fixtures, casework, equipment and site are priced; the plumbing allowance fell from $14 to $9/GSF now that fixtures are priced. `DemoBuildingTests.BaseTotal` pins the number; any later change must be explained in the commit message.

## 6. Burst mode

`--burst 500`: 500 deltas, each modifying 1–20 random existing walls' `AreaSf` by ±10% (layers follow the new area), sequence-correct, sent as fast as acks return. Prints acks/s and p50/p95 round-trip ms at the end. Used to check spec 04 performance targets.

## 7. Rhino scenario (`--host rhino`, M19)

Behaves like the Rhino plug-in (spec 11) so the Rhino flow can be shown and tested without Rhino. Everything else (auth, reconnect, resync, `--loop`, `--drop-seq` at step 3, `--once`, heatmap and select printing) is unchanged.

**Hello:** `Host = "Rhino"` (`ConnectorHosts.Rhino`), `RevitVersion = "rhino-8.22"`, `ModelKey = "fake-rhino-massing"`, `ModelTitle = "Massing.3dm"`, `ConnectorVersion = "fake-0.1.0"`.

**Identity:** keys are Rhino object ids (`"D"` Guids) and derived keys `{id}#floor-{n}`, `#facade`, `#glazing`, `#roof`; `ElementId` = first 8 bytes of SHA-256 of the UTF-8 key, read big-endian, kept to the low 53 bits (spec 11 §3). The driver keeps a local copy (`RhinoIds`) so it does not depend on Connector.Core. No phases: `Phase = null`.

**Scheme (9 elements):** the R1 mass of spec 11 §6, 100 × 60 × 39 ft, mass id `8d3c5a41-2f6e-4b7a-9c10-5e2f7a3b9d01` on layer `Massing`:

| Key | Category | Family / Type | Level | Quantity | Params |
|---|---|---|---|---|---|
| `{id}` | OST_Mass | `Rhino` / `Massing` | | AreaSf 18,000 (Σ floors), VolumeCf 234,000 | FloorToFloorFt=13, GlazingRatio=0.4 |
| `{id}#floor-0..2` | OST_Floors | `Massing` / `Mass slab` | Level 1–3 | AreaSf 6,000 each | |
| `{id}#facade` | OST_Walls | `Massing` / `Mass facade` | | AreaSf 7,488 (12,480 × 0.6) | Function=Exterior |
| `{id}#glazing` | OST_CurtainWallPanels | `Massing` / `Mass glazing` | | AreaSf 4,992 (12,480 × 0.4) | |
| `{id}#roof` | OST_Roofs | `Massing` / `Mass roof` | | AreaSf 6,000 | |
| `1f7b2c90-…-0c9d2e4a7b11` | OST_GenericModel | `Site` / `Paving` | | AreaSf 4,200 | unclassified (layer `Site::Paving`) |
| `5a0e9d3b-…-2d1c8f9a3e22` | OST_GenericModel | `Site::Planting` / `Lawn` | | AreaSf 2,600 | unclassified (layer `Site::Planting::Lawn`) |

Unclassified objects carry `TypeName` = layer leaf and `FamilyName` = parent layer path (spec 11 §4 step 6); no sample rule prices them, so the dashboard lists them as unclassified (spec 05 §4).

**Script** (`RhinoScript`). A mass edit upserts the mass and all its derived elements; derived keys that disappear go in `Removed`:

| Step | Description | Change |
|---|---|---|
| 1 | `Raised the mass to 4 floors (52 ft)` | 8 upserts: mass AreaSf 24,000, VolumeCf 312,000; new `#floor-3` (Level 4); vertical faces 320 × 52 = 16,640 → facade 9,984, glazing 6,656 |
| 2 | `Changed glazing ratio to 50%` | 8 upserts: GlazingRatio=0.5; facade 8,320, glazing 8,320 |
| 3 | `Lowered the mass to 3 floors (39 ft)` | 7 upserts, `Removed = [{id}#floor-3]`; back to 18,000 SF / 234,000 CF; facade 6,240, glazing 6,240 |

Without `--loop` the driver then stays connected. With `--loop`, a `Reset to base model` delta restores the mass, facade and glazing (GlazingRatio 0.4) and the script starts again at step 1. `RhinoSchemeTests` pins the element counts, the R1 numbers, the grow-a-floor delta and the removal.

Until the server knows `OST_Mass` (M19 server work), an API without it lists the mass as unpriced; that is expected.
