import { hostOf } from '../../lib/host'
import { budgetView } from '../../lib/budget'
import { formatCoverage, formatPerSf } from '../../lib/format'
import { StatusPill } from '../../components/StatusPill'
import { StatusChip } from '../../components/ui'
import { TotalFigure, LastChange, RangeLine } from '../overview/HeroTotal'
import { BudgetMeter } from '../overview/BudgetGauge'
import { TopDrivers } from '../drivers/TopDrivers'
import { FeedList } from '../changes/ChangeFeed'
import { HeatmapToggle } from '../shell/HeatmapControl'
import { useProjectContext } from '../shell/ProjectContext'
import { Toasts } from '../shell/Toasts'
import { EstimateGate } from './DashboardStates'

const quietLink = 'text-ink-2 underline decoration-rule-strong underline-offset-4 hover:text-ink hover:decoration-ink'

/**
 * `?embed=revit`: Revit's docked pane (~360 px). The same calm system as the overview: the
 * total first, the budget sentence and bar, the heatmap switch, the drivers and last changes.
 * No rail, no charts (recharts never loads here).
 */
export function EmbeddedDashboard() {
  const ctx = useProjectContext()
  const { estimate, connector, live, now, project, projectId } = ctx
  const fullUrl = `${window.location.origin}/projects/${encodeURIComponent(projectId)}`

  return (
    <div className="min-h-screen bg-paper">
      <main className="mx-auto flex min-w-[300px] max-w-[520px] flex-col px-5 pt-4 pb-6">
        <header className="flex items-center gap-3">
          <h1 className="min-w-0 flex-1 truncate text-[13.5px] text-ink">{project.data?.name ?? 'CostLive'}</h1>
          <StatusPill connector={connector} hubState={live.hubState} now={now} lastActivityAt={estimate?.lastChange?.at ?? estimate?.computedAt} />
        </header>

        <EstimateGate compact>
          {(e) => {
            const b = budgetView(e)
            const unpriced = e.unpriced.length
            return (
              <div className="mt-7 flex flex-col">
                <section aria-label="Estimate summary">
                  <h2 className="eyebrow">Estimated total</h2>
                  <TotalFigure value={e.totalCost} className="mt-1 text-[48px] leading-none tracking-[-0.03em]" />
                  {e.range && <RangeLine range={e.range} className="mt-3 text-[13px] text-ink-2" />}
                  <div className="mt-1">
                    <LastChange estimate={e} now={now} compact />
                  </div>
                  <p className="num mt-3 text-[12px] text-muted">
                    {formatPerSf(e.costPerSf)} per SF · {formatCoverage(e.pricedCoverage)} priced
                  </p>
                </section>

                <section aria-label="Budget" className="mt-8">
                  {b.status === 'None' ? (
                    <p className="text-[13px] text-muted">No budget set for this project.</p>
                  ) : (
                    <>
                      <div className="flex items-baseline justify-between gap-2">
                        <p className="num text-[14px] text-ink" data-testid="budget-headline">
                          {b.sentence}
                        </p>
                        <StatusChip status={b.status} label={b.status === 'Over' ? 'Over' : b.status === 'Near' ? 'Near' : 'Under'} size="sm" />
                      </div>
                      <div className="mt-3">
                        <BudgetMeter estimate={e} />
                      </div>
                    </>
                  )}
                </section>

                <div className="mt-8 border-t border-rule pt-6">
                  <HeatmapToggle />
                </div>
                <div className="mt-8">
                  <TopDrivers estimate={e} onSelect={ctx.select} canSelect={live.canSelect} host={hostOf(ctx.connector)} compact />
                </div>

                {live.feed.length > 0 && (
                  <section aria-label="Last changes" className="mt-8">
                    <h2 className="eyebrow mb-1">Last changes</h2>
                    <FeedList rows={live.feed} now={now} limit={4} dense host={hostOf(connector)} />
                  </section>
                )}

                {unpriced > 0 && (
                  <p className="mt-6 text-[12.5px] text-muted">
                    <a href={`${fullUrl}/library?tab=mapping`} target="_blank" rel="noopener noreferrer" className={quietLink}>
                      {unpriced} {unpriced === 1 ? 'type' : 'types'} unpriced
                    </a>
                  </p>
                )}
              </div>
            )
          }}
        </EstimateGate>

        <div className="mt-8 flex items-center justify-between gap-3 text-[12.5px]">
          <a href={fullUrl} target="_blank" rel="noopener noreferrer" className={quietLink}>
            Open full dashboard
          </a>
          {estimate?.isSampleData && <span className="text-muted">Sample rates</span>}
        </div>
      </main>
      <Toasts toasts={ctx.toasts} onDismiss={ctx.dismiss} embedded />
    </div>
  )
}
