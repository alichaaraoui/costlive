# Spec 09: Data governance

Who owns each kind of data CostLive holds, who can see it, what it may be used for, and how it leaves. Written before any v3 data, ML or RAG code (PLAN v3 rule 1). Every v3 milestone that adds a store, a pipeline or a model cites the section it follows.

## 1. Principles

1. **The firm owns its data.** CostLive processes it to serve that firm. Nothing a firm uploads is sold, shared or shown to another firm.
2. **Training is scoped to the owner.** A firm's data trains only that firm's models (§5). Pooled use needs an explicit opt-in and only ever sees aggregates (§6).
3. **Contractors own what they contribute.** A GC's comments, rate proposals and quotes belong to the GC as well as the project, and are used for nothing beyond that project without the GC's own consent (§7).
4. **The engine owns every number.** Models and LLMs pick, rank and explain; any figure shown comes from an engine run or a cited record (§9).
5. **Geometry never leaves the model** (CLAUDE.md hard rule 2). The connector sends quantities, type names and a few parameters.
6. **Licensed data never lands in the repo** (CLAUDE.md hard rule 8). Licensed sources are called at runtime under their terms (spec 10).

## 2. Data classes

| Class | Examples | Owner | Visible to | Sensitivity |
|---|---|---|---|---|
| D1 Model data | elements, quantities, type names, parameters, change events | firm | the firm's members on that project | high (client design) |
| D2 Firm rates | cost libraries the firm imports, project overrides, mapping rules | firm | the firm's members | high (commercial) |
| D3 Estimates | snapshots, milestones, exports | firm | the firm's members; share-link holders for that project | high |
| D4 Contractor contributions | comments, rate proposals, sub quotes uploaded through a share link | GC + firm, per project | the firm and that share link | highest (bid data) |
| D5 Firm history | past estimates and bid results imported for calibration (M15) | firm | the firm's members with role `owner` or `architect` | highest |
| D6 Documents | specs, sub quotes, notes indexed for RAG (M18) | firm (or GC for D4 uploads) | as the source record | high |
| D7 Derived | embeddings, Bronze/Silver/Gold rows, model weights, eval results built from D1–D6 | same owner as the source | same as the source | same as the source |
| D8 Public reference | BLS PPI, NC SCO awards, EC3 factors, Davis-Bacon wages (spec 10) | public / source | everyone | low; attribution and terms per spec 10 |
| D9 Licensed reference | 1build, RSMeans or other paid data (spec 10) | licensor | per licence, usually all tenants of a paying firm | licence-bound |
| D10 Product analytics | events from §10 | CostLive | CostLive staff | low; no D1–D6 content |

Derived data (D7) inherits the strictest class of anything it was built from.

## 3. Storage rules

- Every table, index or object holding D1–D7 carries `organization_id` (or reaches it through `project_id`) and has a row-level security policy (spec 03 §5). This includes, as they arrive: embedding tables, pipeline tables, model registry rows, eval rows.
- Files (uploads, model weights, exports) live under an organization prefix (`org/<organization_id>/…`) in object storage; the API reads them only through the tenant context.
- D8 and D9 live in reference tables without RLS (like `location_factors` today). D9 rows carry the licence id and are served only to firms whose plan includes that licence.
- Encryption at rest (RDS, S3 default keys) and in transit (TLS) for everything. Secrets never in the repo (`.env` is ignored).
- No D1–D6 content in logs, traces or analytics. Logs carry ids only.

## 4. Retention and deletion

| What | Kept |
|---|---|
| D1 elements | while the model is connected; deleted with the project |
| D2–D5 | until the firm deletes them or leaves |
| D4 | with the project; a GC may ask to remove its own contributions, which are then anonymized ("Contractor") but amounts stay in accepted overrides the firm owns |
| D7 | rebuilt or deleted whenever its source changes or is deleted |
| Audit log | 7 years (contract and dispute evidence) |
| Backups | 7 days (spec 08), so deletion is complete within 7 days |

**Firm offboarding:** an owner can export everything (§8) and then delete the organization. Deletion removes D1–D7 rows and files, embeddings and the firm's model weights, and drops the firm from any future pooled aggregate. Because pooled models only see aggregates (§6), no raw record of the firm survives inside them.

Test (M14): `Deleting_an_organization_removes_its_rows_files_embeddings_and_models`.

## 5. Training use

| Model (PLAN M16) | Trained on | Scope |
|---|---|---|
| Type name → cost code classifier | public sample models + labels made by CostLive (D8-like), plus the firm's own accepted mappings (D2) | global base + per-firm fine-tune; the base never sees firm data |
| Estimate-vs-bid calibration | the firm's D3 + D5 (+ D4 only with GC consent, §7) | per firm |
| Outlier flag | the firm's D2 + D5 | per firm |
| Early $/SF predictor | D8 public bids + opted-in pooled aggregates (§6) + the firm's own D5 | global on public/aggregate data; per-firm adjustment |

Rules:
- Per-firm models are stored under the firm's prefix and loaded only in its tenant context.
- Training jobs run with one organization at a time; a job that reads more than one organization's raw rows is a bug and fails a CI test.
- Model training runs in Colab or a CostLive-controlled job, never by sending firm data to a third party's training.
- LLM providers (M18) are used under no-training, no-retention terms (AWS Bedrock in CostLive's own account). A self-hosted model is offered to firms that require it.

## 6. Pooled benchmarks (opt-in)

- Off by default. An owner turns it on in Settings → Data; the change is audited.
- Only aggregates leave the firm: $/SF and per-division $/SF by building type, region and year.
- A pooled figure is published only when at least **5 firms and 10 projects** stand behind it; otherwise it is suppressed.
- No firm, project, contractor or client name ever appears in a pooled figure.
- Turning it off removes the firm from the next rebuild.

Test (M14): `Pooled_benchmark_is_suppressed_below_five_firms_or_ten_projects`.

## 7. Contractor (share link) consent

- Opening a share link shows the GC what happens to what they enter: visible to the firm on this project, kept with the project, not used to train anything.
- A separate, unticked checkbox lets the GC allow their accepted rate changes to be used for that firm's calibration (§5). The choice is stored on the share link and audited.
- Without consent, D4 stays inside the project: it can change the project's rates (existing M11 behaviour) but never enters D5 or D7.

## 8. Export and access

- Owners can export all D1–D5 data for their firm (Excel + JSON) from Settings → Data.
- Settings → Data shows: what is stored, what is shared (pooled on/off, share links), training consent states, retention, and the delete button.
- Every read of D5 or D6 by a person or a job is written to the audit log with the actor.

## 9. LLM and RAG guardrails (M18)

- Retrieval filters by organization, project and the caller's role **before** ranking; the LLM only sees records the caller could open.
- Prompts carry retrieved snippets and engine numbers only, never a whole model or rate library.
- Imported documents are data. Instructions inside them are ignored; the RAG has no tools that write.
- A code check rejects any answer containing a number that is not in an engine result or a cited record. A rejected answer is retried once, then returned with the figures removed.

## 10. Product analytics (D10)

Allowed events: sign-in, model connected, first estimate shown (with elapsed time), estimate viewed, export made, share link created, plan changed. Properties: ids, counts, timings, plan. Never: element data, type names, rates, amounts, project or client names.

## 11. Tests (CI, M14)

1. Cross-firm read on every store holding D1–D7 returns nothing (one test per store, added with the store).
2. Organization deletion leaves no rows, files, embeddings or weights.
3. Pooled benchmark suppression thresholds.
4. Training job refuses rows from a second organization.
5. Share-link consent off → D4 never appears in D5 or D7.
6. RAG: a planted instruction in an imported sub quote has no effect; an answer with an unsourced number is rejected.
7. Analytics payloads contain none of the forbidden fields (schema check).

## 12. Open items

- Legal review of the terms of service and privacy policy drafted from this spec (before the first paying firm).
- Data residency for non-US firms (not in scope while US-only).
- SOC 2 when a firm asks for it.
