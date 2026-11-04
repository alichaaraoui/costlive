// A small, deterministic stand-in for the cost engine, used by the fixtures and demo mode.
// It prices a list of line specs (quantity × rate, compounding markups) into a full v2
// EstimateDto so every total, share, range and status in the fixtures is consistent.
// Display data only: the real pricing rules live in src/CostLive.Engine (spec 02).
import type {
  BudgetStatus,
  DesignStage,
  DivisionDto,
  EstimateDto,
  LineDto,
  LineSource,
  MarkupLine,
  OptionSetDto,
  UnpricedTypeDto,
} from '../../types/contracts'

export interface LineSpec {
  division: string
  code: string
  description: string
  unit: string
  quantity: number
  unitRate: number
  elementCount: number
  source: LineSource
  /** kg CO2e per unit (A1–A3), SAMPLE. Null for allowances. */
  carbonPerUnit: number | null
  /** First element id; the line owns `elementCount` consecutive ids. */
  firstId: number
}

export interface OptionSpec {
  name: string
  isPrimary: boolean
  elementCount: number
  /** Direct-cost delta per division vs the primary option. */
  divisionDeltas: Record<string, number>
}

export interface DemoModel {
  projectId: string
  revision: number
  computedAt: string
  grossFloorAreaSf: number
  budget: number | null
  /** Fraction of budget that counts as "near" (default 3%). */
  nearBand: number
  stage: DesignStage
  markups: { name: string; percent: number }[]
  lines: LineSpec[]
  unpriced: UnpricedTypeDto[]
  optionSets: { name: string; options: OptionSpec[] }[]
  lastChange: EstimateDto['lastChange']
  warnings: string[]
  /** Pinned library version (M10); defaults to SAMPLE v3. */
  libraryName?: string
  costIndexDate?: string
}

export const DIVISIONS: Record<string, string> = {
  A10: 'Foundations',
  B10: 'Superstructure',
  B20: 'Exterior Enclosure',
  B30: 'Roofing',
  C10: 'Interior Construction',
  C20: 'Stairs',
  C30: 'Interior Finishes',
  D20: 'Plumbing',
  D30: 'HVAC',
  D40: 'Fire Protection',
  D50: 'Electrical',
  G10: 'Site Preparation',
}

/** Accuracy range by design stage (spec 02 §13, AACE-style bands). */
export const STAGE_RANGE: Record<DesignStage, [number, number]> = {
  Concept: [-0.2, 0.3],
  SchematicDesign: [-0.15, 0.2],
  DesignDevelopment: [-0.1, 0.15],
  ConstructionDocuments: [-0.05, 0.1],
}

const r2 = (n: number) => Math.round(n * 100) / 100

export function lineIds(spec: Pick<LineSpec, 'firstId' | 'elementCount'>): number[] {
  return Array.from({ length: spec.elementCount }, (_, i) => spec.firstId + i)
}

export function budgetStatusFor(total: number, budget: number | null | undefined, nearBand = 0.03): BudgetStatus {
  if (budget == null) return 'None'
  if (total > budget) return 'Over'
  if (total >= budget * (1 - nearBand)) return 'Near'
  return 'Under'
}

/** Compounding markups over a direct cost: returns the markup lines and the multiplier. */
export function applyMarkups(direct: number, markups: DemoModel['markups']): { lines: MarkupLine[]; total: number } {
  let running = direct
  const lines = markups.map((m) => {
    const amount = r2(running * m.percent)
    running += amount
    return { name: m.name, percent: m.percent, amount }
  })
  return { lines, total: r2(running) }
}

export function priceModel(model: DemoModel): EstimateDto {
  const lineDtos: (LineDto & { division: string })[] = model.lines
    .filter((l) => l.quantity > 0)
    .map((l) => {
      const total = r2(l.quantity * l.unitRate)
      return {
        division: l.division,
        costItemCode: l.code,
        description: l.description,
        unit: l.unit,
        quantity: r2(l.quantity),
        unitRate: l.unitRate,
        total,
        elementCount: l.source === 'Allowance' ? 0 : l.elementCount,
        elementIds: l.source === 'Allowance' ? [] : lineIds(l),
        isAllowance: l.source === 'Allowance',
        carbonKgCo2e: l.carbonPerUnit == null ? null : Math.round(l.quantity * l.carbonPerUnit),
        source: l.source,
      }
    })

  const divisions: DivisionDto[] = Object.keys(DIVISIONS)
    .sort()
    .map((code) => {
      const lines = lineDtos
        .filter((l) => l.division === code)
        .map(({ division: _d, ...l }) => l)
        .sort((a, b) => b.total - a.total)
      const carbon = lines.reduce((s, l) => s + (l.carbonKgCo2e ?? 0), 0)
      return {
        code,
        name: DIVISIONS[code]!,
        total: r2(lines.reduce((s, l) => s + l.total, 0)),
        lines,
        carbonKgCo2e: carbon > 0 ? carbon : null,
      }
    })
    .filter((d) => d.lines.length > 0)

  const directCost = r2(divisions.reduce((s, d) => s + d.total, 0))
  const { lines: markups, total: totalCost } = applyMarkups(directCost, model.markups)
  const factor = directCost > 0 ? totalCost / directCost : 1
  const gfa = model.grossFloorAreaSf

  const pricedElements = lineDtos.filter((l) => l.source !== 'Room').reduce((s, l) => s + l.elementCount, 0)
  const unpricedElements = model.unpriced.reduce((s, u) => s + u.count, 0)
  const elementCount = pricedElements + unpricedElements

  const topDrivers = lineDtos
    .filter((l) => !l.isAllowance)
    .sort((a, b) => b.total - a.total)
    .slice(0, 5)
    .map(({ division: _d, ...l }) => l)

  const [lowPct, highPct] = STAGE_RANGE[model.stage]
  const carbonTotal = divisions.reduce((s, d) => s + (d.carbonKgCo2e ?? 0), 0)

  const optionSets: OptionSetDto[] = model.optionSets.map((set) => ({
    name: set.name,
    options: set.options.map((o) => {
      const directDelta = Object.values(o.divisionDeltas).reduce((s, v) => s + v, 0)
      const delta = r2(directDelta * factor)
      return {
        name: o.name,
        isPrimary: o.isPrimary,
        total: r2(totalCost + delta),
        deltaVsPrimary: delta,
        elementCount: o.elementCount,
        divisions: Object.entries(o.divisionDeltas).map(([code, d]) => ({ code, name: DIVISIONS[code] ?? code, delta: d })),
      }
    }),
  }))

  return {
    projectId: model.projectId,
    revision: model.revision,
    computedAt: model.computedAt,
    isSampleData: true,
    directCost,
    markups,
    totalCost,
    grossFloorAreaSf: gfa,
    costPerSf: gfa > 0 ? r2(totalCost / gfa) : null,
    budget: model.budget,
    variance: model.budget == null ? null : r2(totalCost - model.budget),
    pricedCoverage: elementCount > 0 ? pricedElements / elementCount : 1,
    elementCount,
    divisions,
    topDrivers,
    unpriced: model.unpriced,
    warnings: model.warnings,
    lastChange: model.lastChange,
    range: { stage: model.stage, low: r2(totalCost * (1 + lowPct)), high: r2(totalCost * (1 + highPct)), lowPercent: lowPct, highPercent: highPct },
    budgetStatus: budgetStatusFor(totalCost, model.budget, model.nearBand),
    carbon: { totalKgCo2e: carbonTotal, kgCo2ePerSf: gfa > 0 ? Math.round((carbonTotal / gfa) * 10) / 10 : null, isSampleData: true },
    optionSets,
    libraryName: model.libraryName ?? 'Sample Library 2026 · v3',
    costIndexDate: model.costIndexDate ?? '2026-10-01',
  }
}

type Spec = Omit<LineSpec, 'firstId'>

/** Demo Building (spec 07 §3): 4-story mixed-use, 44,000 GSF, Charlotte, SAMPLE rates. */
export function demoBuildingLines(scale = 1): LineSpec[] {
  const L = (
    division: string,
    code: string,
    description: string,
    unit: string,
    quantity: number,
    unitRate: number,
    elementCount: number,
    source: LineSource,
    carbonPerUnit: number | null,
  ): Spec => ({
    division,
    code,
    description,
    unit,
    quantity: unit === 'EA' ? Math.max(1, Math.round(quantity * scale)) : r2(quantity * scale),
    unitRate,
    elementCount: Math.max(source === 'Allowance' ? 0 : 1, Math.round(elementCount * scale)),
    source,
    carbonPerUnit,
  })
  const specs: Spec[] = [
    L('A10', 'A1030.10', 'Slab on grade, 5"', 'SF', 11000, 8.74, 1, 'Type', 4.6),
    L('A10', 'A1010.10', 'Spread footings, cast-in-place', 'CY', 94.81, 598, 20, 'Type', 330),
    L('B10', 'B1010.10', 'Elevated slab assembly, 8" concrete on deck', 'SF', 33000, 20.24, 3, 'Assembly', 9.4),
    L('B10', 'B1010.60', 'Concrete beam', 'CY', 391.11, 966, 160, 'Type', 362),
    L('B10', 'B1010.30', 'Concrete column', 'CY', 165.93, 1058, 80, 'Type', 381),
    L('B20', 'B2010.30', 'Exterior wall assembly, brick veneer on CMU', 'SF', 12740, 41.86, 9, 'Assembly', 21.5),
    L('B20', 'B2010.40', 'Exterior wall assembly, metal panel on studs', 'SF', 9240, 38.64, 6, 'Assembly', 16.8),
    L('B20', 'B2020.21', 'Curtain wall panel, insulated glass', 'SF', 1540, 61.8, 24, 'Type', 31.6),
    L('B20', 'B2020.22', 'Curtain wall mullion, aluminum', 'LF', 1860, 21.4, 48, 'Type', 9.6),
    L('B20', 'B2020.10', 'Window, fixed/operable, average', 'EA', 90, 1150, 90, 'Type', 146),
    L('B20', 'B2030.10', 'Exterior door, storefront', 'EA', 3, 4784, 3, 'Type', 262),
    L('B30', 'B3010.10', 'Roof assembly, TPO on polyiso', 'SF', 11000, 14.72, 1, 'Assembly', 6.8),
    L('C10', 'C1010.10', 'Partition, gypsum on metal studs', 'SF', 36000, 12.88, 120, 'Type', 4.1),
    L('C10', 'C1020.10', 'Interior door, single', 'EA', 80, 1702, 80, 'Type', 86),
    L('C10', 'C1010.20', 'Partition, CMU', 'SF', 4480, 22.08, 8, 'Type', 11.2),
    L('C10', 'C1030.10', 'Casework, plastic laminate', 'EA', 14, 3450, 14, 'Type', 118),
    L('C10', 'C1020.20', 'Interior door, double', 'EA', 8, 3128, 8, 'Type', 161),
    L('C20', 'C2010.10', 'Stair, per flight', 'EA', 6, 13340, 6, 'Type', 760),
    L('C20', 'C2010.20', 'Railing', 'LF', 240, 170.2, 6, 'Type', 18.4),
    L('C30', 'C3030.10', 'Ceiling, acoustic tile', 'SF', 36000, 6.9, 4, 'Type', 2.4),
    L('C30', 'C3020.10', 'Floor finish, carpet tile', 'SF', 18400, 6.44, 62, 'Room', 5.8),
    L('C30', 'C3020.20', 'Floor finish, porcelain tile', 'SF', 6200, 15.18, 24, 'Room', 9.2),
    L('C30', 'C3010.10', 'Wall finish, paint (perimeter × height)', 'SF', 52600, 1.66, 104, 'Room', 0.35),
    L('C30', 'C3030.20', 'Ceiling, gypsum board', 'SF', 6000, 10.12, 4, 'Type', 3.1),
    L('C30', 'C3010.20', 'Base, rubber', 'LF', 8650, 3.22, 104, 'Room', 0.6),
    L('C30', 'C3020.30', 'Floor finish, sealed concrete', 'SF', 9800, 2.3, 18, 'Room', 0.4),
    L('D20', 'D2010.10', 'Plumbing fixtures', 'EA', 46, 2116, 46, 'Type', 94),
    L('D20', 'D20.ALW', 'Plumbing allowance, piping', 'GSF', 44000, 8.74, 0, 'Allowance', null),
    L('D30', 'D30.ALW', 'HVAC allowance', 'GSF', 44000, 29.44, 0, 'Allowance', null),
    L('D40', 'D40.ALW', 'Fire protection allowance', 'GSF', 44000, 4.6, 0, 'Allowance', null),
    L('D50', 'D50.ALW', 'Electrical allowance', 'GSF', 44000, 25.76, 0, 'Allowance', null),
    L('G10', 'G1020.10', 'Site grading and excavation', 'CY', 2850, 18.4, 1, 'Type', 2.2),
  ]
  let id = 100000
  return specs.map((s) => {
    const spec = { ...s, firstId: id }
    id += Math.max(1, s.elementCount)
    return spec
  })
}

export const DEFAULT_MARKUPS: DemoModel['markups'] = [
  { name: 'General Conditions', percent: 0.08 },
  { name: 'Contractor OH&P', percent: 0.1 },
  { name: 'Design Contingency', percent: 0.1 },
  { name: 'Escalation', percent: 0.03 },
]

export const DEMO_UNPRICED: UnpricedTypeDto[] = [
  {
    category: 'OST_Walls',
    familyName: 'Basic Wall',
    typeName: 'SIP Panel 6in',
    count: 3,
    elementIds: [109001, 109002, 109003],
    suggestions: [
      {
        costItemCode: 'B2010.40',
        description: 'Exterior wall assembly, metal panel on studs',
        confidence: 0.82,
        reason: 'Exterior function, 6.5" thick; matches 6 priced walls',
      },
      {
        costItemCode: 'C1010.10',
        description: 'Partition, gypsum on metal studs',
        confidence: 0.41,
        reason: 'Type name contains "Panel"',
      },
    ],
  },
  {
    category: 'OST_GenericModel',
    familyName: 'Canopy - Steel',
    typeName: 'Entry Canopy 12ft',
    count: 2,
    elementIds: [109010, 109011],
    suggestions: [
      {
        costItemCode: 'B3020.10',
        description: 'Canopy, steel frame and glass',
        confidence: 0.67,
        reason: 'Family name matches "Canopy"',
      },
    ],
  },
  {
    category: 'OST_SpecialityEquipment',
    familyName: 'Bike Rack',
    typeName: 'Bike Rack 6-Bike',
    count: 4,
    elementIds: [109020, 109021, 109022, 109023],
    suggestions: [],
  },
]

export const DEMO_OPTION_SETS: DemoModel['optionSets'] = [
  {
    name: 'East facade',
    options: [
      { name: 'Brick veneer', isPrimary: true, elementCount: 4, divisionDeltas: {} },
      { name: 'Metal panel', isPrimary: false, elementCount: 4, divisionDeltas: { B20: -131240, B10: -5600 } },
      { name: 'Terracotta rainscreen', isPrimary: false, elementCount: 4, divisionDeltas: { B20: 72600, B10: 2100 } },
    ],
  },
  {
    name: 'Lobby roof',
    options: [
      { name: 'Flat membrane', isPrimary: true, elementCount: 1, divisionDeltas: {} },
      { name: 'Green roof', isPrimary: false, elementCount: 2, divisionDeltas: { B30: 58300, B10: 12400 } },
      { name: 'Skylight atrium', isPrimary: false, elementCount: 3, divisionDeltas: { B20: 31000, B30: -8200, C30: 4400 } },
    ],
  },
]

export function demoBuildingModel(overrides: Partial<DemoModel> = {}): DemoModel {
  return {
    projectId: '00000000-0000-0000-0000-00000000b001',
    revision: 128,
    computedAt: '2026-10-25T14:32:08Z',
    grossFloorAreaSf: 44000,
    budget: 10_100_000,
    nearBand: 0.03,
    stage: 'SchematicDesign',
    markups: DEFAULT_MARKUPS,
    lines: demoBuildingLines(),
    unpriced: DEMO_UNPRICED,
    optionSets: DEMO_OPTION_SETS,
    lastChange: {
      description: 'Added interior partitions on Level 2',
      deltaCost: 46344,
      at: '2026-10-25T14:32:08Z',
    },
    warnings: [],
    ...overrides,
  }
}
