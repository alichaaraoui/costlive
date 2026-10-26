import { lazy, Suspense, useCallback } from 'react'
import type { ProjectDetail, TimelinePoint } from '../../types/api'
import type { ConnectorStatus, EstimateDto } from '../../types/contracts'
import type { FeedItem, HubState } from '../../live/useLiveEstimate'
import { formatRelativeTime } from '../../lib/format'
import { Banner } from '../../components/Banner'
import { Button } from '../../components/Button'
import { ErrorState } from '../../components/EmptyState'
import { HeroRow } from '../overview/HeroRow'
import { DivisionBreakdown } from '../overview/DivisionBreakdown'
import { TopDrivers } from '../drivers/TopDrivers'
import { ChangeFeed, mergeFeed } from '../changes/ChangeFeed'
import { Skeleton } from '../../components/Skeleton'
import { UnpricedPanel } from '../unpriced/UnpricedPanel'
import { DashboardSkeleton, NoModelYet } from './DashboardStates'

// recharts is the heaviest dependency; the embedded Revit pane never loads it.
const CostTimeline = lazy(() => import('../changes/CostTimeline').then((m) => ({ default: m.CostTimeline })))

export interface DashboardViewProps {
  projectId: string
  project: ProjectDetail | undefined
  projectError?: Error | null
  onRetryProject?: () => void
  estimate: EstimateDto | null
  connector: ConnectorStatus | null
  hubState: HubState
  liveError: Error | null
  onRetryLive: () => void
  feed: FeedItem[]
  timeline: TimelinePoint[] | undefined
  timelineLoading: boolean
  timelineError: Error | null
  onRetryTimeline: () => void
  canSelect: boolean
  onSelect: (ids: readonly number[]) => void
  onOpenSettings?: () => void
  now: number
}

/** Connector offline while an estimate exists: everything stays readable (spec 05 §6). */
export function StaleBanners({
  estimate,
  connector,
  hubState,
  onRetryLive,
  now,
}: Pick<DashboardViewProps, 'estimate' | 'connector' | 'hubState' | 'onRetryLive' | 'now'>) {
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
          Revit disconnected. Showing the last estimate from{' '}
          {formatRelativeTime(connector.lastSeenAt ?? estimate.computedAt, now)}.
        </Banner>
      )}
    </>
  )
}

export function DashboardView(props: DashboardViewProps) {
  const { estimate, project, hubState, liveError, onRetryLive, canSelect, onSelect, now } = props

  const showUnpriced = useCallback(() => {
    const el = document.getElementById('unpriced')
    el?.scrollIntoView({ behavior: 'smooth', block: 'start' })
    el?.querySelector<HTMLElement>('button:not([disabled])')?.focus({ preventScroll: true })
  }, [])

  let content: React.ReactNode
  if (!estimate) {
    content =
      liveError && hubState === 'offline' ? (
        <div className="rounded-xl border border-border bg-surface shadow-card">
          <ErrorState title="Can’t reach the CostLive server" message={liveError.message} onRetry={onRetryLive} />
        </div>
      ) : (
        <DashboardSkeleton />
      )
  } else if (estimate.revision === 0) {
    content = <NoModelYet />
  } else {
    content = (
      <>
        <HeroRow estimate={estimate} onShowUnpriced={showUnpriced} onSetBudget={props.onOpenSettings} />
        <div className="grid grid-cols-1 gap-4 lg:grid-cols-12">
          <div className="flex min-w-0 flex-col gap-4 lg:col-span-8">
            <DivisionBreakdown estimate={estimate} onSelect={onSelect} canSelect={canSelect} />
            <Suspense fallback={<Skeleton className="h-[290px] w-full rounded-xl" />}>
              <CostTimeline
                points={props.timeline}
                budget={estimate.budget}
                isLoading={props.timelineLoading}
                error={props.timelineError}
                onRetry={props.onRetryTimeline}
              />
            </Suspense>
          </div>
          <div className="flex min-w-0 flex-col gap-4 lg:col-span-4">
            <TopDrivers estimate={estimate} onSelect={onSelect} canSelect={canSelect} />
            <UnpricedPanel
              estimate={estimate}
              projectId={props.projectId}
              libraryId={project?.costLibrary.id}
              isSampleLibrary={project?.costLibrary.isSample}
              onSelect={onSelect}
              canSelect={canSelect}
            />
            <ChangeFeed rows={mergeFeed(props.feed, props.timeline)} now={now} />
          </div>
        </div>
        {estimate.warnings.length > 0 && (
          <details className="rounded-xl border border-border bg-surface px-5 py-3 text-[13px] text-text-2">
            <summary className="font-medium text-text">
              {estimate.warnings.length} {estimate.warnings.length === 1 ? 'warning' : 'warnings'} from the estimate
            </summary>
            <ul className="mt-2 list-disc pl-5">
              {estimate.warnings.map((w) => (
                <li key={w}>{w}</li>
              ))}
            </ul>
          </details>
        )}
      </>
    )
  }

  return (
    <main className="mx-auto flex max-w-[1320px] flex-col gap-4 px-4 py-6 sm:px-6">
      {props.projectError && (
        <Banner
          tone="error"
          action={
            props.onRetryProject && (
              <Button size="sm" variant="secondary" onClick={props.onRetryProject}>
                Retry
              </Button>
            )
          }
        >
          Couldn’t load project details. {props.projectError.message}
        </Banner>
      )}
      <StaleBanners {...props} />
      {content}
    </main>
  )
}
