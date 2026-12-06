# Architecture

## Requirements that drive the design

| # | Requirement | Consequence |
|---|---|---|
| R1 | Must run inside Revit | Revit's API is .NET only → connector is C# |
| R2 | Feedback in under 1 s, also on large models and weak networks | Send only changed elements; price only what changed |
| R3 | Money math exact and traceable | `decimal` everywhere; every total traces to quantity × rate × factor |
| R4 | Firms' data strictly separated | `organization_id` on tenant data; row-level security after the prototype |
| R5 | People outside Revit see it (GC, principal, owner) | Web UI |
| R6 | Same UI inside Revit and in the browser | Web app shown in a WebView2 docked pane |
| R7 | Old connectors in the field keep working with a newer server | Versioned message contract |
| R8 | Future data and AI work (benchmarks, auto-mapping) | Clean relational data; a separate Python service later |

## Key decision: where cost is calculated

| Option | Speed | Offline | Shared rates and collaboration |
|---|---|---|---|
| Cloud only | Network round trip per edit | No | Yes |
| Inside Revit only | Instant | Yes | No |
| **One engine library used in both** | **Instant** | **Yes** | **Yes** |

**Chosen:** a single pure C# engine (`CostLive.Engine`). The server runs it as the authoritative estimate; the connector will run it locally for offline totals (backlog item 6). One codebase means both always agree. This is why the API is .NET: Revit forces the engine to be .NET, so a .NET server reuses it instead of re-implementing it.

## Decisions

| Layer | Choice | Rejected | Why |
|---|---|---|---|
| Revit connector | C#, `net8.0-windows` (Revit 2025/2026), `net10.0-windows` (Revit 2027) | pyRevit | Revit requires .NET for an installable commercial add-in; pyRevit suits scripts |
| Cost engine | Pure C# library, `net8.0` | One engine per side | Shared by API and connector; identical results |
| API | ASP.NET Core, `net10.0` (LTS) | Node, FastAPI, Go | Reuses engine and contracts; fast; strong with enterprise IT |
| Live transport | SignalR over WebSockets | Raw WebSockets, gRPC streaming | Official clients for .NET 8 and the browser; reconnect built in; groups per project |
| Contract | Shared C# DTOs + `SchemaVersion`; TS mirror (generated later) | Hand-written per side, unversioned | R7; one source of truth |
| Database | PostgreSQL 17 | SQL Server, MongoDB, Firebase | Relational data; JSONB for Revit parameters; row-level security; open source |
| Data access | EF Core + migrations, snake_case | Dapper, raw SQL | Versioned schema changes; raw SQL still available for reports |
| History | `change_events` per delta + throttled `estimate_snapshots` | Totals only | Cost timeline, "what changed the price", audit trail |
| Live state | In-memory `ProjectStateStore` per API instance, write-through to Postgres | Re-query DB per delta | R2. One owner instance per project (below) |
| Scale-out (M12) | Redis SignalR backplane + per-project owner lease in Redis; pilot runs 1 replica | Shared state in Redis; a managed SignalR/WebSocket service; sticky sessions | Keeps the < 50 ms in-memory delta path; a lease is small and testable; sticky sessions pin users, not projects |
| Hosting (M12) | AWS ECS Fargate (ARM64) behind an ALB + RDS for PostgreSQL, CDK (TypeScript) in `infra/`, manual `deploy.yml` | App Runner (as far as we know it doesn't carry WebSocket connections, so SignalR would fall back to SSE/long polling; check again before reconsidering); Elastic Beanstalk; EKS; Azure (owner preference against) | Containers we already build; no cluster or servers to run; ALB carries WebSockets with path routing; managed backups + PITR; typed, unit-tested infrastructure code |
| Telemetry (M12) | OpenTelemetry → OTLP (endpoint optional, nothing exported by default) | A vendor SDK | Vendor-neutral; same code exports to any backend |
| Frontend | React + TypeScript + Vite | WPF, Blazor, Vue, Svelte, Next.js | R5 + R6; strongest table, chart and 3D libraries; largest hiring pool; app needs no SSR |
| Styling | Tailwind CSS v4 with CSS-variable tokens | Component library | Fast to build; consistent tokens; light and dark |
| Charts | Recharts (following skill `dataviz`) | D3 by hand | Enough for bars and a timeline |
| 3D (later) | three.js via react-three-fiber | Autodesk Viewer | Free, full control, no per-use fees |
| Excel import/export | ClosedXML (MIT) | EPPlus (commercial license), NPOI | Free for commercial use, reads and writes .xlsx with typed cell values |
| PDF export | QuestPDF, **Community license** | iText (AGPL), a headless browser | Fluent C# layout, no native browser in the container. Community license is free for individuals, non-profits and companies under US$1M annual gross revenue; set in code (`QuestPDF.Settings.License = LicenseType.Community` in `EstimateReport`). Buy the Professional license before CostLive's revenue passes that line |
| Auth (M11) | OIDC JWT validation against any issuer (WorkOS AuthKit planned); dashboard uses authorization code + PKCE (oidc-client-ts); a Dev sign-in that signs its own tokens in Development only | Build our own login; cookie sessions | Firms need SSO; don't hand-roll passwords. Bearer tokens work the same for REST, SignalR and the connector. Dev sign-in keeps tests, the fake driver and the demo independent of an IdP |
| Roles and tenancy (M11) | Org memberships (owner > architect > viewer); one authorization helper (`RequireMember` / `ForProject`) + a hub filter; org always from the credential | Per-project ACLs; roles in the token | Small firms share everything inside the office; role changes apply on the next request; 404 across tenants hides existence |
| Defense in depth (M11) | Postgres RLS keyed on `app.organization_id`, app drops to non-owner role `costlive_app` per connection | App-level filters only; schema per tenant | One forgotten `WHERE` can't leak a firm's estimate; cheap to add; schemas multiply migrations. `elements` stays outside RLS because `COPY` can't write to RLS tables (spec 03 §5) |
| Connector credentials (M11) | Named device tokens (shown once, SHA-256 at rest, revocable, last used), optionally per project | OAuth device flow inside Revit; user JWT in the add-in | Revit has no browser flow worth trusting; a pasted token is simple, revocable per machine, and never expires mid-model |
| GC sharing (M11, UC8) | Share link = scoped credential (one project, expiry, comment / propose flags); accepted proposals become **project rate overrides** | GC accounts; accept into a new library version | Contractors shouldn't need an account; a GC's number is about this job, so it shouldn't change the firm's library or other projects |
| Hosting | Docker containers + managed Postgres (AWS, M12) | Single VPS | Portable; backups; SOC 2 path |
| Data and AI (later) | Separate Python service reading Postgres | ML in C# | Python's ML ecosystem; stays off the live path |

## System diagram

```
┌──────────────────────── Revit (Windows) ────────────────────────┐
│ CostLive.Connector.Revit                                         │
│  ├─ Extractor: elements → ElementDto (quantities, type, params)  │
│  ├─ ChangeTracker: DocumentChanged → buffer → ModelDelta / 300ms │
│  ├─ SelectionHandler: ExternalEvent                              │
│  └─ Docked pane: WebView2 → dashboard ?embed=revit               │
└──────────────┬───────────────────────────────────────────────────┘
               │ SignalR /hubs/live (SchemaVersion 1)
┌──────────────▼──────────────── API (Docker) ─────────────────────┐
│ LiveHub ─► LivePipeline ─► ProjectStateStore ─► CostLive.Engine  │
│     │                           │                                │
│     │                           └─► PostgreSQL (elements,        │
│     │                               change_events, snapshots)    │
│     └─► broadcasts EstimateUpdated to group project:{id}         │
│ REST /api: projects, estimate, timeline, mapping rules, library  │
└──────────────┬───────────────────────────────────────────────────┘
               │
     Web dashboard (React): browser + inside Revit
```

## What would change these decisions

- A cofounder who is strong in Python or Node: keep C# for connector and engine, write the API in their language, accept that the server re-implements or calls the engine.
- Dropping in-Revit computation entirely: the API language becomes a free choice.
- Scaling past one API instance: see "Scaling out" below. Past a handful of replicas, add project-aware routing.

## Scaling out (M12)

The in-memory `ProjectStateStore` is the reason a delta prices in milliseconds, and also the reason two instances can't both serve one project: each would mutate its own copy and the copies would drift. The options were:

| Option | Verdict |
|---|---|
| Move project state into Redis | Every delta becomes a network round trip and a (de)serialisation of the accumulator; loses R2 |
| Sticky sessions at the load balancer | Pins a *client* to an instance, not a *project*: the connector and two dashboards of one project can land on three instances |
| A managed SignalR/WebSocket service | Solves broadcast fan-out only; state affinity is still ours to solve |
| **Redis backplane + one owner per project (lease)** | **Chosen.** Broadcasts reach every instance; exactly one instance mutates a project; reads elsewhere come fresh from Postgres |

How it works (spec 08 §7): the first instance to write to a project takes a Redis lease (`SET NX PX`, renewed, released on shutdown or idle). Writes on other instances are refused (hub `HubException`, REST `503 Retry-After`) and the connector retries; reads on other instances drop their cache and reload from Postgres; live updates arrive through the backplane. Taking a lease always drops the local cache, so an instance never resumes from a stale copy.

Everything is opt-in: without `Redis:ConnectionString`, one instance owns every project, as before. The pilot runs **one API replica**; the lease still protects the overlap of old and new revisions during a deploy. Before many replicas, add project-aware routing (hash `projectId` → replica) so connectors don't have to retry their way to the owner.

## Known risks

| Risk | Mitigation |
|---|---|
| SignalR client's dependencies conflict with other Revit add-ins | M5 starts with a load spike on Windows; fallback is a minimal `ClientWebSocket` client speaking the SignalR JSON protocol |
| Messy models (wrong types, missing parameters) | Unpriced list, rules by keyword and parameter, coverage % on the dashboard |
| No Windows machine during development | Fake Revit driver covers everything except the connector itself; the connector was then run in Revit 2027 in a Parallels VM (spec 06 §11.1) |
| Sample rates mistaken for real ones | SAMPLE label on library, dashboard and exports (PDF watermark, red notice on every sheet) |
| Rates change under a running project | Library versions are immutable and pinned per project; upgrading is explicit and shows in the change feed |
| A query forgets its organization filter | `ForProject` / `RequireMember` on every endpoint (startup refuses an unguarded project route), the hub filter, and Postgres RLS under the app's non-owner role |
| Leaked device token or share link | Shown once, stored hashed, revocable from the dashboard, last-used timestamps; share links expire (30 days by default) |
