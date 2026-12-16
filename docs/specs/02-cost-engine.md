# Spec 02: Cost engine

`src/CostLive.Engine`. A pure library: no I/O, no clock, no randomness, no logging. Deterministic for identical input. Depends only on `CostLive.Contracts`.

## 1. Inputs

```csharp
public enum CostUnit { SF, CY, LF, EA, GSF }          // GSF = priced on gross floor area (allowances)
public enum QuantitySource { Area, Volume, Length, Count }
public enum RoomFinish { Floor, Wall, Ceiling, Base }  // finish rules (§10.2)

public sealed record CostItem(
    string Code,            // e.g. "B2010.20"
    string Uniformat,       // e.g. "B2010" (UniFormat II level 3)
    string Description,
    CostUnit Unit,
    decimal Rate,           // $ per unit, national base
    decimal WasteFactor = 0m,       // 0.05 = 5%
    decimal? CarbonFactor = null);  // kgCO2e (A1–A3) per Unit, §12; null = unknown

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
    string? ParamValue = null,       // case-insensitive equality
    string? MaterialContains = null, // layer rules: layer material; finish rules: finish text (§10)
    string? LayerFunction = null,    // layer rules only: LayerFunctions name
    RoomFinish? RoomFinish = null);  // finish rules only

public sealed record Markup(string Name, decimal Percent, int SortOrder);   // 0.08 = 8%

public sealed record PricingContext(
    IReadOnlyList<CostItem> Items,
    IReadOnlyList<MappingRule> Rules,
    decimal LocationFactor,          // 1.00 = national average
    IReadOnlyList<Markup> Markups,
    decimal? Budget,
    double? GrossFloorAreaOverrideSf,
    bool IsSampleData,
    DesignStage Stage = DesignStage.SchematicDesign,   // §13
    decimal BudgetNearPercent = 0.03m,                 // §13
    DateOnly? CostIndexDate = null,                    // §17: the pinned library version's index date
    Escalation? Escalation = null,                     // §17: project midpoint + annual rate
    string? LibraryName = null);                       // passed through to EstimateDto.LibraryName

public sealed record Escalation(DateOnly MidpointDate, decimal AnnualRate,
    decimal? KnownFactor = null, DateOnly? KnownThrough = null);   // §17; market basis (LP4)
```

A rule's **kind** follows from its fields:

| Kind | `RoomFinish` | `MaterialContains` | Prices |
|---|---|---|---|
| Type rule | null | null | the whole element (§3–5) |
| Layer rule | null | set | one compound-structure layer (§10.1) |
| Finish rule | set | optional | one room finish (§10.2) |

Element conditions (type, family, param) apply to every kind; specificity counts `MaterialContains` and `LayerFunction` as conditions too.

`PricingContext.Validate()` throws `PricingConfigException` listing every problem:
- duplicate `CostItem.Code`;
- a rule pointing to a missing code, or to a `GSF` item;
- rule unit mismatch: `Area→SF`, `Volume→CY`, `Length→LF`, `Count→EA` only;
- `ParamKey` without `ParamValue` or the reverse;
- `LocationFactor <= 0`, negative rate, waste outside `[0, 1)`, markup percent outside `[0, 1]`;
- negative carbon factor; `BudgetNearPercent` outside `[0, 1)`; `Escalation.AnnualRate` outside `[0, 1)`; a computed escalation above 100%;
- layer rules: category not in `OST_Walls`, `OST_Floors`, `OST_Roofs`, `OST_Ceilings`; quantity other than `Area`/`Volume`; unknown `LayerFunction`;
- `LayerFunction` without `MaterialContains`;
- finish rules: category not `OST_Rooms`, a `LayerFunction`, or a quantity other than `Area` (floor, wall, ceiling) / `Length` (base);
- type or layer rules on `OST_Rooms`, `OST_Areas` or `OST_Mass` (rooms are priced only by finish rules, areas and masses never).

## 2. Which elements are included

An element is **included** in the main estimate unless:
- `IsDemolished` is true, or
- `OptionKind == Secondary`.

Excluded elements don't count toward coverage, GFA or totals. Demolished elements are not priced at all; secondary-option elements are priced so the option comparison (§14) can use them, but they never reach the main estimate.

Each element has a **role** by category: `OST_Rooms` → room (§10.2), `OST_Areas` → area (§11), `OST_Mass` → mass (M19), everything else → building element. Rooms, areas and masses are never "unpriced" and don't count in `ElementCount` or `PricedCoverage`.

A **mass** (Rhino, spec 11 §6) contributes nothing: no lines, no GFA (its `AreaSf` is informational), no design-option element, no heatmap colour. The connector sends it together with derived elements (`Mass slab` floors, `Mass facade` walls, `Mass glazing` curtain panels, `Mass roof` roofs), which are ordinary building elements priced by the appendix B `Mass *` rules; the derived floors define GFA through §11 step 3.

**E24: Mass (spec 11 R1).** Mass `AreaSf` 18,000 + 3 `Mass slab` floors × 6,000, `Mass facade` 7,488 (`Function = Exterior`), `Mass glazing` 4,992, `Mass roof` 6,000; sample library, location 1.00, no markups: GFA **18,000**, `ElementCount = 6`, coverage 1.0, nothing unpriced. B1010.10 `18,000 × 1.03 × 22.00 = 407,880.00`; B2010.90 `7,488 × 1.05 × 35.00 = 275,184.00`; B2020.20 `4,992 × 1.02 × 95.00 = 483,724.80`; B3010.10 `6,000 × 1.05 × 16.00 = 100,800.00`; allowances `74.00 × 18,000 = 1,332,000.00` → direct **2,599,588.80**. The mass alone: GFA 0, no lines, nothing unpriced. Tests: `RhinoMassTests`.

## 3. Rule matching

For an included building element, candidate **type rules** are those where `Category` matches exactly and every non-null condition matches:
- `TypeNameEquals`: `string.Equals(trimmed, OrdinalIgnoreCase)`
- `TypeNameContains` / `FamilyNameContains`: `Contains(…, OrdinalIgnoreCase)`
- `ParamKey`/`ParamValue`: element `Params` has the key and the value equals case-insensitively

Pick the winner by, in order:
1. highest `Priority`;
2. most non-null conditions (a key/value pair counts as one);
3. lowest `Id`.

The same order picks the winning layer rule per layer (§10.1) and finish rule per finish (§10.2). No candidate (and no assembly, §10.1) → the element is **unpriced**.

Priority bands (convention, enforced by the API, not the engine):

| Band | Used for |
|---|---|
| 1000 | Exact type assignments made by users in the dashboard (`TypeNameEquals`) |
| 100 | Keyword rules (`TypeNameContains` / `FamilyNameContains`), layer and finish rules |
| 50 | Parameter rules (e.g. wall `Function = Exterior`) |
| 10 | Category fallbacks (no conditions) |

## 4. Quantities

| Source | Quantity | Unit |
|---|---|---|
| Area | `Q.AreaSf` | SF |
| Volume | `Q.VolumeCf / 27` | CY |
| Length | `Q.LengthLf` | LF |
| Count | `Q.Count` | EA |

Layer lines use the layer's `AreaSf` / `VolumeCf` instead (§10.1); room lines use §10.2.

Quantities convert to `decimal` via `(decimal)value` before any money math. A matched element with quantity `0` is priced at `$0`, counts as priced, and adds a warning: `"{n} {category} elements have zero {source}"` (one count per element, category and source, however many of its lines are zero).

## 5. Pricing

Per element (`ElementPricer.Price(element) → PricedElement`), each priced line is:

```
cost = qty × (1 + waste) × rate × locationFactor
```

`PricedElement(Element, Role, IsIncluded, Lines, MissingFinishes)` with one `PricedLine(Item, Rule, Source, Quantity, Cost, CarbonKgCo2e)` per line: one line for a type rule, one per priced layer for an assembly, one per priced finish for a room. Per-line `Quantity`, `Cost` and carbon are fixed at **10 decimals** (`Math.Round(x, 10, AwayFromZero)`) before they are summed, so sums are exact and order-independent (§16). Cache priced elements per key; re-price an element only when it changes or when the context changes.

Allowances: every `GSF` item applies once per estimate:

```
cost = GFA × (1 + waste) × rate × locationFactor
```

## 6. Aggregation

`EstimateAggregator.Aggregate(IEnumerable<PricedElement>, pricer) → EstimateCore` (everything in `EstimateDto` except `ProjectId`, `Revision`, `ComputedAt`, `LastChange`, which the API adds). It is a thin wrapper over `EstimateAccumulator` (§16).

1. **GFA**: §11.
2. **Lines**: group priced lines of included elements by `CostItemCode`. `Quantity` = Σ qty, rounded to 2. `Total` = round(Σ cost, 2). `UnitRate` = round(rate × locationFactor, 2). `ElementIds` = distinct element ids, ascending; `ElementCount` = their count (an element with two layers of the same item counts once). `Source` = §12. Add one line per allowance item (`IsAllowance = true`, `Source = Allowance`, `ElementIds` empty, `Quantity` = GFA rounded to 2). Skip allowance lines when GFA = 0.
3. **Divisions**: a line's division code = first 3 characters of the item's `Uniformat` (`"B2010"` → `"B20"`). Division total = Σ rounded line totals. Divisions sorted by code; lines inside by `Total` descending, then code.
4. **Direct cost** = Σ division totals.
5. **Markups** (`PricingContext.EffectiveMarkups`, §17), sorted by `SortOrder`, **compounding**: `amount = round(runningSubtotal × percent, 2)`, `runningSubtotal += amount`.
6. **Total** = direct + Σ markup amounts.
7. **CostPerSf** = round(total / GFA, 2), or null when GFA = 0.
8. **Variance** = total − budget, or null without a budget.
9. **TopDrivers** = top 5 non-allowance lines by `Total` (ties: code ascending).
10. **Unpriced**: group building elements by `(Category, FamilyName, TypeName)`, sorted by count descending (then category, family, type); `ElementIds` ascending; `Suggestions` per §15.
11. **PricedCoverage** = priced included building elements / included building elements (1.0 when there are none).
12. **Warnings** (max 20): zero-quantity warnings (§4) sorted by category and source, then room finish warnings (§10.2).
13. **Range** and **BudgetStatus**: §13. **Carbon**: §12. **OptionSets**: §14.

Rounding everywhere: `Math.Round(x, 2, MidpointRounding.AwayFromZero)`. Note: `UnitRate × Quantity × (1 + waste)` may differ from `Total` by a few cents; `Total` is authoritative.

## 7. Division names (UniFormat II, level 2)

| Code | Name | Code | Name |
|---|---|---|---|
| A10 | Foundations | D10 | Conveying |
| A20 | Basement Construction | D20 | Plumbing |
| B10 | Superstructure | D30 | HVAC |
| B20 | Exterior Enclosure | D40 | Fire Protection |
| B30 | Roofing | D50 | Electrical |
| C10 | Interior Construction | E10 | Equipment |
| C20 | Stairs | E20 | Furnishings |
| C30 | Interior Finishes | F10 | Special Construction |
| G10 | Site Preparation | G20 | Site Improvements |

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

Worked examples E11–E22 for §10–16 are at the end of each section; all use the sample library at location `1.00` without markups unless stated. They are the tests in `EstimateDepthTests`.

## 9. Performance

20,000 elements, 79 rules: full price + aggregate < 50 ms; re-price 50 changed elements and rebuild the estimate incrementally (§16) < 10 ms; 200,000 elements: a 100-element delta (remove old, add re-priced, build) < 50 ms (Release build, dev laptop). Precompute rule lists per category and kind, pre-sorted so the first match wins. All three targets are enforced by tests in `EngineBehaviourTests` (Release thresholds; Debug uses 5×/10× looser limits; when `CI=true`, as on GitHub Actions, limits are 3× looser because shared runners measured 56–76 ms against the 50 ms target).

## 10. Assemblies and room finishes

### 10.1 Assembly (layer) pricing

Walls, floors, roofs and ceilings with `Layers` (spec 01 §7.1) can be priced layer by layer. For each layer:
- no `Material` → skipped;
- the winning **layer rule** (§3 order) is a rule of the element's category whose `MaterialContains` is contained in the layer material (case-insensitive), whose `LayerFunction` (if set) equals the layer function, and whose element conditions match the element;
- quantity = layer `AreaSf` (Area) or layer `VolumeCf / 27` (Volume).

The element is priced as the **sum of its layer lines** (`Source = Assembly`) when at least one non-membrane layer with a material exists and **every non-membrane layer with a material matches a layer rule**. Membranes are priced when a rule matches and skipped otherwise. In every other case the element falls back to the type rules (§3) as before, so a single unknown material never loses the whole wall; the fallback may still leave the element unpriced.

Layer rules live in the existing `mapping_rules` table (new nullable columns `material_contains`, `layer_function`, `room_finish`; spec 03): one table keeps one priority/tie-break space, one rule API and one audit trail, and the engine already sorts and filters per category.

Sample layer rules (appendix B, ids 30–52) are function-specific where a material is used inside and outside (`Function = Exterior` → B2010 items, `Interior` → C1010 items). Assemblies price materials; applied finishes come from rooms (§10.2), so a sample floor assembly has no finish layer and a partition's gypsum is priced as board, not paint.

**E11: Compound wall.** `Ext - Brick on CMU`, `Function = Exterior`, `AreaSf = 1000`, layers `Masonry - Brick` (Finish1, 0.3 ft), `Air Barrier - Fluid Applied` (Membrane), `Insulation - Rigid Polyiso` (Insulation, 0.1667 ft), `Masonry - Concrete Masonry Units` (Structure, 0.6667 ft):
brick B2010.31 `1000 × 1.05 × 20.00 = 21,000.00`; air barrier B2010.61 `2,362.50`; rigid B2010.51 `3,937.50`; CMU backup B2010.21 `14,700.00` → **42,000.00**, four `Assembly` lines, coverage 1.0.

**E12: Fallback.** The E11 wall plus a `Stone - Limestone` layer (no rule) → type rule 3 → B2010.30 `1000 × 1.05 × 38.00 = 39,900.00`, `Source = Type`. The E11 wall plus an unmatched `Building Wrap` membrane → still 42,000.00. A wall whose only material layer is a membrane → type rule (39,900.00).

**E13: Volume layers.** `Concrete Slab 8in`, 10,000 SF, `Concrete - Cast-in-Place Concrete` 0.675 ft → 6,750 CF = **250 CY** × 1.03 × 875.00 = **225,312.50** (B1010.11). `Slab on Grade 5in`, 2,700 SF, concrete 0.5 ft → 50 CY × 1.03 × 600.00 = **30,900.00** (rule 44 beats 45 on specificity: it also needs the type name), plus its vapor retarder membrane `2,700 × 1.05 × 0.85 = 2,409.75`.

### 10.2 Room finishes

Rooms (`OST_Rooms`) are priced only by **finish rules**. For each of the four finish parameters that is present and non-empty (trimmed): `FloorFinish`, `WallFinish`, `CeilingFinish`, `BaseFinish`, the winning finish rule has `RoomFinish` = that finish and `MaterialContains` contained in the value (null matches any value). Quantities:

| Finish | Quantity | Unit |
|---|---|---|
| Floor, Ceiling | room `AreaSf` | SF |
| Wall | `LengthLf` (perimeter) × `Params.HeightFt` | SF |
| Base | `LengthLf` (perimeter) | LF |

Lines carry `Source = Room`. A room is never unpriced. A finish value without a rule adds a warning per distinct finish and value: `"{n} rooms have {finish} finish \"{value}\" with no finish rule"` (`"1 room has …"` for one). A room without `HeightFt` prices its wall finish at 0 SF (zero-quantity warning `OST_Rooms … Area`).

No double counting: sample finish rules cover applied finishes only (flooring, paint, wall tile, base, painted exposed ceilings). Modeled ceilings (`OST_Ceilings`) and wall/floor assemblies are priced as elements; a room ceiling finish such as `ACT 2x2` has no sample rule (it warns) because the ceiling element already prices it.

**E14: Room.** `AreaSf = 1000`, `LengthLf = 130`, `HeightFt = 9.5`, finishes floor `Carpet Tile`, wall `Paint`, base `Rubber Base`, ceiling `ACT 2x2`:
floor C3020.10 `1000 × 1.05 × 6.50 = 6,825.00`; wall C3010.10 `130 × 9.5 = 1,235 SF × 1.60 = 1,976.00`; base C3020.50 `130 × 1.05 × 4.25 = 580.125 → 580.13`; direct **9,381.13**; warning `1 room has ceiling finish "ACT 2x2" with no finish rule`; `ElementCount = 0`, coverage 1.0, nothing unpriced.

## 11. Gross floor area

1. `GrossFloorAreaOverrideSf` when set;
2. else, when at least one included `OST_Areas` element has `Params.AreaScheme` containing `Gross` (case-insensitive): Σ `AreaSf` of those areas;
3. else Σ `AreaSf` of included `OST_Floors` elements.

Other area schemes (rentable, usable) are ignored. Areas are never priced and never unpriced. `OST_Mass` elements never count toward GFA (their derived floors do, step 3).

**E15: GFA.** Floors 2 × 11,000; areas `Gross Building` 10,500 + 10,600 and `Rentable` 9,000 → GFA **21,100** (floors alone: 22,000; override 25,000 → 25,000). `ElementCount = 2`.

## 12. Line sources and embodied carbon

`LineDto.Source`: `Type` (type rule), `Assembly` (layer rules), `Room` (finish rules), `Allowance`. A line whose item is reached through several kinds reports the source with the most contributions (ties: Type, Assembly, Room).

Embodied carbon (A1–A3, kgCO2e) per priced line:

```
carbon = qty × (1 + waste) × CarbonFactor          // no location factor
```

- `LineDto.CarbonKgCo2e` = round(Σ line carbon, 2), null when the item has no factor. Allowances use GFA as the quantity; the sample allowances have no factor.
- `DivisionDto.CarbonKgCo2e` = Σ non-null line carbon, null when none.
- `EstimateDto.Carbon` = `CarbonDto(TotalKgCo2e = Σ division carbon, KgCo2ePerSf = round(total / GFA, 2) or null, IsSampleData)`; null when no line has carbon.

Sample carbon factors are labelled **SAMPLE**: illustrative orders of magnitude, not from any licensed or published EPD database. MEP allowances carry none, so sample totals exclude MEP.

**E16: Carbon.** The E11 wall with a 1,000 SF GFA override: brick `1000 × 1.05 × 5.0 = 5,250.00`, air barrier `420.00`, rigid `1,890.00`, CMU `7,875.00` → B20 **15,435.00 kg**, `KgCo2ePerSf = 15.44`; the D30 allowance division has null carbon.

## 13. Cost range by design stage, budget status

AACE-style accuracy bands by `PricingContext.Stage` (project `design_stage`, default `SchematicDesign`; `Concept` when the first model connects from Rhino, spec 04 §3):

| Stage | Low | High |
|---|---|---|
| Concept | −20% | +30% |
| SchematicDesign | −15% | +20% |
| DesignDevelopment | −10% | +15% |
| ConstructionDocuments | −5% | +10% |

```
uncovered   = round((decimal)(1 − PricedCoverage), 4)
HighPercent = stageHigh + uncovered            // unpriced elements only add upside
Low  = round(Total × (1 + stageLow), 2)
High = round(Total × (1 + HighPercent), 2)
```

`EstimateDto.Range = CostRangeDto(Stage, Low, High, LowPercent = stageLow, HighPercent)`; percents are fractions.

`BudgetStatus`: `None` without a budget; `Over` when Total > Budget; `Near` when Budget − Total ≤ Budget × `BudgetNearPercent` (project `budget_near_percent`, default 0.03); else `Under`. The API turns status changes into `BudgetAlert` events (spec 04 §4).

**E17: Range.** Total 1,000,000.00: Concept 800,000.00 / 1,300,000.00; SD 850,000.00 / 1,200,000.00; SD at coverage 0.9 → HighPercent 0.30, High 1,300,000.00; DD 900,000.00 / 1,150,000.00; CD at coverage 0.75 → 950,000.00 / 1,350,000.00 (HighPercent 0.35). E5's model at location 1.00 with the default markups: direct 13,608.00, total 18,316.42, SD range **15,568.96 – 23,811.35**.

**E18: Budget status.** Budget 1,000,000.00, near 3%: total 969,999.99 → Under; 970,000.00 → Near; 1,000,000.00 → Near; 1,000,000.01 → Over; no budget → None.

## 14. Design option sets

Elements with a `DesignOption` are grouped by `DesignOptionSet` (null → `"Design Options"`) and option name. The primary option is the one whose elements have `OptionKind = Primary`; primary elements are part of the main estimate, secondary ones are priced but excluded (§2). For each set (sorted by name) and option (primary first, then by name):

```
optionDivision[d] = Σ over the option's cost items in d of round(Σ item cost, 2)
delta[d]          = optionDivision[d] − primaryDivision[d]          (non-zero deltas listed, by code)
optionDirect      = DirectCost + Σ delta[d]
optionTotal       = optionDirect + compounding markups (§6 step 5)  (the primary option's total = TotalCost)
DeltaVsPrimary    = optionTotal − TotalCost
```

GFA and allowances are held at the main estimate's values. `OptionDto.ElementCount` = the option's non-demolished elements. `EstimateDto.OptionSets` is empty when the model has no options.

**E19: Options.** Set `East Facade`: primary `Brick` = `Ext - Brick on CMU` 1,000 SF (type rule, 39,900.00); secondary `Metal Panel` = `Ext - Metal Panel on Stud` 1,000 SF (`1000 × 1.05 × 42.00 = 44,100.00`). With the default markups: main direct 39,900.00, total **53,705.56** (`Metal Panel` excluded, `ElementCount = 1`); `Brick` total 53,705.56, delta 0, no division deltas; `Metal Panel` B20 delta **+4,200.00**, total **59,358.78**, `DeltaVsPrimary = 5,653.22`.

## 15. Auto-mapping suggestions

`MappingSuggester` proposes up to 3 cost items for each unpriced type, best first. Deterministic and local: no model, no network.

1. **Tokens**: lower-case runs of letters/digits; drop tokens shorter than 2 or containing a digit (dimensions like `6in`, `36x84`); map synonyms (`gwb/gyp/drywall → gypsum`, `act → acoustic`, `conc → concrete`, `alum → aluminum`, `mtl → metal`, `wc → toilet`, `lav → lavatory`, `glazing/glazed → glass`, `bike → bicycle`); strip a plural `s` from tokens longer than 3 (not `ss`); drop stop words (`basic, ext, int, exterior, interior, type, family, generic, default, standard, std, and, on, of, with, in, the, to, for, new, copy, system`).
2. **Element tokens**: name tokens N = tokens of `"{FamilyName} {TypeName}"` minus the category words C:

   | Category | C | Units allowed |
   |---|---|---|
   | Walls | wall, partition | SF |
   | Floors | floor, slab | SF, CY |
   | Roofs | roof | SF, CY |
   | Ceilings | ceiling | SF |
   | Doors / Windows | door / window | EA |
   | Structural columns / framing | column / beam | CY, LF |
   | Structural foundations | footing, foundation | CY |
   | Stairs / Railings | stair / railing | EA / LF |
   | Curtain panels / mullions | curtain, panel / mullion | SF / LF |
   | Casework / Plumbing / Specialty equipment / Generic models | casework, cabinet / plumbing, fixture / equipment / none | EA |
   | Toposolid | site, grading | SF, CY |

   Other categories get no suggestions. `GSF` items are never suggested.
3. **Score** each item I (tokens of its description) with a unit in the allowed list:
   - the family/type text contains the item code → confidence **0.95**, reason `Type name contains code {code}`;
   - else, with H = N ∩ I and at least one of H or C ∩ I non-empty:
     `confidence = round(0.60 × |H|/|N| + 0.25 × |I ∩ (N ∪ C)|/|I| + 0.15 × [C ∩ I ≠ ∅], 2)` (decimal arithmetic, away from zero; |H|/|N| = 0 when N is empty). Reason: `Matches "a", "b"` (+ ` (wall)` when the category matched) or `Same kind of element (wall), priced per SF`.
4. Keep confidence ≥ 0.10; order by confidence descending, then code; take 3.

Suggestions are computed once per unpriced type per pricing context (cached in the accumulator).

**E20: Suggestions.** Wall `Basic Wall` / `SIP Panel 6in`: N = {sip, panel}. `B2020.29 Curtain wall panel, generic` {curtain, wall, panel}: `0.60 × ½ + 0.25 × ⅔ + 0.15 = 0.6167 → 0.62`; `B2010.40 Exterior wall, metal panel on studs` {wall, metal, panel, stud}: `0.30 + 0.125 + 0.15 = 0.575 → 0.58`; `B2020.21 Curtain wall panel, glazed` → 0.58; result `B2020.29, B2010.40, B2020.21` (ties by code), first reason `Matches "panel" (wall)`. Generic model `Bike Rack` / `5 Bike`: N = {bicycle, rack} → `G2040.10 Site furnishings, bicycle rack` `0.60 + 0.25 × 2/4 = 0.725 → 0.73`, reason `Matches "bicycle", "rack"`.

## 16. Incremental aggregation and heatmap

### 16.1 Incremental aggregation

`EstimateAccumulator` keeps running totals so a delta never re-walks the model:
- per cost item: Σ quantity, Σ cost, Σ carbon, element-id reference counts with a sorted id set, source counts, and the cached `LineDto` (rebuilt only when the line changed);
- per unpriced type: a sorted id set and cached DTO; suggestions cached per type;
- floor area, gross area (and count), element and priced counts, zero-quantity and missing-finish counters;
- per option set and option: element counts and Σ cost per item.

`Add(priced)` and `Remove(priced)` apply exactly opposite changes; because per-line values are fixed at 10 decimals (§5), any sequence of adds and removes equals aggregating the final model from scratch, bit for bit. `Build()` touches only lines, divisions, unpriced groups and options. The API keeps one accumulator per project in `ProjectState` (spec 04 §4): an upsert removes the old priced element and adds the new one; a pricing change rebuilds it.

**E22: Incremental = fresh.** A model with assemblies, type-priced walls, an unpriced wall, a room with an unmatched finish, a gross area and an option set, then 20 resized walls, 8 removed and 1 re-added: `Build()` serializes identically to `EstimateAggregator.Estimate` of the final model; removing everything gives the empty estimate.

### 16.2 Heatmap

`HeatmapBuilder` (spec 01 §7.5, spec 06 §12): values are the direct cost of included, priced building elements (Σ line cost, rounded to cents; rooms, areas, unpriced and secondary elements are left out). Metric `cost` uses the element cost; `costPerSf` divides by the element's `AreaSf` and skips elements without area. Sort by value then element id; with n values, an element's bucket is `⌊firstRank × 5 / n⌋`, where `firstRank` is the index of the first element with the same value, so equal values always share a bucket. Empty buckets are omitted. Colors (cheapest first, ColorBrewer YlOrRd): `#FFFFB2`, `#FECC5C`, `#FD8D3C`, `#F03B20`, `#BD0026`. `From`/`To` are the bucket's lowest and highest values.

**E21: Heatmap.** Values 10, 10, 20, 30, …, 90 for ids 1–10 → five buckets of two: `[1, 2]` (10–10) … `[9, 10]` (80–90). Three equal values → one `#FFFFB2` bucket.

## 17. Escalation to the midpoint of construction (M10)

Rates are current as of the pinned library version's **cost index date** (spec 03 `cost_library_versions`). A project can set a **construction midpoint** and an **annual escalation rate**; the API passes both dates in (`CostIndexDate`, `Escalation`), so the engine still never reads a clock.

```
days    = MidpointDate − CostIndexDate            (≤ 0 → percent 0)
n, d    = days ÷ 365, days mod 365                (whole 365-day years, remaining days)
percent = round((1 + r)ⁿ × (1 + r × d / 365) − 1, 4)     // decimal only: compound per year, linear inside the last part-year
```

**Relation to the Escalation markup.** The default markups end with a fixed `Escalation 3%` (appendix B). When the project has an escalation setting **and** the version has a cost index date, `EffectiveMarkups` replaces the percent of the markup named `Escalation` (case-insensitive, trimmed) with the computed one, keeping its position; a project without such a markup gets one appended last (`SortOrder` = max + 1). Without the setting, the markups apply as configured. The computed markup shows in `EstimateDto.Markups` like any other (its `Percent` is the computed value), so the dashboard, option totals (§14) and exports need nothing extra. Escalating line rates instead was rejected: it would hide escalation inside every unit rate and break "rate × quantity" traceability (architecture R3).

**Market basis (LP4, spec 12 §4).** A project can set `escalation_basis = market`. The API then passes `KnownFactor` and `KnownThrough` in the `Escalation` record: the published index growth from the cost index date to `KnownThrough` (the latest month every index has, capped at the midpoint), so only the remaining months are forecast at the annual rate:

```
percent = round(KnownFactor × (1 + g) − 1, 4)     g = the flat formula above from KnownThrough to the midpoint (0 if ≤ 0), unrounded
```

`KnownFactor` must be > 0. Without it (flat basis, or no index data covering the cost index date) the flat formula applies from the cost index date as before. The engine still reads no clock and no table.

**E23b: Market escalation.** Index date 2026-01-01, midpoint 2028-07-01, rate 4%, `KnownFactor` 1.0250 through 2026-10-01 (639 days left = 1 year + 274 days): `1.0250 × 1.04 × (1 + 0.04 × 274/365) − 1 = 0.0980`. Midpoint 2026-07-01 (before `KnownThrough`, so the API caps `KnownThrough` at the midpoint and passes the growth to it, e.g. 1.0120) → 0.0120.

**E23: Escalation.** Index date 2026-01-01, midpoint 2028-07-01 (912 days = 2 years + 182 days), rate 4%: `1.04² × (1 + 0.04 × 182/365) − 1 = 0.1032`. E3's markups with this escalation: Escalation `0.1032 × 130,680.00 = 13,486.18` → **total 144,166.18**. Midpoint 2027-01-01 at 5% → exactly 0.05. A midpoint on or before the index date → 0. Without a midpoint or without an index date → E3's 134,600.40.

## 18. Structural system comparison (M19)

`StructuralSystems.Compare(priced, pricer)` answers "steel, mass timber, concrete or wood frame, and what does each cost?" for the current model. Pure, like the rest of the engine. Only included elements count (secondary design options are left out).

1. **Structure in the model**: every line whose item's Uniformat starts with `B10` (superstructure: columns, beams, elevated floors, roof structure). Its cost and carbon are summed.
2. **Supported area**: the area of every `OST_Floors` or `OST_Roofs` element with at least one B10 line. Slab on grade (A1030) is not supported area. No supported area → no systems and a message.
3. **Levels**: distinct `Level` of floor elements, used only for cautions (light wood frame above 5, mass timber above 18).
4. **Modelled system**: joist floors (`joist`, `stud`, `lumber` in the item description) make it light wood frame; otherwise the costliest kind among column and beam lines (`CLT`/`mass timber` → mass timber, `glulam`/`timber`/`wood` → mass timber, `steel` → steel, else concrete), then among floor lines.
5. **Each system** (SAMPLE rates below, per SF of supported area, location factor applied):
   `structure = supported area × rate × location factor × calibration`; `foundation delta = (A1010 + A1020 lines) × (factor − 1)`; `direct = model direct − model structure + structure + foundation delta`; the total re-applies the project's markups (§6 step 5). Carbon: model carbon − model structure carbon + area × carbon rate × carbon calibration + foundation carbon × (factor − 1).
6. **Calibration**: `model structure cost ÷ (area × matching system rate × location factor)`, the same for carbon. So the matching system is exactly the model (delta 0) and the others move by their relative rate. No matching system → calibration 1 and the sample rates stand. Reported as `CalibrationFactor`.
7. Systems are returned cheapest first.

| Code | System | Rate $/SF | kgCO2e/SF | Footings | Typical limit |
|---|---|---|---|---|---|
| `SteelComposite` | Steel frame, composite deck (fireproofing included) | 40.00 | 18 | × 1.00 | none |
| `MassTimber` | Mass timber, CLT on glulam (encapsulation included) | 46.00 | 10 | × 0.85 | 18 levels |
| `ConcreteFlatPlate` | Concrete flat plate | 36.00 | 28 | × 1.15 | none |
| `LightWoodFrame` | Light wood frame (Type V) | 18.00 | 5 | × 0.80 | 5 levels |

SAMPLE, illustrative system rates for early decisions, not from any licensed source. Each system carries plain notes (floor depth, spans, fire protection, schedule) shown on the dashboard.

## Appendix A: Sample library (SAMPLE, illustrative rates and carbon factors, not from any licensed source)

| Code | UniFormat | Description | Unit | Rate | Waste | kgCO2e/unit |
|---|---|---|---|---|---|---|
| A1010.10 | A1010 | Spread footings, cast-in-place | CY | 650.00 | 0.03 | 260 |
| A1030.10 | A1030 | Slab on grade, 5" | SF | 9.50 | 0.03 | 4 |
| A1030.11 | A1030 | Slab on grade concrete, cast-in-place | CY | 600.00 | 0.03 | 240 |
| A1030.12 | A1030 | Vapor retarder under slab | SF | 0.85 | 0.05 | 0.15 |
| B1010.10 | B1010 | Elevated concrete slab | SF | 22.00 | 0.03 | 7 |
| B1010.11 | B1010 | Elevated slab concrete, formed and reinforced | CY | 875.00 | 0.03 | 300 |
| B1010.12 | B1010 | Composite floor deck, steel | SF | 5.25 | 0.03 | 3.6 |
| B1010.20 | B1010 | Floor framing, wood I-joists with 3/4 in subfloor | SF | 14.50 | 0.08 | 2.4 |
| B1010.30 | B1010 | Concrete column | CY | 1150.00 | 0.03 | 320 |
| B1010.40 | B1010 | Steel column, wide flange | LF | 185.00 | 0.02 | 30 |
| B1010.45 | B1010 | Wood column, glulam or heavy timber post | LF | 68.00 | 0.05 | 2 |
| B1010.50 | B1010 | Steel beam, wide flange | LF | 165.00 | 0.02 | 28 |
| B1010.55 | B1010 | Wood beam, glulam | LF | 92.00 | 0.05 | 3.5 |
| B1010.60 | B1010 | Concrete beam | CY | 1050.00 | 0.03 | 300 |
| B1020.10 | B1020 | Roof deck, steel | SF | 4.50 | 0.03 | 3.2 |
| B2010.10 | B2010 | Exterior wall, cast-in-place concrete | SF | 45.00 | 0.03 | 18 |
| B2010.11 | B2010 | Cast-in-place concrete wall | CY | 950.00 | 0.03 | 290 |
| B2010.20 | B2010 | Exterior wall, CMU | SF | 28.50 | 0.05 | 9 |
| B2010.21 | B2010 | CMU backup wall, 8 in | SF | 14.00 | 0.05 | 7.5 |
| B2010.30 | B2010 | Exterior wall, brick veneer on backup | SF | 38.00 | 0.05 | 14 |
| B2010.31 | B2010 | Brick veneer, 4 in | SF | 20.00 | 0.05 | 5 |
| B2010.40 | B2010 | Exterior wall, metal panel on studs | SF | 42.00 | 0.05 | 12 |
| B2010.41 | B2010 | Metal panel cladding, insulated | SF | 26.00 | 0.05 | 6.5 |
| B2010.51 | B2010 | Rigid insulation, wall, 2 in | SF | 3.75 | 0.05 | 1.8 |
| B2010.61 | B2010 | Air and vapor barrier, fluid-applied | SF | 2.25 | 0.05 | 0.4 |
| B2010.71 | B2010 | Metal stud framing, exterior wall, 6 in | SF | 6.50 | 0.05 | 1.6 |
| B2010.72 | B2010 | Gypsum board, exterior wall inside face | SF | 3.25 | 0.08 | 0.9 |
| B2010.73 | B2010 | Mineral wool batt insulation, exterior wall | SF | 1.90 | 0.05 | 0.7 |
| B2010.80 | B2010 | Exterior wall, 2x6 wood studs, sheathing, batt insulation, board-and-batten siding | SF | 36.00 | 0.08 | 4.5 |
| B2010.85 | B2010 | Exterior wall, natural stone veneer on backup | SF | 68.00 | 0.08 | 18 |
| B2010.90 | B2010 | Exterior wall, generic | SF | 35.00 | 0.05 |  |
| B2020.10 | B2020 | Window, fixed/operable, average | EA | 1250.00 | 0 | 180 |
| B2020.20 | B2020 | Curtain wall, aluminum and glass | SF | 95.00 | 0.02 | 30 |
| B2020.21 | B2020 | Curtain wall panel, glazed | SF | 52.00 | 0.02 | 22 |
| B2020.22 | B2020 | Curtain wall panel, spandrel | SF | 38.00 | 0.02 | 14 |
| B2020.23 | B2020 | Curtain wall mullion, aluminum | LF | 42.00 | 0.02 | 9 |
| B2020.24 | B2020 | Curtain wall perimeter, anchors and sealant | SF | 14.00 | 0.02 | 1.5 |
| B2020.29 | B2020 | Curtain wall panel, generic | SF | 45.00 | 0.02 |  |
| B2020.30 | B2020 | Storefront window | EA | 3800.00 | 0 | 420 |
| B2020.40 | B2020 | Window, aluminum-clad wood, residential | EA | 1950.00 | 0 | 110 |
| B2020.45 | B2020 | Window, picture, aluminum-clad wood, large | EA | 4200.00 | 0 | 240 |
| B2030.10 | B2030 | Exterior door, storefront | EA | 5200.00 | 0 | 350 |
| B2030.20 | B2030 | Exterior door, wood entry | EA | 6500.00 | 0 | 180 |
| B2030.30 | B2030 | Garage door, insulated sectional | EA | 4800.00 | 0 | 320 |
| B2030.40 | B2030 | Exterior door, sliding glass, multi-panel | EA | 9500.00 | 0 | 410 |
| B3010.10 | B3010 | Roof, membrane (TPO/EPDM) | SF | 16.00 | 0.05 | 6 |
| B3010.11 | B3010 | Roof membrane, TPO | SF | 7.50 | 0.05 | 1.2 |
| B3010.20 | B3010 | Roof, standing seam metal | SF | 21.00 | 0.05 | 9 |
| B3010.21 | B3010 | Roof panels, standing seam metal | SF | 15.00 | 0.05 | 6 |
| B3010.25 | B3010 | Roof, standing seam metal on wood rafters and sheathing | SF | 34.00 | 0.08 | 11 |
| B3010.30 | B3010 | Roof, architectural asphalt shingles on wood trusses | SF | 17.00 | 0.08 | 7 |
| B3010.51 | B3010 | Roof insulation, rigid polyiso | SF | 4.25 | 0.05 | 2 |
| B3010.90 | B3010 | Roof, generic | SF | 15.00 | 0.05 |  |
| C1010.10 | C1010 | Partition, gypsum on metal studs | SF | 14.00 | 0.08 | 3.2 |
| C1010.11 | C1010 | Metal stud framing, partition | SF | 5.00 | 0.05 | 1.2 |
| C1010.12 | C1010 | Gypsum board, partition face | SF | 3.25 | 0.08 | 0.9 |
| C1010.13 | C1010 | Mineral wool batt insulation, partition | SF | 1.75 | 0.05 | 0.6 |
| C1010.20 | C1010 | Partition, CMU | SF | 24.00 | 0.05 | 8 |
| C1010.21 | C1010 | CMU partition, 8 in | SF | 22.00 | 0.05 | 7.5 |
| C1010.30 | C1010 | Partition, gypsum on 2x4 wood studs | SF | 9.50 | 0.08 | 1.5 |
| C1010.90 | C1010 | Partition, generic | SF | 12.00 | 0.08 |  |
| C1020.10 | C1020 | Interior door, single | EA | 1850.00 | 0 | 75 |
| C1020.20 | C1020 | Interior door, double | EA | 3400.00 | 0 | 140 |
| C2010.10 | C2010 | Stair, per flight | EA | 14500.00 | 0 | 2500 |
| C2010.20 | C2010 | Railing | LF | 185.00 | 0 | 12 |
| C3010.10 | C3010 | Paint, walls, two coats | SF | 1.60 | 0 | 0.15 |
| C3010.20 | C3010 | Ceramic wall tile | SF | 18.00 | 0.08 | 2.8 |
| C3020.10 | C3020 | Carpet tile | SF | 6.50 | 0.05 | 2.6 |
| C3020.20 | C3020 | Porcelain floor tile | SF | 16.00 | 0.08 | 3.1 |
| C3020.30 | C3020 | Luxury vinyl tile | SF | 7.25 | 0.05 | 1.9 |
| C3020.40 | C3020 | Sealed concrete floor | SF | 1.75 | 0 | 0.1 |
| C3020.50 | C3020 | Rubber base, 4 in | LF | 4.25 | 0.05 | 0.4 |
| C3020.60 | C3020 | Porcelain tile base | LF | 14.00 | 0.08 | 0.8 |
| C3030.10 | C3030 | Ceiling, acoustic tile | SF | 7.50 | 0.08 | 1.6 |
| C3030.20 | C3030 | Ceiling, gypsum board | SF | 11.00 | 0.08 | 2.2 |
| C3030.30 | C3030 | Paint, exposed ceiling structure | SF | 2.10 | 0 | 0.2 |
| C3030.90 | C3030 | Ceiling, generic | SF | 8.00 | 0.08 |  |
| D2010.10 | D2010 | Water closet, wall-hung | EA | 1650.00 | 0 | 95 |
| D2010.20 | D2010 | Lavatory, countertop | EA | 1100.00 | 0 | 60 |
| D2010.30 | D2010 | Sink, stainless steel | EA | 1350.00 | 0 | 70 |
| D2010.90 | D2010 | Plumbing fixture, generic | EA | 1200.00 | 0 |  |
| D20.ALW | D2000 | Plumbing allowance (piping and equipment; fixtures priced separately) | GSF | 9.00 | 0 |  |
| D30.ALW | D3000 | HVAC allowance | GSF | 32.00 | 0 |  |
| D40.ALW | D4000 | Fire protection allowance | GSF | 5.00 | 0 |  |
| D50.ALW | D5000 | Electrical allowance | GSF | 28.00 | 0 |  |
| E1090.10 | E1090 | Specialty equipment, generic | EA | 4500.00 | 0 |  |
| E2010.10 | E2010 | Casework, base cabinet | EA | 1650.00 | 0 | 110 |
| E2010.20 | E2010 | Casework, upper cabinet | EA | 950.00 | 0 | 60 |
| E2010.90 | E2010 | Casework, generic | EA | 1200.00 | 0 |  |
| G1010.10 | G1010 | Site grading, fine grade | SF | 1.25 | 0 | 0.3 |
| G2040.10 | G2040 | Site furnishings, bicycle rack | EA | 1800.00 | 0 | 120 |

Plumbing: `D20.ALW` was $14.00/GSF until M9; it now covers piping and equipment only ($9.00/GSF) because fixtures are priced per fixture (D2010). Curtain walls: the host wall prices perimeter work only (B2020.24); panels (B2020.21/22/29) and mullions (B2020.23) carry the system cost, so nothing is counted twice. `B2020.20` (complete curtain wall per SF) stays available for manual mapping.

## Appendix B: Sample rules

| Id | Category | Condition | → Code | Quantity | Priority |
|---|---|---|---|---|---|
| 1 | OST_Walls | `ParamKey=WallKind`, `ParamValue=Curtain` | B2020.24 | Area | 100 |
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
| 30 | OST_Walls | layer material contains `Brick` | B2010.31 | Area | 100 |
| 31 | OST_Walls | layer material contains `Metal Panel` | B2010.41 | Area | 100 |
| 32 | OST_Walls | layer material contains `Air Barrier` | B2010.61 | Area | 100 |
| 33 | OST_Walls | layer material contains `Vapor` | B2010.61 | Area | 100 |
| 34 | OST_Walls | layer material contains `Rigid` | B2010.51 | Area | 100 |
| 35 | OST_Walls | layer material contains `Masonry Units`, `Function=Exterior` | B2010.21 | Area | 100 |
| 36 | OST_Walls | layer material contains `Masonry Units`, `Function=Interior` | C1010.21 | Area | 100 |
| 37 | OST_Walls | layer material contains `Stud`, `Function=Exterior` | B2010.71 | Area | 100 |
| 38 | OST_Walls | layer material contains `Stud`, `Function=Interior` | C1010.11 | Area | 100 |
| 39 | OST_Walls | layer material contains `Gypsum`, `Function=Exterior` | B2010.72 | Area | 100 |
| 40 | OST_Walls | layer material contains `Gypsum`, `Function=Interior` | C1010.12 | Area | 100 |
| 41 | OST_Walls | layer material contains `Mineral Wool`, `Function=Exterior` | B2010.73 | Area | 100 |
| 42 | OST_Walls | layer material contains `Mineral Wool`, `Function=Interior` | C1010.13 | Area | 100 |
| 43 | OST_Walls | layer material contains `Cast-in-Place` | B2010.11 | Volume | 100 |
| 44 | OST_Floors | layer material contains `Cast-in-Place`, type contains `Slab on Grade` | A1030.11 | Volume | 100 |
| 45 | OST_Floors | layer material contains `Cast-in-Place` | B1010.11 | Volume | 100 |
| 46 | OST_Floors | layer material contains `Vapor` | A1030.12 | Area | 100 |
| 47 | OST_Floors | layer material contains `Deck` | B1010.12 | Area | 100 |
| 48 | OST_Roofs | layer material contains `TPO` | B3010.11 | Area | 100 |
| 49 | OST_Roofs | layer material contains `Standing Seam` | B3010.21 | Area | 100 |
| 50 | OST_Roofs | layer material contains `Rigid` | B3010.51 | Area | 100 |
| 51 | OST_Roofs | layer material contains `Deck` | B1020.10 | Area | 100 |
| 52 | OST_Roofs | layer material contains `Cast-in-Place` | B1010.11 | Volume | 100 |
| 53 | OST_CurtainWallPanels | type contains `Glazed` | B2020.21 | Area | 100 |
| 54 | OST_CurtainWallPanels | type contains `Spandrel` | B2020.22 | Area | 100 |
| 55 | OST_CurtainWallPanels | (fallback) | B2020.29 | Area | 10 |
| 56 | OST_CurtainWallMullions | (fallback) | B2020.23 | Length | 10 |
| 57 | OST_Casework | type contains `Base` | E2010.10 | Count | 100 |
| 58 | OST_Casework | type contains `Upper` | E2010.20 | Count | 100 |
| 59 | OST_Casework | (fallback) | E2010.90 | Count | 10 |
| 60 | OST_PlumbingFixtures | family contains `Toilet` | D2010.10 | Count | 100 |
| 61 | OST_PlumbingFixtures | family contains `Lavatory` | D2010.20 | Count | 100 |
| 62 | OST_PlumbingFixtures | family contains `Sink` | D2010.30 | Count | 100 |
| 63 | OST_PlumbingFixtures | (fallback) | D2010.90 | Count | 10 |
| 64 | OST_SpecialityEquipment | (fallback) | E1090.10 | Count | 10 |
| 65 | OST_Toposolid | (fallback) | G1010.10 | Area | 10 |
| 66 | OST_Rooms | Floor finish contains `Carpet` | C3020.10 | Area | 100 |
| 67 | OST_Rooms | Floor finish contains `Porcelain` | C3020.20 | Area | 100 |
| 68 | OST_Rooms | Floor finish contains `LVT` | C3020.30 | Area | 100 |
| 69 | OST_Rooms | Floor finish contains `Vinyl` | C3020.30 | Area | 100 |
| 70 | OST_Rooms | Floor finish contains `Sealed Concrete` | C3020.40 | Area | 100 |
| 71 | OST_Rooms | Wall finish contains `Paint` | C3010.10 | Area | 100 |
| 72 | OST_Rooms | Wall finish contains `Tile` | C3010.20 | Area | 100 |
| 73 | OST_Rooms | Base finish contains `Rubber` | C3020.50 | Length | 100 |
| 74 | OST_Rooms | Base finish contains `Tile` | C3020.60 | Length | 100 |
| 75 | OST_Rooms | Ceiling finish contains `Paint` | C3030.30 | Area | 100 |
| 76 | OST_Floors | type contains `Mass slab` | B1010.10 | Area | 100 |
| 77 | OST_Walls | type contains `Mass facade` | B2010.90 | Area | 100 |
| 78 | OST_CurtainWallPanels | type contains `Mass glazing` | B2020.20 | Area | 100 |
| 79 | OST_Roofs | type contains `Mass roof` | B3010.10 | Area | 100 |
| 80 | OST_Walls | type contains `Stone` | B2010.85 | Area | 100 |
| 81 | OST_Walls | family contains `Wood` and `Function=Exterior` | B2010.80 | Area | 100 |
| 82 | OST_Walls | family contains `Wood` and `Function=Interior` | C1010.30 | Area | 100 |
| 83 | OST_Floors | family contains `Wood` | B1010.20 | Area | 100 |
| 84 | OST_StructuralColumns | family contains `Wood` | B1010.45 | Length | 100 |
| 85 | OST_StructuralFraming | family contains `Wood` | B1010.55 | Length | 100 |
| 86 | OST_Roofs | type contains `Metal` and family contains `Wood` | B3010.25 | Area | 100 |
| 87 | OST_Roofs | type contains `Shingle` | B3010.30 | Area | 100 |
| 88 | OST_Windows | type contains `Picture` | B2020.45 | Count | 100 |
| 89 | OST_Windows | type contains `Clad` | B2020.40 | Count | 100 |
| 90 | OST_Doors | type contains `Entry` | B2030.20 | Count | 100 |
| 91 | OST_Doors | type contains `Garage` | B2030.30 | Count | 100 |
| 92 | OST_Doors | type contains `Sliding` | B2030.40 | Count | 100 |

Rule 2 needs both conditions, so a `MappingRule` needs `TypeNameContains = "CMU"` plus `ParamKey/Value = Function/Interior`. It beats rule 4 on specificity for interior CMU walls. Rule order matters for ties: `Brick` (3) comes before `CMU` (4) so "Brick on CMU" is priced as brick veneer on backup, and `Metal Panel` (5) before `Stud` (7) so "Metal Panel on Stud" is priced as metal panel. Walls have **no** category fallback on purpose, so walls with neither a keyword, a `Function` nor fully matched layers show as unpriced. Rules 1–29 are type rules (unchanged since M1 except rule 1's code), 30–52 layer rules, 53–65 type rules for the M9 categories, 66–75 room finish rules, 76–79 the M19 keyword rules for the elements a Rhino mass is decomposed into (spec 11 §6). The `Mass *` rules reuse whole-system SAMPLE items because a mass has no layers, mullions or curtain wall host: elevated slab $22.00/SF (also used for the ground floor at this level of detail), generic exterior wall $35.00/SF, complete curtain wall `B2020.20` $95.00/SF (not the panel-only `B2020.21`, since nothing else prices mullions or perimeter), membrane roof $16.00/SF. Users replace them with their own assemblies like any other rule. 80–92 (M19) are a residential light wood frame set, whole-assembly rates for a house modelled at schematic depth (the sample farmhouse, `tools/rhino/sample_farmhouse.py`). In Rhino the family is the parent layer path, so `Wall::Wood Stud::Exterior Board and Batten` is family `Wall::Wood Stud`; rules 81–82 have two conditions and so beat rule 7 (`Stud` → metal stud partition), which would otherwise price a wood stud exterior wall as an interior partition. Migration `WoodFrameSamples` adds the items and rules to existing databases. Generic models have no sample rule (they show as unpriced with suggestions).

Default markups: General Conditions 8%, Contractor OH&P 10%, Design Contingency 10%, Escalation 3% (in that order).
