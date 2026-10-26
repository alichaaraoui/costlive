# Spec 05: Dashboard

`web/`: React 19 + TypeScript (strict) + Vite. Runs in the browser and inside Revit's docked pane (`?embed=revit`). Read skill `dataviz` before building any chart.

## 1. Stack

| Need | Package |
|---|---|
| Live connection | `@microsoft/signalr` |
| REST + cache | `@tanstack/react-query` |
| Tables | `@tanstack/react-table` |
| Charts | `recharts` |
| Styling | Tailwind CSS v4, tokens as CSS variables |
| Routing | `react-router` (two routes only) |
| Tests | Vitest + Testing Library |

Vite dev server on 5174 proxies `/api` and `/hubs` (with `ws: true`) to `http://localhost:5080`, so the app always uses relative URLs.

## 2. Layout

```
web/src/
  main.tsx, App.tsx, routes.tsx
  types/contracts.ts        mirror of spec 01 (SCHEMA_VERSION = 1)
  types/api.ts              mirror of spec 04 §2 types
  api/client.ts             fetch wrapper, ProblemDetails → ApiError
  api/queries.ts            React Query hooks
  live/useLiveEstimate.ts   SignalR hook (§4)
  lib/format.ts             money, $/SF, percent, relative time
  features/overview/        HeroRow, DivisionBreakdown, LineTable
  features/changes/         ChangeFeed, CostTimeline
  features/drivers/         TopDrivers
  features/unpriced/        UnpricedPanel, AssignCostItemDialog
  features/settings/        SettingsDrawer (budget, location, markups)
  components/               StatusPill, Card, EmptyState, Banner, Skeleton
  styles/tokens.css
```

## 3. Routes

| Route | Screen |
|---|---|
| `/` | Project list (name, total, $/SF, connector status). With one project, redirect to it |
| `/projects/:id` | Project dashboard. `?embed=revit` switches to the compact layout |

## 4. Live data (`useLiveEstimate(projectId)`)

- One `HubConnection` per tab, `withAutomaticReconnect([0, 2000, 5000, 10000, 30000])`.
- On connect and every reconnect: `WatchProject(projectId)` → set the returned `EstimateDto`.
- `EstimateUpdated`: replace the estimate if `revision` is newer; ignore older ones. Push `lastChange` to the change feed (keep 50) and append to the timeline cache.
- The `WatchProject` result is also subject to the revision check (an `EstimateUpdated` can arrive before the invoke returns), so a strictly older revision never replaces the current one.
- The change feed shown on screen merges the live feed with `/timeline` (deduped by revision, newest first, 50 max), so a reload still shows history. `ChangeSummary` has no `kind`; the pricing tag icon comes from the matching `TimelinePoint.kind`.
- `ConnectorStatus`: update the status pill.
- Returns `{ estimate, connector, hubState: 'connecting'|'live'|'reconnecting'|'offline', feed }`.
- `selectInRevit(ids)` calls `RequestSelect`; disabled when the connector is offline.

## 5. Dashboard content

**Top bar:** project name · `StatusPill` (`Revit live · Demo Building.rvt · 2s ago`, `Waiting for Revit`, `Revit disconnected`) · SAMPLE DATA badge when `isSampleData` · settings button.

**Hero row (4 cards):**
1. **Total cost**: large number; on change, briefly show `+$46,344` / `−$12,400` next to it (green for down, red for up, 2 s).
2. **$/SF** with GFA under it.
3. **Budget**: bar of total vs budget; `Over by $312k` / `Under by $240k`; muted "Set a budget" link when null.
4. **Coverage**: `99.5% priced` (never rounded up to 100% while anything is unpriced); "1 type unpriced (3 elements)" links to the unpriced panel. The count is `unpriced.length` (types), elements in parentheses.

**Division breakdown:** horizontal bars per division sorted by code, labeled with name, total and share of direct cost. Clicking a bar expands its lines in `LineTable` (description, quantity + unit, unit rate, total, element count, "Select" button). Markups listed below divisions, then the total.

**Top cost drivers:** the 5 `topDrivers`; each row shows description, total, share, and selects its elements in Revit on click.

**Change feed:** newest first: description, `±$` delta, relative time. Pricing changes have a tag icon.

**Cost timeline:** line chart of `totalCost` over time from `/timeline`, live-appended. Budget as a horizontal reference line.

**Unpriced panel:** one row per type: category, family, type, count, `Assign…`. The dialog searches cost items (`/cost-libraries/{id}/items?search=`), filtered to units valid for the category (Walls/Floors/Roofs/Ceilings → SF; Doors/Windows/Stairs → EA; Railings → LF; Foundations → CY; Columns/Framing → CY or LF), with the quantity source picked automatically from the unit. Saving POSTs `CreateMappingRule`; the row disappears when the next `EstimateUpdated` arrives (show a spinner on the row until then).

**Settings drawer:** budget, location factor (select), markups (name, %, reorder). Saving PATCHes / PUTs; the estimate updates through the hub.

## 6. States

| State | Shows |
|---|---|
| Loading | Skeletons in each card |
| No model yet (`revision = 0`) | Empty state: "Open your model in Revit and click Connect", plus how to run the fake driver in Development |
| Connector offline, estimate exists | Amber banner "Revit disconnected. Showing the last estimate from 3 min ago." Everything stays readable; select buttons disabled |
| Hub reconnecting | Status pill pulses; data stays |
| API error | Card-level error with retry; never a blank screen |
| Large numbers | Totals ≥ $1M as `$9.56M` in hero, full `$9,558,684` on hover/tooltip and in tables |

## 7. Embedded mode (`?embed=revit`)

Single column, min width 320 px: status pill, total + delta, $/SF, budget bar, top drivers, unpriced count, link "Open full dashboard" (opens the browser). No settings drawer, no timeline. The link is a `target="_blank"` anchor to `/projects/{id}`; the connector's WebView2 host must handle `NewWindowRequested` by opening the URL in the system browser. The timeline chart (recharts) is lazy-loaded so the embedded pane never downloads it.

## 8. Formatting and style

- `Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD', maximumFractionDigits: 0 })` for totals; 2 decimals for unit rates.
- Tokens in `styles/tokens.css`: background, surface, text, muted, border, accent, up (red), down (green), warn (amber). Light and dark via `prefers-color-scheme`. Tabular numbers for all money columns.
- Keyboard reachable; buttons labeled; color is never the only signal (delta also shows +/−).

## 9. Tests

- `format.ts` unit tests (money, compact millions, deltas, percent).
- `useLiveEstimate` ignores older revisions; caps feed at 50.
- Unpriced dialog filters units by category.
- `npm run build` has zero type errors.
