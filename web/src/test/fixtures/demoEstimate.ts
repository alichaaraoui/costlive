// Demo Building v2 fixtures (spec 07 §3, contracts §7): a 4-story mixed-use building of
// 44,000 GSF priced with the SAMPLE library, Charlotte factor and default markups. Includes
// assembly and room lines, carbon, an accuracy range, design option sets and auto-mapping
// suggestions. Every number comes from `priceModel`, so totals always add up.
import type { CostItemDto, ProjectDetail, ProjectSummary, TimelinePoint } from '../../types/api'
import type { ConnectorStatus, EstimateDto } from '../../types/contracts'
import { demoBuildingLines, demoBuildingModel, priceModel } from './demoModel'

import { DEMO_PROJECT_ID } from '../../lib/demoFlag'

export { DEMO_PROJECT_ID }

export const demoEstimate: EstimateDto = priceModel(demoBuildingModel())

/** The same estimate as a v1 API sends it: none of the §7 fields. */
export const demoEstimateV1: EstimateDto = (() => {
  const {
    range: _r,
    budgetStatus: _b,
    carbon: _c,
    optionSets: _o,
    libraryName: _l,
    costIndexDate: _d,
    ...rest
  } = demoEstimate
  return {
    ...rest,
    divisions: rest.divisions.map(({ carbonKgCo2e: _x, ...d }) => ({
      ...d,
      lines: d.lines.map(({ carbonKgCo2e: _y, source: _s, ...l }) => l),
    })),
    topDrivers: rest.topDrivers.map(({ carbonKgCo2e: _y, source: _s, ...l }) => l),
    unpriced: rest.unpriced.map(({ suggestions: _s, ...u }) => u),
  }
})()

/** A copy with a new revision and change, for live-update tests. */
export function nextEstimate(
  base: EstimateDto,
  revision: number,
  deltaCost: number,
  description = 'Added interior partition on Level 2',
): EstimateDto {
  return {
    ...base,
    revision,
    totalCost: Math.round((base.totalCost + deltaCost) * 100) / 100,
    lastChange: { description, deltaCost, at: new Date(Date.parse(base.computedAt) + revision * 1000).toISOString() },
  }
}

export const demoConnector: ConnectorStatus = {
  projectId: DEMO_PROJECT_ID,
  connected: true,
  modelTitle: 'Demo Building.rvt',
  revitVersion: '2026',
  lastSeenAt: '2026-10-25T14:32:06Z',
}

export const demoProject: ProjectDetail = {
  id: DEMO_PROJECT_ID,
  name: 'Demo Building',
  buildingType: 'Mixed-use',
  budget: demoEstimate.budget,
  gfaOverrideSf: null,
  locationFactor: { id: 'loc-clt', regionCode: 'US-NC-CLT', name: 'Charlotte, NC', factor: 0.92, isSample: true },
  costLibrary: { id: 'lib-sample', name: 'Sample Library 2026', source: 'sample', isSample: true },
  connector: demoConnector,
  designStage: 'SchematicDesign',
}

export const demoLocationFactors = [
  demoProject.locationFactor,
  { id: 'loc-nyc', regionCode: 'US-NY-NYC', name: 'New York, NY', factor: 1.32, isSample: true },
  { id: 'loc-atl', regionCode: 'US-GA-ATL', name: 'Atlanta, GA', factor: 0.94, isSample: true },
  { id: 'loc-chi', regionCode: 'US-IL-CHI', name: 'Chicago, IL', factor: 1.18, isSample: true },
  { id: 'loc-den', regionCode: 'US-CO-DEN', name: 'Denver, CO', factor: 1.02, isSample: true },
]

/** Cost items of the sample library (base rates, before the location factor). */
export const demoCostItems: CostItemDto[] = [
  ...demoBuildingLines()
    .filter((l) => l.source !== 'Allowance')
    .map((l) => ({
      code: l.code,
      uniformat: l.code.slice(0, 5),
      description: l.description,
      unit: l.unit,
      rate: Math.round((l.unitRate / 0.92) * 100) / 100,
      wasteFactor: 0.05,
    })),
  { code: 'B2010.20', uniformat: 'B2010', description: 'Exterior wall, CMU, painted', unit: 'SF', rate: 28.5, wasteFactor: 0.05 },
  { code: 'B2010.50', uniformat: 'B2010', description: 'Exterior wall, fiber cement panel', unit: 'SF', rate: 33.2, wasteFactor: 0.05 },
  { code: 'B2010.60', uniformat: 'B2010', description: 'Exterior wall, SIP panel', unit: 'SF', rate: 29.8, wasteFactor: 0.05 },
  { code: 'B3020.10', uniformat: 'B3020', description: 'Canopy, steel frame and glass', unit: 'EA', rate: 18500, wasteFactor: 0 },
  { code: 'E1090.10', uniformat: 'E1090', description: 'Bike rack, surface mounted', unit: 'EA', rate: 640, wasteFactor: 0 },
  { code: 'E2010.10', uniformat: 'E2010', description: 'Specialty equipment, allowance per unit', unit: 'EA', rate: 2500, wasteFactor: 0 },
  { code: 'D30.ALW', uniformat: 'D30', description: 'HVAC allowance', unit: 'GSF', rate: 32, wasteFactor: 0 },
]

const CHANGES: [string, number, TimelinePoint['kind']?][] = [
  ['Snapshot of Demo Building.rvt', 0, 'snapshot'],
  ['Placed 24 windows on Level 3', 27600],
  ['Changed roof type to TPO on polyiso', -18450],
  ['Extended Level 4 slab for terrace', 36430],
  ['Added curtain wall at the lobby', 71290],
  ['Location factor set to Charlotte, NC', -212300, 'pricing'],
  ['Deleted 6 interior doors on Level 1', -13620],
  ['Moved stair 2 to the east core', 0],
  ['Added casework in the staff lounge', 13800],
  ['Assigned "Storefront 3070" to exterior door', 14352, 'pricing'],
  ['Thickened exterior walls to 12"', 54300],
  ['Removed terrace extension', -36430],
  ['Swapped carpet for porcelain in the lobby', 10170],
  ['Added interior partitions on Level 2', 46344],
]

/** Persisted timeline (`/timeline`) ending at the current total. */
export function demoTimeline(estimate: EstimateDto = demoEstimate, endAt = Date.parse(estimate.computedAt)): TimelinePoint[] {
  const deltas = CHANGES.slice(1).reduce((s, [, d]) => s + d, 0)
  let total = estimate.totalCost - deltas
  const startRev = estimate.revision - (CHANGES.length - 1)
  return CHANGES.map(([description, delta, kind], i) => {
    if (i > 0) total += delta
    const minutesAgo = (CHANGES.length - 1 - i) * 9 + (i % 3) * 2
    return {
      at: new Date(endAt - minutesAgo * 60_000).toISOString(),
      revision: startRev + i,
      totalCost: Math.round(total * 100) / 100,
      deltaCost: i === 0 ? total : delta,
      description,
      kind: kind ?? 'delta',
    }
  })
}

export const demoProjects: ProjectSummary[] = [
  {
    id: DEMO_PROJECT_ID,
    name: 'Demo Building',
    buildingType: 'Mixed-use',
    totalCost: demoEstimate.totalCost,
    costPerSf: demoEstimate.costPerSf,
    updatedAt: demoEstimate.computedAt,
    connector: demoConnector,
  },
]
