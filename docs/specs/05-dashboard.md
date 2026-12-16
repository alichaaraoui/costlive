# Spec 05: Dashboard

`web/`: React 19 + TypeScript (strict) + Vite. Runs in the browser, inside Revit's docked pane (`?embed=revit`) and inside the Rhino panel (`?embed=rhino`, M19; same compact layout). Read skill `dataviz` before building any chart. Milestone M13 rewrote this spec together with the UI; M13 v3 replaced the drawing-sheet look (git tag `ui-v2-drawing-sheet`) with the quiet system below.

## 1. Stack

| Need | Package |
|---|---|
| Live connection | `@microsoft/signalr` |
| REST + cache | `@tanstack/react-query` |
| Charts | `recharts` (timeline only, lazy-loaded); every other figure is plain HTML/SVG |
| Styling | Tailwind CSS v4 on CSS-variable tokens (`styles/tokens.css`) |
| Icons | `lucide-react`, 1.5 px stroke, used sparingly (chevrons, menu, close, a few button glyphs); never in the nav |
| Fonts | `@fontsource-variable/instrument-sans` (self-hosted, no CDN), one family for everything |
| Routing | `react-router` |
| Tests | Vitest + Testing Library |

Vite dev server on 5174 proxies `/api` and `/hubs` (with `ws: true`) to `http://localhost:5080`, so the app always uses relative URLs.

## 2. Design system (v3, "quiet")

One idea: **one number first, everything else on demand.** The owner found v2 "very overwhelming for the eye" and "very claude looking" (warm paper, Inter, clay deltas, dashed SAMPLE badges, uppercase tracked labels, a bordered card on everything). v3 removes all of that. Rule for every later change: add nothing without removing something.

**Surfaces and lines.** A white page. One very light grey (`--sheet-2`) only for subtle fills (active nav item, selected segment, hover rows, the import result box). No card boxes: sections are separated by whitespace and at most one hairline (`--rule`) above them (`Card` = `border-t border-rule pt-5`, no background, no radius). The overview has exactly one hairline. Only floating layers (popovers, toasts, dialogs) carry `--pop`.

**Color.** Cool neutral. Near-black ink and three greys carry all hierarchy. There is no accent hue: interactive elements are ink (`--accent*` tokens now resolve to ink; the primary button is black on white, white on black in dark mode; links are ink with a light underline that darkens on hover). Color appears **only for budget status**, muted and desaturated:

| Token | Light | Dark | Used for |
|---|---|---|---|
| `--paper` / `--sheet` | `#ffffff` / `#ffffff` | `#161617` / `#161617` | page, popovers |
| `--sheet-2` / `--sheet-3` | `#f5f5f6` / `#ebebed` | `#1f1f21` / `#2a2a2c` | subtle fills |
| `--ink` / `--ink-2` | `#111111` / `#3c3c40` | `#ededee` / `#c9c9cc` | text, primary button |
| `--muted` | `#6e6e73` | `#9b9ba0` | labels, secondary text (AA on both) |
| `--faint` | `#a1a1a6` | `#6c6c71` | decoration only, never text |
| `--rule` / `--rule-strong` | `#ececee` / `#d9d9dc` | `#262628` / `#353538` | hairlines, field borders |
| `--good` / `--near` / `--over` | `#3d6b4f` / `#84662a` / `#9a4a42` | `#93b89f` / `#cfb27a` / `#d4958c` | budget status words and bar fill (`--near-fill` `#c4a66a` / `#a88f5c`) |
| `--series` / `--series-track` | `#8e8e93` / `#f0f0f1` | `#77777c` / `#242426` | thin data bars |
| `--focus` | `#111111` | `#ededee` | focus ring |

Cost deltas are plain ink text with an explicit sign (`+$46,344`, `−$12,400`); no arrows, no colored glyphs (`--dec` / `--inc` resolve to ink). Import statuses, source tags, option tags and share-link states are grey words, not pills. Errors keep `--over` text.

**Dark mode** is a neutral charcoal (not warm, not blue). It applies under `prefers-color-scheme: dark` (unless the user picked light) and under `[data-theme='dark']`. The theme switch lives in the account menu (and as a small icon on sign-in and the shared view); the choice is remembered in `localStorage` (`costlive-theme`); `applyStoredTheme()` runs before first paint.

**Type.** Instrument Sans Variable (400–700) for everything; `.num` gives tabular lining figures for all money and quantities; `.mono` keeps codes tabular with slight tracking (same face). Weights: 400 for nearly everything, 500 at most (buttons, a few names); nothing bold. Section labels (`.eyebrow`) are **sentence case, 12.5 px, regular, `--muted`**, no uppercase, no tracking. Scale:

| Use | Size |
|---|---|
| Overview total | 64 px (phone) / 88 px, weight 400, −0.035 em |
| Embedded total | 48 px |
| Shared-view total, coverage figure | 40 px |
| Option totals | 28 px |
| Page title (`PageHeader`) | 24 px, 400 |
| Budget sentence | 20 px |
| Range line | 16 px |
| Body, list rows | 14 px |
| Secondary lines, table cells | 13 px |
| Labels, meta | 12–12.5 px |

**Shape and rhythm.** Radii 6 px (buttons, fields, fills), 4 px (hover rows), full only for the avatar and status dots. Spacing steps of 4: 8 / 16 / 24 / 32 / 40 / 56 / 64. Page header → content 40 px; sections 48–64 px apart.

**Motion** (all off under `prefers-reduced-motion`): the live total tweens (650 ms ease-out, `useTweenedNumber`); the latest delta gets a 2 s grey wash on a new revision; changed rows flash `--accent-wash-2` (a light grey) for 1.6 s; panels and toasts fade up 4 px. No pulsing ring on the live dot (it only pulses while reconnecting).

**Components** (`components/`): `Card` (section with a hairline above, sentence-case title, subtitle, action), `PageHeader`, `Button` (`primary` black, `secondary` hairline, `ghost`, `link` underlined), `IconButton`, `ThemeToggle`, `StatusChip` (budget: small dot + words in the status color, no fill), `SourceBadge` (grey word), `Delta` (signed ink text), `Segmented` (quiet text options, the chosen one on `--sheet-2`), `ShareBar` (2 px), `Stat`, `ComingTag` (grey words), `Popover`, `Modal`, `Banner` (light status wash, no border), `EmptyState`/`ErrorState`, `Skeleton`, `StatusPill` (dot + one word), `SampleBadge` (grey words "Sample rates", used once per surface).

**SAMPLE labeling** (CLAUDE.md rule 8) is said once per surface in quiet grey words instead of a badge on every number: the sidebar footer (`Sample rates`, with library and index date in its tooltip), the embedded pane footer, the Library header strip and version rows, the report's title block, the shared view's title block, the cost-item picker and the location setting.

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
  features/shell/           ProjectRoute, ProjectContext, AppShell (sidebar + top bar), HeatmapControl (HeatmapLink, HeatmapToggle), Toasts
  features/overview/        OverviewPage, HeroTotal (total, range line, context line), BudgetGauge (sentence + bar), DivisionChart
  features/breakdown/       BreakdownPage
  features/options/         OptionsPage
  features/changes/         ChangesPage, ChangeFeed, CostTimeline
  features/drivers/         TopDrivers
  features/library/         LibraryPage (tabs: Rates · Mapping)
  features/unpriced/        UnpricedPage (Mapping tab), AssignCostItemDialog
  features/rates/           RatesPage (Rates tab)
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
| `/projects/new` | New project (M19): name, building type, design stage, location, cost library, budget, modelling tool. Creates the project (`POST /api/projects`, then `PATCH` the stage), a device token for it (`POST /api/org/devices`, architects and owners) and shows the token once as a ready `connector.json` with the connect steps for Rhino or Revit |
| `/demo` | Turns demo mode on and opens the Demo Building (§8) |
| `/projects/:id` | Overview |
| `/projects/:id/breakdown` | Breakdown (`?open=B20` opens and scrolls to a division; `?view=drivers` shows top drivers) |
| `/projects/:id/options` | Design options |
| `/projects/:id/systems` | Structural systems (nav label *Structure*) |
| `/projects/:id/changes` | Changes |
| `/projects/:id/library` | Library (`?tab=mapping` for unpriced types; default Rates) |
| `/projects/:id/rates`, `/unpriced` | Redirect to Library `?tab=rates` / `?tab=mapping` |
| `/projects/:id/reports` | Reports |
| `/projects/:id/review` | Review: contractor comments and rate proposals |
| `/projects/:id/settings` | Settings (`?tab=team` \| `devices` \| `share`) |
| any project route `?embed=revit` or `?embed=rhino` | Embedded pane (§7); Rhino uses the same layout |

`/` and every `/projects/*` route sit under the `RequireAuth` layout route (skipped in demo mode). `ProjectRoute` wraps every project screen in `ProjectProvider` (one live connection, project query, timeline, heatmap state, toasts) and renders either the `AppShell` or the embedded layout. All screens except Overview are lazy-loaded.

**Shell.** Sidebar (220 px from 1024 px; a drawer opened from a menu button below that): the `CostLive` wordmark, then plain text links with no icons: Overview, Breakdown, Options, Changes, Library, Reports, and Review only when the project has rate proposals or comments or a share link exists. Settings sits at the bottom, under it one quiet note `Sample rates` when the library is sample data. Counts appear only where there is something to act on: Library (unpriced types) and Review (proposals waiting). Top bar (sticky, white, no border): the project name as the project switcher (popover listing `/api/projects`), the connection as a small dot and one word followed by the model's design tool in `--muted` (`Live · Revit`, `Live · Rhino`; otherwise `Revit offline`, `Waiting for Revit`, `Connecting…`; the full `Revit connected · model · updated 12s ago` is the tooltip and accessible name). The tool is `ConnectorStatus.host` (spec 01 §9); missing means Revit, and every state word uses it (`Rhino offline`, `Rhino connected`), and the avatar with the account menu (name, email, firm · role, theme, *Sign out*). No budget chip, no DEMO tag, no Color model button. A skip link jumps to `#main`.

### Overview

Three things, left aligned, max 1000 px:

1. **The total**: label *Estimated total*, the compact total very large and light (`$9.96M`, full value in `title`), one quiet line beneath with the range and stage (`Likely $8.46M – $11.95M · Schematic design`; the full values and stage are in its `title`), then the last change as a small grey line (`+$46,344 since the last change · 2 min ago`). Below it one small grey context line: `$226.29 per SF · 98.8% priced`, followed by the coverage link `3 types unpriced (9 elements)` (to Library › Mapping) **only when there are unpriced types**, and the text action **Color model in Revit** (the heatmap popover; reads `Model colored by total cost` while on). On a Rhino model (M19) the action reads **Color model in Rhino**, and unpriced `OST_GenericModel` types are objects no layer rule classified (spec 11 §4): the link counts them first as objects, `2 objects unclassified`, then any other unpriced types (`2 objects unclassified, 1 type unpriced (3 elements)`). Wording in `lib/host.ts`. No `range` → the line shows the full total instead.
2. **Budget** (beside the total from 1024 px, under it below): one sentence (`$143k under the $10.10M budget`, `$214k over the $10.10M budget`, `No budget set. Set a budget`) with the status word (`Near budget`, small dot, status color) and one thin bar (3 px fill in the status color on a hairline track, a short ink tick at the budget; `role="meter"`).
3. **Cost by division** (after the page's single hairline): a quiet list in UniFormat order: code, name, a 2 px grey bar, compact value, share of direct cost; the row's detail (lines, $/SF, carbon) is its tooltip and accessible name; each row links to the breakdown with that division open. One grey line under it: direct cost · markups · total.

Everything else left the overview: top drivers → Breakdown (*Top drivers* view), carbon → Breakdown (*Carbon* column toggle), $/SF and priced share → the context line, element count and benchmark → gone from the overview, the change feed and cost timeline → Changes. Estimate warnings, if any, are a small grey disclosure at the end.

### Breakdown

Header segmented control: **By division** · **Top drivers** (`?view=drivers`). *Top drivers* is the five largest lines (rank, description, source word, quantity and element count, a 2 px share bar, total and share); clicking one selects its elements in Revit. *By division*: toolbar with search (item, code or division), source filter (All / Type / Assembly / Room / Allowance with counts), sort (UniFormat order, highest cost, most carbon when carbon is on), and two quiet text toggles: **Carbon** (adds the carbon column, `aria-pressed`) and *Expand all / Collapse all*. One borderless table: division rows (expand/collapse, code, name, line count, total, share) and line rows (description + code, source word, quantity + unit, unit rate, total, carbon when on, *Select n* in Revit). Searching or filtering expands every matching division. Footer: direct cost, markups, total.

### Options

One section per `optionSets` entry: a one-line answer (`Metal panel instead of brick veneer: −$184k`), options side by side as columns without boxes (name with a grey *Primary* / *Lowest* word, total, delta vs primary with %, element count) and a table *Where the difference comes from*: division rows × alternative options, each cell a thin grey diverging bar around a hairline zero (left = cheaper, right = dearer) plus the signed delta; last row *Total with markups*. No option sets → empty state explaining design options; `optionSets` missing (v1 API) → "isn't on this server yet".

### Structure (`/systems`, M19)

`GET /api/projects/{id}/systems`, refetched when the estimate revision changes. A row of four figures (as modelled total and $/SF, structure in the model and the system it reads as, floor the frame carries and levels, embodied carbon), a one-line answer (`Light wood frame instead of steel frame: −$1.03M, −234 tCO₂e`), then the systems cheapest first as columns without boxes: name with grey *Closest to the model* / *Lowest cost* / *Lowest carbon* words, total, $/SF, delta vs as modelled, structure ($/SF × area), foundation change, carbon and its delta, a *Check:* caution when the storey count exceeds the system's typical limit, and the notes. Under them *Cost and carbon side by side* (two thin bars per system). A closing paragraph says what is replaced, that rates are anchored to the model, and that they are SAMPLE. No frame → empty state with the server's message. The project list has a **New project** button and the project switcher a *New project* link.

### Changes

Three figures without boxes (changes recorded, added cost, removed cost), the timeline at 300 px (one 1.5 px ink-2 step line, dashed budget line), and the full change log (live feed merged with `/timeline`, filter All / Model edits / Pricing).

### Library

One page, two tabs in the header: **Rates** (default) and **Mapping** (with the unpriced count). Both are the former pages without their own headers.

**Mapping.** Coverage header (`98.8% of the model is priced. 3 types unpriced (9 elements) are left out of the total.`, bar, target note). One row per unpriced type (rows divided by hairlines, no boxes): category label, type, family, element count, *Select in Revit*; on the right the `suggestions` (description, code, confidence as 4 short dashes + `Strong / Likely / Weak match · 82%`, reason) each with **Accept** (primary for the best). On a Rhino model an unpriced `OST_GenericModel` row is an unclassified layer: the label reads `Unclassified layer`, the name is the full layer path (`FamilyName::TypeName`, e.g. `Site::Planting::Lawn`; a top-level layer's family `Rhino` is dropped), the count says *objects*, and the select action reads *Select in Rhino*. Mapping it works like any type: the rule matches the layer leaf. Accept POSTs an exact-type `CreateMappingRule` (quantity source from the category's first allowed unit) and the row shows *Repricing the model…* until the next `EstimateUpdated`. *Choose a different item…* / *Assign…* opens `AssignCostItemDialog` (search, units filtered by category, quantity source from the unit).

**Rates.** Library strip (library + pinned version + `Sample rates`, cost index date or escalation midpoint, location factor), cost item browser (items of the pinned version, `?versionId=`; marks items used in the estimate). *Import your rates* (UC7): a dashed drop zone or *Choose file* (.xlsx), cost index date, "the sheet is the whole library" (replace vs merge), *Template* download; upload → *Review the import* (counts added / changed / removed / same / errors / warnings, a diff table filtered Changes · Issues · All rows with old → new rate and row issues, removed items struck through) → *Save as vN* (disabled while there are errors) → *Upgrade project to vN*. *Library versions*: the project's library family (`GET /projects/{id}/library-versions`), pinned tag, *Upgrade* for newer versions and *Use* for older ones (`PUT /projects/{id}/library-version`, re-prices live).

### Reports

Printable estimate summary laid out like a sheet with a title block (stage, revision, date, library, data). The header has one button, **Print summary** (`window.print()`, sidebar and controls hidden by `@media print`). The *Exports* section downloads PDF or Excel for the current estimate or any milestone (`GET /projects/{id}/export`). Milestones: list (stage, revision, date, library, delta vs now), *Freeze current* (name + SD/DD/CD/Concept/Custom), compare any milestone with another or with the current estimate by division (expand a division for its line deltas, quantities A → B), markup deltas and total.

### Settings

Two-column groups (explanation left, controls right): Budget (with the near band %), Design stage (with its range), Escalation (construction midpoint + annual rate, preview of the computed percent from the cost index date; empty = fixed Escalation markup; LP4 checkbox "Use published price indexes up to today" sets `escalationBasis = market` and the preview shows the published part and its date), Location factor (LP4: grouped by state, SAMPLE rows first; a hint says where the factor comes from: labor factor, source, metro or state basis, 40% labor share, materials not adjusted; the New project form uses the same picker and defaults to National average), GFA override, Markups (rename, %, reorder, add, remove). One sticky save bar; saving PATCHes the project and PUTs markups, the estimate updates through the hub. The page header carries a segmented control: **Estimate** (the groups above) · **Team** · **Devices** · **Share links** (`?tab=`). Actions a role can't take are hidden or replaced by a sentence saying who can (`/api/me` role).

- **Team** (firm-wide): members with role (owners change roles with a select and remove people; the last owner is protected by the API's 409) and pending invites (*Revoke*). *Invite*: email + role → the invite link shown once in a read-only field with a copy button (no email is sent, spec 04 §6.7). Owners only.
- **Devices** (architect+): name + scope (*Only this project* / *Any project in the firm*) → the `cld_…` token shown once with copy and where to paste it in the connector (spec 06 §8). List: name, Active/Revoked tag, prefix, scope, created, last used; *Revoke*.
- **Share links** (architect+): label, expiry (7 / 30 / 90 days / never), *Can comment*, *Can propose rates* → the link shown once with copy. List: label, Active/Expired/Revoked, prefix, permissions, expiry, last opened; *Revoke*.

### Review (`/projects/:id/review`)

Two sections side by side. **Rate proposals** (Waiting · Decided filter): code + description, `$41.86 → $38.50 / SF (−8.0%)`, author (contractor marked), age, note; architects get an optional note field, **Accept {code}** and **Reject**. Decided rows say who decided and when; an accepted one whose override is still active shows *Project rate override active.* and *Remove override* (`DELETE …/rate-overrides/{code}`, re-prices). **Comments**: author, age, target (*Whole estimate*, *Division B20 · Exterior Enclosure*, *Line …*), body; members post replies on the whole estimate. `CommentAdded` / `RateProposalUpdated` (contracts §8) patch both lists and the sidebar count live; accepting re-prices through the normal `EstimateUpdated`.

## 4a. Sign-in and session (M11, spec 04 §6)

- `GET /api/auth/config` decides the sign-in page. **Dev**: a picker of `GET /api/dev/users` (name, email, firm · role); a click POSTs `/api/dev/sign-in` and stores the returned JWT. **OIDC**: *Continue with single sign-on* → `oidc-client-ts` `signinRedirect` (authorization code + PKCE, `redirect_uri = {origin}/auth/callback`, scope from the config, `audience` passed when set); `/auth/callback` stores the access token and returns to `next`. The OIDC library is lazy-loaded only in OIDC mode.
- Session in `localStorage` `costlive.session` = `{ accessToken, expiresAt, kind }`; treated as gone 30 s before `expiresAt`. `getAccessToken()` feeds `Authorization: Bearer` on every REST call and the hub's `accessTokenFactory`.
- Any 401 clears the session and navigates to `/sign-in?next=<where you were>` (`RequireAuth` registers the handler; without one the client does a full redirect). `next` must be an app path.
- `RequireAuth`: no session → sign-in; `/api/me` without an organization → the *Set up your firm* step (`POST /api/organizations`); otherwise the app.
- `/invite/:token`: `GET /api/invites/{token}` preview (firm, email, role, validity/status); *Accept* (signed in, same email) → `POST …/accept` → `/`. Not signed in: Dev mode signs in as the invited email first; OIDC signs in and returns here.
- Sign-out clears the session, the query cache and the hub connection; OIDC also ends the IdP session (`signoutRedirect`, falls back to `/sign-in`).

## 4b. Shared view for the contractor (`/share/:token`, UC8)

No account and no shell. The token from the URL becomes the bearer (`setShareToken`, share mode) for REST and a fresh hub connection, and is dropped when leaving the view. `GET /api/share/session` gives project, firm, label, permissions and expiry; 401/404 (revoked or expired) → *This link has expired or was revoked*.

- Header: the `CostLive` wordmark, *Shared by {firm}*, live state (`Live · updated 12s ago` / Reconnecting / Offline), theme toggle. Title block: *Shared estimate · {label}*, project name, a sentence on what the link allows, `Sample rates, not a licensed cost database`, *Link valid until …*.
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
| Loading | Skeleton lines matching the overview layout (`aria-busy`) |
| No model yet (`revision = 0`) | A hairline section with a line drawing: "Open your model in Revit and click Connect", plus the fake driver command and a demo link in Development |
| Connector offline, estimate exists | Amber banner "Revit disconnected. Showing the last estimate from 3 min ago."; select and heatmap controls disabled, everything else readable |
| Hub reconnecting | The live dot pulses ("Reconnecting…"); data stays |
| Hub offline with data | Red banner "Live updates paused…" with *Retry now* |
| Server unreachable, no data | Panel error with Retry, never a blank screen |
| Project details failed | Red banner with Retry above the content |
| v1 estimate (no §7 fields) | Range line, carbon toggle, option sets, suggestions and source badges hide or explain themselves; budget status is derived from `variance` with the 3% near band |
| Endpoint not built yet (404/405/501/unreachable) | Placeholder with a grey `ComingTag` line (e.g. `Arrives with M10`) |
| Not signed in / token expired (401) | `/sign-in?next=…` (§4a) |
| Share link revoked or expired | *This link has expired or was revoked* (§4b) |
| Role too low for an action | The control is hidden or replaced by a sentence saying who can do it |
| Large numbers | `$9.96M` for the total and lists, full `$9,956,591` in `title` and tables |

## 7. Embedded mode (`?embed=revit`)

Single column for Revit's dock pane (designed at 360 px, min 300), the same quiet system: project name with the live dot, *Estimated total* (48 px, tweened), the range line, the last change, one grey line `$/SF · priced`; the budget sentence with the status word and the thin bar; then one hairline; the **Color model by cost** switch (with the bucket legend while on); top 5 drivers (click selects); last 4 changes; `3 types unpriced` as a small link when any; a footer with *Open full dashboard* and `Sample rates`. No rail, no settings, no timeline: recharts is never downloaded. Links are `target="_blank"` anchors; the connector's WebView2 host handles `NewWindowRequested` by opening the system browser. Toasts (budget alerts) span the pane's width at the top.

## 8. Demo mode

`?demo=1` on any URL, or `/demo`, runs the whole app with no backend. The flag sticks for the tab (`sessionStorage`), `?demo=0` turns it off. `main.tsx` lazy-imports `demo/` only when asked, so production bundles never load fixtures otherwise.

- `installDemo()` swaps the REST transport (`setTransport`) for one that answers every spec 04 path (including the M11 auth, team, device and sharing paths) from a `DemoServer`, and swaps the hub factory for a `DemoHub`.
- No sign-in: `RequireAuth` is skipped and `/api/me` is *Demo User*, owner of Demo Firm (members Alex Architect and a viewer, one pending invite, two device tokens, one share link, two comments, one waiting and one rejected proposal). Invites, devices, share links (they all open `/share/demo?demo=1`), comments and proposals work in memory; accepting a proposal sets the line's rate, re-prices and emits `RateProposalUpdated`; removing the override restores it. `/share/demo?demo=1` opens the contractor's view on the Demo Building.
- `DemoServer` holds the Demo Building model (`test/fixtures/demoModel.ts`: line specs priced by a small display-only engine, so totals always add up) and, every 4.5 s, applies the next scripted modeling move (partitions, windows, slab, facade swap…), re-prices, pushes `EstimateUpdated`, appends the timeline, and sends a `BudgetAlert` when the status crosses Near / Over / Under. The script drifts over budget and back.
- Settings, markups, accepting suggestions and assigning cost items all work and re-price live; milestones (freeze, compare with scaled division and line deltas), library versions (pin re-prices), rate import (a plausible preview for any .xlsx; a file name containing "error" shows the blocked path), benchmarks and the heatmap answer from `demo/demoReporting.ts`. Exports download a one-page text PDF or a CSV (the real API returns QuestPDF and .xlsx).
- Three projects: Demo Building (live), plus two that were never connected (no-model state).
- `?demo=1&host=rhino` tells the same model as the fake driver's Rhino file (spec 07 §7): host Rhino, `Massing.3dm`, and the generic models replaced by two unclassified layers (`Site::Paving`, `Site::Planting::Lawn`). Read once at boot; a reload without it is the Revit model again.
- Nothing on screen marks demo mode beyond the `Sample rates` note: the URL says it.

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

WCAG AA contrast for text in both themes (`--muted` is the lightest text color; `--faint` is decoration only); color is never the only signal (budget status always has words; deltas carry a sign and screen-reader text). Every control is a real button/link with a name; disclosure rows use `aria-expanded`; meters use `role="meter"` with `aria-valuetext`; the range line carries the full values in its `title`; tables have captions; toasts use `role="alert"` for budget warnings and `status` otherwise; focus rings use `--focus` (ink, 2 px, offset 2 px); popovers and dialogs close on Escape and return focus.

## 12. Tests

- `format.ts` unit tests (money, compact millions, deltas, percent, carbon, ranges, stages).
- `useLiveEstimate`: ignores older revisions, caps the feed at 50, appends the timeline, budget alerts (dedupe, other projects, dismiss), heatmap gated on the connector.
- Unpriced dialog filters units by category.
- App tests on demo mode (`test/renderApp.tsx`): overview total, range line and budget sentence; the one context line and its coverage link (absent when everything is priced); nothing else on the overview; division order and links; live tick + budget-crossing toast; disconnected banner and `Revit offline` dot; v1 estimate degradation; no-model state; breakdown top-drivers view (select-in-Revit + toast, disabled while disconnected), carbon column toggle, expand/filter/search/`?open=`; options comparison; one-click suggestion accept (old `/unpriced` URL); embedded pane + heatmap switch and bucket legend + `Sample rates`; sidebar navigation into Library and its Mapping tab; quiet top bar (switcher, live dot, account only); host label (`Live · Rhino`, Revit when missing) and Rhino wording (`N objects unclassified` link, layer paths in Mapping, *Color model in Rhino*) in `lib/host.test.ts` and `features/rhino.test.tsx`; `/rates` and `/unpriced` redirects; rate import (upload → preview → commit → upgrade; blocked by errors); reports (export download, freeze, compare with current); settings save; escalation; theme switch in the account menu.
- M11 (`features/m11.test.tsx`): Dev sign-in picker stores the token and opens the workspace; a project route without a session goes to `/sign-in?next=`; a 401 clears the session and redirects; a user without a firm creates one; Team lists members and creates an invite link; Devices shows a new token once, lists it by prefix and revokes; Share links create with expiry and permissions; Review shows the pending badge, accept overrides the rate and re-prices, remove override; a share-link comment arrives live; the shared view renders the estimate and posts a guest rate proposal.
- Demo server: ticks are consistent revisions, budget alerts on crossings; fixtures add up.
- `npm run build` has zero type errors.
