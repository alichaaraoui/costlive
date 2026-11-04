import { Link } from 'react-router'
import type { EstimateDto } from '../../types/contracts'
import { budgetView, NEAR_BAND, statusTone } from '../../lib/budget'
import { formatMoney, formatMoneyCompact, formatPercent } from '../../lib/format'
import { StatusChip } from '../../components/ui'

/**
 * Budget meter: the fill carries the status, the near band (3% under budget) is a hatched
 * zone, the budget is a hairline tick. Over budget, the fill runs past the tick.
 */
export function BudgetMeter({ estimate, compact = false }: { estimate: EstimateDto; compact?: boolean }) {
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
      className={`relative ${compact ? 'h-6' : 'h-8'}`}
    >
      <div className={`absolute inset-x-0 ${compact ? 'top-2' : 'top-3'} h-2 overflow-hidden rounded-full bg-sheet-3`}>
        <div className={`absolute inset-y-0 left-0 rounded-full transition-[width] duration-700 ease-out ${tone.fill}`} style={{ width: pct(estimate.totalCost) }} />
        <div
          className="absolute inset-y-0"
          style={{
            left: pct(v.budget * (1 - NEAR_BAND)),
            width: `calc(${pct(v.budget)} - ${pct(v.budget * (1 - NEAR_BAND))})`,
            backgroundImage: 'repeating-linear-gradient(135deg, color-mix(in srgb, var(--ink) 30%, transparent) 0 1px, transparent 1px 4px)',
          }}
        />
      </div>
      <div className={`absolute ${compact ? 'top-0.5 h-5' : 'top-1.5 h-5'} w-px bg-ink`} style={{ left: pct(v.budget) }} aria-hidden="true" />
    </div>
  )
}

export function BudgetGauge({ estimate, settingsHref }: { estimate: EstimateDto; settingsHref: string }) {
  const v = budgetView(estimate)
  return (
    <section aria-label="Budget" className="flex min-w-0 flex-col rounded-[10px] border border-rule bg-sheet px-6 pt-5 pb-6 lg:col-span-4">
      <div className="flex items-center justify-between gap-3">
        <h2 className="eyebrow">Budget</h2>
        {v.status !== 'None' && <StatusChip status={v.status} label={v.chip} size="sm" />}
      </div>
      {v.budget == null ? (
        <div className="mt-4 flex flex-1 flex-col">
          <p className="display text-[24px] leading-tight font-medium text-muted">No budget set</p>
          <p className="mt-2 text-[13px] text-muted">Set a target and CostLive warns you the moment a design move crosses it.</p>
          <Link to={settingsHref} className="mt-auto pt-5 text-[13px] font-medium text-accent-ink hover:underline">
            Set a budget →
          </Link>
        </div>
      ) : (
        <>
          <p className="display mt-4 text-[26px] leading-tight font-medium tracking-[-0.02em] text-ink" data-testid="budget-headline">
            {v.headline}
          </p>
          <p className="num mt-1 text-[13px] text-muted">
            {formatPercent(v.used ?? 0)} of the {formatMoneyCompact(v.budget)} budget
          </p>
          <div className="mt-auto pt-6">
            <BudgetMeter estimate={estimate} />
            <div className="num mt-1.5 flex justify-between text-[11.5px] text-muted">
              <span>Estimate {formatMoneyCompact(estimate.totalCost)}</span>
              <span title={formatMoney(v.budget)}>Budget {formatMoney(v.budget)}</span>
            </div>
            <p className="mt-3 flex items-center gap-1.5 text-[11.5px] text-muted">
              <span
                aria-hidden="true"
                className="inline-block h-2 w-4 rounded-[2px] border border-rule-strong"
                style={{ backgroundImage: 'repeating-linear-gradient(135deg, var(--rule-strong) 0 1px, transparent 1px 4px)' }}
              />
              Near budget = within {formatPercent(NEAR_BAND, 0)} under it
            </p>
          </div>
        </>
      )}
    </section>
  )
}
