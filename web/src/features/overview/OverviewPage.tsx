import { EstimateGate } from '../dashboard/DashboardStates'
import { useProjectContext } from '../shell/ProjectContext'
import { HeroTotal } from './HeroTotal'
import { hostOf } from '../../lib/host'
import { BudgetGauge } from './BudgetGauge'
import { DivisionChart } from './DivisionChart'

/**
 * One number first, everything else on demand (spec 05 §4 Overview): the total with its range,
 * the budget in one sentence, and cost by division. Drivers, carbon, the change feed and the
 * timeline live on Breakdown and Changes.
 */
export function OverviewPage() {
  const ctx = useProjectContext()
  const base = `/projects/${encodeURIComponent(ctx.projectId)}`

  return (
    <EstimateGate>
      {(estimate) => (
        <div className="flex max-w-[1000px] flex-col pt-4 sm:pt-6">
          <div className="grid grid-cols-1 gap-x-16 gap-y-14 lg:grid-cols-[minmax(0,1fr)_minmax(0,340px)] lg:items-end">
            <HeroTotal estimate={estimate} now={ctx.now} mappingHref={`${base}/library?tab=mapping`} host={hostOf(ctx.connector)} />
            <BudgetGauge estimate={estimate} settingsHref={`${base}/settings`} />
          </div>
          <div className="mt-16 border-t border-rule pt-10">
            <DivisionChart estimate={estimate} breakdownHref={`${base}/breakdown`} />
          </div>
          {estimate.warnings.length > 0 && (
            <details className="mt-10 text-[13px] text-muted">
              <summary className="w-fit hover:text-ink">
                {estimate.warnings.length} {estimate.warnings.length === 1 ? 'note' : 'notes'} from the estimate
              </summary>
              <ul className="mt-2 list-disc pl-5 text-ink-2">
                {estimate.warnings.map((w) => (
                  <li key={w}>{w}</li>
                ))}
              </ul>
            </details>
          )}
        </div>
      )}
    </EstimateGate>
  )
}
