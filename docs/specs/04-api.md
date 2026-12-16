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
| PATCH | `/api/projects/{id}` | `UpdateProject { name?, budget?, clearBudget?, gfaOverrideSf?, clearGfaOverride?, locationFactorId?, costLibraryId?, designStage?, budgetNearPercent?, escalationMidpoint?, escalationRate?, clearEscalation?, escalationBasis? }` | `ProjectDetail`; triggers re-price. `costLibraryId` pins that library's latest version (§7) |
| DELETE | `/api/projects/{id}` | | 204. **Owner only** (`ProjectAccess.Own`; architect or viewer → 403, another firm → 404). Every project table cascades (models, elements, change events, snapshots, milestones, comments, proposals, overrides, share links, device tokens scoped to the project); an audit entry `project / delete` with the name stays. Evicts the in-memory state and connector status |
| GET | `/api/projects/{id}/estimate` | | `EstimateDto` (current) |
| GET | `/api/projects/{id}/systems` | | `SystemComparisonDto`: the live model priced as four structural systems (spec 02 §18); members viewer+ |
| GET | `/api/projects/{id}/timeline` | `?limit=200` (max 1000) | `TimelinePoint[]` newest last |
| GET | `/api/projects/{id}/markups` | | `MarkupDto[]` |
| PUT | `/api/projects/{id}/markups` | `MarkupDto[]` (replaces all) | `MarkupDto[]`; triggers re-price |
| GET | `/api/projects/{id}/mapping-rules` | | `MappingRuleDto[]` (firm-wide + project) |
| POST | `/api/projects/{id}/mapping-rules` | `CreateMappingRule` | 201 `MappingRuleDto`; triggers re-price |
| DELETE | `/api/projects/{id}/mapping-rules/{ruleId}` | | 204; triggers re-price |
| GET | `/api/cost-libraries` | | `CostLibraryDto[]` |
| GET | `/api/cost-libraries/{id}/items` | `?search=&unit=&versionId=` | `CostItemDto[]` of that version (default: latest) |
| GET | `/api/location-factors` | | `LocationFactorDto[]`: SAMPLE rows first, then metros by state and name |

Types (API-only, live in `Features/*`; mirrored in `web/src/types/api.ts`):

```
ProjectSummary   { id, name, buildingType, totalCost, costPerSf, updatedAt, connector: ConnectorStatus }
ProjectDetail    { id, name, buildingType, budget, gfaOverrideSf, locationFactor: LocationFactorDto,
                   costLibrary: CostLibraryDto, connector: ConnectorStatus,
                   designStage: DesignStage, budgetNearPercent,                    // M9
                   libraryVersion: LibraryVersionDto, escalationMidpoint?, escalationRate?,   // M10 (§7, spec 02 §17)
                   escalationBasis, marketEscalation?: MarketEscalationDto }   // LP4
TimelinePoint    { at, revision, totalCost, deltaCost, description, kind }
MarkupDto        { name, percent, sortOrder }
MappingRuleDto   { id, scope: "firm"|"project", category, typeNameEquals?, typeNameContains?,
                   familyNameContains?, paramKey?, paramValue?, quantitySource, costItemCode, priority,
                   materialContains?, layerFunction?, roomFinish? }                 // M9: layer and finish rules
CreateMappingRule { category, typeNameEquals, costItemCode, quantitySource }   // prototype: exact-type only
CostLibraryDto   { id, name, source, isSample }
CostItemDto      { code, uniformat, description, unit, rate, wasteFactor, carbonFactor? }   // M9: kgCO2e per unit
LocationFactorDto { id, regionCode, name, factor, isSample,
                    state?, laborFactor?, laborShare?, basis?, sourceNote? }          // LP4 (spec 12 §5)
MarketEscalationDto { basis: "flat"|"market", knownThrough?, knownPercent?, series[] }   // LP4: null knownThrough = no index data for the cost index date
```

M9 fields are additive. `UpdateProject.designStage` is a `DesignStage` name (spec 01 §7.4); `budgetNearPercent` must be in `[0, 1)` (400 otherwise). M10 escalation: `escalationMidpoint` (yyyy-mm-dd) and `escalationRate` (fraction in `[0, 1)`) are set together (400 if the result would have only one); `clearEscalation` removes both and the fixed Escalation markup applies again (spec 02 §17). `web/src/types/api.ts` mirrors the M9 and M10 fields.

`CreateMappingRule` rules: the API sets `priority = 1000`, `project_id = {id}`, the project's library; validates that the code exists, is not `GSF`, and the unit matches `quantitySource` (spec 02 §1). If a project rule with the same `category + typeNameEquals` exists, replace it (one exact rule per type).

CORS: Development allows `http://localhost:5174` with credentials (SignalR needs it). M11: every route below needs a caller and a role (§6.3): project routes `ForProject`, the rest `RequireMember`.

## 3. SignalR hub: `/hubs/live` (`LiveHub`)

Client → server methods:

| Method | Caller | Args | Returns | Effect |
|---|---|---|---|---|
| `Hello` | connector | `ConnectorHello` | `HelloResult` | Version and host check; upsert `models` row (with `host`); M19 Concept default (below); join group `connector:{projectId}`; remember `(connectionId → projectId, modelKey, host)`; broadcast `ConnectorStatus(connected, host)` |
| `PushSnapshot` | connector | `ModelSnapshot` | `PushAck` | Pipeline §4 |
| `PushDelta` | connector | `ModelDelta` | `PushAck` | Pipeline §4 |
| `WatchProject` | dashboard | `Guid projectId` | `EstimateDto` | Join group `project:{projectId}`; return current estimate; also send current `ConnectorStatus` (after an API restart, built from the most recently seen `models` row: its host, title and version, `connected: false`) |
| `UnwatchProject` | dashboard | `Guid projectId` | | Leave group |
| `RequestSelect` | dashboard | `Guid projectId, long[] elementIds` (max 5,000) | | Forward `SelectElements` to `connector:{projectId}` |
| `RequestHeatmap` | dashboard | `Guid projectId, string metric` (`"cost"` \| `"costPerSf"`) | `HeatmapDto` | Build the heatmap from the project's current model (spec 02 §16.2) under the project lock; send `ApplyHeatmap(HeatmapDto)` to `connector:{projectId}`; return the same DTO so the dashboard can draw the legend. Unknown metric or project → `HubException` |
| `ClearHeatmap` | dashboard | `Guid projectId` | | Send `HeatmapCleared` to `connector:{projectId}` |

Server events added in M9 (spec 01 §7.5): `ApplyHeatmap` and `HeatmapCleared` to connectors; `BudgetAlert(BudgetAlertDto)` to `project:{id}` **and** `connector:{id}` (a connection in both groups, like the fake driver, receives it twice). M11 (spec 01 §8): `CommentAdded` and `RateProposalUpdated` to `project:{id}`.

M11: the hub needs a credential (dashboard JWT, device token, share-link token as the access token) and every method is authorized per §6.3 by `HubAccessFilter`, which runs before the scale-out filters.

Rules:
- `PushSnapshot`/`PushDelta` from a connection that hasn't sent an accepted `Hello` → `HubException("Hello required")`.
- `ProjectId`/`ModelKey` in a push must match the connection's `Hello`.
- On disconnect of a connector connection: broadcast `ConnectorStatus(connected: false)`. Elements stay; the dashboard shows the last estimate as stale.
- M19 host (spec 01 §9): `ConnectorHello.Host` missing, null or empty → `Revit`; `Revit`/`Rhino` match case-insensitively and are stored in canonical case on `models.host`; any other value → `Accepted = false` ("Unknown connector host …"), no model row. `ConnectorStatus.Host` is the host of the most recent accepted `Hello` on the project (null before any).
- M19 Concept default (spec 11 §0): when the `Hello` creates the project's **first** model row, the host is `Rhino` and `projects.design_stage_set_by_user` is false, the project's `design_stage` becomes `Concept` (audit row `update` with reason) and the project is re-priced (`Pricing` change "Design stage set to Concept for a Rhino model") before the status broadcast. `PATCH designStage` sets the flag, so a stage a user picked (even `SchematicDesign`) is never replaced. Revit-first projects and later models change nothing.
- Several models in one project (any mix of hosts, each with its own `ModelKey`) are priced together: one estimate over all their elements (spec 11 §11 Q2).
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
| `ForwardedHeaders:Enabled`, `ForwardedHeaders:ForwardLimit` | `false`, `1` (AWS: `true`, `1`: the ALB is the only hop, spec 08 §10) |
| `Shutdown:TimeoutSeconds` | `20` |
| `Connector:LatestVersion`, `Connector:DownloadUrl`, `Connector:MinSupported` | unset |
| `Auth:*`, `App:PublicUrl`, `Database:AppRole` | M11: §6.6 |

`dotnet CostLive.Api.dll --migrate` applies pending migrations and exits (release step; spec 08 §6). Platform wiring lives in `Platform/` (`builder.AddPlatform()`, `app.UsePlatform()`, `app.MapPlatformEndpoints()`).

## 6. Auth, tenancy and roles (M11)

Files: `src/CostLive.Api/Auth/`. Everything under `/api` and `/hubs` requires a caller (fallback policy) except: `GET /api/health*`, `GET /api/connector/latest`, `GET /api/auth/config`, `GET /api/dev/users` + `POST /api/dev/sign-in` (Dev mode only), `GET /api/invites/{token}`.

### 6.1 Modes (`Auth:Mode`)

| Mode | Where | Tokens |
|---|---|---|
| `Dev` | Development only (startup throws in any other environment) | the API signs its own HS256 JWTs (`iss` = `costlive-dev`, `aud` = `costlive`, `sub` = users.id, `email`, `name`, 12 h) with `Auth:Dev:SigningKey` (≥ 32 bytes; Development default in `appsettings.Development.json`) |
| `Oidc` | any environment; required outside Development | access tokens from an OIDC issuer (WorkOS AuthKit or any IdP), validated with JWKS from discovery (`Auth:Authority` / `Auth:MetadataAddress`) or a plain JWKS URL (`Auth:JwksUri` + `Auth:Issuer`) |

Outside Development the API refuses to start unless `Auth:Mode=Oidc` with an authority (or JWKS URL + issuer). `Auth:Audience` is validated when set. The dashboard learns the mode from `GET /api/auth/config` → `AuthConfig { mode: "dev"|"oidc", authority?, clientId?, scope?, audience? }` and runs authorization code + PKCE (oidc-client-ts) against `authority` with `clientId`.

Credentials all travel as `Authorization: Bearer …` (SignalR: `accessTokenFactory`, i.e. the `access_token` query string on WebSockets/SSE). One policy scheme picks the handler by prefix: `cld_…` device token, `cls_…` share-link token, anything else JWT.

### 6.2 Callers

| Kind | From | Organization | Role |
|---|---|---|---|
| user | JWT `sub` → `users.idp_subject` (Dev: `users.id`); first OIDC sign-in links by `email` claim or creates the user | the user's membership; `X-CostLive-Org: <id>` picks one when they have several (must be a membership), else the oldest | membership role `owner` \| `architect` \| `viewer` |
| device | `device_tokens` (SHA-256 of the token; not revoked) | the token's | connector; limited to `project_id` when set |
| share | `share_links` (SHA-256; not revoked, not expired) | the link's | `gc`, one project, `canComment` / `canProposeRates` |

Organization id always comes from the credential + database, never from a request body. A user's role is read on every request (and once per hub connection), so a role change applies to the next request / reconnect. `last_used_at` of devices and share links is written at most once a minute.

### 6.3 Authorization (one helper: `Auth/Access.cs`)

- `RequireMember(OrgRole.X)` on non-project endpoints: caller is a user with a membership of at least X (owner > architect > viewer). Otherwise 403 (401 without a credential).
- `ForProject(ProjectAccess.X)` on every `/api/projects/{id}/…` endpoint: the project must belong to the caller's organization (share callers: be their project), else **404** (never reveal other tenants). Then: `Read` = viewer+; `Shared` = viewer+ or the share link (project detail, estimate, comments, proposals); `Write` = architect+; `Comment` = viewer+ or share with `canComment`; `Propose` = architect+ or share with `canProposeRates`; `Connect` = device token or architect+. Insufficient role → 403. `ForProject` also tags the endpoint; startup refuses to run if any `/api/projects/{id}…` route lacks it (`ProjectRouteGuard`).
- Libraries, imports and versions are filtered to the caller's organization (+ shared SAMPLE); another organization's library, import or version → 404. Reads viewer+, imports/commits architect+.
- Hub (`HubAccessFilter`): the caller is resolved in `OnConnectedAsync`; per method:

| Method | Allowed |
|---|---|
| `Hello`, `PushSnapshot`, `PushDelta` | device token (its organization, its project if scoped) or architect+ user; `Hello` re-checks the device is not revoked |
| `WatchProject`, `UnwatchProject` | viewer+ of the project's organization, or the share link's project |
| `RequestSelect`, `RequestHeatmap`, `ClearHeatmap` | architect+ |

Refusals are `HubException("Project {id} not found")` across organizations and `HubException("Not allowed")` for a too-low role. `Hello` returns `Accepted = false` with the reason for a project the caller cannot use.

### 6.4 Tenancy in the database (defense in depth)

`TenantContext` (an `AsyncLocal`) holds the caller's organization for the request / hub invocation. A `DbConnectionInterceptor` runs on every connection the app opens: `SET ROLE costlive_app` (config `Database:AppRole`; empty disables) and `set_config('app.organization_id', <org or ''>, false)`. Postgres row-level security (spec 03 §5) then hides other organizations' rows even if a query forgets its filter. Migrations, seeding and identity lookups (user by subject, token hash lookups, invite accept, creating an organization) use `SystemDb`: the login role (table owner), no `SET ROLE`, so RLS does not apply.

### 6.5 Accounts, team, devices (REST)

| Method | Path | Who | Body | Response |
|---|---|---|---|---|
| GET | `/api/auth/config` | anyone | | `AuthConfig` |
| GET | `/api/dev/users` | anyone, Dev mode | | `DevUser[] { email, displayName, organizationName, role }` (users with a membership) |
| POST | `/api/dev/sign-in` | anyone, Dev mode | `{ email }` | `DevSignInResult { accessToken, expiresAt, user: { id, email, displayName } }`; a user with a pending invite is created on the spot; unknown → 404 |
| GET | `/api/me` | user | | `Me { id, email, displayName, organization?: OrgMembership, organizations: OrgMembership[] }`, `OrgMembership { id, name, slug, role }` |
| POST | `/api/organizations` | user | `{ name }` | 201 `Me`; creates an organization with the caller as owner |
| GET | `/api/org/members` | viewer+ | | `MemberDto[] { id, userId?, email, name, role, isPending, invitedAt?, joinedAt? }`: members, then pending invites (`id` = invite id) |
| POST | `/api/org/invites` | owner | `{ email, role }` (`owner`/`architect`/`viewer`) | 201 `InviteCreated { member: MemberDto, url }`; the link is `{App:PublicUrl}/invite/{token}`, valid 14 days, logged at Information (no email is sent, §6.7) |
| DELETE | `/api/org/invites/{inviteId}` | owner | | 204 |
| PATCH | `/api/org/members/{userId}` | owner | `{ role }` | `MemberDto`; 409 when it would leave no owner |
| DELETE | `/api/org/members/{userId}` | owner | | 204; 409 for the last owner |
| GET | `/api/invites/{token}` | anyone | | `InvitePreview { organizationName, email, role, expiresAt, status: "pending"\|"accepted"\|"revoked"\|"expired" }`; 404 unknown |
| POST | `/api/invites/{token}/accept` | user | | `Me`; the user's email must match the invite (case-insensitive); 409 when not pending |
| GET | `/api/org/devices` | architect+ | | `DeviceTokenDto[] { id, name, projectId?, projectName?, prefix, createdAt, createdBy?, lastUsedAt?, revokedAt? }` |
| POST | `/api/org/devices` | architect+ | `{ name, projectId? }` | 201 `DeviceTokenCreated { device, token }`; the token is shown once (stored as SHA-256) |
| DELETE | `/api/org/devices/{deviceId}` | architect+ | | 204; sets `revoked_at` |

Every change here is written to `audit_log` (`membership`, `invite`, `device_token`, `share_link`).

### 6.6 Configuration

| Key | Default |
|---|---|
| `Auth:Mode` | `Dev` in Development, unset elsewhere (startup error) |
| `Auth:Authority` / `Auth:MetadataAddress` | OIDC issuer / its discovery document |
| `Auth:JwksUri` + `Auth:Issuer` | alternative to discovery |
| `Auth:Audience` | unset = audience not validated |
| `Auth:ClientId`, `Auth:Scope` | handed to the dashboard (`openid profile email`) |
| `Auth:EmailClaim`, `Auth:NameClaim` | `email`, `name` |
| `Auth:Dev:SigningKey`, `Auth:Dev:TokenHours` | dev key, `12` |
| `App:PublicUrl` | `http://localhost:5174`: base of invite and share links |
| `Database:AppRole` | `costlive_app` |

### 6.7 Email (not built)

Invites return their link and log it. To send mail, implement `IInviteNotifier` (default `LogInviteNotifier`) with a provider (e.g. Postmark, Resend, Amazon SES) and register it in `AuthSetup`; nothing else changes.

## 7. Versioned libraries and rate import (M10, UC7)

Files: `Features/Reporting/LibraryVersions.cs`, `RateSheet.cs`, `RateImportEndpoints.cs`. Tables: spec 03 `cost_library_versions`, `rate_imports`.

| Method | Path | Body / query | Response |
|---|---|---|---|
| GET | `/api/cost-libraries/{libraryId}/versions` | `?projectId=` (sets `isPinned`) | `LibraryVersionDto[]`, newest first |
| GET | `/api/projects/{id}/library-versions` | | `LibraryVersionDto[]` of the project's library family: its library, the one it was copied from, and the organization's copies; current library first |
| PUT | `/api/projects/{id}/library-version` | `PinLibraryVersion { versionId }` | `ProjectDetail`; re-prices (`kind = pricing`, `Rates → Demo Firm rates · v2`). 409 when the project's rules don't validate against the version (spec 02 §1); a version of another library moves the project's own rules to it |
| GET | `/api/cost-libraries/{libraryId}/import-template` | | `.xlsx`: the latest version of the library the import would land in, in the sheet format, plus a "How to import" sheet |
| POST | `/api/cost-libraries/{libraryId}/imports` | multipart: `file` (.xlsx, ≤ 5 MB), `mode?` (`replace` default \| `merge`), `costIndexDate?` (yyyy-mm-dd, default today UTC), `sourceNote?` | `RateImportPreview`; nothing is applied. 400 not an .xlsx / unreadable, 413 over 5 MB |
| GET | `/api/cost-libraries/{libraryId}/imports/{importId}` | | the stored `RateImportPreview` |
| POST | `/api/cost-libraries/{libraryId}/imports/{importId}/commit` | | 201 `LibraryVersionDto` (the new version). 409 when the preview has errors, was already committed, or the target library got a newer version since the preview |

```
LibraryVersionDto  { id, libraryId, libraryName, version, label ("Sample Library 2026 · v1"), costIndexDate (yyyy-mm-dd),
                     sourceNote, itemCount, createdAt, createdBy?, isPinned, isLatest, isSample }
PinLibraryVersion  { versionId }
RateImportPreview  { importId, libraryId, targetLibraryId? (null = the commit creates the firm's copy), targetLibraryName,
                     baseVersion?, newVersion, fileName, mode, costIndexDate, sourceNote,
                     rows, added, changed, unchanged, removed, errorCount, warningCount, canCommit,
                     items: RateImportRow[], removedItems: RemovedItemDto[], issues: RateImportIssue[] }
RateImportRow      { row, code?, uniformat?, description?, unit?, rate?, wasteFactor?, carbonFactor?, notes?,
                     status: "added"|"changed"|"unchanged"|"invalid", oldRate?, issues }
RateImportIssue    { row (Excel row, 0 = whole sheet), column, severity: "error"|"warning", message }
RemovedItemDto     { code, description, unit, rate }
```

### 7.1 Where an import lands (copy-on-write)

- Library owned by the organization → a new version of it.
- Shared library (SAMPLE) → the organization's copy of it (`based_on_library_id`); the first commit creates that copy (`{Org} rates`, `source = firm`) and copies the organization's firm-wide rules for the shared library, in id order (so the engine's tie-break is unchanged). SAMPLE rows are never written.
- Versions are immutable. Projects keep their pinned version until someone pins another ("upgrade"); new projects and `PATCH costLibraryId` pin the library's latest version.

### 7.2 Sheet format and validation (`RateSheet`, ClosedXML)

- The first worksheet with a header row in its first 10 rows (a sheet named `Rates` is tried first). Headers match ignoring case, spaces and punctuation: code (`code`, `item code`, `cost code`…), UniFormat, description, unit (`unit`, `UoM`…), rate (`rate`, `unit rate`, `unit cost`, `price`…), waste, carbon (`carbon`, `kgCO2e`…), notes. Required: code, description, unit, rate.
- Rows: blank rows skipped; at most 5,000. Per row, **errors** (block the commit): missing code/description/unit/rate, duplicate code, unknown unit (SF, CY, LF, EA, GSF; `sq ft`, `each`, `LIN FT`… accepted), rate not a number or negative, waste outside [0, 1) (`0.05` or `5%`), negative carbon, bad UniFormat, no UniFormat and none derivable from the code. **Warnings**: UniFormat taken from the code (`B2010.20` → `B2010`, `D20.ALW` → `D2000`), unknown division, rate 0, rate changed by more than 50%, values rounded to 4 decimals.
- Rates are `decimal`: number cells via `(decimal)double` (exact for anything typed into Excel), text cells parsed invariant with `$` and `,` stripped.
- Diff against the latest version of the target library (for a first import against SAMPLE: SAMPLE's latest): `added`, `changed` (any of UniFormat, description, unit, rate, waste, carbon differ; `oldRate` shown), `unchanged`, and in `replace` mode `removedItems` = codes missing from the sheet. `merge` keeps missing codes.
- Mapping rules must still price: every rule (firm and project) on the target library whose code would be removed, or whose quantity source no longer matches the unit, is an error. Commit re-checks this inside its transaction.
- A row whose notes contain `SAMPLE` keeps the label; the version's `is_sample` is true when any item is SAMPLE (the downloaded SAMPLE template carries the notes).

## 8. Estimate milestones (M10)

| Method | Path | Body / query | Response |
|---|---|---|---|
| GET | `/api/projects/{id}/milestones` | | `MilestoneDto[]`, newest first |
| POST | `/api/projects/{id}/milestones` | `CreateMilestone { name, stage }` | 201 `MilestoneDto`: freezes the current `EstimateDto` (payload copy); stage = a `DesignStage` name or `Custom` |
| GET | `/api/projects/{id}/milestones/{milestoneId}/estimate` | | the frozen `EstimateDto` |
| GET | `/api/projects/{id}/milestones/compare` | `?a=&b=`: milestone ids or `current` | `MilestoneComparison` (B − A) |

```
MilestoneDto         { id, name, stage, revision, totalCost, costPerSf?, frozenAt, frozenBy?, libraryName?, isSampleData }
MilestoneComparison  { a: ComparedEstimate, b: ComparedEstimate, directDelta, totalDelta,
                       divisions: { code, name, a, b, delta, lines: { costItemCode, description, unit, quantityA, quantityB, a, b, delta }[] }[],
                       markups: { name, a, b, delta }[] }
ComparedEstimate     { id ("current" for the live estimate), name, stage, revision, totalCost, costPerSf?, at }
```

Every division and line on either side appears once (missing side = 0); divisions by code, lines by |delta| descending. Σ division deltas = `directDelta`; `directDelta` + Σ markup deltas = `totalDelta`. Numbers come from the stored payloads, never re-priced, so a milestone keeps its totals after rates change.

## 9. Export and benchmarks (M10, UC9)

| Method | Path | Query | Response |
|---|---|---|---|
| GET | `/api/projects/{id}/export` | `format=pdf\|xlsx` (default pdf), `milestone?` | file download `{project-slug}-rev{n}.pdf` / `{project-slug}-{milestone-slug}.xlsx` |
| GET | `/api/benchmarks` | | `BenchmarkDto[]` (national, SAMPLE) |
| GET | `/api/projects/{id}/benchmark` | | `ProjectBenchmarkDto`; 404 when the building type has no benchmark |

```
BenchmarkDto         { buildingType, name, lowPerSf, medianPerSf, highPerSf, isSample, sourceNote }
ProjectBenchmarkDto  { buildingType, name, lowPerSf, medianPerSf, highPerSf (× location factor, rounded to cents),
                       locationFactor, isSample, sourceNote, projectCostPerSf?, position?: "below"|"within"|"above" }
```

**Content** (`Features/Reporting/EstimateReport.cs`), current estimate or a milestone's frozen payload:
- Title block: project, report (current / milestone name), stage, revision, date (computed / frozen), library + version (`EstimateDto.LibraryName`), cost index date, location, data (SAMPLE or project rates). SAMPLE estimates carry a large `SAMPLE` watermark on every PDF page and a red SAMPLE notice row on every sheet.
- Summary (total, likely range, $/SF, GFA, budget, variance, coverage), divisions ($/SF, share), lines by division, markups with amounts, unpriced types, option sets, embodied carbon.
- **Match to the cent**: both formats print the DTO's own rounded values (line totals, division totals, markup amounts, total) and recompute nothing but $/SF of a division (display only). Excel cells are numbers, not formulas. Test `Excel_export_sums_equal_the_estimate_to_the_cent` reads the workbook back: Σ lines per division = division totals, Σ = direct cost, direct + markups = total, all equal to the `EstimateDto`.
- Excel sheets: `Summary` (label / value / note), `Divisions`, `Lines`, `Markups`, `Unpriced`, `Options`, `Carbon`; row 1 title, row 2 SAMPLE notice, row 4 headers.
- PDF: QuestPDF, Community license (`QuestPDF.Settings.License` set in code; see `docs/architecture.md`), Letter, page x / y footer.

## 10. Sharing with the contractor (M11, UC8)

Files: `Features/Sharing/`. Tables: spec 03 `share_links`, `project_comments`, `rate_proposals`, `project_rate_overrides`.

A share link is a credential for one project. The link `{App:PublicUrl}/share/{token}` opens the dashboard's shared view without an account; the dashboard sends the token as its bearer for REST and the hub.

| Method | Path | Who (§6.3) | Body | Response |
|---|---|---|---|---|
| GET | `/api/projects/{id}/share-links` | Write | | `ShareLinkDto[] { id, projectId, label, prefix, canComment, canProposeRates, expiresAt?, createdAt, lastUsedAt?, revokedAt? }` newest first |
| POST | `/api/projects/{id}/share-links` | Write | `{ label, expiresInDays? (1–365, default 30; 0 = never), canComment, canProposeRates }` | 201 `ShareLinkCreated { link, url, token }`; the token is only returned here |
| DELETE | `/api/projects/{id}/share-links/{linkId}` | Write | | 204; sets `revoked_at` |
| GET | `/api/share/session` | share | | `ShareSession { projectId, projectName, organizationName, label, canComment, canProposeRates, expiresAt? }` |
| GET | `/api/projects/{id}/comments` | Shared | | `ProjectCommentDto[]` oldest first |
| POST | `/api/projects/{id}/comments` | Comment | `{ targetKind: "project"\|"division"\|"line", targetCode?, body (≤ 2,000), authorName? }` | 201 `ProjectCommentDto`; hub `CommentAdded` to `project:{id}` |
| GET | `/api/projects/{id}/rate-proposals` | Shared | | `RateProposalDto[]` newest first |
| POST | `/api/projects/{id}/rate-proposals` | Propose | `{ costItemCode, proposedRate (> 0), note?, authorName? }` | 201 `RateProposalDto`; code must exist in the pinned version; hub `RateProposalUpdated` |
| POST | `/api/projects/{id}/rate-proposals/{proposalId}/accept` | Write | `{ note? }` | `RateProposalDto`; 409 unless pending |
| POST | `/api/projects/{id}/rate-proposals/{proposalId}/reject` | Write | `{ note? }` | `RateProposalDto`; 409 unless pending |
| GET | `/api/projects/{id}/rate-overrides` | Read | | `RateOverrideDto[] { costItemCode, description, unit, libraryRate, rate, note?, proposalId?, createdAt }` |
| DELETE | `/api/projects/{id}/rate-overrides/{code}` | Write | | 204; re-prices |

`ProjectCommentDto` and `RateProposalDto` are contracts (spec 01 §8) because the hub sends them. Share callers may also read `GET /api/projects/{id}` and `/estimate`; every other project endpoint is members only.

**Accept = project rate override.** Accepting writes (or replaces) a row in `project_rate_overrides` for `(project, cost_item_code)` with the proposed rate, then re-prices (`kind = pricing`, description `Rate B2010.20 $48.00 → $44.50 (accepted from Smith Builders)`). `PricingContextLoader` replaces the pinned version's rate for overridden codes. **Rates here are local rates**: `currentRate`, `proposedRate`, the override `rate` and `libraryRate` all include the project's location factor (library rate × factor, to the cent), because that is the unit rate the dashboard and the share view show. The loader converts an override back with `rate ÷ factor`, so an accepted $1,400.00 prices the line at exactly $1,400.00. Why not a new library version: a GC's number is about this job (site, market, their sub quotes), not the firm's library; overrides keep other projects untouched, survive a re-pin as long as the code exists (an override whose code the pinned version lacks is ignored), and are visible and removable per project. Promoting overrides into a library version is a later feature. Accept and reject write `audit_log` (`rate_proposal`, actions `accept` / `reject`, before/after with rates and the decision note); deleting an override writes `rate_override` `delete`.

Author shown: members by their display name (`authorKind = "member"`); share callers by `authorName` (≤ 80 chars, falls back to the link label) with `authorKind = "guest"`.

## 11. Tests (`tests/CostLive.Api.Tests`)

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

M10 (`RatesAndReportingApiTests`):
21. SAMPLE is version 1 (index 2026-01-01), new projects pin it, the estimate carries `LibraryName` / `CostIndexDate`.
22. Escalation midpoint + rate replace the Escalation markup with spec 02 E23's 0.1032; clearing restores the total; a rate ≥ 1 or a lone half is a 400.
23. Import: a bad sheet lists errors and its commit is a 409; a good sheet (renamed headers, `$4.25`, `5%`, `sq ft`) previews 1 added / n changed / 0 removed, commits the firm's copy v1, leaves SAMPLE untouched, and pinning it re-prices the top line; a merge import makes v2.
24. A replace import that removes codes used by rules cannot commit.
25. Not an .xlsx → 400; over 5 MB → 413; unknown library → 404.
26. Milestones freeze, list newest first, compare by division and line (Σ deltas consistent), compare against `current`, reject unknown stages.
27. Excel export sums equal the `EstimateDto` to the cent; PDF export of the estimate and of a milestone are PDFs.
28. Benchmarks are SAMPLE; the project benchmark is national × location factor with a position; unknown building type → 404.
29. Migration `RatesAndReporting` upgrades an M9 database (versions, pinned projects, benchmarks, unique code per version).

M11 (`AccountsAndSharingApiTests`; every other test signs in as Demo Firm's owner through `TestAuth`, tokens minted by the host's `DevTokenIssuer`, direct DB reads use `SystemDb`):
30. No credential → 401 on REST and hub negotiate; health, `connector/latest`, `auth/config` stay public.
31. Dev sign-in lists the seeded owner and architect, issues a token, `/api/me` shows the role; unknown email → 404. Dev mode outside Development and a non-Development host without OIDC refuse to start.
32. Another organization gets 404 on every project route (detail, estimate, timeline, markups, rules, milestones, compare, export, benchmark, library versions, share links, comments, proposals, overrides) and on PATCH/PUT/POST; its list omits them.
33. Libraries and imports are invisible across organizations (items, versions, template, import preview, commit → 404).
34. Hub `WatchProject`, `RequestSelect`, `RequestHeatmap`, `ClearHeatmap` across organizations → "not found"; `Hello` → not accepted.
35. Roles: viewer reads but gets 403 on writes and devices, "Not allowed" on select/heatmap, `Hello` refused; architect writes but can't invite.
36. Every `/api/projects/{id}` route carries `ForProject` (the guard sees all of them).
37. RLS: the app role (`current_user = costlive_app`) without a tenant sees no projects, rules, markups, events, members or users (SAMPLE items still readable); org B sees none of Demo Firm's rows and can't insert an audit row for it (WITH CHECK).
38. Device tokens: shown once, stored as SHA-256, `Hello` + push on their project, refused on another project and for dashboard methods, 403 on REST, last used set, revoke → 401 and the open long-polling connection is cut, audit row.
39. Share link: session, estimate, live `WatchProject`; markups/PATCH 403, another project 404, select refused; comment and proposal reach the architect live; accept → override, re-price (`accepted from …`), audit `accept`; second decide 409; reject audit; removing the override restores the total.
40. Share permissions: read-only link can't comment or propose; viewers comment but can't propose; revoked and expired links → 401; expiry > 365 → 400.
41. Invites: link, preview, wrong account 403, dev sign-in for an invitee, accept → role in that organization only, second accept 409; the last owner can't be demoted; owner promotes and removes; other organizations' members → 404.
42. A user without an organization creates one and becomes its owner.
43. Migration `AccountsAndSharing` upgrades an M10 database: memberships (`member` → architect), the Demo Firm architect, RLS on tenant tables (not `elements`), privileges for `costlive_app`.
44. M19 host: a `Hello` without `host` stores Revit and `ConnectorStatus.Host = Revit`; a Rhino `Hello` stores `Rhino` and the status (hub event, project detail, project list) carries it; `rhino` is accepted as Rhino; an unknown host is refused without a model row.
45. M19 Concept default: a Rhino-first project becomes `Concept` (range −20% / +30%) and prices spec 11 R1 at GFA 18,000 with nothing unpriced; a stage picked later survives a reconnect; Revit-first projects and projects whose stage a user set stay as they are.
46. M19: a Revit model and a Rhino model in one project are priced together (total = engine estimate over both, element counts and GFA summed).
47. Migration `RhinoHost` upgrades an M11 database: `models.host = Revit`, `design_stage_set_by_user` true only for non-default stages, Demo Firm gains rules 76–79; the database refuses an unknown host.
