# Spec 05: Dashboard

`web/`: React 19 + TypeScript (strict) + Vite. Runs in the browser and inside Revit's docked pane (`?embed=revit`). Read skill `dataviz` before building any chart. Milestone M13 rewrote this spec together with the UI.

## 1. Stack

| Need | Package |
|---|---|
| Live connection | `@microsoft/signalr` |
| REST + cache | `@tanstack/react-query` |
| Charts | `recharts` (timeline only, lazy-loaded); every other figure is plain HTML/SVG |
| Styling | Tailwind CSS v4 on CSS-variable tokens (`styles/tokens.css`) |
| Icons | `lucide-react`, 1.6 px stroke, wrapped in `components/Icons.tsx` |
| Fonts | `@fontsource-variable/inter`, `@fontsource-variable/inter-tight`, `@fontsource/ibm-plex-mono` (self-hosted, no CDN) |
| Routing | `react-router` |
| Tests | Vitest + Testing Library |

Vite dev server on 5174 proxies `/api` and `/hubs` (with `ws: true`) to `http://localhost:5080`, so the app always uses relative URLs.

## 2. Design system

The dashboard should read like a well-set drawing sheet: calm, precise, quiet until something changes.

**Surfaces and lines.** Warm paper page (`--paper`), slightly lighter sheets (`--sheet`) for panels, 1 px hairline rules (`--rule`, `--rule-strong`) instead of shadows. Panels: `rounded-[10px] border border-rule bg-sheet`, no shadow. Only floating layers (popovers, toasts, dialogs) carry `--pop`.

**Color.** Near-black ink (`--ink`, `--ink-2`, `--muted`, `--faint`). One accent, a deep blueprint ultramarine (`--accent`, `--accent-ink` for text, `--accent-wash` for quiet fills), used for links, the single chart series, active nav and primary buttons, nothing else. Semantic colors are reserved:

| Token | Meaning | Used for |
|---|---|---|
| `--good` / `--near` + `--near-fill` / `--over` (+ `-wash`) | Budget status | Status chips, budget meter fill, toasts, embedded budget row |
| `--dec` / `--inc` | Cost went down / up (diverging pair) | The ▲▼ glyph beside deltas, option delta bars |
| `--series`, `--series-track`, `--grid`, `--axis` | Charts | Division bars, timeline line, share bars, confidence pips |

Deltas never use status green/red: text stays ink, the sign is explicit (`+$46,344`, `−$12,400`) and a small clay ▲ or blue ▼ carries direction. Chart steps were validated with the dataviz validator against each mode's sheet surface (light `#fbfaf7`, dark `#1b1c1f`).

| Token | Light | Dark |
|---|---|---|
| paper / sheet | `#f6f4ef` / `#fbfaf7` | `#141517` / `#1b1c1f` |
| ink / muted | `#18181a` / `#6b6960` | `#ecebe6` / `#94928a` |
| rule | `#e2ded4` | `#2b2c31` |
| accent / accent-ink | `#2a44b0` / `#2a44b0` | `#6a80ec` / `#9eadf7` |
| good / near / over | `#1d7a3e` / `#8a5a00` / `#b1302a` | `#5cc27f` / `#e8b04b` / `#f0857d` |
| dec / inc | `#2a44b0` / `#b4532a` | `#8b9cf2` / `#e0906b` |

**Dark mode** is selected, not flipped: deep graphite, every step chosen for that surface. It applies under `prefers-color-scheme: dark` (unless the user picked light) and under `[data-theme='dark']`. The theme toggle (top bar, project list) writes `data-theme` on `<html>` and remembers the choice in `localStorage` (`costlive-theme`); `applyStoredTheme()` runs before first paint.

**Type.** Inter Variable for UI (14 px base, `cv11`/`ss03`), Inter Tight for display (hero number, page titles, `.display`), IBM Plex Mono for UniFormat and cost item codes (`.mono`). Section titles use `.eyebrow`: 11 px, 600, uppercase, 0.09 em tracking, muted. All money and quantities use `.num` (tabular, lining figures). The hero total is 56–68 px, weight 500, tight tracking: big and quiet.

**Shape.** Radii: 10 px panels, 7 px buttons and inputs (`.field`), 5–6 px badges, full for chips. Spacing rhythm: 20 px between panels, 24 px panel padding, 28 px page top.

**Motion** (all off under `prefers-reduced-motion`):
- The live total tweens to its new value (650 ms ease-out, `useTweenedNumber`).
- The latest-change delta chip washes accent for 2 s on a new revision.
- Rows whose totals changed (divisions, lines, drivers) flash accent-wash for 1.6 s (`useChangedKeys`).
- Panels, banners, toasts and popovers fade up 4 px; the connection dot has a slow ring while live.

**Components** (`components/`): `Card` (panel with eyebrow title, subtitle, action), `PageHeader`, `Button`/`IconButton`, `StatusChip` (budget, icon + words + color), `SourceBadge` (Type / Assembly / Room / Allowance), `Delta`, `Segmented`, `ShareBar`, `Stat`, `ComingTag`, `Popover`, `Modal`, `Banner`, `EmptyState`/`ErrorState`, `Skeleton`/`SkeletonCard`, `StatusPill`, `SampleBadge` (dashed, every place sample data shows).

## 3. Layout

```
web/src/
  main.tsx, App.tsx, routes.tsx
  types/contracts.ts        mirror of spec 01 (incl. §7 extensions)
  types/api.ts              spec 04 §2, §6.5, §7–10 types
  auth/                     session.ts (token store, share mode, 401 hook), oidc.ts (oidc-client-ts, lazy), useAuth.ts
  api/client.ts             fetch wrapper + bearer, ProblemDetails → ApiError, 401 → sign-in, swappable transport (demo)
  api/queries.ts            React Query hooks for endpoints that exist
  api/reporting.ts          M10: library versions, rate import, milestones, export, benchmark (spec 04 §7–9)
  api/account.ts            M11: auth config, dev sign-in, me, firm, team, invites, devices (spec 04 §6.5)
  api/sharing.ts            M11: share links, share session, comments, rate proposals, overrides, hub events (spec 04 §10)
  live/                     connection.ts, useLiveEstimate.ts (§5)
  lib/                      format, budget, theme, motion, categories, demoFlag, useNow
  demo/                     DemoServer, DemoHub, demo transport, installDemo (§8)
  features/shell/           ProjectRoute, ProjectContext, AppShell (rail + top bar), HeatmapControl, Toasts
  features/overview/        OverviewPage, HeroTotal, BudgetGauge, KpiStrip, DivisionChart
  features/breakdown/       BreakdownPage
  features/options/         OptionsPage
  features/changes/         ChangesPage, ChangeFeed, CostTimeline
  features/drivers/         TopDrivers
  features/unpriced/        UnpricedPage, AssignCostItemDialog
  features/rates/           RatesPage
  features/reports/         ReportsPage
  features/settings/        SettingsPage (tabs), TeamSettings, DeviceSettings, ShareLinkSettings, parts
  features/auth/            SignInPage, AuthPages (RequireAuth, callback, invite), UserMenu, AuthFrame
  features/review/          ReviewPage (comments + rate proposals for the architect)
  features/shared/          SharedView (the contractor's /share/:token view)
  features/dashboard/       EstimateGate + states, EmbeddedDashboard
  features/projects/        ProjectList
  test/                     fixtures (v2), fakeHub, renderApp
```

## 4. Routes and information architecture

| Route | Screen |
|---|---|
| `/sign-in` | Sign in (§4a); `?next=` path to return to; also the create-firm step |
| `/auth/callback` | OIDC redirect target (code + PKCE) |
| `/invite/:token` | Invite preview + accept (§4a) |
| `/share/:token` | Contractor's shared view, no account (§4b) |
| `/` | Project list (name, total, $/SF, connector status). One project → redirect to it |
| `/demo` | Turns demo mode on and opens the Demo Building (§8) |
| `/projects/:id` | Overview |
| `/projects/:id/breakdown` | Breakdown (`?open=B20` opens and scrolls to a division) |
| `/projects/:id/options` | Design options |
| `/projects/:id/changes` | Changes |
| `/projects/:id/unpriced` | Unpriced types / mapping |
| `/projects/:id/rates` | Rates |
| `/projects/:id/reports` | Reports |
| `/projects/:id/review` | Review: contractor comments and rate proposals |
| `/projects/:id/settings` | Settings (`?tab=team` \| `devices` \| `share`) |
| any project route `?embed=revit` | Embedded Revit pane (§7) |

`/` and every `/projects/*` route sit under the `RequireAuth` layout route (skipped in demo mode). `ProjectRoute` wraps every project screen in `ProjectProvider` (one live connection, project query, timeline, heatmap state, toasts) and renders either the `AppShell` or the embedded layout. All screens except Overview are lazy-loaded.

**Shell.** Left rail: logo, project switcher (popover listing `/api/projects`), nav grouped *Estimate* (Overview, Breakdown, Options, Changes), *Model* (Unpriced, count badge), *Library* (Rates, Reports), *Contractor* (Review, badge = proposals waiting), Settings at the bottom, then the library name, SAMPLE badge and cost index date. Rail is 232 px from 1024 px, icons-only (68 px) from 768 px, a drawer under 768 px. Top bar (sticky, paper with blur): connection pill `● Revit connected · Demo Building.rvt · updated 12s ago` (state only on phones), DEMO tag in demo mode, budget status chip, **Color model** heatmap control, theme toggle, user menu (initials; popover with name, email, firm + role, *Sign out*; also on the project list). A skip link jumps to `#main`.

### Overview

1. **Hero** (8/12): eyebrow *Estimated total cost*, stage chip, SAMPLE; total compact (`$9.96M`, full value in `title` and as a smaller line under it), last-change delta + age (`▲ +$46,344 since the last change · 2 min ago`); **range band**: one scale with the accuracy range as a band, the estimate as a dot and the budget as a hairline tick (budget label above, range ends below), caption `Likely $8.46M – $11.95M at Schematic Design (−15% / +20%)`. No `range` → the band is hidden.
2. **Budget** (4/12): status chip, plain headline (`Over budget by $214k`, `Near budget: $143k left`, `Under budget by $1.10M`, `No budget set` + *Set a budget →*), `98.6% of the $10.10M budget`, meter (fill colored by status, hatched near band = the 3% under budget, hairline budget tick), legend for the hatch.
3. **Key figures** strip (hairline-divided): Cost per SF (+ GFA, + SAMPLE benchmark when `/api/benchmarks` answers), Model priced (`98.8%` + link `3 types unpriced (9 elements) →`), Embodied carbon (`1,705 tCO₂e`, `38.7 kg/SF · A1–A3`, SAMPLE), Elements (revision, priced count).
4. **Cost by division** (8/12): horizontal bars, UniFormat order, mono code, name, bar (4 px rounded data end), compact value at the tip column, share of direct cost; hover/focus tooltip with full value, lines, $/SF and carbon; each row links to the breakdown with that division open. Ledger below: direct cost, each markup with %, total.
5. Right column (4/12): **Top cost drivers** (5 lines: rank, description, source badge, quantity and element count, share bar, total; click selects in Revit) and **Recent changes** (5 newest, `All →` to Changes).
6. **Cost over time**: step line of the total per revision with the budget as a reference line; chart / table toggle.

### Breakdown

Toolbar: search (item, code or division), source filter (All / Type / Assembly / Room / Allowance with counts), sort (UniFormat order, highest cost, most carbon). One table: division rows (expand/collapse, code, name, line count, total, share, carbon) and line rows (description + code, source badge, quantity + unit, unit rate, total, carbon in tonnes, select-in-Revit button with element count). Searching or filtering expands every matching division. Footer: direct cost, markups, total. Expand all / collapse all.

### Options

One section per `optionSets` entry: a one-line answer (`Metal panel instead of brick veneer: −$184k`), option tiles side by side (name, Primary / Lowest tags, total, delta vs primary with %, element count) and a table *Where the difference comes from*: division rows × alternative options, each cell a diverging bar (blue left = cheaper, clay right = dearer, gray zero line) plus the delta; last row *Total with markups*. No option sets → empty state explaining design options; `optionSets` missing (v1 API) → "isn't on this server yet".

### Changes

Summary strip (changes recorded, added cost, removed cost), the timeline at 300 px, and the full change log (live feed merged with `/timeline`, filter All / Model edits / Pricing).

### Unpriced / mapping

Coverage header (`98.8% of the model is priced. 3 types unpriced (9 elements) are left out of the total.`, bar, target note). One row per unpriced type: category eyebrow, type, family, element count, *Select* in Revit; on the right the `suggestions` (description, code, confidence as 4 pips + `Strong / Likely / Weak match · 82%`, reason) each with **Accept** (primary for the best). Accept POSTs an exact-type `CreateMappingRule` (quantity source from the category's first allowed unit) and the row shows *Repricing the model…* until the next `EstimateUpdated`. *Choose a different item…* / *Assign…* opens `AssignCostItemDialog` (search, units filtered by category, quantity source from the unit).

### Rates

Library strip (library + pinned version + SAMPLE, cost index date or escalation midpoint, location factor), cost item browser (items of the pinned version, `?versionId=`; marks items used in the estimate). *Import your rates* (UC7): drop zone or *Choose file* (.xlsx), cost index date, "the sheet is the whole library" (replace vs merge), *Template* download; upload → *Review the import* (counts added / changed / removed / same / errors / warnings, a diff table filtered Changes · Issues · All rows with old → new rate and row issues, removed items struck through) → *Save as vN* (disabled while there are errors) → *Upgrade project to vN*. *Library versions*: the project's library family (`GET /projects/{id}/library-versions`), pinned tag, *Upgrade* for newer versions and *Use* for older ones (`PUT /projects/{id}/library-version`, re-prices live).

### Reports

Printable estimate summary laid out like a sheet with a title block (stage, revision, date, library, data). **Print summary** works now (`window.print()`, rail and controls hidden by `@media print`). Header PDF / Excel download the current estimate (`GET /projects/{id}/export`); the *Exports* card downloads the current estimate or any milestone. Milestones: list (stage, revision, date, library, delta vs now), *Freeze current* (name + SD/DD/CD/Concept/Custom), compare any milestone with another or with the current estimate by division (expand a division for its line deltas, quantities A → B), markup deltas and total.

### Settings

Two-column groups (explanation left, controls right): Budget (with the near band %), Design stage (with its range), Escalation (construction midpoint + annual rate, preview of the computed percent from the cost index date; empty = fixed Escalation markup), Location factor, GFA override, Markups (rename, %, reorder, add, remove). One sticky save bar; saving PATCHes the project and PUTs markups, the estimate updates through the hub. The page header carries a segmented control: **Estimate** (the groups above) · **Team** · **Devices** · **Share links** (`?tab=`). Actions a role can't take are hidden or replaced by a sentence saying who can (`/api/me` role).

- **Team** (firm-wide): members with role (owners change roles with a select and remove people; the last owner is protected by the API's 409) and pending invites (*Revoke*). *Invite*: email + role → the invite link shown once in a read-only field with a copy button (no email is sent, spec 04 §6.7). Owners only.
- **Devices** (architect+): name + scope (*Only this project* / *Any project in the firm*) → the `cld_…` token shown once with copy and where to paste it in the connector (spec 06 §8). List: name, Active/Revoked tag, prefix, scope, created, last used; *Revoke*.
- **Share links** (architect+): label, expiry (7 / 30 / 90 days / never), *Can comment*, *Can propose rates* → the link shown once with copy. List: label, Active/Expired/Revoked, prefix, permissions, expiry, last opened; *Revoke*.

### Review (`/projects/:id/review`)

Two cards. **Rate proposals** (Waiting · Decided filter): code + description, `$41.86 → $38.50 / SF (−8.0%)`, author (contractor marked), age, note; architects get an optional note field, **Accept {code}** and **Reject**. Decided rows say who decided and when; an accepted one whose override is still active shows *Project rate override active.* and *Remove override* (`DELETE …/rate-overrides/{code}`, re-prices). **Comments**: author, age, target (*Whole estimate*, *Division B20 · Exterior Enclosure*, *Line …*), body; members post replies on the whole estimate. `CommentAdded` / `RateProposalUpdated` (contracts §8) patch both lists and the rail badge live; accepting re-prices through the normal `EstimateUpdated`.

## 4a. Sign-in and session (M11, spec 04 §6)

- `GET /api/auth/config` decides the sign-in page. **Dev**: a picker of `GET /api/dev/users` (name, email, firm · role); a click POSTs `/api/dev/sign-in` and stores the returned JWT. **OIDC**: *Continue with single sign-on* → `oidc-client-ts` `signinRedirect` (authorization code + PKCE, `redirect_uri = {origin}/auth/callback`, scope from the config, `audience` passed when set); `/auth/callback` stores the access token and returns to `next`. The OIDC library is lazy-loaded only in OIDC mode.
- Session in `localStorage` `costlive.session` = `{ accessToken, expiresAt, kind }`; treated as gone 30 s before `expiresAt`. `getAccessToken()` feeds `Authorization: Bearer` on every REST call and the hub's `accessTokenFactory`.
- Any 401 clears the session and navigates to `/sign-in?next=<where you were>` (`RequireAuth` registers the handler; without one the client does a full redirect). `next` must be an app path.
- `RequireAuth`: no session → sign-in; `/api/me` without an organization → the *Set up your firm* step (`POST /api/organizations`); otherwise the app.
- `/invite/:token`: `GET /api/invites/{token}` preview (firm, email, role, validity/status); *Accept* (signed in, same email) → `POST …/accept` → `/`. Not signed in: Dev mode signs in as the invited email first; OIDC signs in and returns here.
- Sign-out clears the session, the query cache and the hub connection; OIDC also ends the IdP session (`signoutRedirect`, falls back to `/sign-in`).

## 4b. Shared view for the contractor (`/share/:token`, UC8)

No account and no shell. The token from the URL becomes the bearer (`setShareToken`, share mode) for REST and a fresh hub connection, and is dropped when leaving the view. `GET /api/share/session` gives project, firm, label, permissions and expiry; 401/404 (revoked or expired) → *This link has expired or was revoked*.

- Header: logo, *Shared by {firm}*, live state (`Live · updated 12s ago` / Reconnecting / Offline), theme toggle. Title block: *Shared estimate · {label}*, project name, a sentence on what the link allows, SAMPLE badge, *Link valid until …*.
- Summary: estimated total (compact, full in `title`), likely range, $/SF + GFA, direct cost, budget chip, revision + library + rate date.
- Breakdown: divisions (expand, total, share; comment button) and lines (description + code, quantity, unit rate, total; comment and *Propose a rate* buttons; *rate proposed* marker while one is waiting). Read-only otherwise: no select-in-Revit, heatmap, settings or exports.
- Side: *Proposed rates* (status Waiting/Accepted/Rejected, architect's note) when the link allows proposals; *Comments* with *Comment* on the whole estimate when it allows comments.
- Dialogs: **Comment** (target named, body ≤ 2,000, *Your name and company*) and **Propose a rate** (rate in this estimate and quantity, your rate per unit with the change in % and the resulting line total, why, your name). The name is remembered in `localStorage` `costlive.guestName`.
- Live: `WatchProject` with the share token (the API allows the link's project), plus `CommentAdded` / `RateProposalUpdated`, so the contractor sees accept/reject and the re-priced total as they happen.

## 5. Live data (`useLiveEstimate(projectId)`)

- One `HubConnection` per tab, `withAutomaticReconnect([0, 2000, 5000, 10000, 30000])`.
- On connect and every reconnect: `WatchProject(projectId)` → set the returned `EstimateDto`, subject to the revision check (an `EstimateUpdated` can arrive first).
- `EstimateUpdated`: replace the estimate if `revision` is newer; push `lastChange` to the feed (keep 50) and append to the cached timeline.
- `ConnectorStatus`: update the status pill and `canSelect`.
- `CommentAdded` / `RateProposalUpdated` (contracts §8): `useSharingEvents(projectId)` (in `ProjectProvider` and the shared view) merges them into the comments / proposals caches; an accepted proposal also refetches the overrides.
- `BudgetAlert` (contracts §7.5): kept in `alerts` (deduped by revision, 5 max); `ProjectProvider` turns each into a toast (`Over budget by $18k` / `Near budget · $40k left` / `Back under budget`, with total vs budget); dismissing the toast calls `dismissAlert`.
- `selectInRevit(ids)` → `RequestSelect` (max 5,000 ids), only while Revit is connected; the UI confirms with a toast.
- `requestHeatmap(metric)` / `clearHeatmap()` → `RequestHeatmap(projectId, 'cost' | 'costPerSf')` / `ClearHeatmap(projectId)`. `RequestHeatmap` returns the `HeatmapDto` it sent to the connector (spec 04 §3); the legend draws its buckets (the same colors Revit shows, cheapest first, each with its value range and element count) in the popover and under the embedded switch. The on/off state and metric live in `ProjectProvider` (per tab, `sessionStorage`); after a reload the legend waits for the next request.
- The change feed on screen merges the live feed with `/timeline` (deduped by revision, newest first, 50 max); pricing changes carry a tag icon.

## 6. States

| State | Shows |
|---|---|
| Loading | Skeleton panels matching the overview layout (`aria-busy`) |
| No model yet (`revision = 0`) | Dashed panel with a line drawing: "Open your model in Revit and click Connect", plus the fake driver command and a demo link in Development |
| Connector offline, estimate exists | Amber banner "Revit disconnected. Showing the last estimate from 3 min ago."; select and heatmap controls disabled, everything else readable |
| Hub reconnecting | Status pill pulses ("Reconnecting…"); data stays |
| Hub offline with data | Red banner "Live updates paused…" with *Retry now* |
| Server unreachable, no data | Panel error with Retry, never a blank screen |
| Project details failed | Red banner with Retry above the content |
| v1 estimate (no §7 fields) | Range band, carbon, option sets, suggestions and source badges hide or explain themselves; budget status is derived from `variance` with the 3% near band |
| Endpoint not built yet (404/405/501/unreachable) | Designed placeholder with a `ComingTag` (e.g. `Arrives with M10`) |
| Not signed in / token expired (401) | `/sign-in?next=…` (§4a) |
| Share link revoked or expired | *This link has expired or was revoked* (§4b) |
| Role too low for an action | The control is hidden or replaced by a sentence saying who can do it |
| Large numbers | `$9.96M` in hero/tiles, full `$9,956,591` in `title` and tables |

## 7. Embedded mode (`?embed=revit`)

Single column for Revit's dock pane (designed at 360 px, min 300): project name + SAMPLE, connection pill (no model title), *Estimated total* with the tweened total, last delta and the compact range band, a budget row (headline, chip, meter), three mini figures ($/SF, priced, carbon), the **Color model by cost** switch, top 5 drivers (click selects), last 4 changes, unpriced link, *Open full dashboard*. No rail, no settings, no timeline: recharts is never downloaded. Links are `target="_blank"` anchors; the connector's WebView2 host handles `NewWindowRequested` by opening the system browser. Toasts (budget alerts) span the pane's width at the top.

## 8. Demo mode

`?demo=1` on any URL, or `/demo`, runs the whole app with no backend. The flag sticks for the tab (`sessionStorage`), `?demo=0` turns it off. `main.tsx` lazy-imports `demo/` only when asked, so production bundles never load fixtures otherwise.

- `installDemo()` swaps the REST transport (`setTransport`) for one that answers every spec 04 path (including the M11 auth, team, device and sharing paths) from a `DemoServer`, and swaps the hub factory for a `DemoHub`.
- No sign-in: `RequireAuth` is skipped and `/api/me` is *Demo User*, owner of Demo Firm (members Alex Architect and a viewer, one pending invite, two device tokens, one share link, two comments, one waiting and one rejected proposal). Invites, devices, share links (they all open `/share/demo?demo=1`), comments and proposals work in memory; accepting a proposal sets the line's rate, re-prices and emits `RateProposalUpdated`; removing the override restores it. `/share/demo?demo=1` opens the contractor's view on the Demo Building.
- `DemoServer` holds the Demo Building model (`test/fixtures/demoModel.ts`: line specs priced by a small display-only engine, so totals always add up) and, every 4.5 s, applies the next scripted modeling move (partitions, windows, slab, facade swap…), re-prices, pushes `EstimateUpdated`, appends the timeline, and sends a `BudgetAlert` when the status crosses Near / Over / Under. The script drifts over budget and back.
- Settings, markups, accepting suggestions and assigning cost items all work and re-price live; milestones (freeze, compare with scaled division and line deltas), library versions (pin re-prices), rate import (a plausible preview for any .xlsx; a file name containing "error" shows the blocked path), benchmarks and the heatmap answer from `demo/demoReporting.ts`. Exports download a one-page text PDF or a CSV (the real API returns QuestPDF and .xlsx).
- Three projects: Demo Building (live), plus two that were never connected (no-model state).
- The top bar shows a DEMO tag.

## 9. API modules

| Module | Endpoints |
|---|---|
| `api/queries.ts` | spec 04 §2 (projects, estimate, timeline, markups, rules, libraries, location factors) |
| `api/reporting.ts` | spec 04 §7–9 (library versions, rate import, milestones, export, benchmarks) |
| `api/account.ts` | spec 04 §6.5 (`/auth/config`, `/dev/users`, `/dev/sign-in`, `/me`, `/organizations`, `/org/members`, `/org/invites`, `/invites/{token}`, `/org/devices`); `roleAtLeast`, `useMyRole` |
| `api/sharing.ts` | spec 04 §10 (share links, `/share/session`, comments, rate proposals + accept/reject, rate overrides) and `useSharingEvents` |

The M11 placeholders (`api/pending.ts`) are gone; every screen talks to real endpoints.

## 10. Formatting

- `Intl.NumberFormat('en-US', USD, 0 decimals)` for totals, 2 decimals for unit rates and $/SF; compact `$9.96M` / `$312k` for hero and tiles.
- Signed deltas always show `+` / `−`; coverage never rounds up to 100% while anything is unpriced; shares in columns always have one decimal (`2.0%`).
- Carbon: `1,705 tCO₂e` in figures, tonnes with one decimal in table columns (header says the unit), `38.7 kg/SF` intensity.

## 11. Accessibility

WCAG AA contrast for text in both themes; color is never the only signal (status chips carry an icon and words; deltas carry a sign and a glyph with screen-reader text). Every control is a real button/link with a name; disclosure rows use `aria-expanded`; meters use `role="meter"` with `aria-valuetext`; the range band is an `img` with a sentence label; tables have captions; toasts use `role="alert"` for budget warnings and `status` otherwise; focus rings use `--focus`; popovers and dialogs close on Escape and return focus.

## 12. Tests

- `format.ts` unit tests (money, compact millions, deltas, percent, carbon, ranges, stages).
- `useLiveEstimate`: ignores older revisions, caps the feed at 50, appends the timeline, budget alerts (dedupe, other projects, dismiss), heatmap gated on the connector.
- Unpriced dialog filters units by category.
- App tests on demo mode (`test/renderApp.tsx`): overview figures and plain-language budget, division order and links, select-in-Revit + toast, live tick + budget-crossing toast, disconnected banner, v1 estimate degradation, no-model state, breakdown expand/filter/search/`?open=`, options comparison, one-click suggestion accept, embedded pane + heatmap switch and bucket legend, rail navigation, rate import (upload → preview → commit → upgrade; blocked by errors), reports (export download, freeze, compare with current), settings save, escalation, theme toggle.
- M11 (`features/m11.test.tsx`): Dev sign-in picker stores the token and opens the workspace; a project route without a session goes to `/sign-in?next=`; a 401 clears the session and redirects; a user without a firm creates one; Team lists members and creates an invite link; Devices shows a new token once, lists it by prefix and revokes; Share links create with expiry and permissions; Review shows the pending badge, accept overrides the rate and re-prices, remove override; a share-link comment arrives live; the shared view renders the estimate and posts a guest rate proposal.
- Demo server: ticks are consistent revisions, budget alerts on crossings; fixtures add up.
- `npm run build` has zero type errors.
