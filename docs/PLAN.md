# Build plan

Goal of the prototype: **open a model, see its live total cost, change the model, watch the price move in under a second.** It covers UC1, UC2, UC5 and a basic UC6 from [use-cases.md](use-cases.md), and is good enough to demo in validation interviews.

One milestone per session. Each milestone lists the specs to read, the tasks and the done criteria. Tick boxes as you go.

## Dependency order

```
M0 ─► M1 ─► M2 ─► M3 ─┬─► M4 (dashboard)  ─┐
                      └─► M5 (connector)  ─┴─► M6 ─► M7
```

M4 and M5 don't touch the same files and can run in parallel sessions once M3 is done.

---

## M0: Repo foundation

Specs: [08-deploy](specs/08-deploy.md)

- [x] `git init`, `.gitignore` (dotnet + node + `.env`), `.editorconfig`
- [x] `CostLive.sln` with all projects from the repo map in `CLAUDE.md` (connector project can be added in M5)
- [x] `Directory.Build.props`: `Nullable=enable`, `TreatWarningsAsErrors=true`, `LangVersion=latest`, `ImplicitUsings=enable`
- [x] `Directory.Packages.props` (central package versions)
- [x] Local tool manifest with `dotnet-ef`
- [x] `docker-compose.yml` with the `db` service only; `.env.example`
- [x] `.claude/launch.json` with `web` (Vite, 5174) for the preview tool

Done when: `dotnet build` and `dotnet test` pass on an empty test project; `docker compose up -d db` gives a healthy Postgres on 5433.

## M1: Contracts + cost engine

Specs: [01-contracts](specs/01-contracts.md), [02-cost-engine](specs/02-cost-engine.md)

- [x] `CostLive.Contracts`: all DTOs and `SchemaVersion.Current = 1`
- [x] `CostLive.Engine`: `CostItem`, `MappingRule`, `PricingContext`, `RuleMatcher`, `ElementPricer`, `EstimateAggregator`, `UniformatDivisions`
- [x] Sample library as code (`SampleLibrary.Create()`) matching spec 02 appendix
- [x] Tests: every worked example in spec 02 §8, rule priority and tie-breaks, unit validation, demolished and secondary options excluded, rounding, allowances
- [x] Performance test: 20,000 elements priced and aggregated in < 50 ms (Release)

Done when: all tests pass and every number in spec 02 §8 is reproduced exactly.

## M2: Database + API + live hub

Specs: [03-database](specs/03-database.md), [04-api](specs/04-api.md), skill `ef-migration`

- [x] EF Core entities, `CostLiveDbContext`, snake_case naming
- [x] Migration `Initial`; auto-apply in Development
- [x] Seed: Demo Firm, Demo Building, sample library + rules, default markups, location factors
- [x] `ProjectStateStore` (singleton, per-project lock, priced-element cache)
- [x] `LiveHub` at `/hubs/live`: `Hello`, `PushSnapshot`, `PushDelta`, `WatchProject`, `RequestSelect`
- [x] Live pipeline per spec 04 §4, including sequence checks and broadcast coalescing
- [x] REST endpoints per spec 04 §2, ProblemDetails errors, CORS for 5174
- [x] `CostLive.Api.Tests`: Testcontainers Postgres; snapshot → estimate; delta → change event; sequence gap → `ResyncRequested`; mapping rule POST → re-price

Done when: tests pass; `dotnet run` serves `/api/health` and the seeded project's empty estimate.

## M3: Fake Revit driver

Specs: [07-fake-revit](specs/07-fake-revit.md)

- [x] Synthetic Demo Building generator (deterministic)
- [x] Hub client: `Hello`, snapshot, scripted deltas, `SelectElements` and `ResyncRequested` handlers
- [x] CLI options: `--server`, `--project`, `--interval`, `--loop`, `--burst`, `--drop-seq`
- [x] Prints step, acked revision and new total

Verified: snapshot $9,558,684.20 exactly; burst 300 deltas p95 62 ms round trip.

Done when: running the driver against the API prints a rising/falling total per step, `change_events` has a row per step, and the sample building total is within the range stated in spec 07 §5.

## M4: Dashboard

Specs: [05-dashboard](specs/05-dashboard.md), skill `dataviz`, skill `run-stack`

- [x] Vite + React + TS app, Tailwind, `@microsoft/signalr`, TanStack Query
- [x] `web/src/types/contracts.ts` mirroring spec 01
- [x] Live connection hook with reconnect and stale state
- [x] Hero row, division breakdown, change feed, top drivers, unpriced panel with assign, timeline, settings drawer
- [x] `?embed=revit` compact layout
- [x] All states from spec 05 §6

Verified in the preview browser: live updates per step, click-to-select reached the fake driver, SIP Panel assignment re-priced (+$11,234), embedded layout at 360 px, no console errors.

Done when (verified in the preview browser with the fake driver running): total updates within 1 s of each step; clicking a driver makes the fake print `SelectElements`; assigning an unpriced type removes it from the list and changes the total; no console errors.

## M5: Revit connector

Specs: [06-connector](specs/06-connector.md), [01-contracts](specs/01-contracts.md), skill `revit-api-patterns`

- [x] Project compiles on macOS (`EnableWindowsTargeting`) against Revit 2025 API packages
- [ ] **First task: dependency spike.** Load SignalR client inside Revit on Windows; confirm no assembly conflicts (spec 06 §9)
- [x] Ribbon, dockable WebView2 pane, config file
- [x] `CostLive.Connector.Core` + tests (quantity rules, change buffer, delta descriptions), runnable on macOS
- [x] Extractor per spec 06 §4 using Core's `QuantityRules`
- [x] Change tracker, buffer and flusher per spec 06 §5
- [x] Selection via `ExternalEvent`; resync on reconnect
- [x] `.addin` manifest + install script

Code complete and compiling (merged); the dependency spike and everything below still need Windows.

Done when (on Windows, Revit 2025 or 2026, Snowdon Towers sample): first estimate < 30 s; editing a wall updates the dashboard < 1 s; clicking a driver selects elements in Revit; pane docks and shows the embedded dashboard.

## M6: Docker packaging

Specs: [08-deploy](specs/08-deploy.md)

- [x] API Dockerfile (multi-stage), web Dockerfile (build → nginx with `/api` + `/hubs` proxy and WebSocket upgrade)
- [x] Full `docker-compose.yml`

Verified: full stack on 8080, fake driver connects through nginx, live updates in the browser.

Done when: `docker compose up --build` on a clean clone serves the dashboard on 8080 and the fake driver connects through it.

## M7: Demo and pilot readiness

- [x] `docs/demo-script.md`: the 60-second demo, step by step
- [x] README quick start, known limitations list
- [ ] Record the demo video (Snowdon Towers + dashboard side by side)

Done when: someone else can clone, run and see the live loop from the README alone.

---

# Version 2: from prototype to pilot product (started 2026-11-03)

Order: M8 → M9 → M10 → M11 (backend, sequential: each adds a migration). M13 (dashboard) runs in parallel from M9's contracts on. M12 and the Revit-side parts of M9 compile on macOS but need Windows/AWS to verify.

## M8: Safety net

- [x] Private GitHub repo `alichaaraoui/costlive`
- [x] GitHub Actions CI: dotnet build + test (API tests via Testcontainers on the runner), web build + test
- [ ] Ali: reinstall the arm64 .NET 10 SDK, then drop the Docker workaround from CLAUDE.md

## M9: Estimate depth

Specs: 01 §7, 02 §10–16, 03, 04 §3–4, 06 §12, 07

- [x] Contracts: layers, new categories, rooms/areas params, option sets, range, carbon, budget status, suggestions, heatmap, budget alert (additive, schema v1)
- [x] Assembly pricing: price compound walls/floors/roofs/ceilings layer by layer from material rules; fall back to type rules
- [x] Room finish pricing (floor, wall = perimeter × height, ceiling, base) and Areas-based GFA
- [x] New categories in engine, connector extractor and fake driver
- [x] Cost range by design stage; budget status + `BudgetAlert`
- [x] Embodied carbon factors (SAMPLE) per cost item
- [x] Design option set comparison
- [x] Auto-mapping suggestions for unpriced types
- [x] Heatmap: hub methods + connector applies view overrides (compile only)
- [x] Incremental aggregation so large models stay < 50 ms per delta

Verified: Demo Building $9,903,970.13 ($225.09/SF, 759 elements) pinned; migration `EstimateDepth` (schema + SAMPLE data for existing databases, upgrade-tested from an M8 database); 200k-element 100-element delta < 50 ms (Release). Revit side (layers, rooms, areas, option sets, heatmap overrides) compiles only; needs the spec 06 §11 checks on Windows. Dashboard mirror of the new REST fields (`web/src/types/api.ts`) is M13.

## M10: Rates and reporting

Specs: 03, 04 §7–9

- [x] Versioned cost libraries (immutable versions; project pins one; cost index date + escalation)
- [x] Excel rate import: upload → preview with validation → commit as a new library version (UC7)
- [x] Estimate milestones: freeze a revision as SD/DD/CD, compare two milestones by division
- [x] PDF and Excel export that matches the dashboard to the cent (UC9)
- [x] Benchmarks: SAMPLE $/SF ranges by building type

Verified: migration `RatesAndReporting` (SAMPLE becomes v1 `…c101`, index 2026-01-01; upgrade-tested from an M9 database); escalation E23 (0.1032) in engine and API; import copy-on-write never touches SAMPLE; Excel export read back equals the `EstimateDto` to the cent; PDF renders in the Linux SDK container (QuestPDF Community license). Dashboard Rates and Reports screens wired, checked in demo mode, light and dark.

## M11: Accounts, tenancy and sharing

Specs: 03, 04 §6, §10

- [x] OIDC JWT auth (WorkOS-compatible) + local dev sign-in
- [x] Roles: owner, architect, viewer, gc; org membership and invites
- [x] Postgres row-level security keyed on the request's organization
- [x] Connector device tokens (create in dashboard, paste in connector)
- [x] Hub authorization on every method
- [x] GC share link: scoped access, comments and proposed rate changes the architect accepts (UC8)
- [ ] Ali: WorkOS environment (AuthKit domain, client id, redirect URIs, `email`/`name` claims), `docs/deploy-aws.md` §5

Verified: migration `AccountsAndSharing` (memberships from M10 users, Demo Firm architect, role `costlive_app`, RLS on every tenant table but `elements`; upgrade-tested from an M10 database); 15 API tests for sign-in, cross-tenant 404s on every project/library/import route and hub method, roles, RLS without a tenant, device tokens, share links, proposals → project rate override + audit, invites; all earlier API tests run signed in. OIDC validation is configured and unit-checked at startup but not yet exercised against WorkOS. Dashboard: sign-in, user menu, Settings → Team / Devices / Share links, Review panel, shared contractor view; checked in demo mode, light and dark. Revit connector sends `deviceToken` (compile only).

## M12: Platform

Specs: 08

- [x] Optional Redis SignalR backplane, OpenTelemetry, readiness checks
- [x] AWS deployment (CDK: ECS Fargate + RDS), backups
- [x] Connector installer and update check
- [ ] Ali: AWS account and WorkOS account before first deploy

Verified: scale-out by Redis backplane + per-project owner lease (spec 08 §7), tested with two API hosts on Testcontainers Postgres + Redis; health live/ready, rate limits, body limits, shutdown flush and metrics tested; nginx headers checked in the built image; the CDK app in `infra/` synthesizes offline (`npm run synth`) and its assertion tests pass (RDS encrypted / private / 7-day backups, one API task without Redis, ALB routing, idle timeout, HTTPS listener with a domain); CI runs both. Not deployed: no AWS account yet, so the workflow, the migrate task and the PGPASSWORD / Redis connection-string wiring have not run against real AWS. `deploy.yml` is manual-only and stops while its secret and variables are missing. Since M11 the API runs outside Development once `Auth:Mode=Oidc` is configured (`docs/deploy-aws.md` §5). Installer and update banner compile only; Windows checks in spec 06 §13.

## M13: Dashboard v2

Specs: 05 (rewritten), skill `dataviz`

- [x] New design system, light and dark
- [x] App shell: projects, overview, breakdown, options, changes, rates, reports, settings
- [x] Every M9–M11 feature in the UI (M9 REST fields mirrored, Rates/Reports/escalation/heatmap legend wired to the API; M11 sign-in, team, devices, share links, review panel and shared view wired; `pending.ts` removed)
- [x] Embedded Revit layout redesigned for 360 px
- [x] Demo mode (`?demo=1`, `/demo`): fixtures + simulated live feed and budget alerts

---

## Backlog (after the prototype, ordered by expected value)

1. Auth (WorkOS or Auth0) + Postgres row-level security + connector device tokens
2. Rate import from Excel (UC7)
3. Budget target alerts, including inside Revit (UC3)
4. Design option comparison (UC4)
5. PDF and Excel export (UC9)
6. Local engine inside the connector for offline estimates
7. Revit 2024 support (`net48` target)
8. Contractor share link and rate review (UC8)
9. Cost heatmap view written back to Revit
10. Embodied carbon alongside cost
11. Python data service: auto-mapping suggestions, benchmarks
12. CI/CD (GitHub Actions), hosted staging, Autodesk App Store listing
