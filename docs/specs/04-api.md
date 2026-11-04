# Spec 04: API

`src/CostLive.Api`, ASP.NET Core `net10.0`, minimal APIs grouped by feature. Listens on `http://localhost:5080` in Development.

## 1. Project layout

```
src/CostLive.Api/
  Program.cs                 composition only
  Data/                      CostLiveDbContext, entities, configurations, Migrations/, DbSeeder
  Live/                      LiveHub, LivePipeline, BroadcastCoalescer
  Pricing/                   ProjectStateStore, ProjectState, PricingContextLoader
  Features/Projects/         endpoints + request/response types
  Features/Estimates/
  Features/Mapping/
  Features/Library/
  Infrastructure/            JSON options, ProblemDetails, clock (ISystemClock-like TimeProvider)
```

Use `TimeProvider` for all timestamps (tests inject a fake). JSON options per spec 01 §1, shared by REST and SignalR.

## 2. REST endpoints

Base `/api`. Errors are RFC 7807 ProblemDetails; validation errors are 400 with `errors`. Unknown project → 404.

| Method | Path | Body / query | Response |
|---|---|---|---|
| GET | `/api/health` | | `{ status: "ok", db: "ok" }` |
| GET | `/api/health/live` | | M12: `{ status: "ok", checks: {} }`; no dependencies (liveness probe) |
| GET | `/api/health/ready` | | M12: `{ status, checks: { db, shutdown, redis? } }`; 503 when any fails (readiness probe; spec 08 §9) |
| GET | `/api/connector/latest` | | M12: `ConnectorRelease { version, downloadUrl?, minSupported? }` from `Connector:*` config; **204** when `Connector:LatestVersion` is unset (spec 06 §13) |
| GET | `/api/projects` | | `ProjectSummary[]` |
| GET | `/api/projects/{id}` | | `ProjectDetail` |
| POST | `/api/projects` | `CreateProject { name, buildingType?, locationFactorId, costLibraryId, budget? }` | 201 `ProjectDetail` |
| PATCH | `/api/projects/{id}` | `UpdateProject { name?, budget?, clearBudget?, gfaOverrideSf?, clearGfaOverride?, locationFactorId?, costLibraryId?, designStage?, budgetNearPercent? }` | `ProjectDetail`; triggers re-price |
| GET | `/api/projects/{id}/estimate` | | `EstimateDto` (current) |
| GET | `/api/projects/{id}/timeline` | `?limit=200` (max 1000) | `TimelinePoint[]` newest last |
| GET | `/api/projects/{id}/markups` | | `MarkupDto[]` |
| PUT | `/api/projects/{id}/markups` | `MarkupDto[]` (replaces all) | `MarkupDto[]`; triggers re-price |
| GET | `/api/projects/{id}/mapping-rules` | | `MappingRuleDto[]` (firm-wide + project) |
| POST | `/api/projects/{id}/mapping-rules` | `CreateMappingRule` | 201 `MappingRuleDto`; triggers re-price |
| DELETE | `/api/projects/{id}/mapping-rules/{ruleId}` | | 204; triggers re-price |
| GET | `/api/cost-libraries` | | `CostLibraryDto[]` |
| GET | `/api/cost-libraries/{id}/items` | `?search=&unit=` | `CostItemDto[]` |
| GET | `/api/location-factors` | | `LocationFactorDto[]` |

Types (API-only, live in `Features/*`; mirrored in `web/src/types/api.ts`):

```
ProjectSummary   { id, name, buildingType, totalCost, costPerSf, updatedAt, connector: ConnectorStatus }
ProjectDetail    { id, name, buildingType, budget, gfaOverrideSf, locationFactor: LocationFactorDto,
                   costLibrary: CostLibraryDto, connector: ConnectorStatus,
                   designStage: DesignStage, budgetNearPercent }                    // M9
TimelinePoint    { at, revision, totalCost, deltaCost, description, kind }
MarkupDto        { name, percent, sortOrder }
MappingRuleDto   { id, scope: "firm"|"project", category, typeNameEquals?, typeNameContains?,
                   familyNameContains?, paramKey?, paramValue?, quantitySource, costItemCode, priority,
                   materialContains?, layerFunction?, roomFinish? }                 // M9: layer and finish rules
CreateMappingRule { category, typeNameEquals, costItemCode, quantitySource }   // prototype: exact-type only
CostLibraryDto   { id, name, source, isSample }
CostItemDto      { code, uniformat, description, unit, rate, wasteFactor, carbonFactor? }   // M9: kgCO2e per unit
LocationFactorDto { id, regionCode, name, factor, isSample }
```

M9 fields are additive. `UpdateProject.designStage` is a `DesignStage` name (spec 01 §7.4); `budgetNearPercent` must be in `[0, 1)` (400 otherwise). The `web/src/types/api.ts` mirror of the M9 fields belongs to the dashboard v2 work (M13).

`CreateMappingRule` rules: the API sets `priority = 1000`, `project_id = {id}`, the project's library; validates that the code exists, is not `GSF`, and the unit matches `quantitySource` (spec 02 §1). If a project rule with the same `category + typeNameEquals` exists, replace it (one exact rule per type).

CORS: Development allows `http://localhost:5174` with credentials (SignalR needs it).

## 3. SignalR hub: `/hubs/live` (`LiveHub`)

Client → server methods:

| Method | Caller | Args | Returns | Effect |
|---|---|---|---|---|
| `Hello` | connector | `ConnectorHello` | `HelloResult` | Version check; upsert `models` row; join group `connector:{projectId}`; remember `(connectionId → projectId, modelKey)`; broadcast `ConnectorStatus(connected)` |
| `PushSnapshot` | connector | `ModelSnapshot` | `PushAck` | Pipeline §4 |
| `PushDelta` | connector | `ModelDelta` | `PushAck` | Pipeline §4 |
| `WatchProject` | dashboard | `Guid projectId` | `EstimateDto` | Join group `project:{projectId}`; return current estimate; also send current `ConnectorStatus` |
| `UnwatchProject` | dashboard | `Guid projectId` | | Leave group |
| `RequestSelect` | dashboard | `Guid projectId, long[] elementIds` (max 5,000) | | Forward `SelectElements` to `connector:{projectId}` |
| `RequestHeatmap` | dashboard | `Guid projectId, string metric` (`"cost"` \| `"costPerSf"`) | `HeatmapDto` | Build the heatmap from the project's current model (spec 02 §16.2) under the project lock; send `ApplyHeatmap(HeatmapDto)` to `connector:{projectId}`; return the same DTO so the dashboard can draw the legend. Unknown metric or project → `HubException` |
| `ClearHeatmap` | dashboard | `Guid projectId` | | Send `HeatmapCleared` to `connector:{projectId}` |

Server events added in M9 (spec 01 §7.5): `ApplyHeatmap` and `HeatmapCleared` to connectors; `BudgetAlert(BudgetAlertDto)` to `project:{id}` **and** `connector:{id}` (a connection in both groups, like the fake driver, receives it twice).

Rules:
- `PushSnapshot`/`PushDelta` from a connection that hasn't sent an accepted `Hello` → `HubException("Hello required")`.
- `ProjectId`/`ModelKey` in a push must match the connection's `Hello`.
- On disconnect of a connector connection: broadcast `ConnectorStatus(connected: false)`. Elements stay; the dashboard shows the last estimate as stale.
- Max message size: 32 MB (snapshots of large models). Keep-alive 15 s, client timeout 60 s.

## 4. Live pipeline (`LivePipeline`)

Per push, under the project's lock (`ProjectState.Lock`, a `SemaphoreSlim(1)`):

1. Load `ProjectState` on first use: project settings, `PricingContext` (validated), elements from DB, priced cache, current estimate.
2. **Snapshot**: replace the model's elements in memory; in one DB transaction delete the model's elements and bulk insert the new set (batches of 1,000); set `models.last_sequence = Sequence`. Re-price all elements of that model.
   **Delta**: sequence check (spec 01 §4). Apply upserts and removals in memory and in one DB transaction (upsert via `INSERT … ON CONFLICT (model_id, key) DO UPDATE`). Re-price only upserted keys; drop removed keys from the cache. Set `last_sequence`.
   Each re-priced or removed element updates the project's `EstimateAccumulator` (remove the old priced element, add the new one; spec 02 §16), so step 3 never walks the whole model.
3. Aggregate (`EstimateAccumulator.Build()`) → new `EstimateCore`. `revision = project.current_revision + 1`. `deltaCost = newTotal − previousTotal`.
4. Insert `change_events`; update `projects.current_revision`; snapshot row if due (spec 03).
5. Build `EstimateDto` with `LastChange = ChangeSummary(description, deltaCost, at)`.
6. Release the lock, then hand the DTO to `BroadcastCoalescer`. If `BudgetStatus` changed from the previous estimate's, also send `BudgetAlert` right away (not coalesced): on a change **to** `Near` or `Over`, or **back to** `Under` from either. `None → Under` (first estimate, budget set) and losing the budget send nothing. Payload `BudgetAlertDto(projectId, revision, status, totalCost, budget, variance = total − budget, at)`.

`BroadcastCoalescer`: per project, sends `EstimateUpdated` at most every 250 ms. If newer estimates arrive inside the window, only the latest is sent at the end of the window. The first estimate after a quiet period goes out immediately.

**Pricing changes** (markups, rules, project settings): rebuild `PricingContext`, re-price everything, then steps 3–6 with `kind = pricing` and a description like `Mapped "SIP Panel 6in" → C1010.10`.

**Multiple models per project:** elements of all models are priced together. The prototype tests with one model.

Server-side targets: delta of 50 elements → broadcast ≤ 150 ms p95 (excluding coalescing delay); snapshot of 20,000 elements ≤ 3 s.

## 5. Configuration

| Key | Default (Development) |
|---|---|
| `ConnectionStrings:Db` | `Host=localhost;Port=5433;Database=costlive;Username=costlive;Password=costlive_dev` |
| `Cors:Origins` | `http://localhost:5174` |
| `Live:BroadcastIntervalMs` | `250` |
| `Live:SnapshotIntervalSeconds` | `10` |
| `Redis:ConnectionString`, `Redis:KeyPrefix`, `Redis:OwnerLeaseSeconds`, `Redis:OwnerIdleSeconds` | unset (off), `costlive`, `30`, `600`: backplane + project leases (spec 08 §7) |
| `Telemetry:OtlpEndpoint` / `OTEL_EXPORTER_OTLP_ENDPOINT`, `Telemetry:OtlpProtocol`, `Telemetry:ServiceName` | unset (no export), `grpc`, `costlive-api` (spec 08 §8) |
| `RateLimiting:Enabled`, `RestPermitsPerWindow`, `HubConnectsPerWindow`, `WindowSeconds` | off in Development (on elsewhere), `600`, `60`, `60` |
| `Limits:MaxRestBodyBytes`, `Limits:MaxHubBodyBytes` | 10 MB, 33 MB |
| `ForwardedHeaders:Enabled`, `ForwardedHeaders:ForwardLimit` | `false`, `1` (Azure: `true`, `2`) |
| `Shutdown:TimeoutSeconds` | `20` |
| `Connector:LatestVersion`, `Connector:DownloadUrl`, `Connector:MinSupported` | unset |

`dotnet CostLive.Api.dll --migrate` applies pending migrations and exits (release step; spec 08 §6). Platform wiring lives in `Platform/` (`builder.AddPlatform()`, `app.UsePlatform()`, `app.MapPlatformEndpoints()`).

## 6. Auth (prototype vs later)

Prototype: no auth, Development only, everything runs as Demo Firm. A startup check refuses to run outside Development without auth configured. Later (backlog 1): JWT from WorkOS/Auth0 for dashboards; per-connector device tokens; organization id taken from the token, never from the request body.

## 7. Tests (`tests/CostLive.Api.Tests`)

`WebApplicationFactory<Program>` + Testcontainers `postgres:17-alpine`, fake `TimeProvider`.
1. Health returns ok.
2. Hello with wrong schema version → `Accepted = false`.
3. Snapshot of the fake Demo Building → estimate total equals the engine's result for the same input.
4. Delta adds a wall → `change_events` row with correct `delta_cost`; revision + 1.
5. Sequence gap → `ResyncRequired = true`, client receives `ResyncRequested`, nothing applied.
6. Duplicate sequence → ignored, same revision.
7. POST exact mapping rule for an unpriced type → type leaves `Unpriced`, `kind = pricing` event.
8. Unit mismatch in POST rule → 400.
9. Dashboard `WatchProject` receives `EstimateUpdated` after a delta.
10. `RequestSelect` reaches the connector connection.

M9 (`EstimateDepthApiTests`):
11. Layers, design option sets, rooms and gross areas persist: after evicting the cached state the reloaded estimate is identical (assembly and room lines, GFA from areas, suggestions, carbon, range, option sets).
12. `BudgetAlert` reaches dashboard and connector exactly on `Under → Over` and `Over → Under`, not on a delta that stays `Over`.
13. `RequestHeatmap` returns the heatmap and the connector receives the same `ApplyHeatmap`; `ClearHeatmap` → `HeatmapCleared`; an unknown metric is a `HubException`.
14. PATCH `designStage` / `budgetNearPercent` re-prices (range follows the stage); a near band ≥ 1 is a 400; layer/finish rules and carbon factors are visible over REST.
15. Migration `EstimateDepth` upgrades an M8 database (Initial + old seed) to the M9 SAMPLE data.

M12 (`PlatformApiTests`, `ScaleOutTests`; spec 08 §7–9):
16. `/api/health/live` is ok without checks; `/api/health/ready` reports `db` + `shutdown` (no `redis` without Redis) and is 503 with an unreachable database while `live` stays 200.
17. `/api/connector/latest` is 204 until configured, then returns the configured release.
18. REST rate limit → 429 + `Retry-After`, health exempt; hub negotiate limit refuses the next connection; an oversized REST body is 413.
19. Shutdown flush sends a coalesced `EstimateUpdated` at once; deltas are counted and timed on meter `CostLive.Api`.
20. Two instances on one Postgres + Redis: backplane broadcast across instances, fresh reads on the non-owner, writes refused on the non-owner, takeover after release.
