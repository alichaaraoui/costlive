import { useMemo, useState } from 'react'
import {
  CartesianGrid,
  Line,
  LineChart,
  ReferenceLine,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
  type TooltipContentProps,
} from 'recharts'
import type { TimelinePoint } from '../../types/api'
import { formatClock, formatDelta, formatMoney, formatMoneyCompact } from '../../lib/format'
import { Card } from '../../components/Card'
import { ErrorState } from '../../components/EmptyState'
import { Skeleton } from '../../components/Skeleton'

interface Datum {
  ts: number
  totalCost: number
  deltaCost: number
  description: string
  at: string
  revision: number
}

function toData(points: readonly TimelinePoint[]): Datum[] {
  return points
    .map((p) => ({
      ts: Date.parse(p.at),
      totalCost: p.totalCost,
      deltaCost: p.deltaCost,
      description: p.description ?? '',
      at: p.at,
      revision: p.revision,
    }))
    .filter((d) => !Number.isNaN(d.ts))
    .sort((a, b) => a.revision - b.revision)
}

function TimelineTooltip({ active, payload }: TooltipContentProps) {
  const d = payload?.[0]?.payload as Datum | undefined
  if (!active || !d) return null
  const up = d.deltaCost > 0
  return (
    <div className="max-w-[260px] rounded-lg border border-border bg-surface px-3 py-2 text-xs shadow-pop">
      <div className="text-muted">{formatClock(d.at)}</div>
      <div className="mt-0.5 text-[13px] font-semibold text-text tabular-nums">{formatMoney(d.totalCost)}</div>
      {d.description && <div className="mt-1 text-text-2">{d.description}</div>}
      {Math.round(d.deltaCost) !== 0 && (
        <div className={`mt-0.5 font-medium tabular-nums ${up ? 'text-up' : 'text-down'}`}>{formatDelta(d.deltaCost)}</div>
      )}
    </div>
  )
}

/** Line chart of totalCost over time; budget as a horizontal reference line. Single series, no legend. */
export function CostTimeline({
  points,
  budget,
  isLoading,
  error,
  onRetry,
}: {
  points: readonly TimelinePoint[] | undefined
  budget: number | null | undefined
  isLoading: boolean
  error: Error | null
  onRetry: () => void
}) {
  const [view, setView] = useState<'chart' | 'table'>('chart')
  const data = useMemo(() => toData(points ?? []), [points])

  const toggle = (
    <div role="group" aria-label="Timeline view" className="inline-flex rounded-md border border-border bg-surface-2 p-0.5 text-xs">
      {(['chart', 'table'] as const).map((v) => (
        <button
          key={v}
          type="button"
          aria-pressed={view === v}
          onClick={() => setView(v)}
          className={`rounded px-2 py-0.5 capitalize ${view === v ? 'bg-surface font-medium text-text shadow-card' : 'text-muted hover:text-text'}`}
        >
          {v}
        </button>
      ))}
    </div>
  )

  let body: React.ReactNode
  if (error && !points) {
    body = <ErrorState title="Couldn’t load the timeline" message={error.message} onRetry={onRetry} />
  } else if (isLoading && !points) {
    body = <Skeleton className="h-[220px] w-full" />
  } else if (data.length < 2) {
    body = (
      <p className="flex h-[220px] items-center justify-center text-[13px] text-muted">
        The timeline fills in as the model changes.
      </p>
    )
  } else if (view === 'table') {
    body = (
      <div className="max-h-[240px] overflow-y-auto">
        <table className="w-full text-[13px]">
          <caption className="sr-only">Total cost over time</caption>
          <thead>
            <tr className="border-b border-border text-[11px] tracking-[0.04em] text-muted uppercase">
              <th scope="col" className="py-1.5 text-left font-medium">Time</th>
              <th scope="col" className="py-1.5 text-left font-medium">Change</th>
              <th scope="col" className="py-1.5 text-right font-medium">Delta</th>
              <th scope="col" className="py-1.5 text-right font-medium">Total</th>
            </tr>
          </thead>
          <tbody>
            {[...data].reverse().map((d) => (
              <tr key={d.revision} className="border-b border-border/60 last:border-0">
                <td className="py-1.5 whitespace-nowrap text-muted">{formatClock(d.at)}</td>
                <td className="py-1.5 pr-2 text-text-2">{d.description}</td>
                <td className="py-1.5 text-right whitespace-nowrap text-text-2 tabular-nums">{formatDelta(d.deltaCost)}</td>
                <td className="py-1.5 text-right whitespace-nowrap text-text tabular-nums">{formatMoney(d.totalCost)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    )
  } else {
    const values = data.map((d) => d.totalCost)
    if (budget != null) values.push(budget)
    const lo = Math.min(...values)
    const hi = Math.max(...values)
    const pad = Math.max((hi - lo) * 0.15, hi * 0.01)
    const last = data[data.length - 1]!
    body = (
      <div className="h-[220px] w-full" aria-label={`Total cost over time, now ${formatMoney(last.totalCost)}`} role="img">
        <ResponsiveContainer width="100%" height="100%">
          <LineChart data={data} margin={{ top: 12, right: 16, bottom: 0, left: 0 }}>
            <CartesianGrid vertical={false} stroke="var(--chart-grid)" strokeWidth={1} />
            <XAxis
              dataKey="ts"
              type="number"
              scale="time"
              domain={['dataMin', 'dataMax']}
              tickFormatter={(v: number) => formatClock(new Date(v).toISOString())}
              tick={{ fill: 'var(--muted)', fontSize: 11 }}
              tickLine={false}
              axisLine={{ stroke: 'var(--chart-axis)' }}
              minTickGap={48}
            />
            <YAxis
              domain={[Math.max(0, lo - pad), hi + pad]}
              tickFormatter={(v: number) => formatMoneyCompact(v)}
              tick={{ fill: 'var(--muted)', fontSize: 11 }}
              tickLine={false}
              axisLine={false}
              width={64}
              tickCount={4}
            />
            {budget != null && (
              <ReferenceLine
                y={budget}
                stroke="var(--muted)"
                strokeWidth={1}
                label={{
                  value: `Budget ${formatMoneyCompact(budget)}`,
                  position: 'insideTopRight',
                  fill: 'var(--text-2)',
                  fontSize: 11,
                }}
              />
            )}
            <Tooltip
              content={(p) => <TimelineTooltip {...p} />}
              cursor={{ stroke: 'var(--chart-axis)', strokeWidth: 1 }}
              isAnimationActive={false}
            />
            <Line
              type="stepAfter"
              dataKey="totalCost"
              stroke="var(--chart-series)"
              strokeWidth={2}
              strokeLinejoin="round"
              strokeLinecap="round"
              dot={(p) =>
                p.index === data.length - 1 && p.cx != null && p.cy != null ? (
                  <circle
                    key="end"
                    cx={p.cx}
                    cy={p.cy}
                    r={4}
                    fill="var(--chart-series)"
                    stroke="var(--surface)"
                    strokeWidth={2}
                  />
                ) : (
                  <g key={p.index} />
                )
              }
              activeDot={{ r: 4, fill: 'var(--chart-series)', stroke: 'var(--surface)', strokeWidth: 2 }}
              isAnimationActive={false}
            />
          </LineChart>
        </ResponsiveContainer>
      </div>
    )
  }

  return (
    <Card title="Cost over time" subtitle="Total cost after each change" action={data.length >= 2 ? toggle : undefined}>
      {body}
    </Card>
  )
}
