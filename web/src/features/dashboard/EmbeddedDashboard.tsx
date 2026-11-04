import { ExternalLink } from 'lucide-react'
import { budgetView } from '../../lib/budget'
import { formatCarbon, formatCoverage, formatPerSf, formatStageShort } from '../../lib/format'
import { StatusPill } from '../../components/StatusPill'
import { SampleBadge } from '../../components/SampleBadge'
import { LogoMark } from '../../components/Icons'
import { StatusChip } from '../../components/ui'
import { TotalFigure, LastChange, RangeBand } from '../overview/HeroTotal'
import { BudgetMeter } from '../overview/BudgetGauge'
import { TopDrivers } from '../drivers/TopDrivers'
import { FeedList } from '../changes/ChangeFeed'
import { HeatmapToggle } from '../shell/HeatmapControl'
import { useProjectContext } from '../shell/ProjectContext'
import { Toasts } from '../shell/Toasts'
import { EstimateGate } from './DashboardStates'

const Rule = () => <div className="h-px bg-rule" aria-hidden="true" />

/**
 * `?embed=revit`: Revit's docked pane (~360 px). Total and range, budget status, the heatmap
 * switch, top drivers and the last changes. No rail, no charts (recharts never loads here).
 */
export function EmbeddedDashboard() {
  const ctx = useProjectContext()
  const { estimate, connector, live, now, project, projectId } = ctx
  const fullUrl = `${window.location.origin}/projects/${encodeURIComponent(projectId)}`

  return (
    <div className="min-h-screen bg-sheet">
      <main className="mx-auto flex min-w-[300px] max-w-[520px] flex-col gap-4 px-4 pt-3 pb-5">
        <header className="flex items-center gap-2">
          <LogoMark size={18} />
          <h1 className="min-w-0 flex-1 truncate text-[13px] font-semibold text-ink">{project.data?.name ?? 'CostLive'}</h1>
          {estimate?.isSampleData && <SampleBadge compact />}
        </header>
        <StatusPill connector={connector} hubState={live.hubState} now={now} lastActivityAt={estimate?.lastChange?.at ?? estimate?.computedAt} hideModel />

        <EstimateGate compact>
          {(e) => {
            const b = budgetView(e)
            const unpriced = e.unpriced.length
            return (
              <div className="flex flex-col gap-4">
                <section aria-label="Estimate summary">
                  <div className="flex items-center justify-between">
                    <h2 className="eyebrow">Estimated total</h2>
                    {e.range && <span className="text-[11px] font-medium text-muted">{formatStageShort(e.range.stage)} range</span>}
                  </div>
                  <div className="mt-2 flex flex-wrap items-end justify-between gap-x-3 gap-y-1">
                    <TotalFigure value={e.totalCost} className="text-[40px] leading-none tracking-[-0.035em]" />
                    <LastChange estimate={e} now={now} compact />
                  </div>
                  {e.range && (
                    <div className="mt-3">
                      <RangeBand range={e.range} total={e.totalCost} budget={e.budget} compact />
                    </div>
                  )}
                </section>

                <section aria-label="Budget" className="rounded-[9px] border border-rule bg-paper px-3.5 py-3">
                  {b.status === 'None' ? (
                    <p className="text-[12.5px] text-muted">No budget set for this project.</p>
                  ) : (
                    <>
                      <div className="flex items-center justify-between gap-2">
                        <p className="text-[13.5px] font-semibold text-ink" data-testid="budget-headline">
                          {b.headline}
                        </p>
                        <StatusChip status={b.status} label={b.status === 'Over' ? 'Over' : b.status === 'Near' ? 'Near' : 'Under'} size="sm" />
                      </div>
                      <div className="mt-1.5">
                        <BudgetMeter estimate={e} compact />
                      </div>
                    </>
                  )}
                </section>

                <dl className="grid grid-cols-3 text-[11.5px] [&>div+div]:border-l [&>div+div]:border-rule [&>div+div]:pl-3">
                  <div>
                    <dt className="text-muted">Per SF</dt>
                    <dd className="num mt-0.5 text-[14px] font-medium text-ink">{formatPerSf(e.costPerSf)}</dd>
                  </div>
                  <div>
                    <dt className="text-muted">Priced</dt>
                    <dd className="num mt-0.5 text-[14px] font-medium text-ink">{formatCoverage(e.pricedCoverage)}</dd>
                  </div>
                  <div>
                    <dt className="text-muted">Carbon</dt>
                    <dd className="num mt-0.5 text-[14px] font-medium text-ink">{e.carbon ? formatCarbon(e.carbon.totalKgCo2e).replace('CO₂e', '') : '—'}</dd>
                  </div>
                </dl>

                <Rule />
                <HeatmapToggle />
                <Rule />
                <TopDrivers estimate={e} onSelect={ctx.select} canSelect={live.canSelect} compact />

                {live.feed.length > 0 && (
                  <>
                    <Rule />
                    <section aria-label="Last changes">
                      <h2 className="eyebrow mb-1">Last changes</h2>
                      <FeedList rows={live.feed} now={now} limit={4} dense />
                    </section>
                  </>
                )}

                {unpriced > 0 && (
                  <a
                    href={`${fullUrl}/unpriced`}
                    target="_blank"
                    rel="noopener noreferrer"
                    className="flex items-center justify-between rounded-[8px] border border-near/30 bg-near-wash px-3.5 py-2.5 text-[12.5px]"
                  >
                    <span className="font-medium text-ink">
                      {unpriced} {unpriced === 1 ? 'type' : 'types'} unpriced
                    </span>
                    <span className="text-near">Assign in dashboard</span>
                  </a>
                )}
              </div>
            )
          }}
        </EstimateGate>

        <a
          href={fullUrl}
          target="_blank"
          rel="noopener noreferrer"
          className="inline-flex h-9 items-center justify-center gap-1.5 rounded-[7px] border border-rule text-[12.5px] font-medium text-accent-ink hover:bg-paper"
        >
          Open full dashboard
          <ExternalLink size={13} aria-hidden="true" />
        </a>
      </main>
      <Toasts toasts={ctx.toasts} onDismiss={ctx.dismiss} embedded />
    </div>
  )
}
