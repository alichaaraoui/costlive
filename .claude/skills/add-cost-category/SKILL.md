---
name: add-cost-category
description: Checklist for supporting a new Revit category in CostLive end to end (contracts, connector extraction, fake driver, sample library, rules, dashboard unit filter, tests, specs). Use when asked to price a category that isn't supported yet, e.g. plumbing fixtures, casework, curtain panels or rooms.
---

# Add a cost category

Example used below: `OST_PlumbingFixtures`, priced per fixture.

## 1. Decide before coding

- Which quantity prices it? Area (SF), Volume (CY), Length (LF) or Count (EA).
- Does it overlap with something already priced? (e.g. curtain panels vs curtain wall area, or fixtures vs the D20 plumbing allowance). If yes, decide which wins and write it down; never double count.
- Which UniFormat code(s)? (`D2010` for plumbing fixtures.)

Write these three answers in the commit message.

## 2. Steps

1. **Spec 01** (`docs/specs/01-contracts.md` §3): add the category to the supported list. Adding a category is additive, so `SchemaVersion` stays the same. New `Params` keys go in the table too.
2. **Connector**: add it to `Extraction/CategoryCatalog.cs`; add its quantity row to `QuantityRules` and to the table in spec 06 §4; add a `QuantityRules` test.
3. **Fake driver**: add a few elements of the category to the Demo Building (spec 07 §3 table and the generator). Update the expected total in spec 07 §5 and the pinned test number, and say why in the commit.
4. **Sample library**: add cost items to spec 02 appendix A and `SampleLibrary.Create()`; add rules to appendix B with the right priority band (spec 02 §3).
5. **Seed**: the seeder reads `SampleLibrary`, so new items and rules flow in. If the library changes after `Initial` has been applied anywhere, add a data migration through skill `ef-migration` instead of editing seeded rows by hand.
6. **Overlaps**: if an allowance covers the same scope (e.g. plumbing fixtures vs `D20.ALW`), reduce the allowance rate or document the split in spec 02 appendix A notes.
7. **Dashboard**: add the category to the unit filter in spec 05 §5 and in `AssignCostItemDialog`; add a display name in the category label map.
8. **Tests**: engine test pricing one element of the new category; API test showing it in the estimate; dashboard dialog test for the unit filter.

## 3. Done when

- `dotnet test` and `npm test` pass.
- With the fake driver running, the new category shows up in the division breakdown.
- Specs 01, 02, 05, 06 and 07 all mention the category consistently (grep the category name across `docs/`).
