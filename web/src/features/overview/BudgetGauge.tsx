import { Link } from 'react-router'
import type { EstimateDto } from '../../types/contracts'
import { budgetView, statusTone } from '../../lib/budget'
import { formatPercent } from '../../lib/format'
import { StatusChip } from '../../components/ui'

/**
 * One thin bar: the fill carries the budget status, the budget is a short hairline tick.
 * Over budget, the fill runs past the tick.
 */
export function BudgetMeter({ estimate }: { estimate: EstimateDto; compact?: boolean }) {
  const v = budgetView(estimate)
  if (v.budget == null) return null
  const max = Math.max(v.budget * 1.12, estimate.totalCost * 1.03)
  const pct = (n: number) => `${Math.min(100, (n / max) * 100)}%`
  const tone = statusTone[v.status]
  return (
    <div
      role="meter"
      aria-label="Estimate against budget"
      aria-valuemin={0}
      aria-valuemax={Math.round(max)}
      aria-valuenow={Math.round(estimate.totalCost)}
      aria-valuetext={`${v.headline}. ${formatPercent(v.used ?? 0)} of budget used.`}
      className="relative h-[9px]"
    >
      <div className="absolute inset-x-0 top-[4px] h-px bg-rule-strong" />
      <div className={`absolute top-[3px] left-0 h-[3px] transition-[width] duration-700 ease-out ${tone.fill}`} style={{ width: pct(estimate.totalCost) }} />
      <div className="absolute top-0 h-[9px] w-px bg-ink" style={{ left: pct(v.budget) }} aria-hidden="true" />
    </div>
  )
}

/** Budget in one sentence and one thin bar; the status word is the only color. */
export function BudgetGauge({ estimate, settingsHref }: { estimate: EstimateDto; settingsHref: string }) {
  const v = budgetView(estimate)
  return (
    <section aria-label="Budget" className="min-w-0">
      <h2 className="eyebrow">Budget</h2>
      {v.budget == null ? (
        <p className="mt-2 text-[20px] leading-snug text-muted">
          No budget set.{' '}
          <Link to={settingsHref} className="text-ink-2 underline decoration-rule-strong underline-offset-4 hover:text-ink hover:decoration-ink">
            Set a budget
          </Link>
        </p>
      ) : (
        <>
          <div className="mt-2 flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1">
            <p className="num text-[20px] leading-snug text-ink" data-testid="budget-headline">
              {v.sentence}
            </p>
            <StatusChip status={v.status} label={v.chip} size="sm" />
          </div>
          <div className="mt-4">
            <BudgetMeter estimate={estimate} />
          </div>
        </>
      )}
    </section>
  )
}
