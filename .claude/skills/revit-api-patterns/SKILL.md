---
name: revit-api-patterns
description: Rules and patterns for writing Revit API code in the CostLive connector (threading, ExternalEvent, DocumentChanged, parameters, units, collectors, pitfalls). Use before writing or reviewing anything in src/CostLive.Connector.Revit.
---

# Revit API patterns for CostLive

The connector spec is `docs/specs/06-connector.md`. This skill is the "how" behind it.

## 1. Threading: the rule that breaks everything if ignored

The Revit API may only be called on Revit's main thread, **inside an API context**:
- an `IExternalCommand.Execute`,
- an event handler Revit raised (`DocumentChanged`, `Idling`, `ViewActivated`…),
- an `IExternalEventHandler.Execute`.

Never call the API from SignalR callbacks, `System.Threading.Timer`, `Task.Run`, `async` continuations after an `await`, or WPF events on a non-Revit thread. It may appear to work and then crash Revit or corrupt state.

Pattern: `RevitDispatcher`

```csharp
public sealed class RevitDispatcher : IExternalEventHandler
{
    private readonly ConcurrentQueue<Action<UIApplication>> _queue = new();
    private readonly ExternalEvent _event;
    public RevitDispatcher() => _event = ExternalEvent.Create(this);   // create in OnStartup or a command

    public void Run(Action<UIApplication> action) { _queue.Enqueue(action); _event.Raise(); }

    public void Execute(UIApplication app)
    {
        while (_queue.TryDequeue(out var action))
        {
            try { action(app); } catch (Exception ex) { FileLog.Error(ex); }
        }
    }
    public string GetName() => "CostLive dispatcher";
}
```

- `ExternalEvent.Create` itself must run in an API context.
- `Raise()` can be called from any thread. Revit runs `Execute` when it's idle; it may batch several raises into one call, hence the queue.
- Anything that needs a result back to a background thread: complete a `TaskCompletionSource` inside the action.
- Never block Revit's thread waiting for network I/O. Extract on Revit's thread, send on a background thread.

## 2. DocumentChanged

```csharp
app.ControlledApplication.DocumentChanged += (s, e) => tracker.OnChanged(e);
```

- `e.GetDocument()`: ignore if not the tracked document.
- `e.GetAddedElementIds(filter)`, `e.GetModifiedElementIds(filter)`: pass the supported-category `ElementMulticategoryFilter`.
- `e.GetDeletedElementIds()`: the elements are gone. You can't read their category or UniqueId, so keep an `ElementId → UniqueId` cache from the snapshot and earlier changes.
- You **cannot modify the document** in this handler (no transactions). Reading is fine.
- It fires for undo/redo, sync with central, reload latest, and for host elements when a hosted element changes (adding a door modifies the wall).
- Modified `ElementType`s: find instances with
  ```csharp
  new FilteredElementCollector(doc).WhereElementIsNotElementType()
      .WherePasses(new ElementParameterFilter(
          ParameterFilterRuleFactory.CreateEqualsRule(new ElementId(BuiltInParameter.ELEM_TYPE_PARAM), typeId)))
  ```
- Keep the handler fast. Extraction of a few hundred elements is fine; for huge batches (paste of 10k elements) the buffer threshold triggers a snapshot instead.

## 3. Collectors

```csharp
var filter = new ElementMulticategoryFilter(CategoryCatalog.Supported);   // ICollection<BuiltInCategory>
var elements = new FilteredElementCollector(doc)
    .WherePasses(filter)
    .WhereElementIsNotElementType()
    .ToElements();
```

- Apply quick filters (category, class) before slow ones (parameter filters, LINQ).
- Don't call `ToElements()` twice. Dispose nothing (collectors aren't disposable).
- `ElementId.Value` (`long`) is the 2024+ API; `IntegerValue` is obsolete and removed in 2026.

## 4. Parameters and units

```csharp
static double Dbl(Element e, BuiltInParameter p) => e.get_Parameter(p)?.AsDouble() ?? 0;
static string? Str(Element e, BuiltInParameter p) => e.get_Parameter(p)?.AsValueString();
```

- **Internal units are imperial feet**: lengths in ft, areas in ft², volumes in ft³. CostLive contracts use these directly (SF, CF, LF). Never use `UnitUtils.ConvertFromInternalUnits` for contract values; only for display.
- `AsDouble()` on a missing parameter: `get_Parameter` returns null. Always null-check; a missing value is `0`.
- Type parameters live on the type: `doc.GetElement(e.GetTypeId())?.get_Parameter(...)`.
- Wall function: `(WallFunction)wallType.get_Parameter(BuiltInParameter.FUNCTION_PARAM).AsInteger()` → `.ToString()`.
- Wall kind: `((WallType)type).Kind` → `WallKind.Basic | Curtain | Stacked`.
- Door/window width: type `FAMILY_WIDTH_PARAM`, in feet → × 12 for inches.
- Computed values (`HOST_AREA_COMPUTED`, `HOST_VOLUME_COMPUTED`) can be 0 right after creation until regeneration; DocumentChanged fires after regeneration, so this is normally fine.

Parameters used by CostLive: `HOST_AREA_COMPUTED`, `HOST_VOLUME_COMPUTED`, `CURVE_ELEM_LENGTH`, `WALL_BASE_CONSTRAINT`, `WALL_STRUCTURAL_SIGNIFICANT`, `FUNCTION_PARAM`, `FLOOR_PARAM_IS_STRUCTURAL`, `FAMILY_WIDTH_PARAM`, `FAMILY_HEIGHT_PARAM`, `INSTANCE_LENGTH_PARAM`, `STRUCTURAL_FRAME_CUT_LENGTH`, `ELEM_TYPE_PARAM`.

## 5. Selection and views

```csharp
var uidoc = app.ActiveUIDocument;
var ids = requested.Select(v => new ElementId(v)).Where(id => uidoc.Document.GetElement(id) != null).ToList();
uidoc.Selection.SetElementIds(ids);
uidoc.ShowElements(ids);
```

- Must run through `RevitDispatcher`.
- `ShowElements` may switch views if the elements aren't visible in the active one. Acceptable.

## 6. Dockable pane + WebView2

- Register in `OnStartup`: `app.RegisterDockablePane(new DockablePaneId(guid), "CostLive", provider)`. Too late after startup.
- Provider sets `data.FrameworkElement = new CostPane()` and `data.InitialState = new DockablePaneState { DockPosition = DockPosition.Right }`.
- WebView2: `await webView.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, userDataFolder))` with `userDataFolder = %LocalAppData%\CostLive\WebView2`.
- Show: `app.GetDockablePane(id).Show()`.

## 7. Pitfalls checklist

- [ ] No API calls off Revit's thread (search for `Task.Run`, `await` followed by Revit calls, SignalR `On<…>` handlers touching `Document`).
- [ ] No exception escapes an event handler or `Execute` (catch and log; an unhandled exception can take Revit down).
- [ ] Family documents (`doc.IsFamilyDocument`) are refused on Connect.
- [ ] Curtain panels and mullions sent (M9); the curtain wall host is priced for its perimeter only.
- [ ] Deleted ids resolved through the cache, unknown ids ignored.
- [ ] No transactions anywhere except the heatmap painter (spec 06 §12), and that one only inside the ExternalEvent handler.
- [ ] Add-in DLL dependencies checked against other add-ins (spec 06 §9).

## 8. Testing without Revit

Revit's API can't be loaded outside Revit. Keep logic testable by pushing it into pure classes:
- `QuantityRules` (raw values → `Quantities`/`Params`),
- `ChangeBuffer` (coalescing),
- description building for deltas.

These live in `src/CostLive.Connector.Core` (`net8.0`, no Revit references) and are tested in `tests/CostLive.Connector.Core.Tests`, which runs on macOS. The Revit-touching code stays thin and is verified with the manual checklist in spec 06 §11.
