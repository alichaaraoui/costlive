# CostLive

Live construction cost for architects while they design in Revit. A thin Revit connector streams model changes to a cloud cost engine; a web dashboard (in the browser and docked inside Revit) shows total cost, $/SF and a breakdown, updated in under a second.

Status: building. Follow `docs/PLAN.md` one milestone at a time.

Local toolchain note (Ali's Mac): the installed .NET 10 SDK and ASP.NET Core 10 runtime are x64 builds sitting in the arm64 dotnet folder, so anything using ASP.NET Core crashes with `BadImageFormatException`. Until the arm64 .NET 10 SDK is reinstalled:
- build with plain `dotnet` (it picks the working .NET 11 preview SDK; projects still target net8.0/net10.0);
- engine, connector-core and fake-driver tests run locally; API tests run with `tools/test-in-docker.sh tests/CostLive.Api.Tests/CostLive.Api.Tests.csproj`;
- the API runs with `docker compose up -d --build api` (port 5080);
- EF migrations are generated inside the `mcr.microsoft.com/dotnet/sdk:10.0` container (see skill `ef-migration`).

## Read before working

| You are working on | Read |
|---|---|
| Anything | this file + the current milestone in `docs/PLAN.md` |
| Messages between Revit, server, dashboard | `docs/specs/01-contracts.md` |
| Pricing math, mapping rules, markups | `docs/specs/02-cost-engine.md` |
| Tables, migrations, seed data | `docs/specs/03-database.md` |
| REST endpoints, SignalR hub, live pipeline | `docs/specs/04-api.md` |
| Web UI | `docs/specs/05-dashboard.md` |
| Revit add-in | `docs/specs/06-connector.md` + skill `revit-api-patterns` |
| Test driver without Revit | `docs/specs/07-fake-revit.md` |
| Docker, ports, environments | `docs/specs/08-deploy.md` |
| Who owns data, training use, privacy | `docs/specs/09-data-governance.md` |
| Outside data sources, `tools/data/` fetchers | `docs/specs/10-data-sources.md` |
| Rhino plug-in | `docs/specs/11-rhino-connector.md` |
| Live pricing, price service, location factors, indexes | `docs/specs/12-live-pricing.md` |
| Importing contractor/consultant estimates | `docs/specs/13-estimate-importer.md` |
| Why a choice was made | `docs/architecture.md` |
| What users need | `docs/use-cases.md` |

Read only the specs the task needs. Don't re-derive decisions that are already in `docs/architecture.md`.

## Architecture (one screen)

```
Revit ─ Connector (C#, net8.0-windows) ──SignalR /hubs/live──► API (ASP.NET Core, net10.0)
          change tracker, offline buffer,                       ├─ CostLive.Engine (shared, net8.0)
          WebView2 docked panel                                 ├─ ProjectStateStore (in-memory, per project)
                                                                └─ PostgreSQL 17 (EF Core)
Browser ─ Web dashboard (React + TS + Vite) ──REST /api + SignalR──┘
```

## Repo map (target layout)

```
src/CostLive.Contracts        DTOs + SchemaVersion, shared by connector, API, fake driver (net8.0)
src/CostLive.Engine           Pure pricing engine, no I/O (net8.0)
src/CostLive.Api              ASP.NET Core API, SignalR hub, EF Core, seed (net10.0)
src/CostLive.Connector.Core   Revit-free connector logic: quantity rules, change buffer (net8.0)
src/CostLive.Connector.Revit  Revit 2025/2026/2027 add-in (net8.0-windows; 2027: net10.0-windows; compiles on macOS)
tools/CostLive.FakeRevit      Console app that behaves like the connector (net10.0)
tests/CostLive.Engine.Tests   xUnit, worked examples from spec 02
tests/CostLive.Api.Tests      xUnit + Testcontainers Postgres
tests/CostLive.Connector.Core.Tests  xUnit, runs on macOS
web/                          React dashboard
docs/                         plan, use cases, architecture, specs
.claude/skills/               project skills (see below)
```

## Commands (valid from M0 onward)

```bash
docker compose up -d db                                   # Postgres on localhost:5433
dotnet build CostLive.sln
dotnet test CostLive.sln
dotnet run --project src/CostLive.Api                     # http://localhost:5080
dotnet run --project tools/CostLive.FakeRevit -- --loop   # drives the live loop
cd web && npm run dev                                     # http://localhost:5174
docker compose up --build                                 # full stack, http://localhost:8080
```

## Hard rules

1. **Money is `decimal`** in C# and `numeric` in Postgres. Never `double`/`float` for money or rates. Quantities are `double`.
2. **Geometry never leaves the model.** The connector sends quantities, type names and a few parameters only.
3. **Revit API calls only on Revit's thread** (inside commands, event handlers or `ExternalEvent` handlers). Never from SignalR callbacks, timers or `Task.Run`.
4. **The engine is pure**: no I/O, no clock, no randomness. Same input → same output. Worked examples in spec 02 are the tests.
5. **Contract changes** go through skill `change-contracts`: C# DTOs, `web/src/types/contracts.ts`, `SchemaVersion`, spec 01, all in one commit.
6. **Schema changes** go through skill `ef-migration`. Never edit an applied migration.
7. Every tenant table carries `organization_id` (or reaches it through `project_id`). Never query across organizations.
8. Sample cost data is labeled **SAMPLE** everywhere it shows. No RSMeans or other licensed data in the repo.
9. Commit as Ali. No AI attribution lines (`Co-Authored-By`, "Generated with") in commits or PRs.
10. `Nullable` enabled, warnings as errors, file-scoped namespaces, records for DTOs.

## Project skills (`.claude/skills/`)

- `revit-api-patterns`: threading, `ExternalEvent`, `DocumentChanged`, parameters, units, pitfalls.
- `add-cost-category`: support a new Revit category end to end.
- `change-contracts`: change a message shape safely across C#, TS and versions.
- `ef-migration`: add and apply a database migration.
- `run-stack`: start everything and verify the live loop in the browser.

General skill to use: `dataviz` before writing any chart in the dashboard.

## Session protocol

1. Read this file and the current milestone in `docs/PLAN.md`.
2. Read only the specs that milestone lists.
3. Build, then run `dotnet test` (and `npm run build` / `npm test` in `web/` when touched).
4. Tick the milestone's checkboxes in `docs/PLAN.md`. If the build revealed a spec gap, fix the spec in the same commit.
5. Commit with a message naming the milestone, e.g. `M1: cost engine + worked-example tests`.
