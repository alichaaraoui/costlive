import { useState } from 'react'
import { Palette } from 'lucide-react'
import type { HeatmapMetric } from '../../live/useLiveEstimate'
import { Popover } from '../../components/Popover'
import { Button } from '../../components/Button'
import { Segmented } from '../../components/ui'
import { SpinnerIcon } from '../../components/Icons'
import { useProjectContext } from './ProjectContext'

/** Sequential single-hue ramp (dataviz reference blue, light → dark = low → high cost). */
export const HEAT_RAMP = ['#cde2fb', '#86b6ef', '#3987e5', '#1c5cab', '#0d366b']

const metricLabel: Record<HeatmapMetric, string> = { cost: 'Total cost', costPerSf: 'Cost per SF' }

export function HeatLegend({ className = '' }: { className?: string }) {
  return (
    <div className={className}>
      <div className="flex h-2 overflow-hidden rounded-full" aria-hidden="true">
        {HEAT_RAMP.map((c) => (
          <span key={c} className="flex-1" style={{ background: c }} />
        ))}
      </div>
      <div className="mt-1 flex justify-between text-[11px] text-muted">
        <span>Lower cost</span>
        <span>Higher cost</span>
      </div>
    </div>
  )
}

function HeatmapPanel({ close }: { close?: () => void }) {
  const { heatmap, live } = useProjectContext()
  const [metric, setMetric] = useState<HeatmapMetric>(heatmap.metric ?? 'cost')
  const disabled = !live.canSelect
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
      <HeatLegend className="mt-4" />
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
  )
}
