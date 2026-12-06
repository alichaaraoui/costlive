import type { ReactNode } from 'react'
import type { BudgetStatus, LineSource } from '../types/contracts'
import { statusTone } from '../lib/budget'
import { formatDelta, formatDeltaCompact } from '../lib/format'

/**
 * Budget status: a small dot plus words in the status color (never color alone). No fill,
 * no pill: status is the only color on screen, so it stays small.
 */
export function StatusChip({ status, label, size = 'md' }: { status: BudgetStatus; label: string; size?: 'sm' | 'md' }) {
  const tone = statusTone[status]
  return (
    <span
      data-status={status}
      className={`inline-flex shrink-0 items-center gap-1.5 whitespace-nowrap ${tone.text} ${size === 'sm' ? 'text-[12px]' : 'text-[13px]'}`}
    >
      <span aria-hidden="true" className={`size-1.5 rounded-full ${tone.fill}`} />
      {label}
    </span>
  )
}

const sourceStyle: Record<LineSource, { label: string; title: string }> = {
  Type: { label: 'Type', title: 'Priced by a rule on the element type' },
  Assembly: { label: 'Assembly', title: 'Priced layer by layer from the compound structure' },
  Room: { label: 'Room', title: 'Priced from room finish parameters' },
  Allowance: { label: 'Allowance', title: 'Per-GSF allowance; not modeled' },
}

/** How a line was priced (contracts §7.4). Missing source means Type. Plain grey words. */
export function SourceBadge({ source }: { source: LineSource | null | undefined }) {
  const s = sourceStyle[source ?? 'Type'] ?? sourceStyle.Type
  return (
    <span title={s.title} className="shrink-0 text-[12px] text-muted">
      {s.label}
    </span>
  )
}

/** Signed cost delta: plain ink text, the + / − sign carries direction. */
export function Delta({
  value,
  compact = false,
  className = '',
  muted = false,
}: {
  value: number
  compact?: boolean
  className?: string
  muted?: boolean
}) {
  const zero = Math.round(value) === 0
  const up = value > 0
  return (
    <span className={`num whitespace-nowrap ${muted || zero ? 'text-muted' : 'text-ink'} ${className}`}>
      {compact ? formatDeltaCompact(value) : formatDelta(value)}
      {!zero && <span className="sr-only">{up ? ' (cost up)' : ' (cost down)'}</span>}
    </span>
  )
}

/** Segmented control: quiet text options, the chosen one sits on a light grey fill. */
export function Segmented<T extends string>({
  value,
  options,
  onChange,
  label,
  size = 'sm',
}: {
  value: T
  options: readonly { value: T; label: ReactNode }[]
  onChange: (v: T) => void
  label: string
  size?: 'sm' | 'md'
}) {
  return (
    <div role="group" aria-label={label} className="inline-flex gap-0.5">
      {options.map((o) => (
        <button
          key={o.value}
          type="button"
          aria-pressed={value === o.value}
          onClick={() => onChange(o.value)}
          className={`rounded-[6px] whitespace-nowrap transition-colors ${size === 'sm' ? 'h-7 px-2.5 text-[12.5px]' : 'h-8 px-3 text-[13px]'} ${
            value === o.value ? 'bg-sheet-2 text-ink' : 'text-muted hover:text-ink'
          }`}
        >
          {o.label}
        </button>
      ))}
    </div>
  )
}

/** A thin horizontal meter (share of a whole). */
export function ShareBar({ fraction, className = '' }: { fraction: number; className?: string }) {
  const pct = Math.max(0, Math.min(1, fraction)) * 100
  return (
    <span aria-hidden="true" className={`block h-[2px] overflow-hidden bg-series-track ${className}`}>
      <span className="block h-full bg-series" style={{ width: `${pct}%` }} />
    </span>
  )
}

/** Placeholder note for features waiting on a backend milestone. */
export function ComingTag({ children }: { children: ReactNode }) {
  return <span className="text-[12px] text-muted">{children}</span>
}

/** Label / value pair used in ledgers and summary rows. */
export function Stat({ label, value, sub, className = '' }: { label: ReactNode; value: ReactNode; sub?: ReactNode; className?: string }) {
  return (
    <div className={`min-w-0 ${className}`}>
      <div className="eyebrow">{label}</div>
      <div className="num mt-1 text-[20px] leading-tight text-ink">{value}</div>
      {sub && <div className="mt-1 text-[12.5px] leading-snug text-muted">{sub}</div>}
    </div>
  )
}
