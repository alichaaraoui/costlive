# Spec 12: Live pricing and the price service

How CostLive keeps every rate current and local: which observations it stores, how a rate is moved in time (indexes) and in place (location factors), which source wins, how a project sees market changes without its number jumping, and the free public data that feeds it. Written 2026-12-16, before any of this code. Sources and their terms are spec 10; who may see and pool what is spec 09; the money math stays in spec 02.

## 1. Principles

1. **The engine owns every number** (spec 09 §1.4). The price service resolves a *rate* for an item, region and date; the engine still prices `quantity × (1 + waste) × rate × factor` and stays pure (no I/O, no clock).
2. **Free first, licensed later, firm data always.** Public data (D8) keeps rates current and local; the firm's own observations (D2, D5) and accepted contractor rates (D4) give the item prices; licensed data (D9, e.g. 1build) fills gaps only once licensed, at runtime, never stored in the repo.
3. **Every rate shows where it came from and when.** No rate without a source, a region and an as-of date.
4. **Live data never moves a project's number by itself.** A project is pinned to a rate snapshot; market updates are offered, shown as a delta, and applied by a person (§8).
5. **Simple and explainable first.** Index ratios and wage ratios before any model. A forecasting or learning model (later spec) replaces a rule only where it beats it on a published backtest.

## 2. Phases

| Phase | What | Status |
|---|---|---|
| **LP1** Free data in | Bronze fetchers for BLS OEWS wages (metro + national), BLS ECI, FRED series (§10) | **built 2026-12-16** |
| **LP2** Labor location factors | Silver table of metro labor factors from OEWS (§5.2) | **built 2026-12-16** (not yet read by the engine: LP4) |
| **LP3** Rate observations | `rate_observations` table; the smart importer (spec 13) and accepted GC proposals write to it (§3) | spec here; code with spec 13 I1 |
| **LP4** Bring forward + relocate | Index and location math applied to observations (§4, §5) | **v1 built 2026-12-16** at project level (below); per-observation math with LP3 |
| **LP5** Price service | Source order, quote shape, range, market check (§6, §7) | spec here; code after LP4 |
| **LP6** Snapshots and market updates | Pinned rate snapshots, monthly update job, dashboard banner (§8) | spec here; code after LP5 |
| **LP7** Forecast to construction midpoint | Index forecasts with ranges; replaces the flat escalation rate of spec 02 §17 where it wins the backtest | separate spec |

## 3. Rate observations (LP3)

One row per price someone actually saw. Never edited; corrections are new rows.

| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| organization_id | uuid null | null = public (D8) or licensed (D9) reference; else the owning firm (row-level security on it) |
| cost_item_code | text null | CostLive item code once mapped; null while unmapped |
| uniformat | text null | UniFormat II level 3 when known |
| masterformat | text null | MasterFormat number when the source uses it |
| description | text not null | as written in the source |
| unit | text not null | normalized unit (SF, LF, CY, EA, LS, …) |
| quantity | numeric null | quantity in the source, when given |
| material, labor, equipment | numeric null | unit amounts when the source splits them |
| total | numeric not null | unit rate, USD |
| includes_markup | bool not null | true when the rate already includes sub overhead and profit |
| region_cbsa | text null | metro (CBSA code) |
| region_county | text null | county FIPS |
| region_state | text not null | two-letter state; `US` for national |
| observed_on | date not null | when the price applied (estimate date, bid date, quote date), not the upload date |
| source_kind | text not null | `firm_import`, `gc_proposal`, `bid_result`, `public`, `licensed`, `sample` |
| source_ref | text not null | file name + sheet + row, proposal id, or source id from spec 10 |
| project_ref | text null | the firm's project name or number in the source document |
| consent_pooled | bool not null default false | spec 09 §6: may this row feed pooled aggregates |
| created_at, created_by | | |

Rules:
- Money is `numeric`, never float (hard rule 1).
- An observation without a region or a date is stored but flagged `needs_review` and never used by the price service until both are filled.
- Licensed rows (D9) are not stored here unless the licence allows it; otherwise they are fetched at quote time (§6) and only referenced.

## 4. Moving a rate in time (LP4)

### 4.1 Indexes

| Component | Index | Source |
|---|---|---|
| Material, by division | PPI series mapped per UniFormat division (table below) | BLS PPI (spec 10 S1), also via FRED (S12) |
| Material, no mapping | `WPUIP2312301` Inputs to other nonresidential construction, goods | S1 |
| Labor | ECI, total compensation, private industry, construction: `CIU2012300000000I` (quarterly) | S11 |
| Equipment | PPI construction machinery and equipment `WPU112` | S1 / S12 |
| Total, no split | PPI for the building type (`PCU2362…` series of spec 10 §3), else `WPUIP2312301` | S1 |

Division → material series (first version; refined when the backtest says so):

| UniFormat | Series | Title |
|---|---|---|
| A10, B10 (concrete) | WPU1333 | Ready-mix concrete |
| B10 (steel), B20 metal | WPU1017 | Steel mill products |
| B10 (wood), C10 wood | WPU081 | Lumber |
| C10, C30 gypsum | WPU1371 | Gypsum products |
| other | WPUIP2312301 | Inputs to other nonresidential construction, goods |

An item's material series is taken from its UniFormat code and, for B10, its material keyword (concrete, steel, wood); the mapping lives in data, not code.

### 4.2 Index value for a date

`I(t)` = the latest published value at or before month `t`. Quarterly series (ECI) apply to every month of their quarter. Preliminary values are used and replaced when revised (the snapshot that used them keeps them; §8).

### 4.3 Bringing a rate forward

With a split:

```
rate(t) = M × Im(t)/Im(t0) + L × Il(t)/Il(t0) + E × Ie(t)/Ie(t0)
```

Without a split: `rate(t) = total × It(t)/It(t0)` using the total index. `t0` = `observed_on`. Ratios are computed in `decimal` and rounded to 6 places; the result to 2.

## 5. Moving a rate in place

### 5.1 Composite factor

```
factor(region) = m × Fm(region) + l × Fl(region) + e × Fe(region)        (m + l + e = 1)
```

`m, l, e` are the observation's own shares when it has a split, else the division default shares (data table, labelled SAMPLE until calibrated). Relocating from A to B multiplies each component by `F(B)/F(A)`.

- `Fl` = labor location factor (§5.2).
- `Fm` = 1.00 until a free regional material source is verified (open question 1). Labelled "not adjusted" in the UI.
- `Fe` = 1.00 (equipment prices are close to national).

**v1 (project level, until LP3).** The engine applies one factor per project, so v1 uses one labor share for every item: `l = 0.40` (a stated assumption, shown in the UI, until division shares are calibrated). A project picks a metro; `factor = 0.40 × Fl + 0.60`. Escalation on the market basis uses the same split: `KnownFactor = 0.40 × ECI ratio + 0.60 × WPUIP2312301 ratio` from the library's cost index date to the latest month both series have (spec 02 §17). Stored in `location_factors` and `cost_index_values` (spec 03).

### 5.2 Labor location factor (LP2)

From BLS OEWS (spec 10 S10), one value per metro (CBSA) and OEWS year.

Trades (2018 SOC):

| SOC | Trade |
|---|---|
| 47-1011 | First-line supervisors of construction trades |
| 47-2021 | Brickmasons and blockmasons |
| 47-2031 | Carpenters |
| 47-2044 | Tile and stone setters |
| 47-2051 | Cement masons and concrete finishers |
| 47-2061 | Construction laborers |
| 47-2073 | Operating engineers and other construction equipment operators |
| 47-2081 | Drywall and ceiling tile installers |
| 47-2111 | Electricians |
| 47-2121 | Glaziers |
| 47-2141 | Painters, construction and maintenance |
| 47-2152 | Plumbers, pipefitters and steamfitters |
| 47-2181 | Roofers |
| 47-2211 | Sheet metal workers |
| 47-2221 | Structural iron and steel workers |
| 49-9021 | Heating, air conditioning and refrigeration mechanics and installers |

Algorithm, per metro:
1. Rows: OEWS cross-industry (`NAICS = 000000`), detailed occupations, the trades above.
2. Weight of a trade `w` = its **national** employment (`TOT_EMP`, national file). Data-driven: no invented weights.
3. Wage = median hourly wage (`H_MEDIAN`). A value of `*`, `**`, `#` (top-coded) or `~`, or an empty cell, is missing.
4. `Fl = Σ w × (metro wage / national wage) / Σ w` over trades with both wages present.
5. `coverage = Σ w (present) / Σ w (all trades)`. Publish the factor only when `coverage ≥ 0.60`; else the metro falls back to its state's factor (employment-weighted mean of its metros), then 1.00.
6. Round `Fl` to 4 places, `coverage` to 3.

Output (Silver): `data/silver/labor_location_factors/<year>.csv` with `cbsa, area_title, state, factor, basis, coverage, trades_used, oews_year`, sorted by `cbsa`. `basis` is `metro` (step 4), `state` or `national` (step 5 fallbacks); `coverage` and `trades_used` always describe the metro's own data. State fallback weights each published metro by the national-employment-weighted sum of its present trades' metro employment (`TOT_EMP`).

Run: `python3 tools/data/fetch_bls_oews.py --year 2025` then `python3 tools/data/build_labor_location_factors.py --year 2025` (about 15 s).

First run (2026-12-16, OEWS May 2025): 393 metros, 391 on their own data, 2 on the state fallback (Eagle Pass TX, Guayama PR), none national. Examples: San Francisco 1.4887, New York 1.2973, Los Angeles 1.2277, Washington DC 1.0650, Austin 0.9284, Charlotte 0.9165, Raleigh 0.9141, Houston 0.8978, Jackson MS 0.8356, McAllen TX 0.7280. Large metros cover 15–16 of 16 trades.

Notes:
- OEWS wages exclude fringe benefits; a ratio of wages is used as a proxy for the ratio of labor cost. Davis-Bacon wage + fringe (spec 10 S5) can refine it later.
- A metro spanning states (e.g. Charlotte–Concord–Gastonia, NC-SC) is one CBSA; its `state` is OEWS `PRIM_STATE`.
- County → CBSA uses the Census delineation file (spec 10 S15) when a project has a county but no metro.

## 6. Price service (LP5)

`ResolveRate(org, itemCode, region, asOf) → PriceQuote`

Source order, first that yields a value wins:
1. **Firm observations** of this item (the firm's own, D2/D5): brought to `asOf` (§4), relocated to `region` (§5). With several, the median of the adjusted values; observations older than 5 years are used only when nothing newer exists.
2. **Accepted contractor rates** for this project (D4), then for the firm (with the GC's consent, spec 09 §7).
3. **Licensed reference** (D9, once licensed): fetched at quote time, not stored unless the licence allows.
4. **Public reference** (D8) when an item-level public rate exists.
5. **Sample** library rate, labelled SAMPLE (hard rule 8).

```
PriceQuote {
  itemCode, region { cbsa, state }, asOf,
  rate,                           // USD per unit, 2 dp
  components { material, labor, equipment } | null,
  range { low, high },            // §7
  basis: "firm" | "contractor" | "licensed" | "public" | "sample",
  observations: int,              // how many were combined
  sources: [ { sourceKind, sourceRef, observedOn, region, adjustedRate } ],
  marketCheck: { reference, deltaPercent } | null,   // §7
  warnings: [string]
}
```

## 7. Range and market check

**Rate range** (per rate, before the engine's stage range of spec 02 §13):
- `observations ≥ 3`: low/high = 10th / 90th percentile of the adjusted observations.
- else: `rate × (1 ± d)` with `d` by basis: firm 0.10, contractor 0.08, licensed 0.15, public 0.20, sample 0.30. These defaults are SAMPLE and are replaced by the backtest results.

**Market check:** when the winning basis is firm or contractor and a licensed or public reference exists for the same item and region, `deltaPercent = rate / reference − 1`. `|deltaPercent| > 0.20` adds the warning "Rate is X% above/below the current market reference".

## 8. Snapshots and market updates (LP6)

- A project is pinned to a **rate snapshot**: the resolved `PriceQuote` of every item it uses at `asOf`. This extends the library version pinning of M10 (spec 03 `cost_library_versions`); the engine reads the snapshot, so its output only changes when the model or the snapshot changes.
- A monthly job (after the fetchers run) resolves every pinned project's items again at the new date. When the estimate would move by more than 0.5% the dashboard shows: "Market update available: +1.8% (+$210,400) since Nov 2026. Review / Apply." Review lists the items that moved, with old and new rate and why (index, new observation, new contractor rate).
- Apply creates a new snapshot and a `pricing` change event (the Changes page shows it like any pricing change). Nothing applies automatically.

## 9. Governance and security

- `rate_observations` rows with an `organization_id` are tenant data: row-level security on `organization_id`; cross-firm read tests in CI (spec 09 §11).
- Pooled statistics (benchmarks, shared calibration) use only rows with `consent_pooled = true`, published only above the spec 09 §6 minimum (5 firms and 10 projects).
- Public reference data (D8) carries its attribution wherever shown (spec 10).
- Fetchers send a plain descriptive User-Agent with no personal details (spec 10 §2).

## 10. Free sources used (details and terms in spec 10)

| Spec 10 id | Source | Gives | Fetcher |
|---|---|---|---|
| S1 | BLS PPI | material and building-type indexes | `fetch_bls_ppi.py` (exists) |
| S10 | BLS OEWS, May data, metro + national (bulk zip) | median hourly wage by trade and metro | `fetch_bls_oews.py` |
| S11 | BLS Employment Cost Index | labor cost index, construction | `fetch_bls_eci.py` |
| S12 | FRED (CSV, no key) | one download path for PPI, construction spending, interest rates | `fetch_fred.py` |
| S13 | DoD UFC 3-701-01 Facilities Pricing Guide | area cost factors, $/SF by facility type | not yet (PDF; verify terms) |
| S14 | State DOT average unit bid prices | concrete, rebar, earthwork unit prices | not yet (format per state) |
| S15 | Census CBSA delineation file | county → metro crosswalk | not yet |

FRED series fetched (all public-domain US government data; FRED terms say third-party series may carry their own copyright, so only these are used):

| Series | What |
|---|---|
| TLNRESCONS | Total nonresidential construction spending (Census) |
| PNRESCONS | Private nonresidential construction spending (Census) |
| WPUIP2312301 | PPI inputs to other nonresidential construction, goods (BLS) |
| WPU0811 | PPI lumber (BLS) |
| WPU1017 | PPI steel mill products (BLS) |
| PCU327320327320 | PPI ready-mix concrete manufacturing (BLS) |
| WPU112 | PPI construction machinery and equipment (BLS) |
| MORTGAGE30US | 30-year mortgage rate (Freddie Mac; forecasting input only, not displayed) |

## 11. Tooling and tests

- Python 3, standard library only (spec 10 §2). xlsx files are read with `tools/data/_xlsx.py` (zip + streaming XML), no third-party package.
- Bronze: each fetch writes the raw file and a manifest entry (`_bronze.py`). Silver builders read Bronze only, never the network.
- Other fetchers: `python3 tools/data/fetch_bls_eci.py [--start 2015]`, `python3 tools/data/fetch_fred.py [--series …]`. First run 2026-12-16: ECI 2 series, 54 quarterly values (2020–2026); FRED 8 series, all returned data through Oct–Dec 2026.
- Into the app (LP4 v1): `python3 tools/data/export_market_migration.py --year 2025 --out src/CostLive.Api/Data/Migrations/<id>_<Name>.Data.cs --class <Name>` writes the data half of a migration (metro factors + index values); a newer load is a new migration (spec 03 `MarketData`).
- Unit tests: `python3 -m unittest discover -s tools/data/tests` (pure functions: xlsx reader, wage parsing, factor algorithm). Network fetchers are run by hand.

## 12. Open questions

1. A free, verifiable regional **material** price source (DoD area cost factors include material; check terms and whether the factor can be split).
2. OEWS "balance of state" nonmetropolitan areas (`BOS_M*_dl.xlsx`) for rural projects.
3. Division default M/L/E shares: from firm imports with splits once enough exist; SAMPLE until then.
4. How long a firm observation stays trustworthy (5-year cut-off in §6 is a starting point; backtest decides).
5. Whether the monthly market update should also re-run for projects not opened in 90 days.
