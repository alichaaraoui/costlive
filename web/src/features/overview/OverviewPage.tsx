import { lazy, Suspense } from 'react'
import { Skeleton } from '../../components/Skeleton'
import { EstimateGate } from '../dashboard/DashboardStates'
import { useProjectContext } from '../shell/ProjectContext'
import { ChangeFeed, mergeFeed } from '../changes/ChangeFeed'
import { TopDrivers } from '../drivers/TopDrivers'
import { HeroTotal } from './HeroTotal'
import { BudgetGauge } from './BudgetGauge'
import { KpiStrip } from './KpiStrip'
import { DivisionChart } from './DivisionChart'

// recharts is the heaviest dependency; the embedded Revit pane never loads it.
const CostTimeline = lazy(() => import('../changes/CostTimeline').then((m) => ({ default: m.CostTimeline })))

export function OverviewPage() {
  const ctx = useProjectContext()
  const base = `/projects/${encodeURIComponent(ctx.projectId)}`
  const { timeline } = ctx

  return (
    <EstimateGate>
      {(estimate) => (
        <div className="flex flex-col gap-5">
          <div className="grid grid-cols-1 gap-5 lg:grid-cols-12">
            <HeroTotal estimate={estimate} now={ctx.now} />
            <BudgetGauge estimate={estimate} settingsHref={`${base}/settings`} />
          </div>
          <KpiStrip estimate={estimate} unpricedHref={`${base}/unpriced`} buildingType={ctx.project.data?.buildingType} />
          <div className="grid grid-cols-1 items-start gap-5 lg:grid-cols-12">
            <DivisionChart estimate={estimate} breakdownHref={`${base}/breakdown`} />
            <div className="flex min-w-0 flex-col gap-5 lg:col-span-4">
              <TopDrivers estimate={estimate} onSelect={ctx.select} canSelect={ctx.live.canSelect} />
              <ChangeFeed rows={mergeFeed(ctx.live.feed, timeline.data)} now={ctx.now} changesHref={`${base}/changes`} limit={5} />
            </div>
          </div>
          <Suspense fallback={<Skeleton className="h-[320px] w-full rounded-[10px]" />}>
            <CostTimeline
              points={timeline.data}
              budget={estimate.budget}
              isLoading={timeline.isLoading}
              error={timeline.error}
              onRetry={() => void timeline.refetch()}
            />
          </Suspense>
          {estimate.warnings.length > 0 && (
            <details className="rounded-[10px] border border-rule bg-sheet px-6 py-4 text-[13px] text-ink-2">
              <summary className="font-medium text-ink">
                {estimate.warnings.length} {estimate.warnings.length === 1 ? 'warning' : 'warnings'} from the estimate
              </summary>
              <ul className="mt-2 list-disc pl-5">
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
