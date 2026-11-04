# CostLive

See what your building costs while you design it.

CostLive connects to Revit and shows the live construction cost of the model (total, $/SF, breakdown by UniFormat division, top cost drivers, unpriced elements), updating within a second of every change. Architects get cost feedback during design instead of weeks later from an estimator or contractor.

## Quick start (no Revit needed)

Requirements: Docker Desktop and the .NET SDK (8 or later) for the fake Revit model.

```bash
docker compose up -d --build
```

Open http://localhost:8080 and sign in: locally the API runs a **Dev sign-in** (no password), so pick **Demo User** (owner of Demo Firm) or **Avery Architect** on the sign-in page. Then stream a sample 4-story building into it and watch the cost change:

```bash
dotnet run --project tools/CostLive.FakeRevit -- --server http://localhost:8080 --loop
```

The fake model signs itself in as the architect (`--as <email>` to change, `--token cld_…` to use a device token from Settings → Devices). To try the contractor view, create a link in Settings → Share links and open it in a private window. `http://localhost:8080/?demo=1` runs the dashboard on fixtures without the API or a sign-in.

You should see about **$9.90M ($225/SF)**, then a scripted change every 4 seconds (facade swap, extra floor, roof change…).

Stop everything with `docker compose stop`. Reset all data with `docker compose down -v`.

## Development

| Task | Command |
|---|---|
| Database only | `docker compose up -d db` (Postgres on 5433) |
| API | `dotnet run --project src/CostLive.Api` → http://localhost:5080 |
| Dashboard (hot reload) | `cd web && npm install && npm run dev` → http://localhost:5174 |
| Fake Revit model | `dotnet run --project tools/CostLive.FakeRevit -- --loop` |
| .NET tests | `dotnet test CostLive.sln` |
| Web tests | `cd web && npm test` |
| API tests in Docker | `tools/test-in-docker.sh tests/CostLive.Api.Tests/CostLive.Api.Tests.csproj` |
| Revit add-in (Windows) | `tools/install-connector.ps1 -RevitVersion 2025`, see `docs/specs/06-connector.md` §11 |

Working on the code with Claude: start at [CLAUDE.md](CLAUDE.md).

## Status

| Part | State |
|---|---|
| Cost engine, API, live updates, database | Working, tested |
| Accounts, roles, tenancy (RLS), device tokens, contractor share links | Working, tested with dev sign-in; OIDC not yet run against a real IdP |
| Dashboard | Working, verified in the browser |
| Fake Revit model | Working |
| Revit connector | Code complete and compiling; **not yet run inside Revit** |
| Docker packaging | Working (`docker compose up --build`) |

## Known limitations (prototype)

- **Sign-in is dev-only until WorkOS is configured.** Accounts, roles, device tokens and share links work (M11); production needs an OIDC issuer (`docs/deploy-azure.md` §4). Invites return a link; no email is sent.
- **Sample cost data.** Rates are illustrative and labeled SAMPLE; firms will bring their own rates (rate import is on the backlog).
- **Revit connector untested in Revit.** It compiles and its logic is unit-tested; the Windows checklist in spec 06 §11 hasn't been run, including the add-in dependency check (§9).
- **Revit 2025/2026 only**; Revit 2024 needs a separate build.
- **One API instance.** Live state lives in memory; scaling out needs a SignalR backplane.
- **Design options** are priced as main model + primary options; side-by-side option comparison is on the backlog.
- **Linked models** are not included.

## Docs

- [Build plan](docs/PLAN.md): milestones, tasks, done criteria
- [Use cases](docs/use-cases.md): personas, workflows, UC1–UC9
- [Architecture](docs/architecture.md): decisions and why
- [Demo script](docs/demo-script.md): the 60-second demo
- Specs: [contracts](docs/specs/01-contracts.md) · [cost engine](docs/specs/02-cost-engine.md) · [database](docs/specs/03-database.md) · [API](docs/specs/04-api.md) · [dashboard](docs/specs/05-dashboard.md) · [Revit connector](docs/specs/06-connector.md) · [fake Revit](docs/specs/07-fake-revit.md) · [deploy](docs/specs/08-deploy.md)

## Stack

C# (.NET 8 / .NET 10) · ASP.NET Core + SignalR · PostgreSQL 17 + EF Core · React + TypeScript + Vite · Docker
