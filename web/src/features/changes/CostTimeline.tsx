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
import { formatClock, formatMoney, formatMoneyCompact } from '../../lib/format'
import { Card } from '../../components/Card'
import { Delta, Segmented } from '../../components/ui'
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
  return (
    <div className="max-w-[260px] rounded-[8px] border border-rule bg-sheet px-3 py-2 text-[12px] shadow-pop">
      <div className="text-muted">{formatClock(d.at)}</div>
      <div className="num mt-0.5 text-[13px] font-semibold text-ink">{formatMoney(d.totalCost)}</div>
      {d.description && <div className="mt-1 text-ink-2">{d.description}</div>}
      {Math.round(d.deltaCost) !== 0 && (
        <div className="mt-0.5 font-medium">
          <Delta value={d.deltaCost} />
        </div>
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
  height = 230,
  className = '',
}: {
  points: readonly TimelinePoint[] | undefined
  budget: number | null | undefined
  isLoading: boolean
  error: Error | null
  onRetry: () => void
  height?: number
  className?: string
}) {
  const [view, setView] = useState<'chart' | 'table'>('chart')
  const data = useMemo(() => toData(points ?? []), [points])

  const toggle = (
    <Segmented
      label="Timeline view"
      value={view}
      onChange={setView}
      options={[
        { value: 'chart', label: 'Chart' },
        { value: 'table', label: 'Table' },
      ]}
    />
  )

  let body: React.ReactNode
  if (error && !points) {
    body = <ErrorState title="Couldn’t load the timeline" message={error.message} onRetry={onRetry} />
  } else if (isLoading && !points) {
    body = <Skeleton className="h-[var(--chart-h)] w-full" />
  } else if (data.length < 2) {
    body = (
      <p className="flex h-[var(--chart-h)] items-center justify-center text-[13px] text-muted">
        The timeline fills in as the model changes.
      </p>
    )
  } else if (view === 'table') {
    body = (
      <div className="relative max-h-[var(--chart-h)] overflow-y-auto">
        <table className="w-full text-[13px]">
          <caption className="sr-only">Total cost over time</caption>
          <thead>
            <tr className="eyebrow border-b border-rule text-[10.5px]">
              <th scope="col" className="py-1.5 text-left font-medium">Time</th>
              <th scope="col" className="py-1.5 text-left font-medium">Change</th>
              <th scope="col" className="py-1.5 text-right font-medium">Delta</th>
              <th scope="col" className="py-1.5 text-right font-medium">Total</th>
            </tr>
          </thead>
          <tbody>
            {[...data].reverse().map((d) => (
              <tr key={d.revision} className="border-b border-rule last:border-0">
                <td className="py-1.5 whitespace-nowrap text-muted">{formatClock(d.at)}</td>
                <td className="py-1.5 pr-2 text-ink-2">{d.description}</td>
                <td className="py-1.5 text-right whitespace-nowrap"><Delta value={d.deltaCost} /></td>
                <td className="num py-1.5 text-right whitespace-nowrap text-ink">{formatMoney(d.totalCost)}</td>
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
      <div className="h-[var(--chart-h)] w-full" aria-label={`Total cost over time, now ${formatMoney(last.totalCost)}`} role="img">
        <ResponsiveContainer width="100%" height="100%">
          <LineChart data={data} margin={{ top: 12, right: 16, bottom: 0, left: 0 }}>
            <CartesianGrid vertical={false} stroke="var(--grid)" strokeWidth={1} />
            <XAxis
              dataKey="ts"
              type="number"
              scale="time"
              domain={['dataMin', 'dataMax']}
              tickFormatter={(v: number) => formatClock(new Date(v).toISOString())}
              tick={{ fill: 'var(--muted)', fontSize: 11, fontFamily: 'var(--font-sans)' }}
              tickLine={false}
              axisLine={{ stroke: 'var(--axis)' }}
              minTickGap={48}
              padding={{ left: 18, right: 8 }}
            />
            <YAxis
              domain={[Math.max(0, lo - pad), hi + pad]}
              tickFormatter={(v: number) => formatMoneyCompact(v)}
              tick={{ fill: 'var(--muted)', fontSize: 11, fontFamily: 'var(--font-sans)' }}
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
                  fill: 'var(--ink-2)',
                  fontSize: 11,
                }}
              />
            )}
            <Tooltip
              content={(p) => <TimelineTooltip {...p} />}
              cursor={{ stroke: 'var(--axis)', strokeWidth: 1 }}
              isAnimationActive={false}
            />
            <Line
              type="stepAfter"
              dataKey="totalCost"
              stroke="var(--series)"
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
                    fill="var(--series)"
                    stroke="var(--sheet)"
                    strokeWidth={2}
                  />
                ) : (
                  <g key={p.index} />
                )
              }
              activeDot={{ r: 4, fill: 'var(--series)', stroke: 'var(--sheet)', strokeWidth: 2 }}
              isAnimationActive={false}
            />
          </LineChart>
        </ResponsiveContainer>
      </div>
    )
  }

  return (
    <Card
      title="Cost over time"
      subtitle="Total after each change, against the budget"
      action={data.length >= 2 ? toggle : undefined}
      className={className}
    >
      <div style={{ ['--chart-h' as string]: `${height}px` }}>{body}</div>
    </Card>
  )
}
