// Display formatting only. The dashboard never does money arithmetic beyond display (spec 01 §1).

const MINUS = '−'

const usd0 = new Intl.NumberFormat('en-US', {
  style: 'currency',
  currency: 'USD',
  maximumFractionDigits: 0,
})
const usd2 = new Intl.NumberFormat('en-US', {
  style: 'currency',
  currency: 'USD',
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
})
const int = new Intl.NumberFormat('en-US', { maximumFractionDigits: 0 })
const qty2 = new Intl.NumberFormat('en-US', { maximumFractionDigits: 2 })

/** Whole dollars: `$9,558,684`. Negative as `−$12,400`. */
export function formatMoney(value: number): string {
  const s = usd0.format(Math.abs(value))
  return isNegative(value) ? MINUS + s : s
}

/** Unit rates, 2 decimals: `$20.24`. */
export function formatRate(value: number): string {
  const s = usd2.format(Math.abs(value))
  return value < 0 ? MINUS + s : s
}

/**
 * Compact money for hero numbers and short labels.
 * ≥ $1M → `$9.56M`; ≥ $1k → `$312k` (one decimal under $10k: `$4.2k`); otherwise whole dollars.
 */
export function formatMoneyCompact(value: number): string {
  const abs = Math.abs(value)
  let s: string
  if (abs >= 999_995) {
    s = `$${(abs / 1_000_000).toFixed(2)}M`
  } else if (abs >= 10_000) {
    s = `$${Math.round(abs / 1000)}k`
  } else if (abs >= 1000) {
    s = `$${trimZeros((abs / 1000).toFixed(1))}k`
  } else {
    s = usd0.format(abs)
  }
  return isNegative(value) ? MINUS + s : s
}

/** Signed delta with an explicit sign, never color alone: `+$46,344`, `−$12,400`, `$0`. */
export function formatDelta(value: number): string {
  if (Math.round(value) === 0) return '$0'
  return (value > 0 ? '+' : MINUS) + usd0.format(Math.abs(value))
}

/** Signed compact delta: `+$46k`, `−$1.2M`. */
export function formatDeltaCompact(value: number): string {
  if (Math.round(value) === 0) return '$0'
  return (value > 0 ? '+' : '') + formatMoneyCompact(value)
}

/** Cost per square foot: `$217.24`. Null (no GFA) → `—`. */
export function formatPerSf(value: number | null | undefined): string {
  if (value == null) return '—'
  return formatRate(value)
}

/** Fraction to percent: 0.08 → `8%`, 0.995 → `99.5%`. */
export function formatPercent(fraction: number, digits = 1): string {
  const pct = fraction * 100
  const fixed = pct.toFixed(digits)
  return `${trimZeros(fixed)}%`
}

/**
 * Coverage never rounds up to 100%: 0.9996 → `99.9%`, and only exactly 1 reads `100%`.
 */
export function formatCoverage(fraction: number): string {
  if (fraction >= 1) return '100%'
  const floored = Math.floor(fraction * 1000) / 10
  return `${floored.toFixed(1)}%`
}

/** Quantity with unit: `11,000 SF`, `94.81 CY`, `3 EA`. */
export function formatQuantity(value: number, unit: string): string {
  return `${qty2.format(value)} ${unit}`
}

/** Whole square feet: `44,000 SF`. */
export function formatArea(sf: number): string {
  return `${int.format(sf)} SF`
}

export function formatCount(n: number): string {
  return int.format(n)
}

/**
 * Relative time: `just now`, `12s ago`, `3 min ago`, `2 h ago`, then a short date.
 * `now` is injectable for tests.
 */
export function formatRelativeTime(iso: string, now: number = Date.now()): string {
  const t = Date.parse(iso)
  if (Number.isNaN(t)) return ''
  const sec = Math.max(0, Math.round((now - t) / 1000))
  if (sec < 5) return 'just now'
  if (sec < 60) return `${sec}s ago`
  const min = Math.floor(sec / 60)
  if (min < 60) return `${min} min ago`
  const h = Math.floor(min / 60)
  if (h < 24) return `${h} h ago`
  const d = Math.floor(h / 24)
  if (d < 7) return `${d} d ago`
  return new Date(t).toLocaleDateString('en-US', { month: 'short', day: 'numeric' })
}

/** Clock time for chart axes and tooltips: `2:32 PM`. */
export function formatClock(iso: string): string {
  return new Date(iso).toLocaleTimeString('en-US', { hour: 'numeric', minute: '2-digit' })
}

function isNegative(value: number): boolean {
  return value < 0 && Math.round(Math.abs(value)) !== 0
}

function trimZeros(fixed: string): string {
  return fixed.includes('.') ? fixed.replace(/\.?0+$/, '') : fixed
}
