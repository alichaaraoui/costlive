# Spec 10: Data sources

Where CostLive's cost, escalation, benchmark and carbon data comes from, the terms of each source, and how it enters the pipeline. Governance (who sees what, training use) is spec 09; this spec covers the outside sources (classes D8 and D9) and the firm's own imports.

Checked 2026-11-20. Re-check terms before a source goes into production.

## 1. Source register

| # | Source | Gives us | Access | Terms | Status |
|---|---|---|---|---|---|
| S1 | BLS Producer Price Index (API) | monthly escalation indexes for materials and building types | REST, no key (v1) or free key (v2) | cite the access date; state that BLS cannot vouch for derived analyses; no BLS logo | **verified, fetcher built** (§3) |
| S2 | NC State Construction Office, contracts awarded (InterSCOPE) | every state construction contract award: agency, project, SCO file #, oversight, contract type (trade), contractor, amount, award date, 1999 → today | public web report, form post, no login | public record | **verified, fetcher built** (§4) |
| S3 | EC3 (Building Transparency) | A1–A3 embodied carbon factors from EPDs | API key; free tier for exploration, paid for production | notify Building Transparency before integrating; attribution required; fee waivers for research/education | **Ali: register, notify, ask for an education waiver** |
| S4 | 1build | county-level unit prices for materials, labor and equipment (GraphQL API) | API key, pricing on request | licensed (D9): runtime calls only, nothing stored in the repo | **Ali: request startup/student access** |
| S5 | Davis-Bacon wage determinations (SAM.gov) | prevailing wage by trade and county | search UI; bulk/API access not confirmed | public | open: confirm bulk access before building |
| S6 | Published $/SF cost reports (Turner index, Cumming, RLB, JLL) | building-type $/SF ranges, market escalation | PDF only | copyrighted ("All rights reserved"); **not ingested** | reference reading only; written permission needed to use values |
| S7 | Firm imports | the firm's rate libraries (M10 Excel import, built) and past estimates / bid results (M15) | upload in the app | firm-owned (D2, D5) | rates: built; history: M15 |
| S8 | Share-link contributions | GC rate proposals and comments (M11, built) | in the app | spec 09 §7 consent | built; training use gated on consent |
| S10 | BLS OEWS, May data (bulk zips `oesm<yy>nat.zip`, `oesm<yy>ma.zip`) | median and mean wages by occupation, national and per metro (CBSA) | public download, no key | public domain (BLS); cite source and reference period | **verified 2026-12-16, fetcher built** (spec 12 §5.2, §10) |
| S11 | BLS Employment Cost Index (API) | quarterly labor cost index, private industry, construction (`CIU2012300000000I` total compensation, `CIU2022300000000I` wages) | same API as S1 | as S1 | **verified 2026-12-16, fetcher built** |
| S12 | FRED, St. Louis Fed (`fredgraph.csv?id=<series>`) | one CSV path for BLS PPI, Census construction spending, mortgage rate | public download, no key | FRED terms: third-party series may carry their own rights; only the US government series and the mortgage rate listed in spec 12 §10 are used | **verified 2026-12-16, fetcher built** |
| S13 | DoD UFC 3-701-01 Facilities Pricing Guide | area cost factors by location, $/SF by facility type | PDF | US government publication; confirm reuse terms | open |
| S14 | State DOT average unit bid prices (NCDOT first) | awarded unit prices for concrete, rebar, earthwork | per state (PDF/Excel) | public record | open |
| S15 | Census CBSA delineation file | county → metro (CBSA) crosswalk | public download | public domain | open |
| S9 | Public sample models | Revit type names for classifier labels (Snowdon Towers, buildingSMART IFC samples, student models with permission) | download | per model licence | M16 |

## 2. Pipeline layout

```
tools/data/            fetch scripts (Python 3, standard library only)
data/bronze/<source>/  raw responses exactly as fetched, one file per run + manifest.json   (git-ignored)
data/silver/<source>/  cleaned, typed, one row per record                                    (git-ignored, M15)
data/gold/             features the engine and models read                                  (M15: moves into Postgres)
```

- Bronze is never edited. Every Bronze file has a sibling entry in `manifest.json`: source id, URL, request, fetched-at (UTC), row count, SHA-256.
- Fetchers are idempotent and polite: one request at a time, a pause between requests, a plain descriptive User-Agent with no personal details.
- Until M15 ingests into Postgres, `data/` lives only on the machine that ran the fetch (rebuild with the commands in §3–§4). Public data (D8) may later be committed as seed reference data; licensed data (D9) never.

## 3. S1: BLS PPI

Endpoint `POST https://api.bls.gov/publicAPI/v2/timeseries/data/` (v1 when no key). Limits: v1 25 queries/day, 25 series and 10 years per query; v2 (free key in env `BLS_API_KEY`) 500/day, 50 series, 20 years; both 50 requests per 10 s.

Series (all verified to return data on 2026-11-20):

| Series id | Title | Used for |
|---|---|---|
| WPUIP2312301 | Inputs to other nonresidential construction, goods | general escalation |
| PCU236211236211 | New industrial building construction | escalation by building type |
| PCU236221236221 | New warehouse building construction | 〃 |
| PCU236222236222 | New school building construction | 〃 |
| PCU236223236223 | New office building construction | 〃 |
| PCU236224236224 | New health care building construction | 〃 |
| WPU1017 | Steel mill products | division B10/B20 material escalation |
| WPU1333 | Ready-mix concrete | A/B10 |
| WPU081 | Lumber | B10/C |
| WPU1371 | Gypsum products | C10/C30 |

Run: `python3 tools/data/fetch_bls_ppi.py [--start 2015] [--end 2026]`. Output: `data/bronze/bls_ppi/<date>.json`. Silver (M15): one row per (series, year, month, value, preliminary flag); preliminary values are replaced when BLS revises them (up to four months).

Use: replaces the single escalation factor of M10 (spec 02) with an index chosen per building type and, later, per division. Display: "Source: U.S. Bureau of Labor Statistics, PPI, accessed <date>."

## 4. S2: NC SCO contracts awarded

Report: `https://www.interscope.nc.gov/Interscope/Reports/MonthlyContractsAwarded.aspx`, an ASP.NET form: get the page, post back its hidden fields with `ddlReportType=C` (construction; `D` = design) and `ddlFiscalYear=<year>`. Rows are in the hidden field `gvGrid_data` as a JavaScript array.

Fields: agency, project title, SCO file #, SCO oversight, contract type (General, HVAC, Plumbing, Electrical, Pre-Con General Management, …), contractor, contract amount, award date.

First run (2026-11-20, construction, 2015–2026): 692 contracts, 27–111 a year, mostly "General Contract". The report lists SCO-tracked awards only, so it is a sample of NC public building work, not all of it.

**What it doesn't have:** building type and square footage. So it can't give $/SF on its own. It gives:
- real award amounts by trade for public buildings in NC, by agency and year (trade split of a project: general vs HVAC vs electrical vs plumbing);
- the SCO file # to join to project details where they are published (design contracts for the same file, university project pages) to add gross area and type: M15 task, partly manual;
- a labelled set of project titles for the building-type classifier.

Run: `python3 tools/data/fetch_nc_sco_awards.py [--from 2018] [--to 2026] [--type C]`. Output: `data/bronze/nc_sco_awards/<type>_<year>.json`.

## 5. Ali's actions

- [ ] EC3: create an account, notify Building Transparency of the integration, ask for an education/research fee waiver.
- [ ] 1build: request API access and startup/student pricing.
- [ ] BLS: optional free v2 key (`BLS_API_KEY`) for 20-year history in one run.
- [ ] Davis-Bacon: confirm whether SAM.gov offers a bulk download for building wage determinations.
- [ ] Optional: confirm DoD UFC 3-701-01 reuse terms before S13 is fetched.
- [ ] Permission requests, only if needed later: Turner / Cumming / RLB for benchmark values.

## 6. Open questions

- Which other states publish award data in a usable form (SC, VA, GA, TN school districts, universities). S2's fetcher is the template.
- Joining S2 awards to gross area at scale; until then $/SF benchmarks stay SAMPLE.
