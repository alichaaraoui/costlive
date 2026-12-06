# Spec 01: Contracts

All messages between the connector (or fake driver), the API and the dashboard. Source of truth: `src/CostLive.Contracts`. TypeScript mirror: `web/src/types/contracts.ts`. Change them only through skill `change-contracts`.

## 1. Conventions

- C# `record` types, `namespace CostLive.Contracts`, one file per group (`Elements.cs`, `Messages.cs`, `Estimate.cs`).
- JSON: camelCase, enums as strings, nulls omitted. Same options on hub and REST (`JsonSerializerDefaults.Web` + `JsonStringEnumConverter`).
- Money: `decimal`, serialized as a JSON number. The dashboard formats it; it never does money arithmetic beyond display.
- Quantities: `double`, in Revit internal imperial units: **SF, CF, LF, count**. No metric in contracts.
- Timestamps: `DateTimeOffset`, UTC, ISO 8601.
- IDs: `Guid` for server entities. Revit elements use `Key` (Revit `UniqueId`, stable across sessions) and `ElementId` (`long`, valid in the open session, used for selection).

## 2. Versioning

```csharp
public static class SchemaVersion
{
    public const int Current = 1;
    public const int MinSupported = 1;
}
```

- The connector sends its `SchemaVersion` in `Hello`. The server accepts versions in `[MinSupported, Current]` (both `1` today) and rejects others with a message telling the user to update.
- **Additive changes** (new optional field) keep the version. **Breaking changes** (rename, remove, change meaning or units) bump `Current`, and the server keeps a translator for the previous version until `MinSupported` is raised.
- Unknown JSON fields are ignored on both sides.

## 3. Element data

```csharp
public enum DesignOptionKind { Main, Primary, Secondary }

public sealed record Quantities(
    double AreaSf = 0,
    double VolumeCf = 0,
    double LengthLf = 0,
    int Count = 1);

public sealed record ElementDto(
    string Key,                 // Revit UniqueId
    long ElementId,             // Revit ElementId.Value
    string Category,            // BuiltInCategory name, e.g. "OST_Walls"
    string FamilyName,          // system families: e.g. "Basic Wall", "Curtain Wall", "Floor"
    string TypeName,            // e.g. "Ext - Brick on CMU"
    string? Level,
    string? Phase,              // phase created
    bool IsDemolished,
    string? DesignOption,       // null when in the main model
    DesignOptionKind OptionKind,
    Quantities Q,
    IReadOnlyDictionary<string, string>? Params = null);
```

Supported categories (prototype): `OST_Walls`, `OST_Floors`, `OST_Roofs`, `OST_Ceilings`, `OST_Doors`, `OST_Windows`, `OST_StructuralColumns`, `OST_StructuralFraming`, `OST_StructuralFoundation`, `OST_Stairs`, `OST_StairsRailing`.

Known `Params` keys (all optional, string values):

| Key | Values | Source |
|---|---|---|
| `Function` | `Exterior`, `Interior`, `Foundation`, `Retaining`, `Soffit`, `CoreShaft` | Wall type function |
| `WallKind` | `Basic`, `Curtain`, `Stacked` | `WallType.Kind` |
| `Structural` | `true`, `false` | Structural usage flag |
| `WidthIn`, `HeightIn` | number in inches | Door/window type size |

## 4. Connector → server

```csharp
public sealed record ConnectorHello(
    Guid ProjectId,
    string ModelKey,            // ProjectInformation.UniqueId
    string ModelTitle,          // document title
    int SchemaVersion,
    string ConnectorVersion,    // e.g. "0.1.0" or "fake-0.1.0"
    string RevitVersion,        // e.g. "2025", "rhino-8.22" or "fake"
    string Host = "Revit");     // "Revit" | "Rhino" (§9); older connectors omit it

public sealed record HelloResult(bool Accepted, int ServerSchemaVersion, string? Message);

public sealed record ModelSnapshot(
    Guid ProjectId,
    string ModelKey,
    long Sequence,              // starts at 1 for each connection session
    IReadOnlyList<ElementDto> Elements);

public sealed record ModelDelta(
    Guid ProjectId,
    string ModelKey,
    long Sequence,              // previous + 1
    IReadOnlyList<ElementDto> Upserts,
    IReadOnlyList<string> Removed,   // element Keys
    string? Description,             // human summary, e.g. "Modified 3 walls"
    DateTimeOffset At);

public sealed record PushAck(long Revision, bool ResyncRequired = false);
```

Rules:
- A snapshot **replaces** all elements of that model. Its `Sequence` resets the server's expected sequence.
- A delta with `Sequence == last + 1` is applied. `Sequence <= last` is a duplicate: ignored, ack with current revision. `Sequence > last + 1` is a gap: not applied, ack with `ResyncRequired = true`, and the server also sends `ResyncRequested`.
- In one delta, a key appears at most once across `Upserts` and `Removed`. The sender coalesces (last change wins).
- If `Description` is null, the server builds one: `"+{n} added/changed, −{m} removed"`.

## 5. Server → clients

```csharp
public sealed record ConnectorStatus(
    Guid ProjectId,
    bool Connected,
    string? ModelTitle,
    string? RevitVersion,
    DateTimeOffset? LastSeenAt);
```

Hub events (method names are the contract):

| Event | Payload | Sent to |
|---|---|---|
| `EstimateUpdated` | `EstimateDto` | group `project:{id}` (dashboards) |
| `ConnectorStatus` | `ConnectorStatus` | group `project:{id}` |
| `SelectElements` | `long[]` element ids | group `connector:{id}` |
| `ResyncRequested` | none | the connector connection that sent the gap |

## 6. Estimate

```csharp
public sealed record MarkupLine(string Name, decimal Percent, decimal Amount);

public sealed record LineDto(
    string CostItemCode,
    string Description,
    string Unit,                // "SF" | "CY" | "LF" | "EA" | "GSF"
    decimal Quantity,           // rounded to 2 decimals
    decimal UnitRate,           // base rate × location factor, rounded to 2
    decimal Total,              // rounded to cents
    int ElementCount,
    IReadOnlyList<long> ElementIds,   // empty for allowances
    bool IsAllowance);

public sealed record DivisionDto(string Code, string Name, decimal Total, IReadOnlyList<LineDto> Lines);

public sealed record UnpricedTypeDto(
    string Category, string FamilyName, string TypeName, int Count, IReadOnlyList<long> ElementIds);

public sealed record ChangeSummary(string Description, decimal DeltaCost, DateTimeOffset At);

public sealed record EstimateDto(
    Guid ProjectId,
    long Revision,              // increments on every applied snapshot, delta or pricing change
    DateTimeOffset ComputedAt,
    bool IsSampleData,          // true when the cost library is a sample
    decimal DirectCost,
    IReadOnlyList<MarkupLine> Markups,
    decimal TotalCost,
    double GrossFloorAreaSf,
    decimal? CostPerSf,
    decimal? Budget,
    decimal? Variance,          // TotalCost − Budget; positive = over budget
    double PricedCoverage,      // 0..1, by element count
    int ElementCount,           // included elements
    IReadOnlyList<DivisionDto> Divisions,
    IReadOnlyList<LineDto> TopDrivers,      // top 5 non-allowance lines by Total
    IReadOnlyList<UnpricedTypeDto> Unpriced,
    IReadOnlyList<string> Warnings,         // max 20
    ChangeSummary? LastChange);
```

An estimate for a project with no model yet: all totals `0`, empty lists, `Revision = 0`, `LastChange = null`.

## 7. Additive extensions (2026-11-03, still schema v1)

All new fields are optional with defaults, so v1 connectors and dashboards keep working (skill `change-contracts` §2). No `SchemaVersion` bump.

### 7.1 Layers (`ElementDto.Layers`)

Walls, floors, roofs and ceilings with a compound structure send one `LayerDto` per layer, outside to inside (walls) or top to bottom (floors, roofs):

| Field | Meaning |
|---|---|
| `Function` | `LayerFunctions`: Structure, Substrate, Insulation, Finish1, Finish2, Membrane, StructuralDeck (Revit `MaterialFunctionAssignment` names) |
| `Material` | Material name, or null when the layer has none |
| `ThicknessFt` | Layer width in feet |
| `AreaSf` | Element face area (same as `Q.AreaSf`); per layer so later variable-thickness layers can differ |
| `VolumeCf` | `AreaSf × ThicknessFt` |

Membrane layers have thickness 0 and volume 0. Elements without a compound structure (curtain walls, in-place families) send `Layers = null`.

### 7.2 New categories

| Category | Quantities | Params |
|---|---|---|
| `OST_CurtainWallPanels` | `AreaSf` | `Material` |
| `OST_CurtainWallMullions` | `LengthLf` | none |
| `OST_Casework`, `OST_PlumbingFixtures`, `OST_SpecialityEquipment`, `OST_GenericModel` | `Count = 1`, plus `AreaSf`/`VolumeCf` when the family reports them | `Material` when set |
| `OST_Toposolid` | `AreaSf` (top face), `VolumeCf` | `Material` |
| `OST_Rooms` | `AreaSf` = room area, `LengthLf` = perimeter, `VolumeCf` | `FloorFinish`, `WallFinish`, `CeilingFinish`, `BaseFinish` (Revit room finish parameters, trimmed; omitted when empty), `HeightFt` |
| `OST_Areas` | `AreaSf` | `AreaScheme` (area scheme name, e.g. "Gross Building") |

Rooms and areas are never "unpriced": rooms are priced only through finish rules and areas only feed GFA (spec 02 §10–11).

### 7.3 Design option sets

`ElementDto.DesignOptionSet` is the option set name when `DesignOption` is set. Secondary-option elements are still sent; the main estimate excludes them (spec 02 §2) and `EstimateDto.OptionSets` compares them (spec 02 §14).

### 7.4 Estimate additions

| Field | Meaning |
|---|---|
| `LineDto.CarbonKgCo2e`, `DivisionDto.CarbonKgCo2e` | Embodied carbon (A1–A3) when the cost item has a carbon factor |
| `LineDto.Source` | `Type`, `Assembly`, `Room` or `Allowance` (`LineSources`) |
| `UnpricedTypeDto.Suggestions` | Up to 3 auto-mapping proposals, best first |
| `EstimateDto.Range` | Accuracy range for the project's design stage |
| `EstimateDto.BudgetStatus` | `None` (no budget), `Under`, `Near` (within the project's near band, default 3%), `Over` |
| `EstimateDto.Carbon` | Project embodied carbon total and per SF |
| `EstimateDto.OptionSets` | Per design option set: each option's total and delta vs the primary option |
| `EstimateDto.LibraryName`, `CostIndexDate` | Which rate library version priced this estimate |

### 7.5 New hub methods and events

| Name | Direction | Payload |
|---|---|---|
| `RequestHeatmap(projectId, metric)` | dashboard → server | metric `"cost"` or `"costPerSf"`; server answers by sending `ApplyHeatmap(HeatmapDto)` to the project's connectors |
| `ClearHeatmap(projectId)` | dashboard → server | server sends `HeatmapCleared` to connectors |
| `BudgetAlert(BudgetAlertDto)` | server → dashboards and connectors | sent once on the update whose `BudgetStatus` changes to `Near` or `Over` (and back to `Under`) |

## 8. Sharing (M11, 2026-11-03, still schema v1)

Additive: two records and two server → dashboard events, sent to group `project:{id}` (members watching the project and contractors on its share link). Connectors never receive them. REST shapes are spec 04 §10.

| Event | Payload | When |
|---|---|---|
| `CommentAdded` | `ProjectCommentDto { id, projectId, targetKind ("project"\|"division"\|"line"), targetCode?, body, authorName, authorKind ("member"\|"guest"), createdAt }` | a comment is posted |
| `RateProposalUpdated` | `RateProposalDto { id, projectId, costItemCode, description, unit, currentRate, proposedRate, note?, status ("pending"\|"accepted"\|"rejected"), authorName, authorKind, createdAt, decidedAt?, decidedBy?, decisionNote? }` | a proposal is created, accepted or rejected |

`targetCode` is the UniFormat division code for `division` and the cost item code for `line`, null for `project`. Rates are `decimal` (numbers in JSON, spec 01 §1).

Connector authentication (M11) is not part of the message shapes: the connector sends its device token as the SignalR access token (spec 04 §6, spec 06 §8). `Hello` is unchanged.

## 9. Rhino host (M19, 2026-12-06, still schema v1)

Additive, so connectors already in the field keep working (spec 11 §9).

| Change | Shape | Default when missing |
|---|---|---|
| `ConnectorHello.Host` | `"Revit"` \| `"Rhino"` (`ConnectorHosts`) | `"Revit"` |
| `ConnectorStatus.Host` | same, nullable | null (dashboard shows Revit) |
| `ConnectorHello.RevitVersion` from Rhino | `"rhino-8.x"` | n/a |
| Category `OST_Mass` | `AreaSf` = sum of derived floor areas, `VolumeCf` = solid volume, `Count = 1` | n/a |
| Params on masses | `FloorToFloorFt`, `GlazingRatio`, `BuildingType` (invariant culture) | 13, 0.40, none |

`OST_Mass` is like `OST_Areas`: never priced, never listed as unpriced, not in coverage. A mass is always sent together with its derived elements, keys `{id}#floor-{n}`, `{id}#facade`, `{id}#glazing`, `{id}#roof` (spec 11 §3, §6), which are ordinary `OST_Floors`, `OST_Walls`, `OST_CurtainWallPanels` and `OST_Roofs` elements.

**Structural systems (M19, REST only, still schema v1).** `SystemComparisonDto` (`SupportedAreaSf`, `Levels`, `ModelledSystem`, `ModelledTotal`, `ModelledCostPerSf`, `ModelledStructureCost`, `ModelledCarbonKgCo2e`, `Systems`, `IsSampleData`, `Message?`, `CalibrationFactor` = 1) and `SystemOptionDto` (`Code`, `Name`, `IsModelled`, `RatePerSf`, `StructureCost`, `FoundationDelta`, `TotalCost`, `CostPerSf`, `DeltaVsModel`, `CarbonKgCo2e`, `CarbonDeltaKgCo2e`, `Notes`, `Caution?`). New records only, so nothing existing changes. Spec 02 §18.

