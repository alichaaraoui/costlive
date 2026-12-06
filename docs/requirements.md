# Requirements

Personas, the current workflow and use cases UC1–UC9 come from [use-cases.md](use-cases.md); the design consequences of each requirement are in [architecture.md](architecture.md). This file collects the requirements in one place, as functional requirements, non-functional requirements and user stories.

## Scope

**In scope (built):** live cost of a Revit or Rhino model (total, $/SF, breakdown by UniFormat division, top cost drivers, unpriced elements), a New project flow that issues the connector token, budget check, design-option comparison, a structural system comparison (steel, mass timber, concrete, light wood frame, with carbon), a change history, a rate library with Excel import and versions, PDF/Excel reports, accounts with roles, contractor share links, the Revit 2025/2026/2027 connector, the Rhino 8 plug-in, a fake Revit model for testing without Windows, and Docker packaging with an AWS deployment as code.

**Out of scope (for now):** thermal or energy analysis, PDF/DWG takeoff, ArchiCAD/Tekla, licensed cost data in the repo (RSMeans and similar), ML/RAG features (planned in v3, see [PLAN.md](PLAN.md) M14–M18).

**Constraints:** one developer; the Revit API runs only on Windows while development happens on a Mac; no budget for licensed cost data, so rates are illustrative and labeled SAMPLE; built in a semester alongside other courses.

**Assumptions:** architects already model in Revit 2025 or 2026; a firm will trust its own rates more than a published database; a contractor will review a link without creating an account.

## Functional requirements

| # | Requirement | Use case | Where it is built |
|---|---|---|---|
| FR1 | Price every supported Revit element from its quantity and a unit rate, and show the total, $/SF and a breakdown by UniFormat division | UC1 | Engine (spec 02), Overview and Breakdown screens |
| FR2 | Re-price only the elements that changed and push the new total to every open dashboard | UC2 | Connector change tracker, SignalR hub (spec 04) |
| FR3 | Compare the estimate against a target budget and warn when it crosses the line | UC3 | Budget alerts (M9) |
| FR4 | Price each Revit design option and show the difference per option set and per division | UC4 | Options screen |
| FR5 | Rank the top cost lines; clicking one selects those elements in Revit | UC5 | Breakdown "Top drivers", connector select command |
| FR6 | List unpriced types and let the architect map a type to a cost item; remember the rule | UC6 | Library → Mapping |
| FR7 | Import a rate sheet from Excel into a new, immutable library version pinned per project | UC7 | Library, rate import (M10) |
| FR8 | Share a project with a contractor by link; the contractor comments and proposes rates without an account; accepted proposals become project rate overrides | UC8 | Share links, Review screen (M11) |
| FR9 | Export a PDF and an Excel report that match the dashboard to the cent | UC9 | Reports (M10) |
| FR10 | Record every change with its cost delta | UC2, UC5 | Changes screen, `change_events` |
| FR11 | Accounts, organizations and roles (owner, architect, viewer); device tokens for the connector | all | M11 |

## Non-functional requirements

| # | Category | Requirement | How it is checked |
|---|---|---|---|
| NFR1 | Performance | Revit edit → new number on the dashboard in under 1 s | Engine performance tests; fake driver timings |
| NFR2 | Performance | First estimate in under 30 s for a 50,000 SF model | Engine performance test on a large synthetic model |
| NFR3 | Accuracy | Money is `decimal` in C# and `numeric` in Postgres, never floating point; every total traces to quantity × rate × factor | Hard rule 1 in [CLAUDE.md](../CLAUDE.md); worked-example tests in spec 02 |
| NFR4 | Determinism | The engine is pure (no I/O, clock or randomness): same input, same output | Hard rule 4; engine tests |
| NFR5 | Privacy | Geometry never leaves the model; only quantities, type names and a few parameters are sent | Hard rule 2; contract review (spec 01) |
| NFR6 | Security | No firm can read another firm's data | Authorization helper, Postgres row-level security, API tests (see [security.md](security.md)) |
| NFR7 | Compatibility | Older connectors keep working with a newer server | `SchemaVersion` on every message; additive contract changes only |
| NFR8 | Reliability | The connector buffers changes offline and resends them on reconnect | Connector.Core tests |
| NFR9 | Usability | One number first; a calm interface usable inside a docked Revit panel; light and dark; keyboard accessible | Dashboard spec 05; browser review |
| NFR10 | Honesty | Sample cost data is labeled SAMPLE on screen and in every export | Hard rule 8 |
| NFR11 | Portability | The whole stack runs with one `docker compose up` | README quick start |

## User stories

Each story names its persona from [use-cases.md](use-cases.md) and has acceptance criteria that a test or a manual check covers.

1. **As a project architect,** I want to see the building's total cost and $/SF while I model, **so that** I know whether a design move breaks the budget before I draw it in detail.
   *Accepted when:* connecting a model shows a total within 30 s, and every supported element is priced or listed as unpriced.
2. **As a project architect,** I want the number to update when I change the model, **so that** I don't wait weeks for an estimate.
   *Accepted when:* an edit in Revit (or the fake driver) changes the dashboard total in under 1 s and appears in Changes with its delta.
3. **As a project architect,** I want to compare brick against metal panel on the east facade, **so that** I can pick the option that fits the budget.
   *Accepted when:* the Options screen shows each option's total and the difference per division.
4. **As a project architect,** I want to see what drives the cost and select those elements in Revit, **so that** I know where to act.
   *Accepted when:* Top drivers lists the largest lines, and "Select" selects the elements in Revit.
5. **As a project architect,** I want to assign a cost item to an unpriced wall type once, **so that** every wall of that type is priced from then on.
   *Accepted when:* after mapping, the type leaves the unpriced list and the total includes it.
6. **As a firm principal,** I want to set a budget and be warned when the estimate goes over, **so that** I can have the budget conversation early.
   *Accepted when:* the update that crosses the budget shows the warning (fake driver step 5 does this).
7. **As a firm principal,** I want to load our own rates from Excel, **so that** the estimate reflects our market and not sample data.
   *Accepted when:* importing a sheet creates a new library version and the estimate re-prices with it.
8. **As a preconstruction manager (GC),** I want to review the live estimate from a link and propose rates, **so that** I don't re-price the whole set from scratch.
   *Accepted when:* a share link opens the estimate without an account, a comment appears live for the architect, and an accepted proposal changes this project only.
9. **As an owner,** I want a clean PDF of the estimate for a client meeting, **so that** everyone discusses the same number.
   *Accepted when:* the PDF and Excel exports match the dashboard to the cent and carry the SAMPLE notice when sample rates are used.
10. **As a firm IT lead,** I want our estimates isolated from other firms, **so that** using a cloud tool doesn't expose client work.
    *Accepted when:* API tests prove a user from firm A gets 404 on every firm B project route, and row-level security blocks a query without the firm filter.
