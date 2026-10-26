# Spec 06: Revit connector

`src/CostLive.Connector.Revit`, a Revit 2025/2026 add-in. Thin: it extracts element data, streams changes and handles selection. No pricing in the prototype (local engine is backlog item 6). Read skill `revit-api-patterns` before writing any Revit code.

## 1. Project

```xml
<TargetFramework>net8.0-windows</TargetFramework>
<UseWPF>true</UseWPF>
<EnableWindowsTargeting>true</EnableWindowsTargeting>   <!-- compiles on macOS -->
<RevitVersion>2025</RevitVersion>                        <!-- 2025 | 2026 -->
```

| Package | Notes |
|---|---|
| `Nice3point.Revit.Api.RevitAPI` / `.RevitAPIUI` | Version `$(RevitVersion).*`; `ExcludeAssets="runtime"`, `Private="false"`: Revit supplies the real DLLs |
| `Microsoft.AspNetCore.SignalR.Client` | 8.x (matches Revit's .NET 8 runtime) |
| `Microsoft.Web.WebView2` | Docked pane |
| `CostLive.Contracts` | Project reference |

Revit 2024 (`net48`) and 2027 are backlog item 7. Check which .NET runtime Revit 2027 uses before adding it.

## 2. Files

Pure, Revit-free logic lives in **`src/CostLive.Connector.Core`** (`net8.0`, references Contracts only) so it can be unit-tested on macOS in `tests/CostLive.Connector.Core.Tests`:

```
CostLive.Connector.Core/
  QuantityRules.cs          raw values → Quantities/Params
  ChangeBuffer.cs           thread-safe coalescing buffer
  DeltaDescriber.cs         category counts → "Modified 3 walls, added 1 door"
  SequenceCounter.cs
```

The add-in project (`CostLive.Connector.Revit`) references Core and holds only Revit-touching code:

```
App.cs                    IExternalApplication: ribbon, pane, events
Commands/ConnectCommand.cs, DisconnectCommand.cs, ShowPanelCommand.cs, ResyncCommand.cs
Config/ConnectorConfig.cs           %AppData%\CostLive\connector.json
Extraction/CategoryCatalog.cs       supported categories + exclusions
Extraction/ElementExtractor.cs      Element → ElementDto (Revit-dependent)
Tracking/ChangeTracker.cs           DocumentChanged → ChangeBuffer (Core)
Tracking/DeltaFlusher.cs            background: buffer → ModelDelta every 300 ms
Live/LiveClient.cs                  SignalR connection, Hello, pushes, handlers
Live/RevitDispatcher.cs             ExternalEvent wrapper: run an action on Revit's thread
Live/ConnectorSession.cs            one tracked document: tracker + buffer + flusher + client
UI/StatusBar.cs                     status bar text (Win32; the Revit API has no status bar call)
UI/CostPane.xaml(.cs)               IDockablePaneProvider hosting WebView2
Logging/FileLog.cs                  %AppData%\CostLive\logs\connector-yyyyMMdd.log
CostLive.addin                      manifest
```

## 3. Lifecycle

- **OnStartup:** read config; create ribbon tab `CostLive`, panel `Live Cost` with buttons Connect, Disconnect, Show Panel, Resync; register the dockable pane (fixed Guid `6f1d2a4c-9b7e-4c55-8a2b-3c0d5e9f7a11`); create `RevitDispatcher` (the `ExternalEvent` must be created here, in a valid API context); subscribe `ControlledApplication.DocumentChanged`, `DocumentClosing`.
- **Connect (command, on Revit's thread):** active document required (not a family document). Build the full snapshot synchronously (§4), then start `LiveClient` on a background task: connect → `Hello` → `PushSnapshot`. Show progress in the status bar; for large models extract in one pass and log the time.
- **Disconnect / DocumentClosing (tracked doc):** stop flusher, close hub connection.
- **Only one document is tracked** at a time: the one active when Connect was pressed. Changes in other open documents are ignored.
- **Reconnected (SignalR event, background thread):** use `RevitDispatcher` to build a snapshot on Revit's thread, then `Hello` + `PushSnapshot` (resets sequence to 1).
- **ResyncRequested:** same as Reconnected.

## 4. Extraction

Collector: `new FilteredElementCollector(doc).WherePasses(new ElementMulticategoryFilter(supported)).WhereElementIsNotElementType()`.

Exclude:
- `OST_CurtainWallPanels`, `OST_CurtainWallMullions` (curtain walls are priced by wall area, never by panels; double counting otherwise);
- elements in linked models (out of scope for the prototype);
- elements whose `ViewSpecific` is true.

Common fields:

| Field | Source |
|---|---|
| `Key` | `element.UniqueId` |
| `ElementId` | `element.Id.Value` |
| `Category` | `((BuiltInCategory)element.Category.Id.Value).ToString()` |
| `FamilyName`, `TypeName` | `doc.GetElement(element.GetTypeId()) as ElementType` → `FamilyName`, `Name`; empty string if missing |
| `Level` | `doc.GetElement(element.LevelId)?.Name`; walls: `WALL_BASE_CONSTRAINT`; null if none |
| `Phase` | `doc.GetElement(element.CreatedPhaseId)?.Name` |
| `IsDemolished` | `element.DemolishedPhaseId != ElementId.InvalidElementId` |
| `DesignOption`, `OptionKind` | `element.DesignOption` null → `Main`; else name and `IsPrimary ? Primary : Secondary` |

Quantities per category (Revit internal units are already feet: SF, CF, LF; no conversion):

| Category | AreaSf | VolumeCf | LengthLf | Count | Params |
|---|---|---|---|---|---|
| Walls | `HOST_AREA_COMPUTED` | `HOST_VOLUME_COMPUTED` | `CURVE_ELEM_LENGTH` | 1 | `Function` (type `FUNCTION_PARAM` → `WallFunction` name), `WallKind` (`WallType.Kind`), `Structural` (`WALL_STRUCTURAL_SIGNIFICANT`) |
| Floors, Roofs | `HOST_AREA_COMPUTED` | `HOST_VOLUME_COMPUTED` | | 1 | `Structural` for floors (`FLOOR_PARAM_IS_STRUCTURAL`) |
| Ceilings | `HOST_AREA_COMPUTED` | | | 1 | |
| Doors, Windows | | | | 1 | `WidthIn`, `HeightIn` from type `FAMILY_WIDTH_PARAM` / `FAMILY_HEIGHT_PARAM` (feet × 12) |
| Structural columns | | `HOST_VOLUME_COMPUTED` | `INSTANCE_LENGTH_PARAM`, fallback bounding-box height | 1 | |
| Structural framing | | `HOST_VOLUME_COMPUTED` | `STRUCTURAL_FRAME_CUT_LENGTH`, fallback `INSTANCE_LENGTH_PARAM` | 1 | |
| Structural foundations | | `HOST_VOLUME_COMPUTED` | | 1 | |
| Stairs | | | | 1 | |
| Railings | | | sum of `Railing.GetPath()` curve lengths | 1 | |

A missing parameter yields `0`, never an exception. `QuantityRules` (in Core) takes raw doubles/ints (nullable) and returns `Quantities` + `Params`, so it can be unit-tested without Revit. A missing *parameter* value (`Function`, `WallKind`, `Structural`, `WidthIn`, `HeightIn`) is omitted from `Params` rather than sent as `0`; `Function`/`WallKind` are sent only when they are one of the spec 01 §3 values (from the Revit enum names); `WidthIn`/`HeightIn` are rounded to 3 decimals, invariant culture.

## 5. Change tracking

`DocumentChanged` handler (Revit's thread, keep it fast, target < 20 ms typical):

1. Ignore events for documents other than the tracked one.
2. `added = e.GetAddedElementIds(filter)`, `modified = e.GetModifiedElementIds(filter)` with the supported-category filter; `deleted = e.GetDeletedElementIds()` (can't be filtered by category: map through the local `ElementId → Key` cache; unknown ids are ignored).
3. **Type changes:** for modified ids that are `ElementType`s of a supported category, add all their instances (`FilteredElementCollector` + `ElementParameterFilter` on `ELEM_TYPE_PARAM` = type id) to `modified`.
4. Extract every added or modified element to `ElementDto` now (the element can't be read later from another thread). Put upserts and removals in `ChangeBuffer`; update the `ElementId → Key` cache.

`ChangeBuffer` (lock-protected): a dictionary by key; a later change for the same key replaces the earlier one; a removal after an upsert wins; an upsert after a removal (undo) wins.

`DeltaFlusher` (background timer, 300 ms): if the buffer is non-empty, swap it out, build `ModelDelta` with the next sequence and a description (`"Modified 3 walls, added 1 door"`, from category counts), push it, await `PushAck`. If `ResyncRequired`, trigger resync. If the buffer holds more than 5,000 entries, send a snapshot instead (built via `RevitDispatcher`). If disconnected, keep buffering; on reconnect the snapshot supersedes the buffer, so clear it.

Ordering: a snapshot request first marks a snapshot *pending* (atomically with the flusher's ready-check + swap), then extracts on Revit's thread and clears the buffer in the same step. While a snapshot is pending, no deltas are sent; changes made after its extraction stay buffered and go out as deltas (sequence 2, 3, …) once the snapshot is acknowledged. A failed delta push is not retried: it triggers a snapshot instead.

Undo, redo, sync with central and reload latest all raise `DocumentChanged` and are handled the same way.

## 6. Selection

`SelectElements(long[] ids)` arrives on a SignalR thread → `RevitDispatcher.Run(app => …)`:
- keep ids that still exist in the tracked document;
- `uidoc.Selection.SetElementIds(ids)`; `uidoc.ShowElements(ids)` (zooms the active view);
- if the tracked document isn't active, do nothing and log.

## 7. Docked pane

WebView2 navigates to `{dashboardUrl}/projects/{projectId}?embed=revit`. New-window requests (the "Open full dashboard" link) open in the system browser. WebView2 user data folder: `%LocalAppData%\CostLive\WebView2` (the default folder next to Revit.exe isn't writable). If the WebView2 runtime is missing, show a text message with a download link instead of crashing.

## 8. Config (`%AppData%\CostLive\connector.json`)

```json
{
  "serverUrl": "http://localhost:5080",
  "dashboardUrl": "http://localhost:5174",
  "projectId": "00000000-0000-0000-0000-00000000b001"
}
```

When Revit runs in Parallels and the stack runs on the Mac, use the Mac's address on the Parallels network (e.g. `http://10.211.55.2:5080`) and allow it in the API's CORS origins.

## 9. Dependency spike (first task of M5)

The SignalR client brings `Microsoft.Extensions.*` and `System.Text.Json` versions that other add-ins may also load at different versions in the same Revit process.
1. Build a minimal add-in that connects to the hub and sends `Hello`.
2. Load it in Revit 2025 with a couple of common add-ins installed (e.g. pyRevit).
3. If it fails with `FileLoadException` / version conflicts: check Revit 2026's add-in dependency isolation first; else implement `LiveClient` on `System.Net.WebSockets.ClientWebSocket` speaking the SignalR JSON hub protocol (handshake + invocation + completion messages only), with no extra dependencies.

Record the outcome in this spec.

## 10. Manifest and install

`CostLive.addin`: `<AddIn Type="Application">`, `Name` CostLive, `Assembly` absolute path to `CostLive.Connector.Revit.dll`, fixed `AddInId` `0b7c6a52-3f1e-4d8a-9e2f-6a4b1c8d7e30`, `FullClassName` `CostLive.Connector.Revit.App`, `VendorId` `COSTLIVE`.

`tools/install-connector.ps1 -RevitVersion 2025`: build Release, copy the output to `%AppData%\CostLive\Connector\2025\`, write the `.addin` to `%AppData%\Autodesk\Revit\Addins\2025\` with that path.

## 11. Manual test checklist (Windows, Snowdon Towers sample)

- [ ] Ribbon tab appears; pane docks and shows the embedded dashboard
- [ ] Connect: first estimate < 30 s; extraction time logged
- [ ] Move a wall end: total changes < 1 s
- [ ] Change a wall type: all instances re-priced
- [ ] Delete 10 windows, then undo: total returns to the exact previous value
- [ ] Click a top driver: elements selected and zoomed
- [ ] Stop the API, edit, restart the API: reconnects, snapshot, correct total
- [ ] Curtain wall: panels/mullions not in the element count
- [ ] Revit stays responsive during all of the above (no UI freezes > 200 ms from the add-in)
