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
    string RevitVersion);       // e.g. "2025" or "fake"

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
