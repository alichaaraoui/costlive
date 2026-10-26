import type { EstimateDto } from '../../types/contracts'
import { formatMoney, formatMoneyCompact, formatPercent, formatQuantity } from '../../lib/format'
import { Card } from '../../components/Card'
import { CursorIcon } from '../../components/Icons'
import type { SelectProps } from '../overview/LineTable'

/** The 5 `topDrivers`; clicking a row selects its elements in Revit. */
export function TopDrivers({ estimate, onSelect, canSelect, compact = false }: { estimate: EstimateDto; compact?: boolean } & SelectProps) {
  const drivers = estimate.topDrivers.slice(0, 5)
  const total = estimate.totalCost
  const direct = estimate.directCost
  return (
    <Card
      title="Top cost drivers"
      subtitle={canSelect ? 'Click a row to select it in Revit' : 'Share of direct cost'}
      bodyClassName="px-2! pb-2!"
    >
      {drivers.length === 0 ? (
        <p className="px-3 py-4 text-[13px] text-muted">Nothing priced yet.</p>
      ) : (
        <ol className="flex flex-col">
          {drivers.map((line, i) => {
            const share = direct > 0 ? line.total / direct : 0
            return (
              <li key={line.costItemCode}>
                <button
                  type="button"
                  disabled={!canSelect}
                  onClick={() => onSelect(line.elementIds)}
                  aria-label={`${line.description}, ${formatMoney(line.total)}. Select ${line.elementCount} elements in Revit`}
                  title={canSelect ? `Select ${line.elementCount} elements in Revit` : 'Revit is not connected'}
                  className="group flex w-full items-center gap-3 rounded-lg px-3 py-2.5 text-left transition-colors enabled:hover:bg-surface-2 disabled:cursor-default"
                >
                  <span className="w-4 shrink-0 text-xs text-muted tabular-nums">{i + 1}</span>
                  <span className="min-w-0 flex-1">
                    <span className="block truncate text-[13px] font-medium text-text">{line.description}</span>
                    {!compact && (
                      <span className="block text-[11px] text-muted tabular-nums">
                        {formatQuantity(line.quantity, line.unit)} · {line.elementCount.toLocaleString('en-US')} elements
                      </span>
                    )}
                  </span>
                  <span className="shrink-0 text-right tabular-nums">
                    <span className="block text-[13px] font-medium text-text" title={formatMoney(line.total)}>
                      {compact ? formatMoneyCompact(line.total) : formatMoney(line.total)}
                    </span>
                    <span className="block text-[11px] text-muted">{formatPercent(share)}</span>
                  </span>
                  <CursorIcon
                    size={13}
                    className={`shrink-0 text-muted opacity-0 transition-opacity ${canSelect ? 'group-hover:opacity-100 group-focus-visible:opacity-100' : ''}`}
                  />
                </button>
              </li>
            )
          })}
        </ol>
      )}
      {total > 0 && !compact && (
        <p className="px-3 pt-1 pb-2 text-[11px] text-muted">
          Top 5 lines make up {formatPercent(drivers.reduce((s, l) => s + l.total, 0) / Math.max(1, direct))} of direct cost.
        </p>
      )}
    </Card>
  )
}
