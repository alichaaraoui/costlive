# Spec 02: Cost engine

`src/CostLive.Engine`. A pure library: no I/O, no clock, no randomness, no logging. Deterministic for identical input. Depends only on `CostLive.Contracts`.

## 1. Inputs

```csharp
public enum CostUnit { SF, CY, LF, EA, GSF }          // GSF = priced on gross floor area (allowances)
public enum QuantitySource { Area, Volume, Length, Count }

public sealed record CostItem(
    string Code,            // e.g. "B2010.20"
    string Uniformat,       // e.g. "B2010" (UniFormat II level 3)
    string Description,
    CostUnit Unit,
    decimal Rate,           // $ per unit, national base
    decimal WasteFactor = 0m);   // 0.05 = 5%

public sealed record MappingRule(
    long Id,
    string Category,                 // required, exact match on ElementDto.Category
    string CostItemCode,
    QuantitySource Quantity,
    int Priority,
    string? TypeNameEquals = null,   // case-insensitive, trimmed
    string? TypeNameContains = null, // case-insensitive
    string? FamilyNameContains = null,
    string? ParamKey = null,         // both ParamKey and ParamValue, or neither
    string? ParamValue = null);      // case-insensitive equality

public sealed record Markup(string Name, decimal Percent, int SortOrder);   // 0.08 = 8%

public sealed record PricingContext(
    IReadOnlyList<CostItem> Items,
    IReadOnlyList<MappingRule> Rules,
    decimal LocationFactor,          // 1.00 = national average
    IReadOnlyList<Markup> Markups,
    decimal? Budget,
    double? GrossFloorAreaOverrideSf,
    bool IsSampleData);
```

`PricingContext.Validate()` throws `PricingConfigException` listing every problem:
- duplicate `CostItem.Code`;
- a rule pointing to a missing code, or to a `GSF` item;
- rule unit mismatch: `Area→SF`, `Volume→CY`, `Length→LF`, `Count→EA` only;
- `ParamKey` without `ParamValue` or the reverse;
- `LocationFactor <= 0`, negative rate, waste outside `[0, 1)`, markup percent outside `[0, 1]`.

## 2. Which elements are included

An element is **included** unless:
- `IsDemolished` is true, or
- `OptionKind == Secondary`.

Excluded elements don't count toward coverage, GFA or totals. (Option comparison in the backlog will price each option set separately.)

## 3. Rule matching

For an included element, candidate rules are those where `Category` matches exactly and every non-null condition matches:
- `TypeNameEquals`: `string.Equals(trimmed, OrdinalIgnoreCase)`
- `TypeNameContains` / `FamilyNameContains`: `Contains(…, OrdinalIgnoreCase)`
- `ParamKey`/`ParamValue`: element `Params` has the key and the value equals case-insensitively

Pick the winner by, in order:
1. highest `Priority`;
2. most non-null conditions (a key/value pair counts as one);
3. lowest `Id`.

No candidate → the element is **unpriced**.

Priority bands (convention, enforced by the API, not the engine):

| Band | Used for |
|---|---|
| 1000 | Exact type assignments made by users in the dashboard (`TypeNameEquals`) |
| 100 | Keyword rules (`TypeNameContains` / `FamilyNameContains`) |
| 50 | Parameter rules (e.g. wall `Function = Exterior`) |
| 10 | Category fallbacks (no conditions) |

## 4. Quantities

| Source | Quantity | Unit |
|---|---|---|
| Area | `Q.AreaSf` | SF |
| Volume | `Q.VolumeCf / 27` | CY |
| Length | `Q.LengthLf` | LF |
| Count | `Q.Count` | EA |

Quantities convert to `decimal` via `(decimal)value` before any money math. A matched element with quantity `0` is priced at `$0`, counts as priced, and adds a warning: `"{n} {category} elements have zero {source}"` (one warning per category and source).

## 5. Pricing

Per element (`ElementPricer.Price(element, ctx) → PricedElement`):

```
cost_unrounded = qty × (1 + waste) × rate × locationFactor
```

`PricedElement(Key, ElementId, CostItemCode?, Quantity decimal, CostUnrounded decimal)`. Cache these per element key; re-price an element only when it changes or when the context changes.

Allowances: every `GSF` item applies once per estimate:

```
cost_unrounded = GFA × (1 + waste) × rate × locationFactor
```

## 6. Aggregation

`EstimateAggregator.Aggregate(IEnumerable<PricedElement>, includedElements, ctx) → EstimateCore` (everything in `EstimateDto` except `ProjectId`, `Revision`, `ComputedAt`, `LastChange`, which the API adds).

1. **GFA** = override if set, else Σ `AreaSf` of included `OST_Floors` elements.
2. **Lines**: group priced elements by `CostItemCode`. `Quantity` = Σ qty, rounded to 2. `Total` = round(Σ `CostUnrounded`, 2). `UnitRate` = round(rate × locationFactor, 2). Add one line per allowance item (`IsAllowance = true`, `ElementIds` empty, `Quantity` = GFA rounded to 2). Skip allowance lines when GFA = 0.
3. **Divisions**: a line's division code = first 3 characters of the item's `Uniformat` (`"B2010"` → `"B20"`). Division total = Σ rounded line totals. Divisions sorted by code; lines inside by `Total` descending, then code.
4. **Direct cost** = Σ division totals.
5. **Markups**, sorted by `SortOrder`, **compounding**: `amount = round(runningSubtotal × percent, 2)`, `runningSubtotal += amount`.
6. **Total** = direct + Σ markup amounts.
7. **CostPerSf** = round(total / GFA, 2), or null when GFA = 0.
8. **Variance** = total − budget, or null without a budget.
9. **TopDrivers** = top 5 non-allowance lines by `Total` (ties: code ascending).
10. **Unpriced**: group by `(Category, FamilyName, TypeName)`, sorted by count descending.
11. **PricedCoverage** = priced included elements / included elements (1.0 when there are none).

Rounding everywhere: `Math.Round(x, 2, MidpointRounding.AwayFromZero)`. Note: `UnitRate × Quantity × (1 + waste)` may differ from `Total` by a few cents; `Total` is authoritative.

## 7. Division names (UniFormat II, level 2)

| Code | Name | Code | Name |
|---|---|---|---|
| A10 | Foundations | C30 | Interior Finishes |
| A20 | Basement Construction | D10 | Conveying |
| B10 | Superstructure | D20 | Plumbing |
| B20 | Exterior Enclosure | D30 | HVAC |
| B30 | Roofing | D40 | Fire Protection |
| C10 | Interior Construction | D50 | Electrical |
| C20 | Stairs | E10 | Equipment |
| F10 | Special Construction | G10 | Site Preparation |

Unknown codes display as the code itself.

## 8. Worked examples (these are the tests)

**E1: Line total.** Wall `Ext - CMU 8in`, `AreaSf = 1000`. Rule → `B2010.20` CMU wall, `$28.50/SF`, waste 5%. Location factor `0.95`.
`1000 × 1.05 × 28.50 × 0.95 = 28,428.75`. `UnitRate = 27.08` (28.50 × 0.95 = 27.075 → 27.08).

**E2: Volume conversion.** Structural column, `VolumeCf = 2700`. Rule → `B1010.30` concrete column, `$1,150/CY`, waste 3%. Location `1.00`.
`2700 / 27 = 100 CY`; `100 × 1.03 × 1150 = 118,450.00`.

**E3: Compounding markups.** Direct cost `100,000.00`; markups General Conditions 8%, OH&P 10%, Contingency 10%, Escalation 3%:
GC `8,000.00` → 108,000.00; OH&P `10,800.00` → 118,800.00; Contingency `11,880.00` → 130,680.00; Escalation `3,920.40` → **total 134,600.40**.

**E4: Rule priority.** Wall type `Ext - Brick on CMU`, `Params.Function = Exterior`. Rules: R1 contains `Brick` (100), R2 contains `CMU` (100), R3 `Function = Exterior` (50). R1 and R2 tie on priority and specificity → lowest Id wins → **R1** (brick veneer on backup). Add R4 `TypeNameEquals = "Ext - Brick on CMU"` (1000) → **R4**.

**E5: Unpriced.** Wall `SIP Panel 6in`, no `Function` param, no matching keyword, no wall fallback → unpriced, listed once with `Count = n`. Coverage for 9 priced + 1 unpriced = `0.9`.

**E6: Exclusions.** A demolished floor and a floor in a secondary option are not priced, not in GFA, not in coverage.

**E7: Rounding.** `AreaSf = 333.333`, rate `$10.00`, waste 0, location 1 → `3,333.33`. Quantity shown `333.33`.

**E8: Allowance.** GFA `44,000 SF`, `D30.ALW` HVAC allowance `$32.00/GSF`, location `0.92` → `44,000 × 32 × 0.92 = 1,295,360.00`.

**E9: Zero quantity.** A wall matched by a rule with `AreaSf = 0` → priced at 0, counted as priced, warning `"1 OST_Walls elements have zero Area"`.

**E10: Validation.** A rule with `Quantity = Area` pointing to an `EA` item → `PricingConfigException` naming the rule id and both units.

## 9. Performance

20,000 elements, 40 rules: full price + aggregate < 50 ms; re-price 50 changed elements + aggregate < 10 ms (Release build, dev laptop). Precompute rule lists per category, pre-sorted so the first match wins; aggregate in a single pass over elements. Both targets are enforced by tests in `EngineBehaviourTests` (Release thresholds; Debug uses 5×/10× looser limits).

## Appendix A: Sample library (SAMPLE, illustrative rates, not from any licensed source)

| Code | UniFormat | Description | Unit | Rate | Waste |
|---|---|---|---|---|---|
| A1010.10 | A1010 | Spread footings, cast-in-place | CY | 650.00 | 0.03 |
| A1030.10 | A1030 | Slab on grade, 5" | SF | 9.50 | 0.03 |
| B1010.10 | B1010 | Elevated concrete slab | SF | 22.00 | 0.03 |
| B1010.30 | B1010 | Concrete column | CY | 1150.00 | 0.03 |
| B1010.40 | B1010 | Steel column, wide flange | LF | 185.00 | 0.02 |
| B1010.50 | B1010 | Steel beam, wide flange | LF | 165.00 | 0.02 |
| B1010.60 | B1010 | Concrete beam | CY | 1050.00 | 0.03 |
| B2010.10 | B2010 | Exterior wall, cast-in-place concrete | SF | 45.00 | 0.03 |
| B2010.20 | B2010 | Exterior wall, CMU | SF | 28.50 | 0.05 |
| B2010.30 | B2010 | Exterior wall, brick veneer on backup | SF | 38.00 | 0.05 |
| B2010.40 | B2010 | Exterior wall, metal panel on studs | SF | 42.00 | 0.05 |
| B2010.90 | B2010 | Exterior wall, generic | SF | 35.00 | 0.05 |
| B2020.10 | B2020 | Window, fixed/operable, average | EA | 1250.00 | 0 |
| B2020.20 | B2020 | Curtain wall, aluminum and glass | SF | 95.00 | 0.02 |
| B2020.30 | B2020 | Storefront window | EA | 3800.00 | 0 |
| B2030.10 | B2030 | Exterior door, storefront | EA | 5200.00 | 0 |
| B3010.10 | B3010 | Roof, membrane (TPO/EPDM) | SF | 16.00 | 0.05 |
| B3010.20 | B3010 | Roof, standing seam metal | SF | 21.00 | 0.05 |
| B3010.90 | B3010 | Roof, generic | SF | 15.00 | 0.05 |
| C1010.10 | C1010 | Partition, gypsum on metal studs | SF | 14.00 | 0.08 |
| C1010.20 | C1010 | Partition, CMU | SF | 24.00 | 0.05 |
| C1010.90 | C1010 | Partition, generic | SF | 12.00 | 0.08 |
| C1020.10 | C1020 | Interior door, single | EA | 1850.00 | 0 |
| C1020.20 | C1020 | Interior door, double | EA | 3400.00 | 0 |
| C2010.10 | C2010 | Stair, per flight | EA | 14500.00 | 0 |
| C2010.20 | C2010 | Railing | LF | 185.00 | 0 |
| C3030.10 | C3030 | Ceiling, acoustic tile | SF | 7.50 | 0.08 |
| C3030.20 | C3030 | Ceiling, gypsum board | SF | 11.00 | 0.08 |
| C3030.90 | C3030 | Ceiling, generic | SF | 8.00 | 0.08 |
| D20.ALW | D2000 | Plumbing allowance | GSF | 14.00 | 0 |
| D30.ALW | D3000 | HVAC allowance | GSF | 32.00 | 0 |
| D40.ALW | D4000 | Fire protection allowance | GSF | 5.00 | 0 |
| D50.ALW | D5000 | Electrical allowance | GSF | 28.00 | 0 |

## Appendix B: Sample rules

| Id | Category | Condition | → Code | Quantity | Priority |
|---|---|---|---|---|---|
| 1 | OST_Walls | `ParamKey=WallKind`, `ParamValue=Curtain` | B2020.20 | Area | 100 |
| 2 | OST_Walls | type contains `CMU` and `Function=Interior` (two conditions) | C1010.20 | Area | 100 |
| 3 | OST_Walls | type contains `Brick` | B2010.30 | Area | 100 |
| 4 | OST_Walls | type contains `CMU` | B2010.20 | Area | 100 |
| 5 | OST_Walls | type contains `Metal Panel` | B2010.40 | Area | 100 |
| 6 | OST_Walls | type contains `Concrete` | B2010.10 | Area | 100 |
| 7 | OST_Walls | type contains `Stud` | C1010.10 | Area | 100 |
| 8 | OST_Walls | `Function=Exterior` | B2010.90 | Area | 50 |
| 9 | OST_Walls | `Function=Interior` | C1010.90 | Area | 50 |
| 10 | OST_Floors | type contains `Slab on Grade` | A1030.10 | Area | 100 |
| 11 | OST_Floors | (fallback) | B1010.10 | Area | 10 |
| 12 | OST_Roofs | type contains `Metal` | B3010.20 | Area | 100 |
| 13 | OST_Roofs | type contains `TPO` | B3010.10 | Area | 100 |
| 14 | OST_Roofs | (fallback) | B3010.90 | Area | 10 |
| 15 | OST_Ceilings | type contains `ACT` | C3030.10 | Area | 100 |
| 16 | OST_Ceilings | type contains `GWB` | C3030.20 | Area | 100 |
| 17 | OST_Ceilings | (fallback) | C3030.90 | Area | 10 |
| 18 | OST_Doors | type contains `Storefront` | B2030.10 | Count | 100 |
| 19 | OST_Doors | type contains `Double` | C1020.20 | Count | 100 |
| 20 | OST_Doors | (fallback) | C1020.10 | Count | 10 |
| 21 | OST_Windows | type contains `Storefront` | B2020.30 | Count | 100 |
| 22 | OST_Windows | (fallback) | B2020.10 | Count | 10 |
| 23 | OST_StructuralColumns | family contains `Concrete` | B1010.30 | Volume | 100 |
| 24 | OST_StructuralColumns | family contains `Steel` | B1010.40 | Length | 100 |
| 25 | OST_StructuralFraming | family contains `Concrete` | B1010.60 | Volume | 100 |
| 26 | OST_StructuralFraming | family contains `Steel` | B1010.50 | Length | 100 |
| 27 | OST_StructuralFoundation | (fallback) | A1010.10 | Volume | 10 |
| 28 | OST_Stairs | (fallback) | C2010.10 | Count | 10 |
| 29 | OST_StairsRailing | (fallback) | C2010.20 | Length | 10 |

Rule 2 needs both conditions, so a `MappingRule` needs `TypeNameContains = "CMU"` plus `ParamKey/Value = Function/Interior`. It beats rule 4 on specificity for interior CMU walls. Rule order matters for ties: `Brick` (3) comes before `CMU` (4) so "Brick on CMU" is priced as brick veneer on backup, and `Metal Panel` (5) before `Stud` (7) so "Metal Panel on Stud" is priced as metal panel. Walls have **no** category fallback on purpose, so walls with neither a keyword nor a `Function` show as unpriced.

Default markups: General Conditions 8%, Contractor OH&P 10%, Design Contingency 10%, Escalation 3% (in that order).
