import { useMemo } from 'react'
import { ConnectorHosts, type ConnectorHost, type EstimateDto } from '../../types/contracts'
import { formatMoney, formatMoneyCompact, formatQuantity, formatShare } from '../../lib/format'
import { useChangedKeys } from '../../lib/motion'
import { ShareBar, SourceBadge } from '../../components/ui'

export interface SelectProps {
  onSelect: (ids: readonly number[], what?: string) => void
  canSelect: boolean
  /** The connected design tool, for the select wording (spec 11). Revit when unknown. */
  host?: ConnectorHost
}

/** The largest lines, cost first; clicking one selects its elements in the model (UC5). */
export function TopDrivers({ estimate, onSelect, canSelect, compact = false, host = ConnectorHosts.Revit }: { estimate: EstimateDto; compact?: boolean } & SelectProps) {
  const drivers = estimate.topDrivers.slice(0, 5)
  const totals = useMemo(() => new Map(drivers.map((d) => [d.costItemCode, d.total])), [drivers])
  const changed = useChangedKeys(totals)

  return (
    <section aria-label="Top cost drivers">
      <div className="flex items-baseline justify-between gap-4">
        <h2 className="eyebrow">Top cost drivers</h2>
        {!compact && <p className="text-[12.5px] text-muted">{canSelect ? `Click one to select it in ${host}` : `Connect ${host} to select elements`}</p>}
      </div>
      {drivers.length === 0 ? (
        <p className="py-4 text-[13px] text-muted">No priced lines yet.</p>
      ) : (
        <ol className="mt-2 flex flex-col">
          {drivers.map((d, i) => {
            const share = estimate.directCost > 0 ? d.total / estimate.directCost : 0
            const selectable = canSelect && d.elementIds.length > 0
            return (
              <li key={d.costItemCode}>
                <button
                  type="button"
                  disabled={!selectable}
                  onClick={() => onSelect(d.elementIds, d.description)}
                  title={canSelect ? `Select ${d.elementCount} elements in ${host}` : `${host} is not connected`}
                  aria-label={`${d.description}, ${formatMoney(d.total)}. Select ${d.elementCount} elements in ${host}`}
                  className={`-mx-2 grid w-[calc(100%+16px)] grid-cols-[20px_minmax(0,1fr)_auto] items-start gap-x-3 rounded-[4px] px-2 text-left transition-colors enabled:hover:bg-sheet-2 disabled:cursor-default ${compact ? 'py-2' : 'py-3'} ${changed.has(d.costItemCode) ? 'animate-row-flash' : ''}`}
                >
                  <span className="num pt-px text-[12px] text-muted">{i + 1}</span>
                  <span className="min-w-0">
                    <span className={`block text-ink ${compact ? 'text-[12.5px] leading-snug' : 'text-[14px] leading-snug'}`}>{d.description}</span>
                    <span className="mt-0.5 flex items-center gap-2 text-[12px] text-muted">
                      {!compact && (
                        <>
                          <SourceBadge source={d.source} />
                          <span aria-hidden="true">·</span>
                        </>
                      )}
                      <span className="num truncate">
                        {formatQuantity(d.quantity, d.unit)} · {d.elementCount} el.
                      </span>
                    </span>
                    {!compact && <ShareBar fraction={share} className="mt-2.5 max-w-[320px]" />}
                  </span>
                  <span className="flex flex-col items-end">
                    <span className={`num text-ink ${compact ? 'text-[12.5px]' : 'text-[14px]'}`} title={formatMoney(d.total)}>
                      {formatMoneyCompact(d.total)}
                    </span>
                    {!compact && <span className="num text-[12px] text-muted">{formatShare(share)}</span>}
                  </span>
                </button>
              </li>
            )
          })}
        </ol>
      )}
    </section>
  )
}
