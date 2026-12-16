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

# Version 3: from pilot product to market (planned 2026-11-20)

**Position:** the live cost layer between design and the contractor. The nearest competitor, Nezo (NZ/AU), is carbon and compliance first: its cost plan is not released yet, plans are 1 user / 5 projects, and it lists no API or estimating-software integration. CostLive wins on cost depth, not breadth, starting in the US (UniFormat + MasterFormat).

**Scorecard.** Every v3 milestone moves one of these, measured in `eval/`:

| Axis | Target |
|---|---|
| Speed | Revit edit → new number in < 1 s, recorded side by side |
| Accuracy | published error against real bids; cost range narrows from SD to CD |
| Contractor loop | GC reviews the live model, accepted changes flow back, estimate exports to Ediphi / DESTINI / Sage / CostX |
| Firm scale | unlimited projects, roles, SSO, API, firm-owned rates |
| Decisions | engine-priced alternatives with exact cost + carbon delta |

**Not competing on:** thermal, NABERS / Green Star / BASIX, PDF/DWG takeoff, ArchiCAD / Tekla / Civil 3D. Rhino only after Revit is proven in the field.

**v3 rules**

1. Spec 09 (data governance) is written before any data, ML or RAG code.
2. The engine owns every number. Models and LLMs pick, rank and explain; they never produce a figure. A code check rejects any output figure that doesn't come from an engine run or a cited record.
3. A firm's data trains only that firm's models. Pooled benchmarks are opt-in aggregates only (≥ 5 firms and ≥ 10 projects per figure).
4. Model training runs in Colab, never on Ali's Mac.
5. No Spark until data volume demands it; Bronze/Silver/Gold layers live in Postgres until then.

Order: L → M14 → M15 → M16 → M17 → M18.

## L: Beta launch (before any v3 feature)

- [ ] Ali: run the spec 06 §11 checklist in Revit on Windows; fix what breaks (first run done in Revit 2027 in Parallels, 2026-12-06, spec 06 §11.1: loads, prices, live delta, undo; slow first snapshot and missing ribbon icons to fix)
- [ ] Ali: AWS + WorkOS accounts, first deploy (`docs/deploy-aws.md`)
- [ ] Record the demo video (M7 leftover): Revit edit → number moves, timer on screen
- [ ] Landing page + beta waitlist
- [ ] Product analytics: model connected, time to first estimate, weekly active models, return visits (no model content, no rates)
- [ ] Terms of service + privacy policy, drafted from spec 09
- [ ] Autodesk App Store listing (free beta)
- [ ] Ali: NC LLC + Stripe before the first paying firm; per-firm price

Done when: a firm outside the team signs up, connects a real Revit model and sees an estimate without help.

## M14: Data governance

Specs: 09, 03, 04

- [x] Write spec 09: data classes (model quantities, firm rates, contractor proposals, bid data, documents), owner, who can see, retention, training use, deletion
- [ ] Row-level security on every new store (embeddings, pipeline tables, model artifacts), keyed on organization
- [ ] Training-consent flags per firm and per GC share link, default off
- [ ] Settings → Data: what is stored and shared, opt-ins, export, delete
- [ ] CI leak tests: cross-firm reads on every new store; benchmark minimum-group test

Done when: tests prove no cross-firm read on any store, and deleting a firm removes its data, embeddings and models.

## M15: Integration and real data

Specs: 02, 03, 04, 09, 10

- [x] Bronze fetchers for free public sources: BLS PPI (10 series) and NC SCO contract awards (`tools/data/`, spec 10)
- [ ] Ali: EC3 account + integration notice, 1build access request (spec 10 §5)
- [ ] Ali: choose the cost data source (licensed data via API at runtime, cost-data API, or firm rates only); nothing licensed lands in the repo (hard rule 8)
- [ ] UniFormat ↔ MasterFormat crosswalk; every estimate viewable both ways
- [ ] Import past estimates and bid results (Excel/CSV exports from Sage, WinEst, Procore) into a firm's history (now spec 13, P2a I1–I3)
- [ ] Export estimates in formats Ediphi, DESTINI, Sage and CostX import
- [ ] Bronze/Silver/Gold tables: raw import → normalized units, location and escalation → per-project and per-type features
- [ ] Carbon: A1–A3 factors from EC3 replace SAMPLE carbon where available

Done when: one real firm's past estimates import and normalize, and an estimate exports into one contractor tool and reads back to the cent.

## M16: ML layer + eval

Specs: 02, 09 · Colab notebooks

- [ ] `eval/`: labeled type-name → code set, held-out projects, `results.csv`, `summary.md`
- [ ] Type name → UniFormat + MasterFormat classifier (embeddings + nearest neighbour); replaces rule-based suggestions only where it beats them on eval
- [ ] Estimate-vs-bid calibration per division → cost range from data instead of stage defaults
- [ ] Outlier flag: element rate far outside the firm's history
- [ ] Early $/SF predictor, only once enough real projects exist; must beat the benchmark-average baseline

Done when: every model beats its baseline on eval and the numbers are published in `eval/summary.md`.

## M17: Decisions

- [ ] Alternatives for the top cost drivers: candidate swaps from the library, each priced by the engine with exact cost + carbon delta
- [ ] "What moves the number" panel in the dashboard and the Revit dock
- [ ] Budget alert proposes the cheapest set of swaps that gets back under target

Done when: a test asserts every suggested figure traces to an engine run.

## M18: RAG over firm history

- [ ] Index the firm's past estimates, specs, sub quotes and GC comments (pgvector, row-level security)
- [ ] Filter by firm, project and role before ranking
- [ ] Answers cite records; a code check rejects any number not from the engine or a cited record
- [ ] Imported documents are data only (prompt-injection test with a planted sub quote)
- [ ] LLM via AWS Bedrock in our own account; self-hosted option for firms that require it
- [ ] Eval: grounding, hit rate, latency, refusals, injection

Done when: eval shows grounded answers and zero cross-firm leaks.

## M19: Rhino connector (early design)

Spec: `docs/specs/11-rhino-connector.md`. Answer its §11 open questions first.

- [x] Contracts/Core loadable by Rhino 8 (runtime check, extra target if needed); shared LiveClient/session logic moved to Core
- [x] Core: classifier + layer presets (CostLive default, Revit DWG/AIA), `StableId`, `MassDecomposer` with tests R1–R3 (macOS)
- [x] Server: `ConnectorHello.Host`, `OST_Mass` category, Concept default stage for Rhino-first projects, sample `Mass *` rules
- [x] Plug-in: connect, snapshot, change tracking on Idle, select in model, heatmap conduit, Eto panel with dashboard
- [x] Dashboard: host badge, unclassified-objects list; fake driver `--host rhino`
- [x] Yak package (`tools/package-rhino.sh`); manual test on Rhino 8.22 for Mac (2026-12-06, spec 11 §12)
- [x] Sample models: layered office and wood frame farmhouse (`tools/rhino/`), wood frame items and rules 80–92
- [x] Design assist: New project flow with device token and connect steps; structural system comparison (spec 02 §18, `/systems`)
- [ ] Manual test on Rhino 8 for Windows; 3-mass scheme; AIA preset on a real Revit DWG export (spec 11 §10, §11 Q3)

Done when: spec 11 §10 passes on the Mac.

---

# Version 4: from beta to a product firms rely on (planned 2026-12-06)

**Order of what matters to a buyer:** trustworthy numbers first, then security (to pass procurement), then speed at real scale. Every rate today is SAMPLE, so accuracy is the first real gap; the security foundation (org-scoped requests, cross-firm tests) is already right.

v3 milestones still apply and are referenced below instead of repeated. Phases run in order; the only exception is the business track, which runs alongside.

**Focus rule:** nothing past Phase 1 starts until a firm outside the team uses CostLive weekly. Their feedback reorders everything after it.

## P1: Works on real machines (≈ 4–6 weeks)

Specs: 06, 11 · includes v3 **L** (beta launch)

- [ ] Ali: spec 06 §11 checklist on native x64 Windows (wall moves, type changes, selection, heatmap, reconnect, a large model)
- [ ] Rhino 8 on Windows (spec 11 §10)
- [x] Fix: connector host lives only in memory, so Rhino projects show "Revit disconnected" after an API restart; status now falls back to the last stored model (`ConnectorStatuses`)
- [x] Fix: color-by-cost overrides create "Modified…" rows in the change log; trackers drop modifications whose extracted element is unchanged (`ElementContent.Same`), Revit and Rhino. Confirm in Revit on Windows
- [ ] Fix: slow first snapshot in Revit
- [x] Fix: Changes page says "Revit" on Rhino projects; use the host-aware wording
- [x] Delete project (owner only, type the name to confirm; `DELETE /api/projects/{id}`, cascades, audit entry stays)
- [ ] Linked Revit models read and priced
- [ ] More than one project per computer (one `connector.json` per model, not per machine)
- [ ] Revit 2024 (`net48` target)
- [ ] 3 design-partner firms, ideally local, with a weekly check-in

Done when: a design-partner firm connects its own model without help and uses CostLive weekly.

## P2: Numbers firms trust

Specs: 02, 09, 10 · includes v3 **M15** and the eval part of **M16**

- [ ] Rate import that takes a firm's existing spreadsheet in minutes (mapping preview, unit checks)
- [ ] Ali: choose the cost data source: licensed book, cost-data API (1build-style) or firm rates only; nothing licensed lands in the repo
- [ ] Estimate vs. real bid results from design partners, per division; publish the error in `eval/summary.md`
- [ ] MasterFormat view alongside UniFormat (crosswalk)
- [ ] Export to Sage, DESTINI and CostX formats
- [ ] Ali: a cost estimator on the team (co-founder or paid advisor) to review rates, assemblies and markups

Done when: a published accuracy figure exists from real bids, and one partner's estimate exports into their estimating tool and reads back to the cent.

### P2a: Live pricing (spec 12)

- [x] LP1: Bronze fetchers for BLS OEWS (metro + national), BLS ECI, FRED (spec 12 §10)
- [x] LP2: labor location factors per metro from OEWS (spec 12 §5.2), Silver CSV + unit tests
- [ ] LP3: `rate_observations` table (spec 12 §3); importer and accepted GC proposals write to it
- [ ] LP4: bring forward (indexes) and relocate (location factors) observations (spec 12 §4–5)
- [ ] LP5: price service, source order, `PriceQuote`, range, market check (spec 12 §6–7)
- [ ] LP6: pinned rate snapshots, monthly market update, "Market update available" banner (spec 12 §8)
- [ ] LP4 v1: metro location factors and market escalation in the app, project level (spec 12 §5.1 v1, spec 02 §17)
- [ ] I1: smart estimate importer, deterministic: sheets, columns, row types, rates, units, MasterFormat, metadata, checks, review, commit (spec 13 §7); needs 5 real estimates first
- [ ] I2: firm memory, keyword cost-item suggestions, UniFormat crosswalk, library update proposal (spec 13 §6, §5.2)
- [ ] I3: LLM help for headers and classification, retrieval over firm mappings; must beat I2 on the eval (spec 13 §7, §9)
- [ ] LP7: forecast to construction midpoint with ranges (own spec; must beat flat escalation on a backtest)

## P3: Secure enough to pass procurement

Specs: 09, `docs/security.md` · includes v3 **M14**

- [ ] SSO against a real WorkOS tenant (only the dev issuer has been tested)
- [ ] Postgres row-level security as a second wall behind `RequireMember` / `ForProject`
- [ ] Audit log: who saw, changed, exported or shared what
- [ ] Encryption keys in AWS KMS; retention and deletion as spec 09 defines; Settings → Data (export, delete)
- [ ] Dependency-audit gate in CI; secret scanning
- [ ] External penetration test
- [ ] Security questionnaire answers and a trust page (the AI rules: no cross-firm training, the engine owns every number)
- [ ] SOC 2 Type I (Vanta or Drata), then Type II once paying firms ask

Done when: a mid-size firm's IT signs off on CostLive from the trust page, the questionnaire and the pen-test report.

## P4: Fast at real scale

Specs: 01, 02, 06 · v3 scorecard: edit → number in < 1 s

- [ ] Benchmark models of 50k, 200k and 500k elements; record edit → number and first-snapshot times
- [ ] Send and price only what changed (incremental diffs end to end)
- [ ] More than one API instance: Redis backplane in production, sticky-free live hub
- [ ] Load test: many firms, many live models at once
- [ ] Local engine inside the connector for offline estimates

Done when: edit → new number stays under 1 s on a 200k-element model with several API instances under load.

## P5: Expand

Includes v3 **M16**, **M17**, **M18**

- [ ] Contractor loop: GC share link, rate review, accepted changes flow back
- [ ] Decisions: "what moves the number" and the cheapest swaps back under budget, each priced by the engine with cost and carbon
- [ ] Per-firm learning: type auto-mapping, ranges calibrated on the firm's bids, search over past estimates
- [ ] More hosts (ArchiCAD next) and location factors outside the US

Done when: a firm makes a design decision from a CostLive suggestion and the GC accepts the change through the share link.

## Business track (alongside P1–P5)

- [ ] Free beta on the Autodesk App Store
- [ ] Landing page, waitlist, product analytics (no model content, no rates)
- [ ] Terms of service and privacy policy from spec 09
- [ ] Ali: NC LLC and Stripe before the first paying firm
- [ ] Pricing per firm, not per seat (the value is the firm's own rate library)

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
13. Spark pipeline, once multi-firm data volume outgrows Postgres
14. Rhino connector for early design (now M19, spec 11)
