import { describe, expect, it } from 'vitest'
import type { LocationFactorDto } from '../../types/api'
import { groupLocations, locationHint } from './LocationSelect'

const sample: LocationFactorDto = { id: 's', regionCode: 'US-NAT', name: 'National average', factor: 1, isSample: true }
const clt: LocationFactorDto = {
  id: 'c', regionCode: 'US-CBSA-16740', name: 'Charlotte-Concord-Gastonia, NC-SC', factor: 0.9666, isSample: false,
  state: 'NC', laborFactor: 0.9165, laborShare: 0.4, basis: 'metro', sourceNote: 'BLS OEWS May 2025',
}
const eaglePass: LocationFactorDto = { ...clt, id: 'e', regionCode: 'US-CBSA-20580', name: 'Eagle Pass, TX', state: 'TX', laborFactor: 0.8888, basis: 'state' }

describe('groupLocations', () => {
  it('keeps SAMPLE rows in their own group, then one group per state in API order', () => {
    expect(groupLocations([sample, clt, eaglePass]).map((g) => [g.label, g.items.length])).toEqual([
      ['Sample factors', 1],
      ['NC', 1],
      ['TX', 1],
    ])
  })
})

describe('locationHint', () => {
  it('explains where a metro factor comes from', () => {
    expect(locationHint(clt)).toBe(
      'Labor ×0.92 from BLS OEWS May 2025, metro wages. Labor is taken as 40% of cost; materials and equipment are not adjusted.',
    )
    expect(locationHint(eaglePass)).toContain('TX average (too few trades reported for this metro)')
    expect(locationHint(sample)).toContain('SAMPLE')
  })
})
