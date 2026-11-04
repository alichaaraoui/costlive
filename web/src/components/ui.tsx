import type { ReactNode } from 'react'
import { CircleAlert, CircleCheck, CircleMinus, TriangleAlert } from 'lucide-react'
import type { BudgetStatus, LineSource } from '../types/contracts'
import { statusTone } from '../lib/budget'
import { formatDelta, formatDeltaCompact } from '../lib/format'

const statusIcon: Record<BudgetStatus, typeof CircleCheck> = {
  None: CircleMinus,
  Under: CircleCheck,
  Near: TriangleAlert,
  Over: CircleAlert,
}

/** Budget status: icon + words + color (never color alone). */
export function StatusChip({ status, label, size = 'md' }: { status: BudgetStatus; label: string; size?: 'sm' | 'md' }) {
  const Icon = statusIcon[status]
  const tone = statusTone[status]
  return (
    <span
      data-status={status}
      className={`inline-flex shrink-0 items-center gap-1.5 rounded-full font-medium whitespace-nowrap ${tone.wash} ${tone.text} ${size === 'sm' ? 'h-6 px-2 text-[11.5px]' : 'h-7 px-2.5 text-[12px]'}`}
    >
      <Icon size={size === 'sm' ? 13 : 14} strokeWidth={2} aria-hidden="true" />
      {label}
    </span>
  )
}

const sourceStyle: Record<LineSource, { label: string; title: string }> = {
  Type: { label: 'Type', title: 'Priced by a rule on the Revit type' },
  Assembly: { label: 'Assembly', title: 'Priced layer by layer from the compound structure' },
  Room: { label: 'Room', title: 'Priced from room finish parameters' },
  Allowance: { label: 'Allowance', title: 'Per-GSF allowance; not modeled' },
}

/** How a line was priced (contracts §7.4). Missing source means Type. */
export function SourceBadge({ source }: { source: LineSource | null | undefined }) {
  const s = sourceStyle[source ?? 'Type'] ?? sourceStyle.Type
  const filled = source === 'Assembly' || source === 'Room'
  return (
    <span
      title={s.title}
      className={`inline-flex h-[19px] shrink-0 items-center rounded-[4px] px-1.5 text-[10.5px] font-medium tracking-[0.02em] ${
        filled
          ? 'bg-accent-wash text-accent-ink'
          : source === 'Allowance'
            ? 'border border-dashed border-rule-strong text-muted'
            : 'border border-rule text-muted'
      }`}
    >
      {s.label}
    </span>
  )
}

/**
 * Signed cost delta. Text stays ink; a small glyph in the diverging pair (decrease blue,
 * increase clay) carries direction alongside the explicit + / − sign.
 */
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
    <span className={`num inline-flex items-center gap-1 whitespace-nowrap ${muted || zero ? 'text-muted' : 'text-ink'} ${className}`}>
      {!zero && (
        <svg width="8" height="8" viewBox="0 0 8 8" aria-hidden="true" className={up ? 'text-inc' : 'text-dec'}>
          {up ? <path d="M4 0.8 7.6 7H0.4Z" fill="currentColor" /> : <path d="M4 7.2 0.4 1h7.2Z" fill="currentColor" />}
        </svg>
      )}
      {compact ? formatDeltaCompact(value) : formatDelta(value)}
      {!zero && <span className="sr-only">{up ? ' (cost up)' : ' (cost down)'}</span>}
    </span>
  )
}

/** Segmented control (radio-like buttons). */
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
    <div role="group" aria-label={label} className="inline-flex rounded-[7px] border border-rule bg-sheet-2 p-0.5">
      {options.map((o) => (
        <button
          key={o.value}
          type="button"
          aria-pressed={value === o.value}
          onClick={() => onChange(o.value)}
          className={`rounded-[5px] font-medium whitespace-nowrap transition-colors ${size === 'sm' ? 'h-6 px-2.5 text-[12px]' : 'h-8 px-3 text-[13px]'} ${
            value === o.value ? 'bg-sheet text-ink shadow-[0_0_0_1px_var(--rule)]' : 'text-muted hover:text-ink'
          }`}
        >
          {o.label}
        </button>
      ))}
    </div>
  )
}

/** A thin horizontal meter (share of a whole). Track is a lighter step of the same hue. */
export function ShareBar({ fraction, className = '' }: { fraction: number; className?: string }) {
  const pct = Math.max(0, Math.min(1, fraction)) * 100
  return (
    <span aria-hidden="true" className={`block h-1 overflow-hidden rounded-full bg-series-track ${className}`}>
      <span className="block h-full rounded-full bg-series" style={{ width: `${pct}%` }} />
    </span>
  )
}

/** Placeholder note for features waiting on a backend milestone. */
export function ComingTag({ children }: { children: ReactNode }) {
  return (
    <span className="inline-flex h-[22px] items-center rounded-full border border-rule-strong px-2 text-[11px] font-medium text-muted">
      {children}
    </span>
  )
}

/** Label / value pair used in ledgers and KPI cells. */
export function Stat({ label, value, sub, className = '' }: { label: ReactNode; value: ReactNode; sub?: ReactNode; className?: string }) {
  return (
    <div className={`min-w-0 ${className}`}>
      <div className="eyebrow">{label}</div>
      <div className="num mt-2 text-[22px] leading-tight font-medium tracking-[-0.015em] text-ink">{value}</div>
      {sub && <div className="mt-1 text-[12.5px] leading-snug text-muted">{sub}</div>}
    </div>
  )
}
