import { useMemo } from 'react'
import { MousePointer2 } from 'lucide-react'
import type { EstimateDto } from '../../types/contracts'
import { formatMoney, formatMoneyCompact, formatPercent, formatQuantity } from '../../lib/format'
import { useChangedKeys } from '../../lib/motion'
import { Card } from '../../components/Card'
import { ShareBar, SourceBadge } from '../../components/ui'

export interface SelectProps {
  onSelect: (ids: readonly number[], what?: string) => void
  canSelect: boolean
}

/** The 5 largest lines; clicking one selects its elements in Revit (UC5). */
export function TopDrivers({ estimate, onSelect, canSelect, compact = false }: { estimate: EstimateDto; compact?: boolean } & SelectProps) {
  const drivers = estimate.topDrivers.slice(0, 5)
  const totals = useMemo(() => new Map(drivers.map((d) => [d.costItemCode, d.total])), [drivers])
  const changed = useChangedKeys(totals)

  const list =
    drivers.length === 0 ? (
      <p className="py-4 text-[13px] text-muted">No priced lines yet.</p>
    ) : (
      <ol className="-mx-2 flex flex-col">
        {drivers.map((d, i) => {
          const share = estimate.totalCost > 0 ? d.total / estimate.directCost : 0
          const selectable = canSelect && d.elementIds.length > 0
          return (
            <li key={d.costItemCode}>
              <button
                type="button"
                disabled={!selectable}
                onClick={() => onSelect(d.elementIds, d.description)}
                title={canSelect ? `Select ${d.elementCount} elements in Revit` : 'Revit is not connected'}
                aria-label={`${d.description}, ${formatMoney(d.total)}. Select ${d.elementCount} elements in Revit`}
                className={`group grid w-full grid-cols-[22px_minmax(0,1fr)_auto] items-start gap-x-3 rounded-[7px] px-2 text-left transition-colors enabled:hover:bg-sheet-2 disabled:cursor-default ${compact ? 'py-2' : 'py-2.5'} ${changed.has(d.costItemCode) ? 'animate-row-flash' : ''}`}
              >
                <span className="mono pt-px text-[11.5px] text-faint">{String(i + 1).padStart(2, '0')}</span>
                <span className="min-w-0">
                  <span className={`block text-ink ${compact ? 'text-[12.5px] leading-snug' : 'line-clamp-2 text-[13px] leading-snug'}`}>{d.description}</span>
                  <span className="mt-1 flex items-center gap-2 text-[11.5px] text-muted">
                    {!compact && <SourceBadge source={d.source} />}
                    <span className="num truncate">
                      {formatQuantity(d.quantity, d.unit)} · {d.elementCount} el.
                    </span>
                  </span>
                  {!compact && <ShareBar fraction={share} className="mt-2" />}
                </span>
                <span className="flex flex-col items-end gap-1">
                  <span className="num text-[13px] font-medium text-ink" title={formatMoney(d.total)}>
                    {formatMoneyCompact(d.total)}
                  </span>
                  <span className="flex items-center gap-1 text-[11.5px] text-muted">
                    <span className="num">{formatPercent(share)}</span>
                    <MousePointer2
                      size={12}
                      aria-hidden="true"
                      className="text-faint opacity-0 transition-opacity group-enabled:group-hover:opacity-100 group-focus-visible:opacity-100"
                    />
                  </span>
                </span>
              </button>
            </li>
          )
        })}
      </ol>
    )

  if (compact) {
    return (
      <section aria-label="Top cost drivers">
        <h2 className="eyebrow mb-1.5">Top cost drivers</h2>
        {list}
      </section>
    )
  }
  return (
    <Card title="Top cost drivers" label="Top cost drivers" subtitle={canSelect ? 'Click one to select its elements in Revit' : 'Connect Revit to select elements'} >
      {list}
    </Card>
  )
}
