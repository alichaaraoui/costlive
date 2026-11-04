---
name: run-stack
description: Start the CostLive stack locally (Postgres, API, dashboard, fake Revit driver) and verify the live loop in the preview browser. Use to run the app, demo it, or check that a change works end to end.
---

# Run and verify the stack

Ports and services: `docs/specs/08-deploy.md`.

## 1. Start

Run each long-lived process in the background, not in the foreground:

```bash
docker compose up -d db                                       # wait for healthy
dotnet run --project src/CostLive.Api                         # background; ready when /api/health is ok
dotnet run --project tools/CostLive.FakeRevit -- --loop       # background, after the API is ready
```

Dashboard: `preview_start` with name `web` (from `.claude/launch.json`). Never start Vite through Bash.

Readiness checks:

```bash
docker compose ps db                                          # healthy
curl -s localhost:5080/api/health                              # {"status":"ok","db":"ok"}
curl -s localhost:5080/api/projects/00000000-0000-0000-0000-00000000b001/estimate | head -c 300
```

## 2. Verify the live loop

In the preview tab at `/projects/00000000-0000-0000-0000-00000000b001`:

1. `read_page`: hero shows a total near $9.90M, `$/SF` near $225, status pill `Revit live · Demo Building.rvt`, SAMPLE DATA badge.
2. Wait one fake-driver step (default 4 s); `read_page` again: total changed and the change feed has the step's description.
3. Click a top driver; the fake driver's output shows `SELECT n elements`.
4. Unpriced panel: assign `SIP Panel 6in` → `C1010.10`; the row disappears and the feed shows a pricing change.
5. `read_console_messages` with `onlyErrors`: none.
6. Screenshot as proof.

Embedded layout: same URL with `?embed=revit`, resize to 360 px wide.

## 3. Common problems

| Symptom | Cause / fix |
|---|---|
| API can't connect to DB | `db` not healthy yet, or another Postgres on 5433 (`lsof -iTCP:5433`) |
| Dashboard stuck "Waiting for Revit" | Fake driver not running, or wrong `--project` |
| Hub connects then drops in Vite | Vite proxy for `/hubs` missing `ws: true` |
| CORS error | Origin missing from `Cors:Origins` |
| Total differs from ≈ $9.90M | Sample library, rules, location factor or markups changed; check spec 02 appendices and the pinned test (spec 07 §5) |

## 4. Stop

Stop the background API and fake driver tasks, `preview_stop` the web server, then `docker compose stop db`. Data persists in the `costlive-db` volume.
