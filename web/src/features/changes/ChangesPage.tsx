import { lazy, Suspense, useMemo, useState } from 'react'
import { PageHeader, Card } from '../../components/Card'
import { Skeleton } from '../../components/Skeleton'
import { Delta, Segmented, Stat } from '../../components/ui'
import { formatCount } from '../../lib/format'
import { EstimateGate } from '../dashboard/DashboardStates'
import { useProjectContext } from '../shell/ProjectContext'
import { FeedList, mergeFeed } from './ChangeFeed'

const CostTimeline = lazy(() => import('./CostTimeline').then((m) => ({ default: m.CostTimeline })))

type Kind = 'all' | 'model' | 'pricing'

export function ChangesPage() {
  const ctx = useProjectContext()
  const [kind, setKind] = useState<Kind>('all')
  const rows = useMemo(() => mergeFeed(ctx.live.feed, ctx.timeline.data), [ctx.live.feed, ctx.timeline.data])
  const filtered = rows.filter((r) => kind === 'all' || (kind === 'pricing' ? r.kind === 'pricing' : r.kind !== 'pricing'))
  const ups = rows.filter((r) => r.kind !== 'snapshot' && r.deltaCost > 0).reduce((s, r) => s + r.deltaCost, 0)
  const downs = rows.filter((r) => r.kind !== 'snapshot' && r.deltaCost < 0).reduce((s, r) => s + r.deltaCost, 0)

  return (
    <EstimateGate>
      {(estimate) => (
        <>
          <PageHeader title="Changes" description="Every edit from Revit and every pricing change, with what it did to the total." />
          <div className="flex flex-col gap-5">
            <section aria-label="Change summary" className="grid grid-cols-1 rounded-[10px] border border-rule bg-sheet sm:grid-cols-3 [&>*]:px-6 [&>*]:py-5 max-sm:[&>*+*]:border-t sm:[&>*+*]:border-l [&>*]:border-rule">
              <Stat label="Changes recorded" value={formatCount(rows.filter((r) => r.kind !== 'snapshot').length)} sub="Since the model was first synced" />
              <Stat label="Added cost" value={<Delta value={ups} compact />} sub="Sum of changes that raised the total" />
              <Stat label="Removed cost" value={<Delta value={downs} compact />} sub="Sum of changes that lowered it" />
            </section>
            <Suspense fallback={<Skeleton className="h-[380px] w-full rounded-[10px]" />}>
              <CostTimeline
                points={ctx.timeline.data}
                budget={estimate.budget}
                isLoading={ctx.timeline.isLoading}
                error={ctx.timeline.error}
                onRetry={() => void ctx.timeline.refetch()}
                height={300}
              />
            </Suspense>
            <Card
              title="Change log"
              label="Change log"
              subtitle="Newest first"
              action={
                <Segmented
                  label="Filter changes"
                  value={kind}
                  onChange={setKind}
                  options={[
                    { value: 'all', label: 'All' },
                    { value: 'model', label: 'Model edits' },
                    { value: 'pricing', label: 'Pricing' },
                  ]}
                />
              }
            >
              <FeedList rows={filtered} now={ctx.now} />
            </Card>
          </div>
        </>
      )}
    </EstimateGate>
  )
}
