import { useState } from 'react'
import { Palette } from 'lucide-react'
import type { HeatmapMetric } from '../../live/useLiveEstimate'
import { Popover } from '../../components/Popover'
import { Button } from '../../components/Button'
import { Segmented } from '../../components/ui'
import { SpinnerIcon } from '../../components/Icons'
import type { HeatmapBucketDto } from '../../types/contracts'
import { formatCount, formatMoneyCompact, formatPerSf } from '../../lib/format'
import { useProjectContext } from './ProjectContext'

const metricLabel: Record<HeatmapMetric, string> = { cost: 'Total cost', costPerSf: 'Cost per SF' }

/**
 * Legend of the colors Revit is showing: the buckets the server sent back from RequestHeatmap
 * (spec 02 §16.2), cheapest first, with each band's value range and element count.
 */
export function HeatLegend({
  buckets,
  metric,
  className = '',
}: {
  buckets: readonly HeatmapBucketDto[]
  metric: HeatmapMetric | null
  className?: string
}) {
  if (buckets.length === 0)
    return <p className={`text-[12px] text-muted ${className}`}>The legend shows the cost bands once the model is colored.</p>
  const fmt = (v: number) => (metric === 'costPerSf' ? `${formatPerSf(v)}/SF` : formatMoneyCompact(v))
  return (
    <div className={className}>
      <div className="flex h-2 overflow-hidden rounded-full shadow-[inset_0_0_0_1px_var(--rule)]" aria-hidden="true">
        {buckets.map((b) => (
          <span key={b.color} className="flex-1" style={{ background: b.color }} />
        ))}
      </div>
      <ol aria-label="Heatmap legend" className="mt-2 flex flex-col gap-1 text-[11.5px]">
        {buckets.map((b) => (
          <li key={b.color} className="flex items-center gap-2">
            <span className="size-2.5 shrink-0 rounded-[3px] shadow-[inset_0_0_0_1px_var(--rule)]" style={{ background: b.color }} aria-hidden="true" />
            <span className="num min-w-0 flex-1 text-ink-2">{b.from === b.to ? fmt(b.from) : `${fmt(b.from)} – ${fmt(b.to)}`}</span>
            <span className="num text-muted">
              {formatCount(b.elementIds.length)} {b.elementIds.length === 1 ? 'element' : 'elements'}
            </span>
          </li>
        ))}
      </ol>
    </div>
  )
}

function HeatmapPanel({ close }: { close?: () => void }) {
  const { heatmap, live } = useProjectContext()
  const [metric, setMetric] = useState<HeatmapMetric>(heatmap.metric ?? 'cost')
  const disabled = !live.canSelect
  const showing = heatmap.metric === metric
  return (
    <div className="w-[300px] p-4">
      <p className="text-[13px] font-semibold text-ink">Color the Revit view by cost</p>
      <p className="mt-1 text-[12.5px] leading-snug text-muted">
        Temporary overrides in the active view, so the expensive parts of the model stand out.
      </p>
      <div className="mt-4 flex items-center justify-between gap-3">
        <span className="text-[12px] text-ink-2">Measure</span>
        <Segmented
          label="Heatmap measure"
          value={metric}
          onChange={setMetric}
          options={[
            { value: 'cost', label: 'Total cost' },
            { value: 'costPerSf', label: 'Cost / SF' },
          ]}
        />
      </div>
      <HeatLegend className="mt-4" buckets={showing ? heatmap.buckets : []} metric={heatmap.metric} />
      {disabled && <p className="mt-3 text-[12px] text-near">Connect Revit to color the model.</p>}
      <div className="mt-4 flex justify-end gap-2">
        {heatmap.metric && (
          <Button
            size="sm"
            variant="ghost"
            disabled={heatmap.busy}
            onClick={() => {
              heatmap.clear()
              close?.()
            }}
          >
            Clear colors
          </Button>
        )}
        <Button
          size="sm"
          variant="primary"
          disabled={disabled || heatmap.busy}
          onClick={() => {
            heatmap.apply(metric)
            close?.()
          }}
        >
          {heatmap.busy && <SpinnerIcon size={12} />}
          {heatmap.metric ? 'Update colors' : 'Color model'}
        </Button>
      </div>
    </div>
  )
}

/** Top bar control (contracts §7.5: RequestHeatmap / ClearHeatmap). */
export function HeatmapControl() {
  const { heatmap } = useProjectContext()
  const on = heatmap.metric != null
  return (
    <Popover
      label="Color model by cost"
      triggerClassName={`inline-flex h-8 items-center gap-2 rounded-[7px] border px-2.5 text-[12.5px] font-medium transition-colors ${
        on ? 'border-accent/40 bg-accent-wash text-accent-ink' : 'border-rule bg-sheet text-ink-2 hover:border-rule-strong hover:text-ink'
      }`}
      trigger={
        <>
          <Palette size={15} strokeWidth={1.7} aria-hidden="true" />
          <span className="hidden lg:inline">{on ? `Colored by ${metricLabel[heatmap.metric!].toLowerCase()}` : 'Color model'}</span>
        </>
      }
    >
      {(close) => <HeatmapPanel close={close} />}
    </Popover>
  )
}

/** Embedded pane: an inline switch row. */
export function HeatmapToggle() {
  const { heatmap, live } = useProjectContext()
  const on = heatmap.metric != null
  return (
    <div>
      <div className="flex items-center gap-3">
        <div className="min-w-0 flex-1">
          <p className="text-[13px] font-medium text-ink">Color model by cost</p>
          <p className="text-[11.5px] text-muted">{on ? 'Darker elements cost more' : 'Highlights expensive elements in the view'}</p>
        </div>
        <button
          type="button"
          role="switch"
          aria-checked={on}
          aria-label="Color model by cost"
          disabled={!live.canSelect || heatmap.busy}
          onClick={() => (on ? heatmap.clear() : heatmap.apply('cost'))}
          className={`relative inline-flex h-6 w-10 shrink-0 items-center rounded-full transition-colors disabled:opacity-40 ${on ? 'bg-accent' : 'bg-rule-strong'}`}
        >
          <span className={`inline-block size-[18px] rounded-full bg-white shadow transition-transform ${on ? 'translate-x-[19px]' : 'translate-x-[3px]'}`} />
        </button>
      </div>
      {on && heatmap.buckets.length > 0 && <HeatLegend className="mt-3" buckets={heatmap.buckets} metric={heatmap.metric} />}
    </div>
  )
}
