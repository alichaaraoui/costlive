import { useEffect, useRef, useState } from 'react'
import type { CostRangeDto, EstimateDto } from '../../types/contracts'
import {
  formatMoney,
  formatMoneyCompact,
  formatRelativeTime,
  formatSignedPercent,
  formatStage,
} from '../../lib/format'
import { useTweenedNumber } from '../../lib/motion'
import { Delta } from '../../components/ui'
import { SampleBadge } from '../../components/SampleBadge'

/** True for a moment after a newer revision arrives (drives the delta highlight). */
export function useJustChanged(revision: number, ms = 2200): boolean {
  const [on, setOn] = useState(false)
  const last = useRef(revision)
  useEffect(() => {
    if (revision <= last.current) return
    last.current = revision
    setOn(true)
    const t = setTimeout(() => setOn(false), ms)
    return () => clearTimeout(t)
  }, [revision, ms])
  return on
}

/** The big number, tweened. Compact (`$9.96M`) with the full value in the title. */
export function TotalFigure({ value, className = '' }: { value: number; className?: string }) {
  const tweened = useTweenedNumber(value)
  return (
    <span data-testid="total-cost" title={formatMoney(value)} className={`display num font-medium text-ink ${className}`}>
      {formatMoneyCompact(tweened)}
    </span>
  )
}

export function FullTotal({ value, className = '' }: { value: number; className?: string }) {
  const tweened = useTweenedNumber(value)
  return <span className={`num ${className}`}>{formatMoney(tweened)}</span>
}

/** Delta of the latest change with its age: `▲ +$46,344 since the last change · 2 min ago`. */
export function LastChange({ estimate, now, compact = false }: { estimate: EstimateDto; now: number; compact?: boolean }) {
  const flash = useJustChanged(estimate.revision)
  const c = estimate.lastChange
  if (!c || Math.abs(c.deltaCost) >= estimate.totalCost * 0.999) return null
  return (
    <p aria-live="polite" className={`flex flex-wrap items-center gap-x-2 gap-y-0.5 ${compact ? 'text-[12px]' : 'text-[13px]'}`}>
      <span
        key={estimate.revision}
        className={`rounded-[5px] px-1.5 py-0.5 font-medium transition-colors duration-700 ${flash ? 'bg-accent-wash' : 'bg-sheet-2'}`}
      >
        <Delta value={c.deltaCost} />
      </span>
      <span className="text-muted">
        {compact ? '' : 'since the last change · '}
        {formatRelativeTime(c.at, now)}
      </span>
    </p>
  )
}

/**
 * Accuracy range as a band on one scale with the estimate and the budget (contracts §7.4).
 * Labels: range ends below the track, budget above it, so they never collide.
 */
export function RangeBand({ range, total, budget, compact = false }: { range: CostRangeDto; total: number; budget?: number | null; compact?: boolean }) {
  const lo = Math.min(range.low, budget ?? Infinity)
  const hi = Math.max(range.high, budget ?? -Infinity)
  const pad = (hi - lo) * 0.1
  const d0 = lo - pad
  const span = hi + pad - d0
  const x = (v: number) => `${((v - d0) / span) * 100}%`
  const w = (a: number, b: number) => `${((b - a) / span) * 100}%`
  const label = `Likely between ${formatMoney(range.low)} and ${formatMoney(range.high)} at ${formatStage(range.stage)}`
  return (
    <figure className="m-0">
      <div role="img" aria-label={label} className={`relative h-[46px]`}>
        {/* budget label above the track */}
        {budget != null && (
          <span
            className="num absolute top-0 -translate-x-1/2 text-[11px] whitespace-nowrap text-ink-2"
            style={{ left: `clamp(36px, ${x(budget)}, calc(100% - 36px))` }}
          >
            Budget {formatMoneyCompact(budget)}
          </span>
        )}
        <div className={`absolute inset-x-0 top-[21px] h-px bg-rule-strong`} />
        <div
          className={`absolute top-[17px] h-[9px] rounded-full bg-accent-wash-2`}
          style={{ left: x(range.low), width: w(range.low, range.high) }}
        />
        {budget != null && (
          <div className={`absolute top-[15px] h-[13px] w-px bg-ink`} style={{ left: x(budget) }} />
        )}
        <div
          className={`absolute top-[15px] size-[13px] -translate-x-1/2 rounded-full border-2 border-sheet bg-accent`}
          style={{ left: x(total) }}
          title={`Estimate ${formatMoney(total)}`}
        />
        <span className={`num absolute top-[31px] text-[11px] text-muted`} style={{ left: x(range.low) }}>
          {formatMoneyCompact(range.low)}
        </span>
        <span
          className={`num absolute top-[31px] -translate-x-full text-[11px] text-muted`}
          style={{ left: x(range.high) }}
        >
          {formatMoneyCompact(range.high)}
        </span>
      </div>
      {!compact && (
        <figcaption className="mt-2 text-[13px] text-ink-2">
          Likely <span className="num font-medium text-ink">{formatMoneyCompact(range.low)} – {formatMoneyCompact(range.high)}</span> at{' '}
          {formatStage(range.stage)}
          <span className="num text-muted">
            {' '}
            ({formatSignedPercent(range.lowPercent, 0)} / {formatSignedPercent(range.highPercent, 0)})
          </span>
        </figcaption>
      )}
    </figure>
  )
}

export function HeroTotal({ estimate, now }: { estimate: EstimateDto; now: number }) {
  return (
    <section aria-label="Estimated total" className="flex min-w-0 flex-col rounded-[10px] border border-rule bg-sheet px-6 pt-5 pb-6 sm:px-7 lg:col-span-8">
      <div className="flex items-center justify-between gap-3">
        <h2 className="eyebrow">Estimated total cost</h2>
        <div className="flex items-center gap-2">
          {estimate.range && (
            <span className="inline-flex h-[22px] items-center rounded-full border border-rule px-2 text-[11px] font-medium text-ink-2">
              {formatStage(estimate.range.stage)}
            </span>
          )}
          {estimate.isSampleData && <SampleBadge compact />}
        </div>
      </div>
      <div className="mt-4 flex flex-wrap items-end gap-x-5 gap-y-2">
        <TotalFigure value={estimate.totalCost} className="text-[56px] leading-[0.95] tracking-[-0.04em] sm:text-[68px]" />
        <div className="pb-1.5">
          <FullTotal value={estimate.totalCost} className="block text-[13px] text-muted" />
          <LastChange estimate={estimate} now={now} />
        </div>
      </div>
      {estimate.range ? (
        <div className="mt-auto pt-7">
          <RangeBand range={estimate.range} total={estimate.totalCost} budget={estimate.budget} />
        </div>
      ) : (
        <p className="mt-6 text-[13px] text-muted">Direct cost {formatMoney(estimate.directCost)} plus markups.</p>
      )}
    </section>
  )
}
