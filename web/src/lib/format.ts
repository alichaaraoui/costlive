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

/** Share in a column, always one decimal so figures align: 0.02 → `2.0%`. */
export function formatShare(fraction: number): string {
  return `${(fraction * 100).toFixed(1)}%`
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

/** Embodied carbon: kg → `1,705 tCO₂e` (≥ 10 t) or `840 kgCO₂e`. */
export function formatCarbon(kg: number): string {
  if (Math.abs(kg) >= 10_000) return `${int.format(Math.round(kg / 1000))} tCO₂e`
  return `${int.format(Math.round(kg))} kgCO₂e`
}

/** Tonnes for table columns (header carries the unit): 8,976 kg → `9.0`, 510,400 kg → `510`. */
export function formatTonnes(kg: number): string {
  const t = kg / 1000
  return t >= 100 ? int.format(Math.round(t)) : t.toFixed(1)
}

/** Carbon intensity: `38.7 kg/SF`. */
export function formatCarbonPerSf(kgPerSf: number | null | undefined): string {
  if (kgPerSf == null) return '—'
  return `${kgPerSf.toFixed(1)} kg/SF`
}

/** Accuracy range: `$8.46M – $11.95M`. */
export function formatRange(low: number, high: number): string {
  return `${formatMoneyCompact(low)} – ${formatMoneyCompact(high)}`
}

/** Signed percent from a fraction: −0.15 → `−15%`, 0.2 → `+20%`. */
export function formatSignedPercent(fraction: number, digits = 1): string {
  if (Math.abs(fraction) < 0.0005) return '0%'
  return (fraction > 0 ? '+' : MINUS) + formatPercent(Math.abs(fraction), digits)
}

const stageLabels: Record<string, string> = {
  Concept: 'Concept',
  SchematicDesign: 'Schematic Design',
  DesignDevelopment: 'Design Development',
  ConstructionDocuments: 'Construction Documents',
}
const stageShort: Record<string, string> = {
  Concept: 'Concept',
  SchematicDesign: 'SD',
  DesignDevelopment: 'DD',
  ConstructionDocuments: 'CD',
}

/** `SchematicDesign` → `Schematic Design`. */
export function formatStage(stage: string): string {
  return stageLabels[stage] ?? stage
}

/** `SchematicDesign` → `SD`. */
export function formatStageShort(stage: string): string {
  return stageShort[stage] ?? stage
}

/**
 * Escalation percent from the cost index date to the construction midpoint (spec 02 §17):
 * `(1 + r)^n × (1 + r × d / 365) − 1` with n whole 365-day years and d the remaining days, to 4 decimals.
 * Display only; the API computes the priced value.
 */
export function escalationPercent(indexDate: string, midpoint: string, rate: number): number {
  const days = Math.round((Date.parse(`${midpoint}T00:00:00Z`) - Date.parse(`${indexDate}T00:00:00Z`)) / 86_400_000)
  if (!Number.isFinite(days) || days <= 0) return 0
  const factor = (1 + rate) ** Math.floor(days / 365) * (1 + (rate * (days % 365)) / 365)
  return Math.round((factor - 1) * 10_000) / 10_000
}

/**
 * Market basis (spec 02 §17): published growth to `knownThrough`, then the annual rate to the midpoint.
 * Null when the midpoint is before `knownThrough` (the API recomputes the published part then). Display only.
 */
export function marketEscalationPercent(knownPercent: number, knownThrough: string, midpoint: string, rate: number): number | null {
  const days = Math.round((Date.parse(`${midpoint}T00:00:00Z`) - Date.parse(`${knownThrough}T00:00:00Z`)) / 86_400_000)
  if (!Number.isFinite(days) || days < 0) return null
  const growth = (1 + rate) ** Math.floor(days / 365) * (1 + (rate * (days % 365)) / 365)
  return Math.round(((1 + knownPercent) * growth - 1) * 10_000) / 10_000
}

/** Date for lists: `Oct 25, 2026`. */
export function formatDate(iso: string): string {
  const t = Date.parse(iso)
  if (Number.isNaN(t)) return ''
  return new Date(t).toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric' })
}
