import { Link } from 'react-router'
import type { EstimateDto } from '../../types/contracts'
import {
  formatCarbon,
  formatMoney,
  formatMoneyCompact,
  formatPercent,
  formatPerSf,
  formatShare,
} from '../../lib/format'
import { useChangedKeys } from '../../lib/motion'
import { Card } from '../../components/Card'
import { useLineTotals } from '../shell/ProjectContext'

/**
 * Horizontal bars of direct cost per UniFormat division, sorted by code (the order estimators
 * read). One series, so one color and no legend; value at the bar tip, share in its own
 * column; hover / focus shows lines, carbon and $/SF. Rows link to the breakdown.
 */
export function DivisionChart({ estimate, breakdownHref }: { estimate: EstimateDto; breakdownHref: string }) {
  const divisions = [...estimate.divisions].sort((a, b) => a.code.localeCompare(b.code))
  const max = Math.max(...divisions.map((d) => d.total), 1)
  const totals = useLineTotals(estimate)
  const changed = useChangedKeys(totals)
  const gfa = estimate.grossFloorAreaSf

  return (
    <Card
      id="divisions"
      title="Cost by division"
      subtitle="Direct cost before markups, UniFormat order"
      className="lg:col-span-8"
      action={
        <Link to={breakdownHref} className="text-[12.5px] font-medium text-accent-ink hover:underline">
          Full breakdown →
        </Link>
      }
    >
      <ol className="-mx-2 flex flex-col">
        {divisions.map((d) => {
          const share = estimate.directCost > 0 ? d.total / estimate.directCost : 0
          const detail = [
            `${d.lines.length} ${d.lines.length === 1 ? 'line' : 'lines'}`,
            gfa > 0 ? `${formatPerSf(d.total / gfa)}/SF` : null,
            d.carbonKgCo2e ? formatCarbon(d.carbonKgCo2e) : null,
          ]
            .filter(Boolean)
            .join(' · ')
          return (
            <li key={d.code}>
              <Link
                to={`${breakdownHref}?open=${d.code}`}
                aria-label={`${d.name}: ${formatMoney(d.total)}, ${formatShare(share)} of direct cost. ${detail}`}
                className={`group relative grid grid-cols-[34px_minmax(0,1fr)_76px_46px] items-center gap-x-3 rounded-[6px] px-2 py-[7px] hover:bg-sheet-2 focus-visible:bg-sheet-2 sm:grid-cols-[40px_minmax(120px,190px)_minmax(0,1fr)_84px_50px] ${changed.has(d.code) ? 'animate-row-flash' : ''}`}
              >
                <span className="mono text-[11.5px] text-muted">{d.code}</span>
                <span className="truncate text-[13px] text-ink">{d.name}</span>
                <span className="relative col-span-4 col-start-1 row-start-2 mt-1.5 h-[10px] sm:col-span-1 sm:col-start-auto sm:row-start-auto sm:mt-0" aria-hidden="true">
                  <span
                    className="absolute inset-y-0 left-0 rounded-r-[4px] bg-series transition-[width] duration-500 ease-out group-hover:opacity-85"
                    style={{ width: `max(2px, ${(d.total / max) * 100}%)` }}
                  />
                  {/* tooltip */}
                  <span
                    className="pointer-events-none absolute bottom-[calc(100%+8px)] z-10 hidden min-w-[180px] rounded-[8px] border border-rule bg-sheet px-3 py-2 text-left shadow-pop group-hover:block group-focus-visible:block"
                    style={{ left: `min(${(d.total / max) * 100}%, calc(100% - 180px))` }}
                  >
                    <span className="block text-[12px] font-semibold text-ink">{d.name}</span>
                    <span className="num block text-[12px] text-ink">{formatMoney(d.total)}</span>
                    <span className="num block text-[11.5px] text-muted">{detail}</span>
                  </span>
                </span>
                <span className="num text-right text-[13px] font-medium text-ink" title={formatMoney(d.total)}>
                  {formatMoneyCompact(d.total)}
                </span>
                <span className="num text-right text-[12px] text-muted">{formatShare(share)}</span>
              </Link>
            </li>
          )
        })}
      </ol>

      <dl className="mt-4 border-t border-rule pt-3 text-[13px]">
        <div className="flex justify-between py-1">
          <dt className="text-ink-2">Direct cost</dt>
          <dd className="num text-ink">{formatMoney(estimate.directCost)}</dd>
        </div>
        {estimate.markups.map((m) => (
          <div key={m.name} className="flex justify-between py-1">
            <dt className="text-muted">
              {m.name} <span className="num text-faint">{formatPercent(m.percent)}</span>
            </dt>
            <dd className="num text-ink-2">{formatMoney(m.amount)}</dd>
          </div>
        ))}
        <div className="mt-1.5 flex justify-between border-t border-rule pt-2.5">
          <dt className="font-semibold text-ink">Total</dt>
          <dd className="num font-semibold text-ink">{formatMoney(estimate.totalCost)}</dd>
        </div>
      </dl>
    </Card>
  )
}
