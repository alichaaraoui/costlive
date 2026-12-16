import { Link } from 'react-router'
import { Tag } from 'lucide-react'
import type { TimelinePoint } from '../../types/api'
import { FEED_LIMIT, type FeedItem } from '../../live/useLiveEstimate'
import { formatClock, formatRelativeTime } from '../../lib/format'
import { Card } from '../../components/Card'
import { Delta } from '../../components/ui'
import { ConnectorHosts, type ConnectorHost } from '../../types/contracts'

export interface FeedRow extends FeedItem {
  kind?: string
}

/**
 * Live feed merged with the persisted timeline (so a reload still shows history).
 * Newest first, de-duplicated by revision, capped at FEED_LIMIT. The timeline supplies `kind`
 * (`pricing` rows get a tag icon); live rows pick it up once the timeline has them.
 */
export function mergeFeed(feed: readonly FeedItem[], timeline: readonly TimelinePoint[] | undefined): FeedRow[] {
  const byRevision = new Map<number, FeedRow>()
  for (const p of timeline ?? []) {
    if (p.kind === 'snapshot' && Math.round(p.deltaCost) === 0) continue
    byRevision.set(p.revision, {
      revision: p.revision,
      description: p.description ?? (p.kind === 'snapshot' ? 'Model synced' : 'Model changed'),
      deltaCost: p.deltaCost,
      at: p.at,
      kind: p.kind,
    })
  }
  for (const f of feed) {
    const existing = byRevision.get(f.revision)
    byRevision.set(f.revision, { ...f, kind: existing?.kind })
  }
  return [...byRevision.values()].sort((a, b) => b.revision - a.revision).slice(0, FEED_LIMIT)
}

export function FeedList({
  rows,
  now,
  limit,
  dense = false,
  clamp = false,
  host = ConnectorHosts.Revit,
}: {
  rows: FeedRow[]
  now: number
  /** Design tool the model comes from, for the empty-state wording. */
  host?: ConnectorHost
  limit?: number
  dense?: boolean
  /** One line per description (overview panel). */
  clamp?: boolean
}) {
  const shown = limit ? rows.slice(0, limit) : rows
  if (shown.length === 0) {
    return <p className="py-6 text-center text-[13px] text-muted">Changes from {host} show up here as you model.</p>
  }
  return (
    <ol className="-mx-2 flex flex-col" aria-label="Recent changes">
      {shown.map((r) => (
        <li
          key={r.revision}
          className={`animate-fade-up grid grid-cols-[14px_minmax(0,1fr)_auto] items-start gap-x-3 rounded-[6px] px-2 ${dense ? 'py-1.5' : 'py-2'}`}
        >
          <span className="flex h-[19px] items-center justify-center text-muted">
            {r.kind === 'pricing' ? (
              <Tag size={12} aria-label="Pricing change" role="img" />
            ) : r.kind === 'snapshot' ? (
              <span className="size-[7px] rounded-full border border-muted" aria-hidden="true" />
            ) : (
              <span className="size-[5px] rounded-full bg-rule-strong" aria-hidden="true" />
            )}
          </span>
          <span className="min-w-0">
            <span title={r.description} className={`block text-ink ${dense ? 'truncate text-[12.5px]' : clamp ? 'truncate text-[13px]' : 'text-[13px] leading-snug'}`}>
              {r.description}
            </span>
            <span className="block text-[11.5px] text-muted" title={formatClock(r.at)}>
              {formatRelativeTime(r.at, now)}
            </span>
          </span>
          <Delta value={r.deltaCost} compact={dense} className={dense ? 'text-[12px]' : 'text-[13px]'} />
        </li>
      ))}
    </ol>
  )
}

export function ChangeFeed({
  rows,
  now,
  changesHref,
  limit = 7,
  host = ConnectorHosts.Revit,
}: {
  rows: FeedRow[]
  now: number
  changesHref?: string
  limit?: number
  host?: ConnectorHost
}) {
  return (
    <Card
      title="Recent changes"
      label="Recent changes"
      subtitle={`Each edit in ${host}, with what it did to the total`}
      action={
        changesHref && rows.length > limit ? (
          <Link to={changesHref} className="text-[12.5px] text-ink underline decoration-rule-strong underline-offset-4 hover:decoration-ink">
            All →
          </Link>
        ) : undefined
      }
    >
      <FeedList rows={rows} now={now} limit={limit} clamp host={host} />
    </Card>
  )
}
