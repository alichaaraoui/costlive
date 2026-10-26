import { useState } from 'react'
import type { EstimateDto } from '../../types/contracts'
import { formatMoney, formatMoneyCompact, formatPercent } from '../../lib/format'
import { Card } from '../../components/Card'
import { ChevronIcon } from '../../components/Icons'
import { LineTable, type SelectProps } from './LineTable'

/**
 * Horizontal bars per division (sorted by code), labeled with name, total and share of direct cost.
 * Single series: one hue, no legend; values are direct-labeled at the bar end and in the table.
 * Clicking a bar expands its lines.
 */
export function DivisionBreakdown({ estimate, onSelect, canSelect }: { estimate: EstimateDto } & SelectProps) {
  const [open, setOpen] = useState<string | null>(null)
  const divisions = [...estimate.divisions].sort((a, b) => a.code.localeCompare(b.code))
  const max = Math.max(1, ...divisions.map((d) => d.total))
  const direct = estimate.directCost

  return (
    <Card
      id="divisions"
      title="Cost by division"
      subtitle="UniFormat II · share of direct cost"
      bodyClassName="px-2! pb-3!"
    >
      <ul className="flex flex-col">
        {divisions.map((d) => {
          const share = direct > 0 ? d.total / direct : 0
          const expanded = open === d.code
          const panelId = `division-${d.code}`
          return (
            <li key={d.code} className="rounded-lg">
              <button
                type="button"
                aria-expanded={expanded}
                aria-controls={panelId}
                onClick={() => setOpen(expanded ? null : d.code)}
                title={`${d.name}: ${formatMoney(d.total)} (${formatPercent(share)} of direct cost)`}
                className={`group grid w-full grid-cols-[16px_minmax(110px,190px)_1fr_auto] items-center gap-3 rounded-lg px-3 py-2 text-left transition-colors hover:bg-surface-2 ${expanded ? 'bg-surface-2' : ''}`}
              >
                <ChevronIcon size={14} className={`text-muted transition-transform ${expanded ? 'rotate-90' : ''}`} />
                <span className="min-w-0">
                  <span className="block truncate text-[13px] font-medium text-text">{d.name}</span>
                  <span className="block text-[11px] text-muted tabular-nums">{d.code}</span>
                </span>
                <span className="relative h-3 min-w-[60px]" aria-hidden="true">
                  <span
                    className="absolute inset-y-0 left-0 rounded-r-[4px] transition-[width] duration-500 group-hover:brightness-110"
                    style={{ width: `${Math.max(0.5, (d.total / max) * 100)}%`, background: 'var(--chart-series)' }}
                  />
                </span>
                <span className="w-[132px] text-right whitespace-nowrap tabular-nums">
                  <span className="text-[13px] font-medium text-text">{formatMoneyCompact(d.total)}</span>
                  <span className="ml-2 inline-block w-[44px] text-xs text-muted">{formatPercent(share)}</span>
                </span>
              </button>
              {expanded && (
                <div id={panelId} className="mx-3 mt-1 mb-3 rounded-lg border border-border bg-surface">
                  <LineTable
                    lines={d.lines}
                    onSelect={onSelect}
                    canSelect={canSelect}
                    caption={`${d.name} line items`}
                  />
                </div>
              )}
            </li>
          )
        })}
      </ul>

      <dl className="mx-3 mt-3 border-t border-border pt-3 text-[13px] tabular-nums">
        <div className="flex justify-between px-3 py-1">
          <dt className="text-text-2">Direct cost</dt>
          <dd className="font-medium text-text">{formatMoney(direct)}</dd>
        </div>
        {estimate.markups.map((m) => (
          <div key={m.name} className="flex justify-between px-3 py-1">
            <dt className="text-text-2">
              {m.name} <span className="text-muted">{formatPercent(m.percent)}</span>
            </dt>
            <dd className="text-text-2">{formatMoney(m.amount)}</dd>
          </div>
        ))}
        <div className="mt-1 flex justify-between border-t border-border px-3 pt-2.5 pb-1">
          <dt className="font-semibold text-text">Total</dt>
          <dd className="font-semibold text-text">{formatMoney(estimate.totalCost)}</dd>
        </div>
      </dl>
    </Card>
  )
}
