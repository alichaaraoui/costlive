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
| Revit connector | C#, `net8.0-windows` (Revit 2025/2026) | pyRevit | Revit requires .NET for an installable commercial add-in; pyRevit suits scripts |
| Cost engine | Pure C# library, `net8.0` | One engine per side | Shared by API and connector; identical results |
| API | ASP.NET Core, `net10.0` (LTS) | Node, FastAPI, Go | Reuses engine and contracts; fast; strong with enterprise IT |
| Live transport | SignalR over WebSockets | Raw WebSockets, gRPC streaming | Official clients for .NET 8 and the browser; reconnect built in; groups per project |
| Contract | Shared C# DTOs + `SchemaVersion`; TS mirror (generated later) | Hand-written per side, unversioned | R7; one source of truth |
| Database | PostgreSQL 17 | SQL Server, MongoDB, Firebase | Relational data; JSONB for Revit parameters; row-level security; open source |
| Data access | EF Core + migrations, snake_case | Dapper, raw SQL | Versioned schema changes; raw SQL still available for reports |
| History | `change_events` per delta + throttled `estimate_snapshots` | Totals only | Cost timeline, "what changed the price", audit trail |
| Live state | In-memory `ProjectStateStore` per API instance, write-through to Postgres | Re-query DB per delta | R2. Single API instance for the prototype; Redis backplane when scaling out |
| Frontend | React + TypeScript + Vite | WPF, Blazor, Vue, Svelte, Next.js | R5 + R6; strongest table, chart and 3D libraries; largest hiring pool; app needs no SSR |
| Styling | Tailwind CSS v4 with CSS-variable tokens | Component library | Fast to build; consistent tokens; light and dark |
| Charts | Recharts (following skill `dataviz`) | D3 by hand | Enough for bars and a timeline |
| 3D (later) | three.js via react-three-fiber | Autodesk Viewer | Free, full control, no per-use fees |
| Excel import/export | ClosedXML (MIT) | EPPlus (commercial license), NPOI | Free for commercial use, reads and writes .xlsx with typed cell values |
| PDF export | QuestPDF, **Community license** | iText (AGPL), a headless browser | Fluent C# layout, no native browser in the container. Community license is free for individuals, non-profits and companies under US$1M annual gross revenue; set in code (`QuestPDF.Settings.License = LicenseType.Community` in `EstimateReport`). Buy the Professional license before CostLive's revenue passes that line |
| Auth (after prototype) | WorkOS or Auth0 | Build our own | Firms need SSO; don't hand-roll security |
| Hosting | Docker containers + managed Postgres (Azure or AWS) | Single VPS | Portable; backups; SOC 2 path |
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
- Scaling past one API instance: add a Redis backplane for SignalR and move `ProjectStateStore` to sticky routing by project.

## Known risks

| Risk | Mitigation |
|---|---|
| SignalR client's dependencies conflict with other Revit add-ins | M5 starts with a load spike on Windows; fallback is a minimal `ClientWebSocket` client speaking the SignalR JSON protocol |
| Messy models (wrong types, missing parameters) | Unpriced list, rules by keyword and parameter, coverage % on the dashboard |
| No Windows machine during development | Fake Revit driver covers everything except the connector itself |
| Sample rates mistaken for real ones | SAMPLE label on library, dashboard and exports (PDF watermark, red notice on every sheet) |
| Rates change under a running project | Library versions are immutable and pinned per project; upgrading is explicit and shows in the change feed |
