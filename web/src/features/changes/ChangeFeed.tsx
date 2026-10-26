import type { TimelinePoint } from '../../types/api'
import { FEED_LIMIT, type FeedItem } from '../../live/useLiveEstimate'
import { formatDelta, formatRelativeTime } from '../../lib/format'
import { Card } from '../../components/Card'
import { TagIcon } from '../../components/Icons'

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

export function ChangeFeed({ rows, now }: { rows: FeedRow[]; now: number }) {
  return (
    <Card title="Changes" subtitle="Newest first" bodyClassName="px-2! pb-2!">
      {rows.length === 0 ? (
        <p className="px-3 py-6 text-center text-[13px] text-muted">Changes from Revit will show up here as you model.</p>
      ) : (
        <ol className="flex max-h-[360px] flex-col overflow-y-auto" aria-label="Recent changes">
          {rows.map((r) => {
            const up = r.deltaCost > 0
            const zero = Math.round(r.deltaCost) === 0
            return (
              <li key={r.revision} className="flex items-start gap-3 rounded-lg px-3 py-2 hover:bg-surface-2/60">
                <span className="mt-0.5 flex size-5 shrink-0 items-center justify-center text-muted">
                  {r.kind === 'pricing' ? (
                    <TagIcon size={14} aria-label="Pricing change" role="img" aria-hidden={false} />
                  ) : (
                    <span className="size-1.5 rounded-full bg-border-strong" aria-hidden="true" />
                  )}
                </span>
                <span className="min-w-0 flex-1">
                  <span className="block text-[13px] text-text">{r.description}</span>
                  <span className="block text-[11px] text-muted">{formatRelativeTime(r.at, now)}</span>
                </span>
                <span
                  className={`shrink-0 text-[13px] font-medium tabular-nums ${zero ? 'text-muted' : up ? 'text-up' : 'text-down'}`}
                >
                  {formatDelta(r.deltaCost)}
                </span>
              </li>
            )
          })}
        </ol>
      )}
    </Card>
  )
}
