import { describe, expect, it } from 'vitest'
import { hostOf, layerPath, unpricedSummary } from './host'
import { statusPillContent } from '../components/StatusPill'
import type { ConnectorStatus, UnpricedTypeDto } from '../types/contracts'

const connector = (over: Partial<ConnectorStatus> = {}): ConnectorStatus => ({
  projectId: 'p',
  connected: true,
  modelTitle: 'Massing.3dm',
  lastSeenAt: '2026-12-06T10:00:00Z',
  ...over,
})
const now = Date.parse('2026-12-06T10:00:12Z')
const type = (category: string, familyName: string, typeName: string, count: number): UnpricedTypeDto => ({
  category,
  familyName,
  typeName,
  count,
  elementIds: [],
})

describe('host label', () => {
  it('is Revit when the host is missing, Rhino when the connector says so', () => {
    expect(hostOf(null)).toBe('Revit')
    expect(hostOf(connector())).toBe('Revit')
    expect(hostOf(connector({ host: null }))).toBe('Revit')
    expect(hostOf(connector({ host: 'Rhino' }))).toBe('Rhino')
  })

  it('reads Live · host in the top bar while connected, and names the host in every state', () => {
    const rhino = statusPillContent(connector({ host: 'Rhino' }), 'live', now)
    expect([rhino.short, rhino.host]).toEqual(['Live', 'Rhino'])
    expect(rhino.label).toBe('Rhino connected · Massing.3dm · updated 12s ago')

    const revit = statusPillContent(connector({ modelTitle: 'Demo Building.rvt' }), 'live', now)
    expect([revit.short, revit.host, revit.state]).toEqual(['Live', 'Revit', 'Revit connected'])

    const off = statusPillContent(connector({ host: 'Rhino', connected: false }), 'live', now)
    expect([off.short, off.host]).toEqual(['Rhino offline', null])
    expect(statusPillContent(null, 'live', now).short).toBe('Waiting for Revit')
  })
})

describe('unclassified wording', () => {
  const site = [type('OST_GenericModel', 'Site', 'Paving', 1), type('OST_GenericModel', 'Site::Planting', 'Lawn', 3)]
  const sip = type('OST_Walls', 'Basic Wall', 'SIP Panel 6in', 2)

  it('counts unclassified Rhino objects in their own words', () => {
    expect(unpricedSummary({ unpriced: site }, 'Rhino')).toBe('4 objects unclassified')
    expect(unpricedSummary({ unpriced: [site[0]!] }, 'Rhino')).toBe('1 object unclassified')
    expect(unpricedSummary({ unpriced: [...site, sip] }, 'Rhino')).toBe('4 objects unclassified, 1 type unpriced (2 elements)')
  })

  it('keeps the type wording on Revit models, generic models included', () => {
    expect(unpricedSummary({ unpriced: [...site, sip] })).toBe('3 types unpriced (6 elements)')
    expect(unpricedSummary({ unpriced: [sip] }, 'Rhino')).toBe('1 type unpriced (2 elements)')
  })

  it('names the layer by its full path', () => {
    expect(layerPath(site[1]!)).toBe('Site::Planting::Lawn')
    expect(layerPath(type('OST_GenericModel', 'Rhino', 'Sketch', 1))).toBe('Sketch')
  })
})
