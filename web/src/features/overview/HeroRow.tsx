import { useEffect, useRef, useState } from 'react'
import type { EstimateDto } from '../../types/contracts'
import {
  formatArea,
  formatCoverage,
  formatDelta,
  formatMoney,
  formatMoneyCompact,
  formatPerSf,
} from '../../lib/format'
import { ArrowDownIcon, ArrowUpIcon } from '../../components/Icons'

const DELTA_MS = 2000

function StatCard({ label, children, className = '' }: { label: string; children: React.ReactNode; className?: string }) {
  return (
    <div className={`flex min-w-0 flex-col rounded-xl border border-border bg-surface px-5 py-4 shadow-card ${className}`}>
      <div className="text-xs font-medium text-muted">{label}</div>
      {children}
    </div>
  )
}

/** Shows the latest change's delta next to the total for 2 s after a newer revision arrives. */
export function useDeltaFlash(estimate: EstimateDto): number | null {
  const [delta, setDelta] = useState<number | null>(null)
  const lastRevision = useRef(estimate.revision)
  useEffect(() => {
    if (estimate.revision <= lastRevision.current) return
    lastRevision.current = estimate.revision
    const d = estimate.lastChange?.deltaCost
    if (d == null || Math.round(d) === 0) return
    setDelta(d)
    const t = setTimeout(() => setDelta(null), DELTA_MS)
    return () => clearTimeout(t)
  }, [estimate.revision, estimate.lastChange])
  return delta
}

export function DeltaChip({ value }: { value: number }) {
  const up = value > 0
  return (
    <span
      className={`animate-delta-in inline-flex items-center gap-1 rounded-md px-1.5 py-0.5 text-[13px] font-semibold tabular-nums ${up ? 'bg-up-wash text-up' : 'bg-down-wash text-down'}`}
    >
      {up ? <ArrowUpIcon size={12} /> : <ArrowDownIcon size={12} />}
      {formatDelta(value)}
      <span className="sr-only">{up ? 'cost increase' : 'cost decrease'}</span>
    </span>
  )
}

export function TotalCost({ estimate, size = 'lg' }: { estimate: EstimateDto; size?: 'lg' | 'md' }) {
  const delta = useDeltaFlash(estimate)
  return (
    <div className="mt-1.5 flex flex-wrap items-baseline gap-x-3 gap-y-1">
      <span
        title={formatMoney(estimate.totalCost)}
        className={`font-semibold tracking-[-0.02em] text-text ${size === 'lg' ? 'text-[34px] leading-[1.1]' : 'text-[28px] leading-[1.1]'}`}
        data-testid="total-cost"
      >
        {formatMoneyCompact(estimate.totalCost)}
      </span>
      <span aria-live="polite">{delta != null && <DeltaChip value={delta} />}</span>
    </div>
  )
}

export function BudgetMeter({ estimate, onSetBudget }: { estimate: EstimateDto; onSetBudget?: () => void }) {
  const { budget, variance, totalCost } = estimate
  if (budget == null || budget <= 0) {
    return (
      <div className="mt-2">
        <div className="text-[26px] leading-[1.3] font-semibold text-muted">—</div>
        {onSetBudget ? (
          <button type="button" onClick={onSetBudget} className="mt-1 text-xs text-muted underline underline-offset-2 hover:text-text">
            Set a budget
          </button>
        ) : (
          <p className="mt-1 text-xs text-muted">No budget set</p>
        )}
      </div>
    )
  }
  const ratio = totalCost / budget
  const over = (variance ?? totalCost - budget) > 0
  const near = !over && ratio >= 0.95
  const fill = over ? 'var(--up)' : near ? 'var(--warn-strong)' : 'var(--chart-series)'
  const v = Math.abs(variance ?? totalCost - budget)
  return (
    <div className="mt-1.5">
      <div className="flex flex-wrap items-baseline justify-between gap-x-2">
        <span className="text-[26px] leading-[1.3] font-semibold tracking-[-0.015em] text-text" title={formatMoney(budget)}>
          {formatMoneyCompact(budget)}
        </span>
        <span className={`text-xs font-semibold whitespace-nowrap ${over ? 'text-up' : 'text-down'}`} title={formatMoney(v)}>
          {over ? `Over by ${formatMoneyCompact(v)}` : `Under by ${formatMoneyCompact(v)}`}
        </span>
      </div>
      <div
        role="meter"
        aria-label="Total cost against budget"
        aria-valuemin={0}
        aria-valuemax={100}
        aria-valuenow={Math.round(ratio * 100)}
        aria-valuetext={`${Math.round(ratio * 100)}% of budget`}
        className="relative mt-2.5 h-2 overflow-hidden rounded-full bg-chart-track"
      >
        <div
          className="h-full rounded-r-full transition-[width] duration-500"
          style={{ width: `${Math.min(100, ratio * 100)}%`, background: fill }}
        />
      </div>
      <div className="mt-1.5 text-xs text-muted tabular-nums">{Math.round(ratio * 100)}% of budget used</div>
    </div>
  )
}

export function HeroRow({
  estimate,
  onShowUnpriced,
  onSetBudget,
}: {
  estimate: EstimateDto
  onShowUnpriced: () => void
  onSetBudget?: () => void
}) {
  const unpricedTypes = estimate.unpriced.length
  const unpricedElements = estimate.unpriced.reduce((n, u) => n + u.count, 0)
  return (
    <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
      <StatCard label="Total cost">
        <TotalCost estimate={estimate} />
        <div className="mt-auto pt-2 text-xs text-muted tabular-nums">
          Direct {formatMoneyCompact(estimate.directCost)} + markups
        </div>
      </StatCard>

      <StatCard label="Cost per SF">
        <div className="mt-1.5 text-[26px] leading-[1.3] font-semibold tracking-[-0.015em] text-text">
          {formatPerSf(estimate.costPerSf)}
        </div>
        <div className="mt-auto pt-2 text-xs text-muted tabular-nums">
          {estimate.grossFloorAreaSf > 0 ? `${formatArea(estimate.grossFloorAreaSf)} GFA` : 'No floor area yet'}
        </div>
      </StatCard>

      <StatCard label="Budget">
        <BudgetMeter estimate={estimate} onSetBudget={onSetBudget} />
      </StatCard>

      <StatCard label="Coverage">
        <div className="mt-1.5 flex items-baseline gap-2">
          <span className="text-[26px] leading-[1.3] font-semibold tracking-[-0.015em] text-text">
            {formatCoverage(estimate.pricedCoverage)}
          </span>
          <span className="text-[13px] text-text-2">priced</span>
        </div>
        <div className="mt-auto pt-2 text-xs">
          {unpricedTypes > 0 ? (
            <button
              type="button"
              onClick={onShowUnpriced}
              className="inline-flex items-center gap-1 font-medium text-warn underline-offset-2 hover:underline"
            >
              {unpricedTypes} {unpricedTypes === 1 ? 'type' : 'types'} unpriced
              <span className="font-normal text-muted">
                ({unpricedElements} {unpricedElements === 1 ? 'element' : 'elements'})
              </span>
            </button>
          ) : (
            <span className="text-muted tabular-nums">{estimate.elementCount.toLocaleString('en-US')} elements, all priced</span>
          )}
        </div>
      </StatCard>
    </div>
  )
}
