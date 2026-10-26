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
```

## 2. Behaviour

1. Connect with automatic reconnect. On every (re)connect: `Hello` (`ConnectorVersion = "fake-0.1.0"`, `RevitVersion = "fake"`, `ModelKey = "fake-demo-building"`, `ModelTitle = "Demo Building.rvt"`), then a full `PushSnapshot` with `Sequence = 1`.
2. Run the script (§4), one step per interval, each as a `PushDelta` with the next sequence.
3. Handle `SelectElements(ids)`: print `SELECT 12 elements: 100204, 100205, …` (first 10 ids).
4. Handle `ResyncRequested`: send a full snapshot with the next sequence, then continue the script.
5. Print one line per ack: `step 3  rev 7  total $9,512,340  (−$46,344)  Deleted 6 windows on Level 4`. The total comes from the `EstimateUpdated` event the driver also subscribes to.
6. Ctrl+C disconnects cleanly.

## 3. Demo Building (deterministic)

4-story mixed-use, footprint 110 ft × 100 ft, 14 ft floor to floor, GFA 44,000 SF. Element keys `fake-{slug}-{n}`, element ids from 100000 upward in generation order. Same output every run.

| Elements | Category | Family / Type | Qty each | Params |
|---|---|---|---|---|
| 20 footings | OST_StructuralFoundation | `Footing-Rectangular` / `8x8x2` | VolumeCf 128 | |
| L1 slab | OST_Floors | `Floor` / `Slab on Grade 5in` | AreaSf 11,000 | |
| L2–L4 slabs | OST_Floors | `Floor` / `Concrete Slab 8in` | AreaSf 11,000 | |
| Roof | OST_Roofs | `Basic Roof` / `TPO Membrane Roof` | AreaSf 11,000 | |
| L1 south wall | OST_Walls | `Curtain Wall` / `Ext - Storefront Curtain Wall` | AreaSf 1,540, LengthLf 110 | Function=Exterior, WallKind=Curtain |
| L1 N/E/W walls | OST_Walls | `Basic Wall` / `Ext - Brick on CMU` | 1,540 / 1,400 / 1,400 SF | Function=Exterior, WallKind=Basic |
| L2–L4 N/S walls | OST_Walls | `Basic Wall` / `Ext - Metal Panel on Stud` | 1,540 SF | Function=Exterior |
| L2–L4 E/W walls | OST_Walls | `Basic Wall` / `Ext - Brick on CMU` | 1,400 SF | Function=Exterior |
| 30 partitions per level | OST_Walls | `Basic Wall` / `Int - Gypsum Stud 4 7/8in` | 300 SF, 25 LF | Function=Interior |
| 2 shaft walls per level | OST_Walls | `Basic Wall` / `Int - CMU Shaft 8in` | 560 SF | Function=Interior |
| 3 penthouse walls on L4 | OST_Walls | `Basic Wall` / `SIP Panel 6in` | 200 SF | **none** (unpriced on purpose) |
| Ceilings per level | OST_Ceilings | `Compound Ceiling` / `ACT 2x2` 9,000 SF; `GWB Ceiling` 1,500 SF | | |
| 20 single doors per level | OST_Doors | `Single-Flush` / `36x84` | Count 1 | WidthIn 36, HeightIn 84 |
| 2 double doors per level | OST_Doors | `Double-Flush` / `Double 72x84` | Count 1 | |
| 3 doors on L1 | OST_Doors | `Storefront Door` / `Storefront Double` | Count 1 | |
| 30 windows per level L2–L4 | OST_Windows | `Fixed` / `48x72` | Count 1 | |
| 20 columns per level | OST_StructuralColumns | `Concrete-Rectangular-Column` / `24x24` | VolumeCf 56, LengthLf 14 | |
| 40 beams per level L2–Roof | OST_StructuralFraming | `Concrete-Rectangular Beam` / `18x24` | VolumeCf 66, LengthLf 22 | |
| 6 stairs (2 per floor transition) | OST_Stairs | `Assembled Stair` / `Cast-in-Place` | Count 1 | |
| 6 railings | OST_StairsRailing | `Railing` / `Handrail - Pipe` | LengthLf 40 | |

All elements: `Phase = "New Construction"`, `IsDemolished = false`, `OptionKind = Main`, `Level = "Level 1"…"Level 4"` / `"Roof"`.

## 4. Script

| Step | Description (sent as `ModelDelta.Description`) | Change |
|---|---|---|
| 1 | `Added interior partition on Level 2` | +1 gypsum stud wall, 300 SF |
| 2 | `Swapped Level 2 south facade to curtain wall` | L2 south wall → `Curtain Wall` / `Ext - Storefront Curtain Wall`, WallKind=Curtain |
| 3 | `Deleted 6 windows on Level 4` | remove 6 windows |
| 4 | `Extended Level 3 slab by 1,200 SF` | L3 slab AreaSf 12,200 |
| 5 | `Added Level 5 (copy of Level 4)` | +1 slab, +4 exterior walls, +32 interior walls, ceilings, 22 doors, 30 windows, 20 columns, 40 beams, +2 stairs, +2 railings (new keys) |
| 6 | `Removed Level 5` | remove every key added in step 5 |
| 7 | `Changed roof to standing seam metal` | roof type → `Standing Seam Metal Roof` |
| 8 | `Added 4 SIP Panel walls on Level 1` | +4 unpriced walls |

Without `--loop`, the driver stays connected after step 8 (still answering `SelectElements`) until Ctrl+C. With `--loop`, after step 8 the driver reverts steps 8, 7, 4, 3, 2, 1 as one delta (`Reset to base model`) and starts again at step 1.

## 5. Expected numbers (sanity checks)

With the sample library, Charlotte factor 0.92 and default markups, the base model (after the snapshot) is ≈ **$9.56M total, ≈ $217/SF**, 613 elements, coverage 99.5% (3 SIP walls unpriced). Step 5 should push the total over the $9.8M seeded budget. The M3 test pins the exact base total once the engine computes it; any later change to that number must be explained in the commit message.

## 6. Burst mode

`--burst 500`: 500 deltas, each modifying 1–20 random existing walls' `AreaSf` by ±10%, sequence-correct, sent as fast as acks return. Prints acks/s and p50/p95 round-trip ms at the end. Used to check spec 04 performance targets.
