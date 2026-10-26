import type { ConnectorStatus, EstimateDto } from '../../types/contracts'
import type { HubState } from '../../live/useLiveEstimate'
import { formatArea, formatPerSf } from '../../lib/format'
import { StatusPill } from '../../components/StatusPill'
import { SampleBadge } from '../../components/SampleBadge'
import { ExternalIcon } from '../../components/Icons'
import { ErrorState } from '../../components/EmptyState'
import { BudgetMeter, TotalCost } from '../overview/HeroRow'
import { TopDrivers } from '../drivers/TopDrivers'
import { StaleBanners } from './DashboardView'
import { DashboardSkeleton, NoModelYet } from './DashboardStates'

/**
 * `?embed=revit`: single column for Revit's docked pane (min width 320 px). Status pill,
 * total + delta, $/SF, budget bar, top drivers, unpriced count, link to the full dashboard.
 * No settings drawer, no timeline.
 */
export function EmbeddedDashboard({
  projectId,
  projectName,
  estimate,
  connector,
  hubState,
  liveError,
  onRetryLive,
  canSelect,
  onSelect,
  now,
}: {
  projectId: string
  projectName: string | undefined
  estimate: EstimateDto | null
  connector: ConnectorStatus | null
  hubState: HubState
  liveError: Error | null
  onRetryLive: () => void
  canSelect: boolean
  onSelect: (ids: readonly number[]) => void
  now: number
}) {
  const fullUrl = `${window.location.origin}/projects/${encodeURIComponent(projectId)}`
  const unpricedTypes = estimate?.unpriced.length ?? 0

  return (
    <main className="mx-auto flex min-w-[320px] max-w-[520px] flex-col gap-3 px-3 py-3">
      <div className="flex items-center gap-2">
        <h1 className="min-w-0 flex-1 truncate text-[13px] font-semibold text-text">{projectName ?? 'CostLive'}</h1>
        {estimate?.isSampleData && <SampleBadge compact />}
      </div>
      <StatusPill
        connector={connector}
        hubState={hubState}
        now={now}
        lastActivityAt={estimate?.lastChange?.at ?? estimate?.computedAt}
      />
      <StaleBanners estimate={estimate} connector={connector} hubState={hubState} onRetryLive={onRetryLive} now={now} />

      {!estimate ? (
        liveError && hubState === 'offline' ? (
          <div className="rounded-xl border border-border bg-surface">
            <ErrorState title="Can’t reach the CostLive server" message={liveError.message} onRetry={onRetryLive} />
          </div>
        ) : (
          <DashboardSkeleton />
        )
      ) : estimate.revision === 0 ? (
        <NoModelYet />
      ) : (
        <>
          <section className="rounded-xl border border-border bg-surface px-4 py-3.5 shadow-card" aria-label="Estimate summary">
            <div className="text-xs font-medium text-muted">Total cost</div>
            <TotalCost estimate={estimate} size="md" />
            <div className="mt-3 grid grid-cols-2 gap-3 border-t border-border pt-3">
              <div>
                <div className="text-xs text-muted">Cost per SF</div>
                <div className="mt-0.5 text-[17px] font-semibold text-text">{formatPerSf(estimate.costPerSf)}</div>
                <div className="text-[11px] text-muted tabular-nums">{formatArea(estimate.grossFloorAreaSf)} GFA</div>
              </div>
              <div className="min-w-0">
                <div className="text-xs text-muted">Budget</div>
                <BudgetMeter estimate={estimate} />
              </div>
            </div>
          </section>

          <TopDrivers estimate={estimate} onSelect={onSelect} canSelect={canSelect} compact />

          {unpricedTypes > 0 && (
            <a
              href={`${fullUrl}#unpriced`}
              target="_blank"
              rel="noopener noreferrer"
              className="flex items-center justify-between rounded-xl border border-warn-border bg-warn-wash px-4 py-2.5 text-[13px] font-medium text-warn"
            >
              <span>
                {unpricedTypes} {unpricedTypes === 1 ? 'type' : 'types'} unpriced
              </span>
              <span className="text-xs font-normal">Assign in dashboard</span>
            </a>
          )}
        </>
      )}

      <a
        href={fullUrl}
        target="_blank"
        rel="noopener noreferrer"
        className="inline-flex items-center justify-center gap-1.5 rounded-lg py-2 text-[13px] font-medium text-accent hover:underline"
      >
        Open full dashboard
        <ExternalIcon size={13} />
      </a>
    </main>
  )
}
