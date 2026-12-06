import { afterEach, describe, expect, it } from 'vitest'
import { budgetView } from './budget'
import { demoRequested } from './demoFlag'
import {
  formatCarbon,
  formatCarbonPerSf,
  formatRange,
  formatSignedPercent,
  formatStage,
  formatStageShort,
  formatTonnes,
} from './format'
import { demoEstimate } from '../test/fixtures/demoEstimate'
import { budgetStatusFor, demoBuildingModel, priceModel } from '../test/fixtures/demoModel'
import { filterDivisions } from '../features/breakdown/BreakdownPage'
import { optionHeadline } from '../features/options/OptionsPage'
import { ruleFromSuggestion } from '../features/unpriced/UnpricedPage'
import { DemoServer } from '../demo'

describe('v2 formatting', () => {
  it('formats carbon, ranges, percents and stages', () => {
    expect(formatCarbon(1_704_722)).toBe('1,705 tCO₂e')
    expect(formatCarbon(840)).toBe('840 kgCO₂e')
    expect(formatTonnes(8976)).toBe('9.0')
    expect(formatTonnes(510_400)).toBe('510')
    expect(formatCarbonPerSf(38.74)).toBe('38.7 kg/SF')
    expect(formatCarbonPerSf(null)).toBe('—')
    expect(formatRange(8_463_102, 11_947_909)).toBe('$8.46M – $11.95M')
    expect(formatSignedPercent(-0.15, 0)).toBe('−15%')
    expect(formatSignedPercent(0.2, 0)).toBe('+20%')
    expect(formatSignedPercent(0)).toBe('0%')
    expect(formatStage('SchematicDesign')).toBe('Schematic Design')
    expect(formatStageShort('DesignDevelopment')).toBe('DD')
  })
})

describe('budgetView', () => {
  const at = (totalCost: number, budget: number | null, budgetStatus?: 'Under' | 'Near' | 'Over') =>
    budgetView({ totalCost, budget, variance: budget == null ? null : totalCost - budget, budgetStatus })

  it('speaks plainly in every state', () => {
    expect(at(10_314_000, 10_100_000).headline).toBe('Over budget by $214k')
    expect(at(9_956_591, 10_100_000).headline).toBe('Near budget: $143k left')
    expect(at(9_000_000, 10_100_000).headline).toBe('Under budget by $1.10M')
    expect(at(9_000_000, null).headline).toBe('No budget set')
    expect(at(10_314_000, 10_100_000).sentence).toBe('$214k over the $10.10M budget')
    expect(at(9_956_591, 10_100_000).sentence).toBe('$143k under the $10.10M budget')
    expect(at(9_000_000, null).sentence).toBe('No budget set')
  })

  it('derives the status when a v1 API leaves budgetStatus out, and trusts it when sent', () => {
    expect(at(9_956_591, 10_100_000).status).toBe('Near')
    expect(at(9_700_000, 10_100_000).status).toBe('Under')
    expect(at(10_200_000, 10_100_000).status).toBe('Over')
    expect(at(9_956_591, 10_100_000, 'Under').status).toBe('Under')
  })
})

describe('demo mode', () => {
  afterEach(() => sessionStorage.clear())

  it('turns on with ?demo=1 or /demo, sticks for the tab, and ?demo=0 turns it off', () => {
    expect(demoRequested({ search: '', pathname: '/' })).toBe(false)
    expect(demoRequested({ search: '?demo=1', pathname: '/' })).toBe(true)
    expect(demoRequested({ search: '', pathname: '/projects/x' })).toBe(true)
    expect(demoRequested({ search: '?demo=0', pathname: '/projects/x' })).toBe(false)
    expect(demoRequested({ search: '', pathname: '/projects/x' })).toBe(false)
    expect(demoRequested({ search: '', pathname: '/demo' })).toBe(true)
  })

  it('simulates a live feed: each tick is a new revision with a change and a consistent total', () => {
    const server = new DemoServer()
    const events: string[] = []
    server.subscribe((e) => events.push(e))
    const before = server.estimate
    server.tick()
    expect(server.estimate.revision).toBe(before.revision + 1)
    expect(server.estimate.lastChange?.description).toBe('Added 14 partitions on Level 2')
    expect(server.estimate.lastChange?.deltaCost).toBeCloseTo(server.estimate.totalCost - before.totalCost, 2)
    expect(server.timeline.at(-1)?.revision).toBe(server.estimate.revision)
    expect(events).toEqual(['EstimateUpdated'])
  })

  it('sends a BudgetAlert when the status crosses Near → Over and back', () => {
    const server = new DemoServer()
    const alerts: string[] = []
    server.subscribe((e, p) => e === 'BudgetAlert' && alerts.push((p as { status: string }).status))
    for (let i = 0; i < 12; i++) server.tick()
    expect(alerts[0]).toBe('Over')
    expect(alerts.length).toBeGreaterThanOrEqual(2)
  })
})

describe('v2 fixtures and view logic', () => {
  it('prices consistently: divisions sum to direct cost, markups compound to the total', () => {
    const e = demoEstimate
    const sum = e.divisions.reduce((s, d) => s + d.total, 0)
    expect(sum).toBeCloseTo(e.directCost, 2)
    expect(e.directCost + e.markups.reduce((s, m) => s + m.amount, 0)).toBeCloseTo(e.totalCost, 2)
    expect(e.range?.low).toBeCloseTo(e.totalCost * 0.85, 1)
    expect(e.divisions.flatMap((d) => d.lines.map((l) => l.source))).toEqual(expect.arrayContaining(['Type', 'Assembly', 'Room', 'Allowance']))
    expect(e.unpriced[0]?.suggestions?.[0]?.confidence).toBe(0.82)
    expect(e.optionSets).toHaveLength(2)
    expect(budgetStatusFor(e.totalCost, e.budget)).toBe(e.budgetStatus)
    expect(priceModel(demoBuildingModel({ budget: null })).budgetStatus).toBe('None')
  })

  it('filters breakdown lines by source and search, and sorts divisions', () => {
    const rooms = filterDivisions(demoEstimate.divisions, '', 'Room', 'code')
    expect(rooms.map((d) => d.code)).toEqual(['C30'])
    expect(rooms[0]!.lines.every((l) => l.source === 'Room')).toBe(true)
    const byName = filterDivisions(demoEstimate.divisions, 'roofing', 'all', 'code')
    expect(byName.map((d) => d.code)).toEqual(['B30'])
    const byCost = filterDivisions(demoEstimate.divisions, '', 'all', 'cost')
    expect(byCost[0]!.code).toBe('D30')
  })

  it('summarizes an option set in one line', () => {
    expect(optionHeadline(demoEstimate.optionSets![0]!)).toBe('Metal panel instead of brick veneer: −$184k')
  })

  it('builds an exact-type rule from a suggestion with the category’s quantity source', () => {
    const sip = demoEstimate.unpriced[0]!
    expect(ruleFromSuggestion(sip, sip.suggestions![0]!)).toEqual({
      category: 'OST_Walls',
      typeNameEquals: 'SIP Panel 6in',
      costItemCode: 'B2010.40',
      quantitySource: 'Area',
    })
  })
})

describe('structural systems', () => {
  it('prices the demo building four ways, cheapest first, and names the trade-off', async () => {
    const { demoSystems } = await import('../demo/demoSystems')
    const { systemsHeadline } = await import('../features/systems/SystemsPage')
    const c = demoSystems(demoEstimate)
    expect(c.systems.map((s) => s.code).sort()).toEqual(['ConcreteFlatPlate', 'LightWoodFrame', 'MassTimber', 'SteelComposite'])
    expect(c.systems.map((s) => s.totalCost)).toEqual([...c.systems.map((s) => s.totalCost)].sort((a, b) => a - b))
    expect(c.systems.filter((s) => s.isModelled)).toHaveLength(1)
    expect(systemsHeadline(c)).toMatch(/ instead of /)
    expect(systemsHeadline({ ...c, modelledSystem: null })).toBeNull()
  })
})

describe('new project', () => {
  it('reads a budget and writes the connector config', async () => {
    const { parseBudget, connectorConfig } = await import('../features/projects/NewProjectPage')
    expect(parseBudget('')).toBeNull()
    expect(parseBudget('$8,500,000')).toBe(8_500_000)
    expect(parseBudget('-5')).toBe('invalid')
    expect(parseBudget('abc')).toBe('invalid')
    expect(JSON.parse(connectorConfig('http://localhost:8080', 'p-1', 'cld_x'))).toEqual({
      serverUrl: 'http://localhost:8080',
      dashboardUrl: 'http://localhost:8080',
      projectId: 'p-1',
      deviceToken: 'cld_x',
    })
  })
})
