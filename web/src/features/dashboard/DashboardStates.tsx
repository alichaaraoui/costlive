import type { ReactNode } from 'react'
import { Link } from 'react-router'
import { Skeleton, SkeletonCard } from '../../components/Skeleton'
import { EmptyState, ErrorState } from '../../components/EmptyState'
import { Banner } from '../../components/Banner'
import { Button } from '../../components/Button'
import { formatRelativeTime } from '../../lib/format'
import type { ConnectorStatus, EstimateDto } from '../../types/contracts'
import type { HubState } from '../../live/useLiveEstimate'
import { useProjectContext } from '../shell/ProjectContext'

export function DashboardSkeleton({ compact = false }: { compact?: boolean }) {
  if (compact) {
    return (
      <div className="flex flex-col gap-3" aria-busy="true" aria-label="Loading estimate">
        <SkeletonCard lines={4} />
        <SkeletonCard lines={5} />
      </div>
    )
  }
  return (
    <div className="flex flex-col gap-5" aria-busy="true" aria-label="Loading estimate">
      <div className="grid grid-cols-1 gap-5 lg:grid-cols-12">
        <div className="rounded-[10px] border border-rule bg-sheet px-6 py-6 lg:col-span-8">
          <Skeleton className="h-2.5 w-32" />
          <Skeleton className="mt-5 h-14 w-64" />
          <Skeleton className="mt-6 h-2 w-full" />
          <Skeleton className="mt-3 h-3 w-56" />
        </div>
        <SkeletonCard lines={4} className="lg:col-span-4" />
      </div>
      <SkeletonCard lines={3} />
      <div className="grid grid-cols-1 gap-5 lg:grid-cols-12">
        <SkeletonCard lines={9} className="lg:col-span-8" />
        <SkeletonCard lines={7} className="lg:col-span-4" />
      </div>
    </div>
  )
}

/** revision = 0: nothing has been pushed for this project yet. */
export function NoModelYet({ compact = false }: { compact?: boolean }) {
  return (
    <div className="rounded-[10px] border border-dashed border-rule-strong bg-sheet">
      <EmptyState
        compact={compact}
        title="Open your model in Revit and click Connect"
        icon={
          <svg width="56" height="44" viewBox="0 0 56 44" fill="none" aria-hidden="true">
            <path d="M4 40h48" stroke="currentColor" strokeWidth="1.2" />
            <path d="M10 40V18l14-10 14 10v22" stroke="currentColor" strokeWidth="1.2" />
            <path d="M38 40V26h10v14" stroke="currentColor" strokeWidth="1.2" />
            <path d="M18 40v-9h12v9" stroke="currentColor" strokeWidth="1.2" />
            <path d="M24 2v4M2 18h4M50 18h4" stroke="currentColor" strokeWidth="1.2" strokeLinecap="round" opacity=".5" />
          </svg>
        }
      >
        <p>The estimate appears a moment after the CostLive add-in sends the model. Every change you make in Revit updates it live.</p>
        {import.meta.env.DEV && !compact && (
          <div className="mt-5 rounded-[8px] border border-rule bg-sheet-2 px-4 py-3 text-left">
            <p className="text-[12px] font-medium text-ink-2">No Revit at hand? Run the fake driver, or open the demo:</p>
            <code className="mono mt-1.5 block overflow-x-auto text-[12px] whitespace-nowrap text-ink">
              dotnet run --project tools/CostLive.FakeRevit -- --loop
            </code>
            <a href="/demo?demo=1" className="mt-2 inline-block text-[12px] font-medium text-accent-ink hover:underline">
              Open the demo →
            </a>
          </div>
        )}
      </EmptyState>
    </div>
  )
}

/** Stale and offline states: everything stays readable (spec 05 §6). */
export function StaleBanners({
  estimate,
  connector,
  hubState,
  onRetryLive,
  now,
}: {
  estimate: EstimateDto | null
  connector: ConnectorStatus | null
  hubState: HubState
  onRetryLive: () => void
  now: number
}) {
  if (!estimate) return null
  return (
    <>
      {hubState === 'offline' && (
        <Banner
          tone="error"
          action={
            <Button size="sm" variant="secondary" onClick={onRetryLive}>
              Retry now
            </Button>
          }
        >
          Live updates paused: can’t reach the CostLive server. Retrying…
        </Banner>
      )}
      {estimate.revision > 0 && connector && !connector.connected && (
        <Banner tone="warn">
          Revit disconnected. Showing the last estimate from {formatRelativeTime(connector.lastSeenAt ?? estimate.computedAt, now)}.
        </Banner>
      )}
    </>
  )
}

/**
 * Renders `children(estimate)` once a priced estimate exists; otherwise the loading, error
 * or no-model state. Banners for stale data sit above the content.
 */
export function EstimateGate({ children, compact = false }: { children: (estimate: EstimateDto) => ReactNode; compact?: boolean }) {
  const { estimate, live, connector, now, project } = useProjectContext()
  let body: ReactNode
  if (!estimate) {
    body =
      live.error && live.hubState === 'offline' ? (
        <div className="rounded-[10px] border border-rule bg-sheet">
          <ErrorState title="Can’t reach the CostLive server" message={live.error.message} onRetry={live.retry} />
        </div>
      ) : (
        <DashboardSkeleton compact={compact} />
      )
  } else if (estimate.revision === 0) {
    body = <NoModelYet compact={compact} />
  } else {
    body = children(estimate)
  }
  return (
    <div className="flex flex-col gap-5">
      {project.error && (
        <Banner
          tone="error"
          action={
            <Button size="sm" variant="secondary" onClick={() => void project.refetch()}>
              Retry
            </Button>
          }
        >
          Couldn’t load project details. {project.error.message}
        </Banner>
      )}
      <StaleBanners estimate={estimate} connector={connector} hubState={live.hubState} onRetryLive={live.retry} now={now} />
      {body}
    </div>
  )
}

export function BackToOverview() {
  const { projectId } = useProjectContext()
  return (
    <Link to={`/projects/${projectId}`} className="text-[13px] font-medium text-accent-ink hover:underline">
      Back to overview
    </Link>
  )
}
