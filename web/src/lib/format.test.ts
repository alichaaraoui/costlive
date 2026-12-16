import { describe, expect, it } from 'vitest'
import {
  escalationPercent,
  marketEscalationPercent,
  formatArea,
  formatCoverage,
  formatDelta,
  formatDeltaCompact,
  formatMoney,
  formatMoneyCompact,
  formatPercent,
  formatPerSf,
  formatQuantity,
  formatRate,
  formatRelativeTime,
} from './format'

const M = '−'

describe('formatMoney', () => {
  it('formats whole dollars with grouping', () => {
    expect(formatMoney(9558684.2)).toBe('$9,558,684')
    expect(formatMoney(0)).toBe('$0')
    expect(formatMoney(46344.49)).toBe('$46,344')
  })
  it('uses a real minus sign for negatives', () => {
    expect(formatMoney(-12400)).toBe(`${M}$12,400`)
    expect(formatMoney(-0.2)).toBe('$0')
  })
})

describe('formatRate', () => {
  it('uses 2 decimals for unit rates', () => {
    expect(formatRate(20.24)).toBe('$20.24')
    expect(formatRate(1058)).toBe('$1,058.00')
    expect(formatRate(8.7)).toBe('$8.70')
  })
})

describe('formatMoneyCompact', () => {
  it('shows millions with 2 decimals', () => {
    expect(formatMoneyCompact(9558684.2)).toBe('$9.56M')
    expect(formatMoneyCompact(9_800_000)).toBe('$9.80M')
    expect(formatMoneyCompact(12_345_678)).toBe('$12.35M')
    expect(formatMoneyCompact(999_999)).toBe('$1.00M')
  })
  it('shows thousands as k', () => {
    expect(formatMoneyCompact(312_400)).toBe('$312k')
    expect(formatMoneyCompact(241_315.8)).toBe('$241k')
    expect(formatMoneyCompact(4_200)).toBe('$4.2k')
    expect(formatMoneyCompact(4_000)).toBe('$4k')
  })
  it('keeps small values whole and signs negatives', () => {
    expect(formatMoneyCompact(850)).toBe('$850')
    expect(formatMoneyCompact(-1_250_000)).toBe(`${M}$1.25M`)
  })
})

describe('formatDelta', () => {
  it('always carries an explicit sign', () => {
    expect(formatDelta(46344)).toBe('+$46,344')
    expect(formatDelta(-12400)).toBe(`${M}$12,400`)
    expect(formatDelta(0)).toBe('$0')
    expect(formatDelta(0.4)).toBe('$0')
  })
  it('has a compact form', () => {
    expect(formatDeltaCompact(312_000)).toBe('+$312k')
    expect(formatDeltaCompact(-1_200_000)).toBe(`${M}$1.20M`)
  })
})

describe('percent and coverage', () => {
  it('formats fractions as percent', () => {
    expect(formatPercent(0.08)).toBe('8%')
    expect(formatPercent(0.1)).toBe('10%')
    expect(formatPercent(0.995)).toBe('99.5%')
    expect(formatPercent(0.1824, 1)).toBe('18.2%')
    expect(formatPercent(0.03)).toBe('3%')
  })
  it('never rounds coverage up to 100%', () => {
    expect(formatCoverage(610 / 613)).toBe('99.5%')
    expect(formatCoverage(0.9996)).toBe('99.9%')
    expect(formatCoverage(1)).toBe('100%')
    expect(formatCoverage(0.9)).toBe('90.0%')
  })
})

describe('quantities', () => {
  it('formats $/SF, area and quantity', () => {
    expect(formatPerSf(217.24)).toBe('$217.24')
    expect(formatPerSf(null)).toBe('—')
    expect(formatArea(44000)).toBe('44,000 SF')
    expect(formatQuantity(94.81, 'CY')).toBe('94.81 CY')
    expect(formatQuantity(36000, 'SF')).toBe('36,000 SF')
  })
})

describe('formatRelativeTime', () => {
  const now = Date.parse('2026-10-25T15:00:00Z')
  it('formats recent times', () => {
    expect(formatRelativeTime('2026-10-25T14:59:58Z', now)).toBe('just now')
    expect(formatRelativeTime('2026-10-25T14:59:48Z', now)).toBe('12s ago')
    expect(formatRelativeTime('2026-10-25T14:57:00Z', now)).toBe('3 min ago')
    expect(formatRelativeTime('2026-10-25T13:00:00Z', now)).toBe('2 h ago')
    expect(formatRelativeTime('2026-10-23T15:00:00Z', now)).toBe('2 d ago')
  })
  it('clamps future times and ignores bad input', () => {
    expect(formatRelativeTime('2026-10-25T15:00:30Z', now)).toBe('just now')
    expect(formatRelativeTime('not a date', now)).toBe('')
  })
})

describe('marketEscalationPercent', () => {
  it('matches spec 02 E23b', () => {
    expect(marketEscalationPercent(0.025, '2026-10-01', '2028-07-01', 0.04)).toBe(0.098)
    expect(marketEscalationPercent(0.012, '2026-07-01', '2026-07-01', 0.04)).toBe(0.012)
    expect(marketEscalationPercent(0.012, '2026-07-01', '2026-03-01', 0.04)).toBeNull()
  })
})

describe('escalationPercent', () => {
  it('matches spec 02 E23', () => {
    expect(escalationPercent('2026-01-01', '2028-07-01', 0.04)).toBe(0.1032)
    expect(escalationPercent('2026-01-01', '2027-01-01', 0.05)).toBe(0.05)
    expect(escalationPercent('2026-01-01', '2025-06-01', 0.04)).toBe(0)
  })
})
