# Spec 11: Rhino connector

`src/CostLive.Connector.Rhino`, a Rhino 8 plug-in for **Windows and macOS**. Same job as the Revit connector (spec 06): extract objects, stream changes, select and colour from the dashboard. No pricing in the plug-in.

## 0. Why, and what it is not

Rhino is where many projects start: massing, site studies, competition schemes. Nobody has a Revit model yet, but the client already asks "what does this cost?". The Rhino connector answers that with a **general overview**: cost per GSF, a UniFormat breakdown and a wide cost range, live while the massing changes.

It does not try to match Revit detail. Rhino geometry has no types, no compound layers, no phases. Detail comes from what the designer adds (layer names, a few user-text keys); with nothing added, a mass still prices.

| | Revit connector | Rhino connector |
|---|---|---|
| Typical stage | SD → CD | Concept → early SD |
| Meaning of an object | Built in (category, type, layers) | Inferred (layer name, block name, user text) |
| Default `PricingContext.Stage` | `SchematicDesign` | `Concept` (−20% / +30%) |
| Unclassified geometry | n/a | Sent as `OST_GenericModel`, unpriced, widens the range |

The server, engine, dashboard, rates, sharing and hosting are unchanged except for §9.

## 1. Project

```xml
<TargetFramework>net8.0</TargetFramework>   <!-- Rhino 8.22 loads plug-ins on .NET 8 (§11 Q1, answered) -->
<RhinoVersion>8</RhinoVersion>
```

| Package | Notes |
|---|---|
| `RhinoCommon` 8.22 | `ExcludeAssets="runtime"`: Rhino supplies it. As built: `8.22.25217.12451-rc`, the newest 8.22 package on NuGet (the 8.22 release itself is not published there); the 8.0 package only ships `net48` assemblies, so it cannot be used for a `net8.0` plug-in |
| `Eto.Forms` (ships with Rhino) | Panel UI; comes with the RhinoCommon package (`Eto.dll`, `Rhino.UI.dll`), excluded at runtime too |
| `Microsoft.AspNetCore.SignalR.Client` | Same major as the runtime target |
| `CostLive.Contracts`, `CostLive.Connector.Core` | Project references; both `net8.0`, which Rhino 8 loads (§11 Q1). Core brings `Microsoft.AspNetCore.SignalR.Client` 8.0.x |

No WPF and no WinForms, so one `.rhp` runs on both platforms. Package as a Yak package (Rhino's package manager) for install and updates.

## 2. Files

Rhino-free logic goes in **`CostLive.Connector.Core`** so it is unit-tested on macOS without Rhino:

```
CostLive.Connector.Core/ (additions)
  Rhino/Classifier.cs          layer path, block name, user text → category, type, params (§4)
  Rhino/LayerPresets.cs        built-in layer tables (§4.2)
  Rhino/MassDecomposer.cs      floor areas, facade, roof, glazing → derived elements (§6)
  Rhino/StableId.cs            Guid → long ElementId (§3)
  Rhino/UnitScale.cs           feet per model unit → length / area / volume factors (§5)
  Live/LiveSession.cs, LiveClient.cs, DeltaFlusher.cs, ILiveHost.cs, IConnectorLog.cs
                               shared with the Revit connector (moved there in M19)
```

The plug-in holds only RhinoCommon code:

```
CostLivePlugIn.cs              PlugIn (loads at startup): registers the panel, disconnects on shutdown
Commands/Commands.cs           CostLiveConnect, CostLiveDisconnect, CostLiveResync, CostLivePanel, CostLiveClassify
Extraction/ObjectExtractor.cs  RhinoObject → ElementDto(s) (geometry → numbers, then Core)
Extraction/GeometryMeasure.cs  area, volume, oriented box, plane sections; unit scale to feet
Tracking/ChangeTracker.cs      RhinoDoc events → dirty Ids; RhinoApp.Idle → ObjectExtractor → ChangeBuffer (Core's
                               DeltaFlusher pushes every 300 ms); keeps what was sent per object for removed keys
Live/Connection.cs             the one tracked document: Connect / Disconnect / Resync / Status
Logging/RhinoLog.cs            IConnectorLog: connector-rhino.log next to the config; warnings to the command line
Resources/CostLive.ico         panel icon (embedded)
Live/RhinoLiveHost.cs          ILiveHost for Core's LiveSession: Post = RhinoApp.InvokeOnUiThread; extract, select, heatmap
                               LiveSessionOptions: Host = ConnectorHosts.Rhino, HostVersion = "rhino-8.x"
Live/HeatmapConduit.cs         DisplayConduit; never edits object colours (§8)
UI/CostPanel.cs                Eto panel hosting Eto.WebView (WebView2 on Windows, WKWebView on Mac)
Config/ConnectorConfig.cs      %AppData%/CostLive or ~/Library/Application Support/CostLive
```

The `LiveClient` / session logic that is not Revit-specific lives in `Core/Live` (done in M19): the plug-in creates a `LiveSession` with its `ILiveHost` and an `IConnectorLog`, records changes into `LiveSession.Buffer`, and calls `Start(snapshot)`, `RequestResync()` and `Stop()`.

## 3. Identity

| Field | Source |
|---|---|
| `Key` | `RhinoObject.Id` as `"D"` string. Derived mass parts: `{id}#floor-{n}`, `{id}#facade`, `{id}#glazing`, `{id}#roof` |
| `ElementId` | `StableId.From(key)`: first 8 bytes of SHA-256 of the UTF-8 key, read big-endian, kept to the low 53 bits (0 becomes 1), so always a positive `long` that a JavaScript number in the dashboard holds exactly (select and heatmap send ids back). The fake driver's `RhinoIds` is the same function The plug-in keeps `ElementId → Guid` for selection and heatmap |
| `ModelKey` | Document user string `costlive.modelKey`, a Guid written on first Connect (the doc becomes modified once; say so in the command line) |
| `ModelTitle` | `RhinoDoc.Name`, or `"Untitled.3dm"` |

`ConnectorHello.RevitVersion` carries `"rhino-8.x"`; `Host` is added in §9.

## 4. Classification

Each object gets a category, a type name and params, first match wins:

1. Object user text `costlive.category` (+ optional `costlive.type`).
2. Layer user text `costlive.category` on the object's layer or the nearest parent layer that has it.
3. Layer path matched against the active **layer table** (§4.2), deepest layer first.
4. Block definition name matched against the same table (doors, windows, furniture).
5. Closed solid on a layer named like `Mass*` / `Massing*` → `OST_Mass` (§6).
6. Otherwise `OST_GenericModel` with `TypeName` = layer leaf name.

| Field | Value |
|---|---|
| `Category` | The `OST_*` names the engine already uses, plus `OST_Mass` (§9) |
| `TypeName` | `costlive.type`, else block name, else layer leaf name (e.g. `Ext - Brick`) |
| `FamilyName` | Parent layer path (e.g. `Building::Walls`), or `"Block"` / `"Rhino"` |
| `Level` | User text `costlive.level`, else null (masses: `Level {n}` on derived floors) |
| `Params.Material` | Render material name when assigned |
| `Params.Function` | `Exterior` / `Interior` from layer or user text, same values as Revit |

Details as built (M19, `Rhino/Classifier.cs`):

- User-text keys are matched case-insensitively. Object user text wins over layer user text for every key (`costlive.type`, `costlive.level`, `costlive.function` and the mass keys too), then the nearest layer up the path.
- A `costlive.category` value may omit `OST_` (`Walls`); unknown values are ignored and classification falls through to the next rule.
- Layer-table rules match one layer name at a time (not the full path), whole name, `*` / `?` globs, case-insensitive; the first rule in table order wins, so specific patterns go first (`A-FLOR-STRS*` before `A-FLOR*`).
- `OST_Mass` (from user text, the table or rule 5) only applies to closed solids; an open surface on a `Mass` layer falls through to the next rule.
- `Params.Function` comes from `costlive.function`, else the matched table rule's `function`, else a layer-name token (`Ext`, `Extr`, `Exterior`, `Int`, `Intr`, `Interior`, deepest layer first, so `A-WALL-EXTR` and `Ext - Brick` read Exterior).
- `FamilyName` is `"Block"` for block instances, else the parent layer path, else `"Rhino"` for an object on a root layer.

Because type names come from layer names, the dashboard's existing mapping UI and auto-mapping suggestions (spec 02 §15) work unchanged: a user maps `Ext - Brick` once and every object on that layer prices.

### 4.1 What is sent

Sent: Breps, extrusions, SubDs (as their Brep), closed meshes, block instances. Not sent: curves, points, annotations, lights, clipping planes, objects on layers with user text `costlive.ignore = true` (`true`, `yes` or `1`; on the object's layer or any parent layer). Objects on layers that are **off** (the layer or any parent) are skipped by default (setting `includeHiddenLayers`); designers park old schemes on hidden layers. `costlive.ignore` wins even when hidden layers are included.

### 4.2 Layer tables

| Preset | Example matches |
|---|---|
| `CostLive default` | `Walls`, `Wall*` → `OST_Walls`; `Floors`, `Slab*` → `OST_Floors`; `Roof*`; `Glazing`, `Curtain*` → `OST_CurtainWallPanels`; `Column*`; `Beam*`, `Framing`; `Stair*`; `Mass*` |
| `Revit DWG export (AIA)` | `A-WALL*` → walls, `A-FLOR*` → floors, `A-ROOF*`, `A-DOOR*`, `A-GLAZ*` → windows, `A-CLNG*` → ceilings, `S-COLS*`, `S-BEAM*`, `S-FNDN*`, `A-FLOR-STRS*` → stairs |

The AIA preset covers models brought over from Revit through DWG export (Revit's default export layer table). Check the exact names against a real export before release (§11 Q3). The default preset also has `Floor*`, `Ceiling*`, `Door*`, `Window*`, `Foundation*`, `Footing*`, `Railing*` so block names like `Door 36x84` classify (rule 4).

Firms can add their own table as JSON in config (`LayerPresets.FromJson`; categories may omit `OST_`, `function` is optional):

```json
{ "name": "Firm X", "rules": [ { "pattern": "EXT-WALL*", "category": "OST_Walls", "function": "Exterior" } ] }
```

`CostLiveClassify` command: select objects, pick a category and type, writes object user text. This is the "fix the unclassified ones" tool.

## 5. Quantities

Units: multiply by `RhinoMath.UnitScale(doc.ModelUnitSystem, UnitSystem.Feet)` (squared / cubed as needed) before anything else: `new UnitScale(factor)` gives `Length`, `Area`, `Volume` (Core).

| Category | Area (SF) | Volume (CF) | Length (LF) | Count |
|---|---|---|---|---|
| Walls, floors, roofs, ceilings, curtain panels | Closed solid: `volume / t`, where `t` = smallest side of the minimum oriented box. Open surface: single-sided area | Solid volume, else 0 | 0 | 1 |
| Columns, framing, foundations | Surface area | Volume | Longest side of the oriented box | 1 |
| Doors, windows (blocks) | 0 | 0 | 0 | 1; `WidthIn` / `HeightIn` from the block's box |
| Stairs, railings, generic | Surface area | Volume | Longest side | 1 |

Area and volume use `AreaMassProperties` / `VolumeMassProperties`; never compute them on the UI thread for more than 200 objects at once (batch in the snapshot, §7).

## 6. Masses

A closed solid classified `OST_Mass` is a building volume. It is sent as **one `OST_Mass` element plus derived elements**, so the existing engine prices it elementally with no new pricing code:

| Parameter (mass user text) | Default |
|---|---|
| `costlive.floorToFloorFt` | `13` (also when ≤ 0 or not a number, invariant culture) |
| `costlive.glazingRatio` | `0.40` (also when outside 0–1 or not a number) |
| `costlive.buildingType` | none (only used for benchmarks) |

`MassDecomposer` produces:

| Derived element | Category / Params | Quantity |
|---|---|---|
| `#floor-{n}`, one per level | `OST_Floors`, `TypeName = "Mass slab"`, `Level = "Level {n+1}"` | Area of the plane section at `zmin + n × floorToFloor + 0.01 ft`, n = 0 … max(1, floor(height / f2f)) − 1 |
| `#facade` | `OST_Walls`, `Function = Exterior`, `TypeName = "Mass facade"` | Vertical-face area × (1 − glazingRatio) |
| `#glazing` | `OST_CurtainWallPanels`, `TypeName = "Mass glazing"` | Vertical-face area × glazingRatio |
| `#roof` | `OST_Roofs`, `TypeName = "Mass roof"` | Up-facing face area (normal z > 0.7) |

A face counts as vertical when |normal z| < 0.3, measured per Brep face on a render mesh. The `OST_Mass` element itself carries `AreaSf` = Σ floor areas and `VolumeCf`, and is never priced (like `OST_Areas`). The derived floors feed GFA through the normal rule (spec 02 §11 step 3). Services, interiors and sitework come from the existing `GSF` allowances.

Sample rules for the four `Mass *` types are added to Appendix B of spec 02 (keyword rules at priority 100). The user can replace them with real assemblies in the dashboard like any other type.

As built (M19, `Rhino/MassDecomposer.cs`), filling gaps above:

- Sections are cut 0.01 ft above each level, so the base cut doesn't land on the bottom face (a coplanar contour returns nothing in Rhino) and a setback exactly at a level gives the upper footprint.
- A mass lower than one floor-to-floor (a 10 ft pavilion) still gets one floor: `max(1, …)`; floor(height / f2f) alone would give 0 GFA.
- Derived elements with zero quantity are not sent (e.g. glazing at ratio 0, a floor whose section is empty); keys that disappear go in `Removed` (`MassDecomposer.RemovedKeys(previous, current)`).
- Facade, glazing and roof have `Level = null`; derived elements carry the mass's `FamilyName`; facade, glazing and roof are one element each per mass.
- The `OST_Mass` element carries `FloorToFloorFt`, `GlazingRatio`, `BuildingType` (when set) plus the classifier's `Material`/`Function`.
- R3 check (`FindPossibleDoubleCounts`) uses bounding boxes: a non-derived `OST_Floors` element whose box is within a mass's height range and overlaps its plan box. Coarse for L-shapes (the notch counts), which is fine for a "possible" warning.

**Worked example (test R1):** 100 × 60 × 39 ft box, f2f 13 → 3 floors × 6,000 = **18,000 SF GFA**; vertical faces 2 × (100 + 60) × 39 = 12,480 SF → facade **7,488**, glazing **4,992**; roof **6,000**.

**R2:** an L-shaped extrusion 30 ft high, f2f 13 → floors at 0 and 13 only (26 < 30 < 39), 2 floors.

**R3:** a mass and a slab object on a `Floors` layer overlapping it: both count. Warn in the panel when a non-mass floor sits inside a mass ("possible double count").

## 7. Lifecycle and change tracking

- **Connect:** active document; pick the project in the panel (same flow as Revit); full snapshot, then `Hello` + `PushSnapshot`.
- **Events:** `RhinoDoc.AddRhinoObject`, `DeleteRhinoObject`, `UndeleteRhinoObject`, `ReplaceRhinoObject`, `ModifyObjectAttributes` (layer or user text changed → reclassify), `LayerTableEvent` (rename, user text, on/off → reclassify every object on that layer and its children), `InstanceDefinitionTableEvent` (block edited → re-extract its instances), `UserStringChanged` on the doc.
- A transform fires delete + add of the same Id; the `ChangeBuffer` coalesces it into one upsert (last change wins), so moving a mass is one delta.
- Event handlers only record Ids. Extraction happens on `RhinoApp.Idle`, never inside the event (RhinoCommon rule), and only for dirty Ids.
- A mass edit upserts its derived keys; derived keys that disappear (fewer floors) go in `Removed`.
- **Close / new document / Disconnect:** stop flusher, close the hub connection. One tracked document at a time.
- Server-initiated calls (select, heatmap) run on the UI thread through `RhinoApp.InvokeOnUiThread`.

## 8. Select and heatmap

- **Select in model:** `ElementId` → Guid (derived keys select their mass), `doc.Objects.Select`, zoom to selection.
- **Heatmap:** a `DisplayConduit` draws each object shaded in its heat colour. Object colours and the file are never changed, so the heatmap needs no cleanup and never dirties the document (better than Revit's view overrides).

## 9. Server and contract changes (schema v1, additive)

| Change | Where |
|---|---|
| `ConnectorHello.Host` (`"Revit"` default, `"Rhino"`) | spec 01 §4; stored on the model row |
| `OST_Mass` category: never priced, never unpriced, not in coverage | spec 01 §7.2, spec 02 §2 |
| New projects connected first from Rhino default to `Stage = Concept` | API project creation |
| Sample `Mass *` rules | spec 02 Appendix B |
| Dashboard: host badge on the model; "N objects unclassified" link listing their layer names | spec 05 |
| Fake driver: `--host rhino` scenario with a mass (R1) that grows a floor | spec 07 |

No engine math changes beyond `OST_Mass` handling. Revit projects are unaffected (`Host` defaults to Revit).

## 10. Tests and done

- **Core (macOS, xUnit):** classifier order and presets; `StableId`; `MassDecomposer` on R1–R3 using plain polygons and face lists (no Rhino types); unit conversion. Done in M19: `tests/CostLive.Connector.Core.Tests/Rhino/`.
- **Plug-in:** manual test script in `docs/demo-script.md`: open a massing file on the Mac, connect, change the height of a mass and see the estimate update; repeat on Windows once Windows is available.
- **Done when:** on Rhino 8 for Mac a 3-mass scheme prices end to end, edits show in the dashboard in under 1 s, the Concept range shows, and a Revit DWG export opened in Rhino classifies at least 80% of its solids with the AIA preset.

## 11. Open questions (answer before coding)

1. **Runtime.** Answered (M19): Rhino 8.22 loads plug-ins on .NET 8, so Contracts and Core stay `net8.0` with no extra target.
2. **One file or two:** a model brought from Revit is better priced by the Revit connector. Do we block a Rhino connection to a project that already has a Revit model, or allow both and sum them (site work in Rhino + building in Revit)? **Answered (M19 server, 2026-12-06): allow both.** Each model keeps its own `ModelKey` and `models.host`; the project's estimate is one estimate over all models' elements, as with several Revit models (spec 04 §3, API test `Rhino_and_revit_models_in_one_project_are_summed`). Avoiding double counts (the same building in both tools) stays the user's job; the stage default only applies when Rhino connects first.
3. **Revit → Rhino path.** Confirm the layer names of a real Revit DWG export, and whether IFC import (via a plug-in) gives better categories than DWG.
4. **Rhino.Inside.Revit** users run Rhino inside Revit on Windows; out of scope, they already have the Revit connector.

## 12. Install, settings and the Mac test (M19, 2026-12-06)

**Install (macOS).** `tools/package-rhino.sh` builds the plug-in and packs it with `yak build` (`tools/rhino/manifest.yml`) into `artifacts/rhino/costlive-<version>-rh8_22-any.yak`; `--install` unpacks it into `~/Library/Application Support/McNeel/Rhinoceros/packages/8.0/CostLive/<version>/`, as `yak install` would. Restart Rhino; the log line `CostLive 0.1.0 loaded in rhino-8.22` confirms the load.

**Settings.** `~/Library/Application Support/CostLive/connector.json` (Windows: `%AppData%\CostLive\connector.json`, shared with the Revit connector): `serverUrl`, `dashboardUrl`, `projectId`, `deviceToken`, plus Rhino's `layerPreset` (`CostLive default` or `Revit DWG export (AIA)`), `layerPresetFile` (a firm's JSON table, §4.2) and `includeHiddenLayers`. Written with defaults on first use. Log: `connector-rhino.log` in the same folder.

**Panel.** Registered with the `System.Drawing.Icon` overload of `Panels.RegisterPanel`. The assembly-resource overload registered nothing on Rhino 8 for Mac (no error, no panel), found in this test. The panel shows the connection status (refreshed every second), Connect/Disconnect and Resync, and the dashboard at `?embed=rhino` (spec 05 §3, same compact layout as Revit's pane). The dashboard's select, heatmap and connection wording follows `ConnectorStatus.host` (`Select 1 element in Rhino`, `Color the Rhino view by cost`).

**Manual test on Rhino 8.22, macOS (Apple silicon), local Docker stack.** Scripted with `rhinocode` (Rhino's CLI; needs `DOTNET_ROLL_FORWARD=Major` because it targets .NET 7). Model: the R1 mass, a 100 × 60 × 39 ft box on a `Massing` layer, saved as `artifacts/rhino/r1-mass-test.3dm` (not committed).

| Check | Result |
|---|---|
| Plug-in loads from the Yak package folder at startup | Pass |
| Connect: snapshot of 7 elements (mass, 3 floors, facade, glazing, roof) | Pass: 162–227 ms extraction, `Hello` with `Host = Rhino`, `rhino-8.22` |
| New project connected first from Rhino gets Concept stage | Pass: `Likely $2.80M – $4.55M · Concept` |
| Estimate matches R1 | Pass: GFA 18,000 SF, $3,499,057, $194.39/SF, 100% priced |
| Raise the mass to 52 ft | Pass: 4 floors, GFA 24,000, +$1,121,127, change "added 1 floor" |
| Lower it back to 39 ft | Pass: `#floor-3` removed, total back to $3,499,057 exactly |
| Edit to recomputed estimate | 283 ms (plug-in "Recorded" log line → server `computedAt`) |
| Heatmap from the dashboard | Pass: the mass drawn in its bucket colour by the conduit; file not modified |
| Select from the dashboard (roof line) | Pass: the derived `#roof` id selects its mass, a 53-bit id round-trip through the browser |
| Close the document | Pass: disconnects |
| Panel with the embedded dashboard | Pass after the registration fix above |

Not yet done: a 3-mass scheme, the AIA preset on a real Revit DWG export (§11 Q3), Rhino 8 for Windows, and `CostLiveClassify` by hand.


### 12.1 Sample building models (M19, 2026-12-06)

A mass is only the Concept-stage path. Two scripted sample models show element-by-element pricing from a layered Rhino model (scripts in `tools/rhino/`, run in an open document with `rhinocode script` or the ScriptEditor; the `.3dm` files are not committed). Renders and dashboards: `docs/screenshots/`.

| Model | What is modelled | Result (sample library, Schematic Design, location 1.00) |
|---|---|---|
| `sample_office.py`: 4-storey office, 120 × 72 ft, 13 ft floor to floor, steel frame on a 24 ft grid | 602 elements: pad and strip footings, slab on grade, 3 composite decks, 96 steel columns and 152 steel beams (`Structure::Steel::…`), brick end walls and podium with punched windows, 144 curtain wall modules, concrete core, partitions, 75 windows, 22 doors, stairs, rails, ceilings, TPO roof on deck, parapets, plant room | GFA 33,930 SF, **$7.65M**, $225/SF, 100% priced, snapshot of 602 elements sent in 0.4 s |
| `sample_farmhouse.py`: modern farmhouse, about 6,700 SF, light wood frame (original design) | 157 elements: stem walls and footings, slabs on grade, I-joist level 2 floor, 2x6 board-and-batten exterior walls with gable ends, wood stud partitions, glulam beams and timber posts, standing seam metal roof planes on wood rafters, shingle garage roof, stone chimney, 44 clad-wood and picture windows, entry, sliding, garage and interior doors, stair and guard | GFA 6,680 SF, **$1.91M**, $286/SF, 100% priced, every line at a wood frame rate (spec 02 rules 80–92) |

Lessons that went into the scripts and the library: the family is the parent layer path, so put the material in the path (`Structure::Steel::Column`, `Wall::Wood Stud::…`) for the family rules to fire; a roof deck on a `Floor` layer is counted as floor area (model it on the roof layer); the type name `Slab on Grade` picks the slab-on-grade rate; one element per roof plane, because a V-shaped solid has no single thickness to divide its volume by.

Known limit: `connector.json` holds one project and one device token, so switching between two documents means changing the config (or reconnecting from a second device token). A per-document project id (document user text) is the follow-up.
