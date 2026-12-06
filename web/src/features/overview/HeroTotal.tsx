import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router'
import { ConnectorHosts, type ConnectorHost, type CostRangeDto, type EstimateDto } from '../../types/contracts'
import { formatCoverage, formatMoney, formatMoneyCompact, formatPerSf, formatRelativeTime, formatStage } from '../../lib/format'
import { useTweenedNumber } from '../../lib/motion'
import { Delta } from '../../components/ui'
import { HeatmapLink } from '../shell/HeatmapControl'
import { unpricedSummary } from '../../lib/host'

/** True for a moment after a newer revision arrives (drives the quiet highlight). */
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
    <span data-testid="total-cost" title={formatMoney(value)} className={`display num block font-normal text-ink ${className}`}>
      {formatMoneyCompact(tweened)}
    </span>
  )
}

export function FullTotal({ value, className = '' }: { value: number; className?: string }) {
  const tweened = useTweenedNumber(value)
  return <span className={`num ${className}`}>{formatMoney(tweened)}</span>
}

/** `Schematic Design` → `Schematic design`. */
export const stageSentence = (stage: string) => {
  const s = formatStage(stage)
  return s.charAt(0) + s.slice(1).toLowerCase()
}

/** The accuracy range as one quiet line: `Likely $8.46M – $11.95M · Schematic design`. */
export function RangeLine({ range, className = '' }: { range: CostRangeDto; className?: string }) {
  return (
    <p
      className={`num ${className}`}
      data-testid="range"
      title={`Likely between ${formatMoney(range.low)} and ${formatMoney(range.high)} at ${formatStage(range.stage)}`}
    >
      Likely {formatMoneyCompact(range.low)} – {formatMoneyCompact(range.high)} · {stageSentence(range.stage)}
    </p>
  )
}

/** Latest change as a small grey line: `+$46,344 since the last change · 2 min ago`. */
export function LastChange({ estimate, now, compact = false }: { estimate: EstimateDto; now: number; compact?: boolean }) {
  const flash = useJustChanged(estimate.revision)
  const c = estimate.lastChange
  if (!c || Math.abs(c.deltaCost) >= estimate.totalCost * 0.999) return null
  return (
    <p aria-live="polite" className={`text-muted ${compact ? 'text-[12px]' : 'text-[13px]'}`}>
      <span key={estimate.revision} className={`rounded-[4px] ${flash ? 'animate-chip-flash' : ''}`}>
        <Delta value={c.deltaCost} />
      </span>{' '}
      {compact ? '' : 'since the last change · '}
      {formatRelativeTime(c.at, now)}
    </p>
  )
}

/** Re-exported for older imports; the wording lives in `lib/host` (Rhino says "objects unclassified"). */
export { unpricedSummary }

/**
 * One number first: the total, very large and light, the likely range beneath it, then the
 * last change and one small line of context ($/SF, priced share, the coverage link only when
 * something is unpriced; `2 objects unclassified` on a Rhino model) with the "Color model in Revit"
 * (or "in Rhino") action.
 */
export function HeroTotal({
  estimate,
  now,
  mappingHref,
  host = ConnectorHosts.Revit,
}: {
  estimate: EstimateDto
  now: number
  mappingHref: string
  host?: ConnectorHost
}) {
  const unpriced = estimate.unpriced.length
  return (
    <section aria-label="Estimated total" className="min-w-0">
      <h2 className="eyebrow">Estimated total</h2>
      <TotalFigure value={estimate.totalCost} className="mt-2 text-[64px] leading-[1] tracking-[-0.035em] sm:text-[88px]" />
      {estimate.range ? (
        <RangeLine range={estimate.range} className="mt-4 text-[16px] text-ink-2" />
      ) : (
        <p className="mt-4 text-[16px] text-ink-2">
          <FullTotal value={estimate.totalCost} />
        </p>
      )}
      <div className="mt-1.5">
        <LastChange estimate={estimate} now={now} />
      </div>
      <div className="mt-8 flex flex-wrap items-baseline gap-x-6 gap-y-2 text-[13px] text-muted">
        <p className="num" data-testid="context-line">
          {formatPerSf(estimate.costPerSf)} per SF · <span data-testid="coverage">{formatCoverage(estimate.pricedCoverage)}</span> priced
          {unpriced > 0 && (
            <>
              {' · '}
              <Link to={mappingHref} className="text-ink-2 underline decoration-rule-strong underline-offset-4 hover:text-ink hover:decoration-ink">
                {unpricedSummary(estimate, host)}
              </Link>
            </>
          )}
        </p>
        <HeatmapLink />
      </div>
    </section>
  )
}
