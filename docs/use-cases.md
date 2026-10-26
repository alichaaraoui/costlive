# Use case study

## Problem

Architects make most of a building's cost decisions during schematic design and design development, but they get cost feedback weeks later, from a cost consultant or a contractor's preconstruction team. The result is repeated estimate rounds, value-engineering meetings, late redesigns, unpaid hours and blown budgets.

## Personas

| Persona | Role | What they need |
|---|---|---|
| **Project architect** | Models in Revit every day | Know whether a design move breaks the budget before it's drawn in detail |
| **Firm principal** | Owns the client relationship and the fee | Fewer redesign cycles, protected fees, confident budget conversations |
| **Preconstruction manager (GC)** | Prices the design for the contractor | Earlier, cleaner information; fewer full re-pricing rounds |
| **Owner / developer** | Pays for the building | A design that lands on budget, without surprises late |

Primary user: the project architect. Buyer: the firm principal or operations lead.

## Workflow today

1. The architect completes a schematic design or design development set (weeks of work).
2. Drawings go to a cost consultant or the GC.
3. The estimate returns 1–3 weeks later: "You're 12% over."
4. Value-engineering meetings decide what to cut.
5. The architect redesigns, resubmits and waits again.

Each loop costs weeks plus redesign hours, and rushed cuts make the design worse.

## Workflow with CostLive

1. The architect models in Revit; the docked panel shows the live total and $/SF against the budget.
2. They test options while designing: "metal panel instead of brick on the east facade: −$180k."
3. They share the live estimate with the GC, who reviews rates instead of re-pricing from scratch.
4. The formal estimate confirms what the team already knows. One round instead of three.

## Use cases

| # | Use case | Trigger | What the tool does | Acceptance criteria |
|---|---|---|---|---|
| UC1 | Live total | Architect opens a model and connects | Prices every supported element; shows total, $/SF, division breakdown | First estimate < 30 s on a 50k SF model |
| UC2 | Instant change | Architect adds, edits or deletes elements | Re-prices only what changed | Dashboard updates < 1 s after the edit |
| UC3 | Budget check | Firm sets a target budget | Shows over/under and warns when the total crosses it | Warning shows on the update that crosses the line |
| UC4 | Compare options | Architect uses Revit design options | Side-by-side cost per option and per division | Difference shown per option set |
| UC5 | Find cost drivers | "Why is this so expensive?" | Ranked top cost lines; click selects the elements in Revit | Click → elements selected and zoomed in Revit |
| UC6 | Handle missing data | Model has types with no cost mapping | Lists unpriced types; architect assigns a cost item; rule is remembered | ≥ 90% of elements priced after a 10-minute mapping pass |
| UC7 | Use real rates | Firm or GC has its own costs | Imports a rate sheet from Excel | Estimate re-prices with the imported rates |
| UC8 | Share with GC | Architect wants contractor input | Share link; GC reviews and adjusts rates without Revit | GC comment or rate edit visible to the architect live |
| UC9 | Report | Client meeting | One-click PDF and Excel breakdown | Export matches the dashboard to the cent |

## Scope by stage

| Stage | Use cases |
|---|---|
| Prototype (M0–M7) | UC1, UC2, UC5, UC6 (basic: exact-type assignment) |
| Pilot MVP | + UC3, UC4, UC7, UC9 |
| Later | UC8 |

## Test models

1. **Fake Revit "Demo Building"**: synthetic 4-story, ~44,000 GSF mixed-use building (spec 07). Used for all development on macOS.
2. **Autodesk Snowdon Towers sample** (ships with Revit 2023+): realistic, public, safe to show anyone.
3. **One of Ali's studio projects**: proves it works on a real, messy architect's model.
4. **A pilot firm's model** once one is signed.

## Success measures

| Measure | Target |
|---|---|
| First estimate (UC1) | < 30 s for 50k SF |
| Update latency (UC2) | < 1 s edit-to-dashboard |
| Coverage | ≥ 90% of included elements priced |
| Accuracy (pilots) | Within ±15% of a professional estimate at schematic design, ±10% at design development |
| Value (pilots) | Fewer estimate rounds and redesign hours, reported by pilot firms |

## Questions to validate in interviews

1. Does the "today" workflow match your experience? How many rounds, how many weeks per round?
2. Rank UC1–UC9 by how much each would help.
3. Whose rates would you trust: your firm's history, the GC's, or a published database?
4. Would your GC use a shared live estimate (UC8), or resist it?
5. Who in your firm would approve buying this, and what does software like this usually cost you?
