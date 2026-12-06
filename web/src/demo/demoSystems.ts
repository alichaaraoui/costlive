import type { EstimateDto, SystemComparisonDto, SystemOptionDto } from '../types/contracts'

/**
 * Demo mode (no API): a structural system comparison worked out from the demo estimate's lines, with the same
 * SAMPLE system rates and anchoring as the engine (spec 02 §18). The server does this per element; here the B10 SF lines stand
 * in for the supported area.
 */
const SYSTEMS = [
  { code: 'SteelComposite', name: 'Steel frame, composite deck', rate: 40, carbon: 18, foundation: 1.0, maxLevels: null },
  { code: 'MassTimber', name: 'Mass timber, CLT on glulam', rate: 46, carbon: 10, foundation: 0.85, maxLevels: 18 },
  { code: 'ConcreteFlatPlate', name: 'Concrete flat plate', rate: 36, carbon: 28, foundation: 1.15, maxLevels: null },
  { code: 'LightWoodFrame', name: 'Light wood frame', rate: 18, carbon: 5, foundation: 0.8, maxLevels: 5 },
] as const

const NOTES: Record<string, string[]> = {
  SteelComposite: ['Wide-flange columns and beams, concrete on composite metal deck.', 'Floor depth about 30 in with beams; long spans are easy.', 'Needs sprayed or board fireproofing; included in the rate.'],
  MassTimber: ['Cross-laminated timber panels on glulam beams and columns.', 'Lighter building: footings about 15% smaller.', 'Fire: char design plus gypsum encapsulation, included in the rate.'],
  ConcreteFlatPlate: ['Thinnest floor, about 9 to 10 in.', 'Heaviest building: footings about 15% larger.', 'Highest embodied carbon of the four.'],
  LightWoodFrame: ['Lowest cost and carbon; spans limited to about 16 to 20 ft.', 'Type V construction: usually 4 to 5 storeys at most.'],
}

const round = (v: number) => Math.round(v * 100) / 100

export function demoSystems(estimate: EstimateDto, levels = 4, locationFactor = 0.92): SystemComparisonDto {
  const lines = estimate.divisions.flatMap((d) => d.lines)
  const b10 = lines.filter((l) => l.costItemCode.startsWith('B10'))
  const footings = lines.filter((l) => l.costItemCode.startsWith('A1010') || l.costItemCode.startsWith('A1020'))
  const structure = b10.reduce((s, l) => s + l.total, 0)
  const structureCarbon = b10.reduce((s, l) => s + (l.carbonKgCo2e ?? 0), 0)
  const foundation = footings.reduce((s, l) => s + l.total, 0)
  const sfQuantity = b10.filter((l) => l.unit === 'SF').reduce((s, l) => s + l.quantity, 0)
  const area = sfQuantity > 0 ? sfQuantity : (estimate.grossFloorAreaSf * (levels - 1)) / levels
  const markupFactor = estimate.directCost > 0 ? estimate.totalCost / estimate.directCost : 1
  const baseCarbon = estimate.carbon?.totalKgCo2e ?? null
  const steelish = b10.some((l) => /steel|deck/i.test(l.description))

  const modelled = steelish ? 'SteelComposite' : 'ConcreteFlatPlate'
  const match = SYSTEMS.find((s) => s.code === modelled)!
  const anchor = structure > 0 ? structure / (area * match.rate * locationFactor) : 1
  const carbonAnchor = structureCarbon > 0 ? structureCarbon / (area * match.carbon) : 1

  const systems: SystemOptionDto[] = SYSTEMS.map((s) => {
    const isModelled = s.code === modelled
    const structureCost = isModelled ? round(structure) : round(area * s.rate * locationFactor * anchor)
    const foundationDelta = isModelled ? 0 : round(foundation * (s.foundation - 1))
    const total = isModelled ? estimate.totalCost : round((estimate.directCost - structure + structureCost + foundationDelta) * markupFactor)
    const carbon =
      baseCarbon == null ? null : isModelled ? baseCarbon : round(baseCarbon - structureCarbon + area * s.carbon * carbonAnchor)
    return {
      code: s.code,
      name: s.name,
      isModelled,
      ratePerSf: round(structureCost / area),
      structureCost,
      foundationDelta,
      totalCost: total,
      costPerSf: estimate.grossFloorAreaSf > 0 ? round(total / estimate.grossFloorAreaSf) : null,
      deltaVsModel: round(total - estimate.totalCost),
      carbonKgCo2e: carbon,
      carbonDeltaKgCo2e: carbon == null || baseCarbon == null ? null : round(carbon - baseCarbon),
      notes: NOTES[s.code] ?? [],
      caution: s.maxLevels != null && levels > s.maxLevels ? `The model has ${levels} levels; usually limited to about ${s.maxLevels}.` : null,
    }
  }).sort((a, b) => a.totalCost - b.totalCost)

  return {
    supportedAreaSf: area,
    levels,
    modelledSystem: modelled,
    modelledTotal: estimate.totalCost,
    modelledCostPerSf: estimate.costPerSf ?? null,
    modelledStructureCost: round(structure),
    modelledCarbonKgCo2e: baseCarbon,
    systems,
    isSampleData: estimate.isSampleData,
    calibrationFactor: Math.round(anchor * 10_000) / 10_000,
  }
}
