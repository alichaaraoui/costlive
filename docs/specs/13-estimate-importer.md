# Spec 13: Smart estimate importer

Turns the estimates a firm already has (contractor estimates, cost consultant estimates, bid tabs, sub quotes, in their own messy Excel formats) into **rate observations** (spec 12 §3) and a record of each estimate, and from those into the firm's rate library. Written 2026-12-16, before any of this code.

The M10 template import (spec 04 §7) stays as it is: it is for a clean rate library in CostLive's own sheet format. This importer is for **documents someone else made**.

Related: spec 12 (where observations go and how they are moved in time and place), spec 09 (D5 firm history: who sees it, training use), spec 02 §15 (the keyword suggester reused here), spec 04 §7 (library versions and commit).

## 1. Goals and non-goals

Goals:
1. A firm uploads a real estimate file and gets usable, traceable rates in **under 5 minutes** of review for a typical 300–1,500 line estimate.
2. Every imported number traces back to file, sheet and row.
3. Nothing is written until a person reviews and commits (same preview → commit pattern as M10).
4. Each import teaches the next one (the firm's confirmed mappings are remembered).

Non-goals (v1):
- PDF or scanned estimates (phase I4).
- Evaluating spreadsheet formulas (cached values only, §10).
- Pricing anything: the importer reads prices; the engine and the price service (spec 12) use them.

## 2. Inputs

| Format | v1 | Notes |
|---|---|---|
| `.xlsx` | yes | all sheets read |
| `.xlsm` | yes, macros never run | read like `.xlsx` |
| `.csv` | yes | UTF-8 or Windows-1252; delimiter sniffed (`,` `;` tab) |
| `.xls` (Excel 97–2003) | no | message: "Save as .xlsx and upload again" |
| `.pdf` | no | phase I4 |

Limits: 20 MB per file, 50 sheets, 20,000 rows per sheet, uncompressed archive size 200 MB (zip-bomb guard, §10). Up to 20 files per upload batch; each file is its own import.

## 3. Pipeline

```
upload → store original (D5) → sheet discovery → column mapping → row typing → derive rates
      → normalize units → classify (UniFormat / MasterFormat / cost item) → document metadata
      → checks → review (preview) → commit → rate_observations + estimate_documents (+ library proposal)
```

### 3.1 Sheet discovery

For each sheet, find the header row in the first 30 rows: the row with the most cells matching known column synonyms (§3.2), at least 2 of them a description and an amount-like column. Score each sheet as:

| Kind | Signal |
|---|---|
| `line_items` | header found, ≥ 10 rows below with a description and a number |
| `summary` | short sheet with division names / totals and few quantities |
| `cover` | few rows, label: value pairs (Project, Location, Date, GSF…) |
| `other` | none of the above; ignored but listed |

The user can change any sheet's kind in the review.

### 3.2 Column mapping

Roles:

| Role | Synonyms (normalized: lower case letters and digits) | Required |
|---|---|---|
| `code` | code, costcode, itemcode, csi, masterformat, section, spec, phase, wbs | no |
| `description` | description, desc, item, scope, workitem, line | **yes** |
| `quantity` | qty, quantity, takeoff, amount (only when a separate total exists) | no |
| `unit` | unit, uom, units, um | no |
| `unit_cost` | unitcost, unitprice, rate, unitrate, price, costunit | one of `unit_cost` or `total` |
| `material_unit` / `labor_unit` / `equipment_unit` / `sub_unit` | material, mat, labor, lab, equipment, equip, subcontract, sub (with "unit" or per-unit context) | no |
| `material_total` / `labor_total` / `equipment_total` / `sub_total` | same words with total/extended/ext | no |
| `total` | total, extended, ext, amount, extendedcost, totalcost | one of `unit_cost` or `total` |
| `labor_hours` | hours, mh, manhours, laborhours | no |
| `notes` | notes, comments, remarks, assumptions | no |

Order: exact synonym → synonym contained in the header → the firm's remembered mapping for a header text seen before (§6) → phase I3 suggestion (§7). Ambiguous headers (`amount`) are resolved by position and by checking which column equals quantity × unit cost. The user confirms or changes the mapping per sheet; a confirmed mapping is remembered per firm.

### 3.3 Row typing

Every row of a `line_items` sheet gets one type:

| Type | Rule |
|---|---|
| `item` | description and (quantity and unit cost) or total |
| `section` | text only, often bold, uppercase or a division code with no amounts; sets the section for the rows below |
| `subtotal` | description contains total/subtotal/sum, or its amount equals the sum of the item rows since the last section within 0.5% |
| `markup` | description matches general conditions, general requirements, fee, OH&P, overhead, profit, contingency, escalation, bond, insurance, permit, tax, design contingency; or a percent next to an amount |
| `allowance` | description contains allowance or ALW |
| `alternate` | description starts with alternate/alt/add/deduct or sits under an "Alternates" section |
| `blank` / `note` | no amounts |

Markup rows are kept as the estimate's markups (percent and amount) and are never turned into rate observations. Alternates are stored but excluded from totals unless the user includes them.

### 3.4 Derive rates

Per `item` row:
- `total` present, `quantity` > 0 → unit rate = total ÷ quantity (when both unit cost and total exist and differ by more than 1%, the row gets a warning and the unit cost is used).
- Component unit rates from component columns when present; component totals ÷ quantity otherwise. `material + labor + equipment + sub` must equal the unit rate within 1% or the row is warned.
- No quantity, only a total (lump sum) → unit `LS`, kept as an observation but used by the price service only as an allowance reference.
- Money in `numeric`, parsed from cached cell values; text like `$1,234.50` is parsed; negative amounts allowed only on `alternate` (deduct) rows.

`includes_markup` (spec 12 §3): set per document in the review. Default `true` for line items of a GC or sub estimate (they normally carry the sub's overhead and profit), `false` for an estimate the user marks as "direct cost only".

### 3.5 Units

Normalized to CostLive units with conversion where exact:

| Seen | Becomes |
|---|---|
| sf, sq ft, sqft, s.f., ft2 | SF |
| sy, sq yd | SF (× 9; rate ÷ 9) |
| lf, lin ft, ft (in a length context) | LF |
| cy, cu yd | CY |
| cf, cu ft | CY (÷ 27; rate × 27) |
| ea, each, no, nr, pcs | EA |
| ls, lump, lump sum | LS |
| ton, tons, tn | TON |
| msf | SF (× 1000; rate ÷ 1000) |
| sq (roofing square) | SF (× 100; rate ÷ 100) |

Unknown units are kept as written and the row needs review. Every conversion is recorded on the row (`unit_conversion`).

### 3.6 Classify

Each item gets `masterformat`, `uniformat` and a suggested `cost_item_code`, each with a confidence and the reason:

1. **MasterFormat** from the code column or the section header (`03 30 00`, `033000`, `03300`; 16-division 1995 numbers are detected and flagged, not converted, in v1).
2. **UniFormat** from the MasterFormat number through a crosswalk table (data, not code); else from description keywords.
3. **Cost item** (the firm's library): the firm's remembered description → item mappings (§6), then the spec 02 §15 tokenizer and synonyms against the library items, then (phase I3) retrieval + LLM.

Confidence bands: `high` ≥ 0.85 (pre-accepted in review), `medium` 0.5–0.85 (shown, needs a click), `low` < 0.5 (unmapped). The row keeps its observation even when unmapped: `cost_item_code` stays null (spec 12 §3).

### 3.7 Document metadata

| Field | Required to commit | Found from |
|---|---|---|
| project name | no | cover sheet, file name |
| location (city/state or ZIP → county + CBSA) | **yes** | cover sheet, file name, user |
| estimate date (`observed_on`) | **yes** | cover sheet, file properties (suggestion only), user |
| source type: `gc_estimate`, `cost_consultant`, `bid_tab`, `sub_quote`, `firm_estimate` | **yes** | user (suggested from keywords) |
| design stage: Concept, SD, DD, CD, Bid | no | cover sheet, user |
| building type, GSF | no | cover sheet, user |
| includes markup (§3.4) | yes (defaulted) | user |

Location and date are required because spec 12 cannot move a rate in time or place without them.

### 3.8 Checks

| Check | Result |
|---|---|
| Item totals per section vs that section's subtotal row | warning beyond 0.5% |
| Sum of items + markups vs the document's grand total | warning beyond 0.5%; shown on the review header |
| quantity × unit cost vs total | warning beyond 1% |
| Same file (SHA-256) already imported by this firm | blocks with a link to the earlier import |
| Same project name + date already imported | warning (possible revision) |
| Unit rate far outside the firm's own observations or a public reference for the item (spec 12 §7 market check) | warning, not a block |

## 4. Review (dashboard)

Library → Import estimate. One screen per file:
1. **Header**: file, sheets found, grand total read vs computed, metadata form (§3.7).
2. **Sheets**: kind per sheet (§3.1), column mapping per line-item sheet (§3.2) with a 5-row preview.
3. **Lines**: table of item rows with type, description, qty, unit, unit rate, components, MasterFormat, UniFormat, suggested cost item and confidence colour. Filters: needs review, unmapped, warnings. Bulk actions: accept all high, accept section, exclude rows, change type.
4. **Markups** read from the estimate.
5. **Commit**: "Import 742 lines as observations" + optional "Propose library update" (§5.2).

Target: a typical estimate reviewed in under 5 minutes once the firm has imported 3 of the same contractor's format (the remembered mappings do most of it).

## 5. Commit

### 5.1 Writes (one transaction)

- `estimate_documents` row: metadata, grand total, totals per UniFormat division, markups, source file reference.
- `rate_observations` (spec 12 §3): one per accepted `item` row with `source_kind = firm_import`, `source_ref = <file>#<sheet>!<row>`, `project_ref`, `observed_on` and region from the document, `consent_pooled` from the firm's setting (spec 09 §6, default false).
- `import_mappings` (§6): confirmed header and description mappings.
- Audit entry `estimate_import / commit`.

### 5.2 Library update (optional)

"Propose library update" asks the price service (spec 12 §6) for each mapped cost item, at today and the firm's home region, and opens a normal M10 import preview (spec 04 §7) with the proposed rates: `changed` rows show old rate, new rate and the observations behind it. The user commits it like any rate import, creating a new library version. Nothing changes pinned projects (spec 12 §8).

## 6. Firm memory (`import_mappings`)

| Column | Notes |
|---|---|
| organization_id | RLS |
| kind | `header` or `description` |
| key | normalized header text, or normalized description (lower case, digits kept, punctuation and repeated spaces removed) |
| value | column role, or `cost_item_code` (+ uniformat) |
| source_ref | the import that taught it |
| confirmed_by, confirmed_at | |
| uses | incremented each time it is applied |

Exact key match → `high` confidence. A user correction replaces the mapping (the old one stays in the audit log).

## 7. Phases

| Phase | Scope | Gate |
|---|---|---|
| **I1** | Upload, storage, sheet discovery, column mapping by synonyms, row typing, rate derivation, units, MasterFormat from codes, metadata form, checks, review, commit to `estimate_documents` + `rate_observations` | 5 real estimates from pilot firms import with ≤ 5 minutes review each |
| **I2** | Firm memory (§6), keyword suggester for cost items, UniFormat crosswalk, library update proposal (§5.2) | ≥ 70% of item rows `high` on the 3rd import of a known contractor format |
| **I3** | LLM help for unknown headers and for classification: retrieval over the firm's confirmed mappings and the library (pgvector, org-filtered first), Claude on AWS Bedrock (spec 09 §5 terms). The model returns a role or a code plus a reason; it never returns or changes an amount | beats I2 top-1 classification on the eval set (§9) by ≥ 10 points, with no amount ever altered |
| **I4** | PDF estimates (text PDFs first) | separate spec addendum |

## 8. Data model and API

Tables (spec 03 gets the full definitions with the migration):
- `estimate_imports`: id, organization_id, file name, SHA-256, storage key, status (`uploaded`, `previewed`, `committed`, `discarded`), preview payload (jsonb), created_by/at, committed_at.
- `estimate_documents`: id, organization_id, import_id, metadata (§3.7), grand_total, division_totals (jsonb), markups (jsonb).
- `rate_observations`: spec 12 §3.
- `import_mappings`: §6.

Endpoints (spec 04 gets the full shapes):

| Method | Path | Notes |
|---|---|---|
| POST | `/api/estimate-imports` | multipart, 1–20 files; architect+; returns import ids |
| GET | `/api/estimate-imports/{id}` | `EstimateImportPreview` (sheets, mappings, rows, metadata, checks) |
| PATCH | `/api/estimate-imports/{id}` | change metadata, sheet kinds, column mapping, row types, row mappings, exclusions; returns the updated preview |
| POST | `/api/estimate-imports/{id}/commit` | 201; 409 when required metadata is missing, errors remain, or it was already committed |
| POST | `/api/estimate-imports/{id}/library-proposal` | opens an M10 rate import preview (§5.2) |
| DELETE | `/api/estimate-imports/{id}` | discard an uncommitted import and its stored file |
| GET | `/api/estimate-documents` | the firm's imported estimates (filters: source type, date, region) |

## 9. Evaluation

`eval/importer/`: real estimates from pilot firms (with written permission, stored under the firm's prefix, never in the repo) plus synthetic files that copy common layouts. Labels per file: header rows, column roles, row types, MasterFormat, cost item.

| Metric | I1 target | I2 target |
|---|---|---|
| Header row found | 95% of sheets | 98% |
| Column roles correct | 90% | 97% |
| Row type correct | 95% | 97% |
| Item rows with a correct cost item at `high` | — | 70% |
| Amounts read exactly (to the cent) | 100% | 100% |
| Review time, typical estimate | ≤ 5 min | ≤ 3 min |

Amounts read exactly is a hard rule: any mismatch is a bug.

## 10. Security

- Files are firm history (D5, spec 09): stored encrypted under the organization's prefix, visible to the firm's owners and architects only, deleted with the import or on the firm's request (spec 09 §4).
- Parsing runs with limits (§2): uncompressed size, sheet and row counts, a time limit per file. External links, formulas, macros and embedded objects are never executed or followed; only cached values are read.
- Cell text is data. Anything sent to an LLM (I3) is marked as untrusted document content; instructions inside cells are ignored (spec 09 §9). A planted-instruction test file is part of the eval set.
- Exports of imported text escape formula-leading characters (`=`, `+`, `-`, `@`) to prevent CSV/Excel injection.
- Row-level security on every new table; cross-firm read tests (spec 09 §11).
- Every commit, discard and library proposal is audited.

## 11. Open questions

1. Collect 5–10 real estimates from pilot firms (with permission) before building I1: their layouts decide the synonym lists and row rules.
2. MasterFormat and UniFormat titles are CSI/ASTM publications: confirm what can be shown in the UI and stored as a crosswalk (numbers vs full titles) before I2.
3. 16-division (1995) MasterFormat: convert, or keep as-is and map by description only?
4. Multi-building or multi-phase estimates in one file: one document with parts, or one document per building?
5. Sub quotes with only a lump sum and a scope letter: keep as `LS` observations only, or parse scope quantities (I4)?
