# Spec 06: Revit connector

`src/CostLive.Connector.Revit`, a Revit 2025/2026/2027 add-in (2025/2026 build `net8.0-windows`, 2027 builds `net10.0-windows` with `-p:RevitVersion=2027`; Revit 2027 runs on .NET 10). Thin: it extracts element data, streams changes and handles selection. No pricing in the prototype (local engine is backlog item 6). Read skill `revit-api-patterns` before writing any Revit code.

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

Pure, Revit-free logic lives in **`src/CostLive.Connector.Core`** (`net8.0`, references Contracts and the SignalR client) so it can be unit-tested on macOS in `tests/CostLive.Connector.Core.Tests`, and is shared with the Rhino connector (spec 11):

```
CostLive.Connector.Core/
  QuantityRules.cs          raw values → Quantities/Params
  ChangeBuffer.cs           thread-safe coalescing buffer
  DeltaDescriber.cs         category counts → "Modified 3 walls, added 1 door"
  SequenceCounter.cs
  Live/LiveClient.cs        SignalR connection, Hello, pushes, handlers, reconnect (moved from the add-in in M19)
  Live/LiveSession.cs       buffer + sequence + client + flusher; host work goes through ILiveHost
  Live/DeltaFlusher.cs      background: buffer → ModelDelta every 300 ms
  Live/ILiveHost.cs         what a host provides: Post to its thread, extract, select, heatmap, rejected
  Live/IConnectorLog.cs     log sink (the add-in routes it to FileLog)
```

The add-in project (`CostLive.Connector.Revit`) references Core and holds only Revit-touching code:

```
App.cs                    IExternalApplication: ribbon, pane, events
Commands/ConnectCommand.cs, DisconnectCommand.cs, ShowPanelCommand.cs, ResyncCommand.cs
Config/ConnectorConfig.cs           %AppData%\CostLive\connector.json
Extraction/CategoryCatalog.cs       supported categories + exclusions
Extraction/ElementExtractor.cs      Element → ElementDto (Revit-dependent)
Tracking/ChangeTracker.cs           DocumentChanged → ChangeBuffer (Core)
Live/RevitDispatcher.cs             ExternalEvent wrapper: run an action on Revit's thread
Live/ConnectorSession.cs            one tracked document: ILiveHost for Core's LiveSession + tracker, extraction, select, heatmap
Live/HeatmapPainter.cs              view graphic overrides for ApplyHeatmap / HeatmapCleared (§12)
UI/StatusBar.cs                     status bar text (Win32; the Revit API has no status bar call)
UI/CostPane.xaml(.cs)               IDockablePaneProvider hosting WebView2
Logging/FileLog.cs                  %AppData%\CostLive\logs\connector-yyyyMMdd.log
Logging/FileConnectorLog.cs         IConnectorLog (Core) → FileLog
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
- unplaced rooms and areas (`SpatialElement.Location` is null);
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
| Curtain panels | `HOST_AREA_COMPUTED` | | | 1 | `Material` |
| Curtain mullions | | | `CURVE_ELEM_LENGTH`, fallback `LocationCurve` length | 1 | |
| Casework, plumbing fixtures, specialty equipment, generic models | `HOST_AREA_COMPUTED` when reported | `HOST_VOLUME_COMPUTED` when reported | | 1 | `Material` |
| Toposolid | `HOST_AREA_COMPUTED` | `HOST_VOLUME_COMPUTED` | | 1 | `Material` |
| Rooms | `Room.Area` | `Room.Volume` | `Room.Perimeter` | 1 | `FloorFinish`, `WallFinish`, `CeilingFinish`, `BaseFinish` (`ROOM_FINISH_FLOOR` / `_WALL` / `_CEILING` / `_BASE`, trimmed, omitted when empty), `HeightFt` (`Room.UnboundedHeight`, 3 decimals, invariant) |
| Areas | `Area.Area` | | | 1 | `AreaScheme` (`Area.AreaScheme.Name`) |

Since M9 curtain panels and mullions are sent: the curtain wall host is priced only for perimeter work (spec 02 appendix B rule 1), so panels and mullions don't double count.

**Names of type-less elements:** rooms send `FamilyName = "Room"`, areas `"Area"`; `TypeName` is the `ROOM_NAME` parameter (falls back to `Element.Name`).

**Material** (`Params["Material"]`): instance `MATERIAL_ID_PARAM`, else type `MATERIAL_ID_PARAM`, else the first layer with a material of a compound type (toposolid); the material element's `Name`.

**Layers** (walls, floors, roofs, ceilings; spec 01 §7.1): `type is HostObjAttributes` → `GetCompoundStructure()` (null for curtain and stacked walls, in-place families) → `GetLayers()` in Revit order (exterior first for walls, top first for floors and roofs). Per layer: `Function` = `MaterialFunctionAssignment` name (layers with `None` or unknown functions are dropped), `Material` = `doc.GetElement(layer.MaterialId)?.Name`, `ThicknessFt` = `layer.Width` (0 for membranes), `AreaSf` = the element's `HOST_AREA_COMPUTED`, `VolumeCf` = area × width. Changing a type's structure or a layer material on the type modifies the type, so every instance is re-extracted (§5 step 3); renaming a `Material` element alone does not.

**Design option set:** `DesignOptionSet` = name of the element `doc.GetElement(option.get_Parameter(OPTION_SET_ID).AsElementId())`; null for main-model elements.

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
  "projectId": "00000000-0000-0000-0000-00000000b001",
  "deviceToken": "cld_…"
}
```

`deviceToken` (M11, spec 04 §6): created in the dashboard under Settings → Devices (owner or architect; optionally limited to one project), shown once, pasted here. The connector sends it as the SignalR access token (`AccessTokenProvider`). The server answers a missing, unknown or revoked token with 401 at connect; the connector then stops retrying and shows "CostLive refused this connector's device token…" in the pane (same path as a rejected `Hello`). A `Hello` for a project outside the token's organization or scope is rejected with the reason. Revoking a token cuts long-polling connections at once; a WebSocket connection keeps its current session until its next `Hello` (reconnect or new snapshot), which is refused. Against a Development API (`Auth:Mode=Dev`) a dev sign-in JWT also works in `deviceToken`.

When Revit runs in Parallels and the stack runs on the Mac, use the Mac's address on the Parallels network (e.g. `http://10.211.55.2:5080`) and allow it in the API's CORS origins.

## 9. Dependency spike (first task of M5)

The SignalR client brings `Microsoft.Extensions.*` and `System.Text.Json` versions that other add-ins may also load at different versions in the same Revit process.
1. Build a minimal add-in that connects to the hub and sends `Hello`.
2. Load it in Revit 2025 with a couple of common add-ins installed (e.g. pyRevit).
3. If it fails with `FileLoadException` / version conflicts: check Revit 2026's add-in dependency isolation first; else implement `LiveClient` on `System.Net.WebSockets.ClientWebSocket` speaking the SignalR JSON hub protocol (handshake + invocation + completion messages only), with no extra dependencies.

Record the outcome in this spec.

## 10. Manifest and install

`CostLive.addin`: `<AddIn Type="Application">`, `Name` CostLive, `Assembly` absolute path to `CostLive.Connector.Revit.dll`, fixed `AddInId` `0b7c6a52-3f1e-4d8a-9e2f-6a4b1c8d7e30`, `FullClassName` `CostLive.Connector.Revit.App`, `VendorId` `COSTLIVE`.

`tools/install-connector.ps1 -RevitVersion 2025|2026|2027`: build Release, copy the output to `%AppData%\CostLive\Connector\<version>\`, write the `.addin` to `%AppData%\Autodesk\Revit\Addins\<version>\` with that path. `-BuildOutput <dir>` skips the build and installs one made elsewhere: a Windows VM without the .NET SDK installs the Mac's build over the Parallels share, e.g. `dotnet build src/CostLive.Connector.Revit -c Release -p:RevitVersion=2027 -o artifacts/revit2027` on the Mac, then `install-connector.ps1 -RevitVersion 2027 -BuildOutput \\Mac\Home\…\artifacts\revit2027` in the VM.

## 11. Manual test checklist (Windows, Snowdon Towers sample)

- [ ] Ribbon tab appears; pane docks and shows the embedded dashboard
- [ ] Connect: first estimate < 30 s; extraction time logged
- [ ] Move a wall end: total changes < 1 s
- [ ] Change a wall type: all instances re-priced
- [ ] Delete 10 windows, then undo: total returns to the exact previous value
- [ ] Click a top driver: elements selected and zoomed
- [ ] Stop the API, edit, restart the API: reconnects, snapshot, correct total
- [ ] Curtain wall: host priced for perimeter only; panels and mullions appear as their own lines (B2020.21–.29, B2020.23)
- [ ] Revit stays responsive during all of the above (no UI freezes > 200 ms from the add-in)
- [ ] M9: a compound wall shows assembly lines; editing a layer material in the type re-prices every instance
- [ ] M9: rooms with finishes add C30 lines; a gross area scheme sets GFA
- [ ] M9: heatmap colors the active view; clear removes every override; Undo reverts a heatmap

### 11.1 First live run: Revit 2027.4 in Parallels (2026-12-06)

Windows 11 on ARM in Parallels on an Apple Silicon Mac, Revit 2027.4 (x64, emulated), Snowdon Towers Sample Architectural (copy in `C:\Users\Public\CostLiveTest`). API and dashboard in Docker on the Mac at `10.211.55.2`; project *Revit Live Office* made with the dashboard's New project flow, budget $9M, its own device token.

| Item | Result |
|---|---|
| Add-in loads in Revit 2027 (net10.0 build, no code changes) | Pass: `CostLive 0.1.0 starting in Revit 2027` |
| Ribbon tab and docked pane with the embedded dashboard | Pass. The ribbon buttons show text only: their icons don't render in 2027 (follow-up) |
| Connect: first estimate < 30 s | **Fail here**: extraction 53.9 s for 5,589 elements, snapshot sent in 3.1 s. Emulated x64 on ARM; Revit shows Not Responding while extracting (the extraction is synchronous by design, §3). Needs a native x64 machine to judge, and a progress note or batched extraction |
| Estimate | $23,891,704 · $412.20/SF · 91.0% priced · Schematic range $20.31M–$30.81M |
| Budget alert | Pass: *Over budget by $14.89M* in the pane at revision 1 |
| Delete then undo | Pass with one door: `Modified 1 wall, removed 1 door` −$2,355.18, then `added 1 door` +$2,355.18, total back to the exact value. DocumentChanged handled in 74 ms; committed on the server about 1.2 s after the edit |
| Other checklist items | Not run yet |

Screenshot: `docs/screenshots/revit2027-live.jpg`.

## 12. Heatmap (M9)

The dashboard calls `RequestHeatmap(projectId, metric)`; the server sends `ApplyHeatmap(HeatmapDto)` to `connector:{projectId}` (spec 04 §3) and `ClearHeatmap` → `HeatmapCleared`.

`LiveClient` handles both on a SignalR thread and only hands them to `ConnectorSession`, which queues them on `RevitDispatcher` (hard rule 3). `Live/HeatmapPainter.cs` runs inside the `ExternalEvent` handler:

1. The tracked document must be the active one, not read-only and not already in a transaction (`doc.IsModifiable`); the active view must allow overrides (`View.AreGraphicsOverridesAllowed()`). Otherwise log and do nothing.
2. One transaction `CostLive heatmap`: reset the overrides this painter set earlier in that view, then per bucket an `OverrideGraphicSettings` with the bucket color (`#RRGGBB` → `Autodesk.Revit.DB.Color`) as projection and cut line color and as surface and cut foreground pattern color, using the document's solid fill pattern (`FillPatternElement` whose `GetFillPattern().IsSolidFill`); `view.SetElementOverrides(id, settings)` for every id that still exists. Commit; on error roll back and log.
3. The painter remembers view → ids. `HeatmapCleared` opens one transaction `CostLive heatmap (clear)` that sets an empty `OverrideGraphicSettings` on every remembered id in every remembered view that still exists.

This is the connector's only document change. It is view-only and undoable (one Undo step per heatmap). Overrides were expected to modify only the view, but the first Revit run (2026-12-06) showed them reporting the painted elements as modified, which filled the change log with "Modified…" rows. The change tracker therefore keeps the last element it sent per id and drops a modification whose extracted element is equal in content (`CostLive.Connector.Core.ElementContent.Same`: every field, params and layers by value). Any edit that leaves the sent fields unchanged (heatmap colours, hiding, moving a tag) never reaches the server. The Rhino tracker applies the same check. Budget alerts (`BudgetAlert`) are only logged by the connector in M9; the docked dashboard shows them.

Compile-only on macOS; the manual checks are in §11.

## 13. Distribution and update check (M12)

**Package.** `tools/package-connector.sh` builds Release for Revit 2025 and 2026; the csproj picks the Revit API package per version (`RevitApiPackageVersion`: 2025.4.60 / 2026.4.10). The zip holds `2025\`, `2026\`, the `.addin` template, `VERSION`, `README.txt`, `Install-CostLive.ps1`, `Uninstall-CostLive.ps1`. Revit's own API DLLs are never shipped.

**Install (per user, no admin).** `Install-CostLive.ps1` from the extracted zip: refuses while Revit runs; for each packaged version whose Revit is installed (or `-AllVersions` / `-RevitVersion 2026`): copy to `%AppData%\CostLive\Connector\<version>\`, `Unblock-File` (downloaded zips carry the internet zone mark, which Revit refuses to load), write `%AppData%\Autodesk\Revit\Addins\<version>\CostLive.addin` with the absolute DLL path. `-ServerUrl` / `-DashboardUrl` / `-ProjectId` write `connector.json` only if it doesn't exist (or with `-Configure`). On AWS the server and dashboard URL are the same public address (the load balancer routes `/hubs` and `/api` to the API). `Uninstall-CostLive.ps1` removes the `.addin` files and the install folders (settings and logs stay unless `-RemoveSettings`). `tools/install-connector.ps1` stays the developer path (build from source + install one version).

**Update check.** `connector.json` `checkForUpdates` (default `true`). In `OnStartup`, after the pane is registered, `App` starts one `GET {serverUrl}/api/connector/latest` (5 s timeout) on a thread-pool thread; no Revit API is touched. `CostLive.Connector.Core.UpdateCheck` (unit-tested on macOS) compares versions (`1.2.3`, suffixes ignored): newer → "available" notice; below `minSupported` → "required" notice. 204, errors and timeouts mean no notice. The notice is a dismissible banner above the docked dashboard (`CostPane.ShowUpdateNotice`, on the pane's WPF dispatcher) with a Download link (https only). Nothing installs itself; the user runs the new installer.

**Not done yet (needs Windows):** an MSI (WiX v5 `Scope="perUser"`; WiX needs Windows to build) and code signing; see `docs/deploy-aws.md` §11. Manual checks on Windows: install from a browser-downloaded zip for 2025 and 2026; banner appears with `Connector:LatestVersion` set higher; no banner on 204 or with the server down; Revit starts normally with the server unreachable.
