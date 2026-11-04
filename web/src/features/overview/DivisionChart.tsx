import { Link } from 'react-router'
import type { EstimateDto } from '../../types/contracts'
import { formatCarbon, formatMoney, formatMoneyCompact, formatPerSf, formatShare } from '../../lib/format'
import { useChangedKeys } from '../../lib/motion'
import { useLineTotals } from '../shell/ProjectContext'

/**
 * Direct cost per UniFormat division as a quiet list: code, name, a thin grey bar, the value
 * and its share. One series, so one grey and no legend. Rows link to the breakdown with that
 * division open; the detail (lines, $/SF, carbon) is in the tooltip and accessible name.
 */
export function DivisionChart({ estimate, breakdownHref }: { estimate: EstimateDto; breakdownHref: string }) {
  const divisions = [...estimate.divisions].sort((a, b) => a.code.localeCompare(b.code))
  const max = Math.max(...divisions.map((d) => d.total), 1)
  const totals = useLineTotals(estimate)
  const changed = useChangedKeys(totals)
  const gfa = estimate.grossFloorAreaSf
  const markups = estimate.totalCost - estimate.directCost

  return (
    <section id="divisions" aria-labelledby="divisions-title" className="min-w-0">
      <div className="flex items-baseline justify-between gap-4">
        <h2 id="divisions-title" className="eyebrow">
          Cost by division
        </h2>
        <Link to={breakdownHref} className="text-[13px] text-muted hover:text-ink">
          Breakdown
        </Link>
      </div>
      <ol className="mt-3 flex flex-col">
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
                title={`${formatMoney(d.total)} · ${detail}`}
                aria-label={`${d.name}: ${formatMoney(d.total)}, ${formatShare(share)} of direct cost. ${detail}`}
                className={`group -mx-2 grid grid-cols-[36px_minmax(0,1fr)_72px_48px] items-center gap-x-4 rounded-[4px] px-2 py-[9px] transition-colors hover:bg-sheet-2 sm:grid-cols-[40px_minmax(150px,220px)_minmax(0,1fr)_80px_52px] ${changed.has(d.code) ? 'animate-row-flash' : ''}`}
              >
                <span className="mono text-[12px] text-muted">{d.code}</span>
                <span className="truncate text-[14px] text-ink">{d.name}</span>
                <span className="relative col-span-4 col-start-1 row-start-2 mt-2 h-[2px] bg-series-track sm:col-span-1 sm:col-start-auto sm:row-start-auto sm:mt-0" aria-hidden="true">
                  <span
                    className="absolute inset-y-0 left-0 bg-series transition-[width,background-color] duration-500 ease-out group-hover:bg-ink-2"
                    style={{ width: `max(2px, ${(d.total / max) * 100}%)` }}
                  />
                </span>
                <span className="num text-right text-[14px] text-ink">{formatMoneyCompact(d.total)}</span>
                <span className="num text-right text-[12.5px] text-muted">{formatShare(share)}</span>
              </Link>
            </li>
          )
        })}
      </ol>
      <p className="num mt-5 flex flex-wrap gap-x-2 text-[13px] text-muted">
        <span>
          Direct cost <span className="text-ink-2">{formatMoney(estimate.directCost)}</span>
        </span>
        <span aria-hidden="true">·</span>
        <span>
          Markups <span className="text-ink-2">{formatMoney(markups)}</span>
        </span>
        <span aria-hidden="true">·</span>
        <span>
          Total <span className="text-ink">{formatMoney(estimate.totalCost)}</span>
        </span>
      </p>
    </section>
  )
}
