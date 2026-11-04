import { Fragment, useDeferredValue, useEffect, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router'
import { ChevronRight, MousePointer2, Search } from 'lucide-react'
import type { DivisionDto, EstimateDto, LineDto, LineSource } from '../../types/contracts'
import {
  formatMoney,
  formatTonnes,
  formatPercent,
  formatQuantity,
  formatRate,
  formatShare,
} from '../../lib/format'
import { useChangedKeys } from '../../lib/motion'
import { PageHeader } from '../../components/Card'
import { Button } from '../../components/Button'
import { Segmented, SourceBadge } from '../../components/ui'
import { EstimateGate } from '../dashboard/DashboardStates'
import { useLineTotals, useProjectContext } from '../shell/ProjectContext'

type SourceFilter = 'all' | LineSource
type Sort = 'code' | 'cost' | 'carbon'

const lineSource = (l: LineDto): LineSource => l.source ?? (l.isAllowance ? 'Allowance' : 'Type')

export function filterDivisions(divisions: readonly DivisionDto[], query: string, source: SourceFilter, sort: Sort): DivisionDto[] {
  const q = query.trim().toLowerCase()
  const lineSort = (a: LineDto, b: LineDto) =>
    sort === 'carbon' ? (b.carbonKgCo2e ?? -1) - (a.carbonKgCo2e ?? -1) : b.total - a.total
  const out = divisions
    .map((d) => {
      const nameHit = q !== '' && `${d.code} ${d.name}`.toLowerCase().includes(q)
      const lines = d.lines
        .filter((l) => source === 'all' || lineSource(l) === source)
        .filter((l) => q === '' || nameHit || `${l.costItemCode} ${l.description}`.toLowerCase().includes(q))
        .sort(lineSort)
      return { ...d, lines }
    })
    .filter((d) => d.lines.length > 0)
  if (sort === 'code') out.sort((a, b) => a.code.localeCompare(b.code))
  if (sort === 'cost') out.sort((a, b) => b.total - a.total)
  if (sort === 'carbon') out.sort((a, b) => (b.carbonKgCo2e ?? -1) - (a.carbonKgCo2e ?? -1))
  return out
}

function LineRow({
  line,
  flash,
  canSelect,
  onSelect,
  showCarbon,
}: {
  line: LineDto
  flash: boolean
  canSelect: boolean
  onSelect: (ids: readonly number[], what?: string) => void
  showCarbon: boolean
}) {
  return (
    <tr className={`border-t border-rule/70 text-[13px] ${flash ? 'animate-row-flash' : ''}`}>
      <td className="py-2.5 pr-3 pl-[52px]">
        <div className="text-ink">{line.description}</div>
        <div className="mono text-[11px] text-faint">{line.costItemCode}</div>
      </td>
      <td className="px-3 py-2.5">
        <SourceBadge source={lineSource(line)} />
      </td>
      <td className="num px-3 py-2.5 text-right whitespace-nowrap text-ink-2">{formatQuantity(line.quantity, line.unit)}</td>
      <td className="num px-3 py-2.5 text-right whitespace-nowrap text-ink-2">
        {formatRate(line.unitRate)}
        <span className="text-faint">/{line.unit}</span>
      </td>
      <td className="num px-3 py-2.5 text-right whitespace-nowrap text-ink">{formatMoney(line.total)}</td>
      {showCarbon && (
        <td className="num px-3 py-2.5 text-right whitespace-nowrap text-muted">
          {line.carbonKgCo2e != null ? formatTonnes(line.carbonKgCo2e) : '—'}
        </td>
      )}
      <td className="py-2.5 pr-3 pl-1 text-right">
        {line.elementIds.length > 0 && (
          <button
            type="button"
            disabled={!canSelect}
            onClick={() => onSelect(line.elementIds, line.description)}
            aria-label={`Select ${line.elementCount} ${line.description} in Revit`}
            title={canSelect ? `Select ${line.elementCount} elements in Revit` : 'Revit is not connected'}
            className="inline-flex h-7 items-center gap-1 rounded-[6px] px-2 text-[12px] text-muted transition-colors enabled:hover:bg-sheet-2 enabled:hover:text-ink disabled:opacity-40"
          >
            <MousePointer2 size={13} aria-hidden="true" />
            <span className="num">{line.elementCount}</span>
          </button>
        )}
      </td>
    </tr>
  )
}

function BreakdownTable({ estimate }: { estimate: EstimateDto }) {
  const ctx = useProjectContext()
  const [params, setParams] = useSearchParams()
  const [query, setQuery] = useState('')
  const deferred = useDeferredValue(query)
  const [source, setSource] = useState<SourceFilter>('all')
  const [sort, setSort] = useState<Sort>('code')
  const [open, setOpen] = useState<Set<string>>(() => new Set(params.get('open') ? [params.get('open')!] : []))
  const totals = useLineTotals(estimate)
  const changed = useChangedKeys(totals)
  const showCarbon = estimate.divisions.some((d) => d.carbonKgCo2e != null)

  useEffect(() => {
    const target = params.get('open')
    if (!target) return
    document.getElementById(`div-${target}`)?.scrollIntoView?.({ block: 'start', behavior: 'smooth' })
    const next = new URLSearchParams(params)
    next.delete('open')
    setParams(next, { replace: true })
  }, [params, setParams])

  const rows = useMemo(() => filterDivisions(estimate.divisions, deferred, source, sort), [estimate.divisions, deferred, source, sort])
  const searching = deferred.trim() !== '' || source !== 'all'
  const counts = useMemo(() => {
    const c: Record<string, number> = { all: 0, Type: 0, Assembly: 0, Room: 0, Allowance: 0 }
    for (const d of estimate.divisions)
      for (const l of d.lines) {
        c.all!++
        c[lineSource(l)]!++
      }
    return c
  }, [estimate.divisions])

  const toggle = (code: string) =>
    setOpen((s) => {
      const n = new Set(s)
      if (n.has(code)) n.delete(code)
      else n.add(code)
      return n
    })
  const allOpen = rows.every((d) => open.has(d.code))
  const cols = showCarbon ? 7 : 6

  return (
    <>
      <PageHeader
        title="Breakdown"
        description="Every priced line by UniFormat division: quantity from the model, unit rate from the library."
        actions={
          <Button size="sm" variant="secondary" onClick={() => setOpen(allOpen ? new Set() : new Set(rows.map((d) => d.code)))}>
            {allOpen ? 'Collapse all' : 'Expand all'}
          </Button>
        }
      />
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <label className="relative min-w-[220px] flex-1 sm:max-w-[320px]">
          <span className="sr-only">Search lines</span>
          <Search size={15} className="pointer-events-none absolute top-1/2 left-3 -translate-y-1/2 text-faint" aria-hidden="true" />
          <input
            type="search"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            placeholder="Search by item, code or division"
            className="field pl-9"
          />
        </label>
        <div className="-mx-1 max-w-full overflow-x-auto px-1">
        <Segmented
          label="Filter by source"
          value={source}
          onChange={setSource}
          options={(['all', 'Type', 'Assembly', 'Room', 'Allowance'] as const)
            .filter((s) => s === 'all' || (counts[s] ?? 0) > 0)
            .map((s) => ({
              value: s,
              label: (
                <>
                  {s === 'all' ? 'All' : s} <span className="num text-faint">{counts[s]}</span>
                </>
              ),
            }))}
        />
        </div>
        <label className="ml-auto flex items-center gap-2 text-[12.5px] text-muted">
          Sort
          <select value={sort} onChange={(e) => setSort(e.target.value as Sort)} className="field h-8 w-auto pr-8">
            <option value="code">UniFormat order</option>
            <option value="cost">Highest cost</option>
            {showCarbon && <option value="carbon">Most carbon</option>}
          </select>
        </label>
      </div>

      <div className="relative overflow-x-auto rounded-[10px] border border-rule bg-sheet">
        <table className="w-full min-w-[820px] border-collapse">
          <caption className="sr-only">Cost breakdown by division and line</caption>
          <thead>
            <tr className="eyebrow border-b border-rule text-left text-[10.5px]">
              <th scope="col" className="py-3 pr-3 pl-5 font-semibold">Division / item</th>
              <th scope="col" className="px-3 py-3 font-semibold">Source</th>
              <th scope="col" className="px-3 py-3 text-right font-semibold">Quantity</th>
              <th scope="col" className="px-3 py-3 text-right font-semibold">Unit rate</th>
              <th scope="col" className="px-3 py-3 text-right font-semibold">Total</th>
              {showCarbon && (
                <th scope="col" className="px-3 py-3 text-right font-semibold">
                  Carbon (t)
                </th>
              )}
              <th scope="col" className="py-3 pr-3 pl-1 text-right font-semibold">
                <span className="sr-only">Select in Revit</span>
              </th>
            </tr>
          </thead>
          <tbody>
            {rows.length === 0 && (
              <tr>
                <td colSpan={cols} className="px-5 py-12 text-center text-[13px] text-muted">
                  No lines match “{deferred}”.{' '}
                  <button type="button" className="font-medium text-accent-ink hover:underline" onClick={() => (setQuery(''), setSource('all'))}>
                    Clear filters
                  </button>
                </td>
              </tr>
            )}
            {rows.map((d) => {
              const isOpen = searching || open.has(d.code)
              const share = estimate.directCost > 0 ? d.total / estimate.directCost : 0
              return (
                <Fragment key={d.code}>
                  <tr id={`div-${d.code}`} className={`scroll-mt-20 border-t border-rule first:border-t-0 ${changed.has(d.code) ? 'animate-row-flash' : ''}`}>
                    <th scope="row" colSpan={4} className="p-0 text-left font-normal">
                      <button
                        type="button"
                        aria-expanded={isOpen}
                        onClick={() => toggle(d.code)}
                        className="flex w-full items-center gap-3 py-3 pr-3 pl-4 text-left hover:bg-sheet-2"
                      >
                        <ChevronRight
                          size={15}
                          aria-hidden="true"
                          className={`shrink-0 text-muted transition-transform duration-150 ${isOpen ? 'rotate-90' : ''}`}
                        />
                        <span className="mono w-9 shrink-0 text-[12px] text-muted">{d.code}</span>
                        <span className="text-[13.5px] font-semibold text-ink">{d.name}</span>
                        <span className="num text-[12px] text-faint">
                          {d.lines.length} {d.lines.length === 1 ? 'line' : 'lines'}
                        </span>
                      </button>
                    </th>
                    <td className="num px-3 py-3 text-right text-[13.5px] font-semibold whitespace-nowrap text-ink">
                      {formatMoney(d.total)}
                      <span className="block text-[11px] font-normal text-muted">{formatShare(share)} of direct</span>
                    </td>
                    {showCarbon && (
                      <td className="num px-3 py-3 text-right text-[12.5px] whitespace-nowrap text-muted">
                        {d.carbonKgCo2e != null ? formatTonnes(d.carbonKgCo2e) : '—'}
                      </td>
                    )}
                    <td />
                  </tr>
                  {isOpen &&
                    d.lines.map((l) => (
                      <LineRow
                        key={l.costItemCode}
                        line={l}
                        flash={changed.has(l.costItemCode)}
                        canSelect={ctx.live.canSelect}
                        onSelect={ctx.select}
                        showCarbon={showCarbon}
                      />
                    ))}
                </Fragment>
              )
            })}
          </tbody>
          <tfoot className="text-[13px]">
            <tr className="border-t border-rule-strong">
              <th scope="row" colSpan={4} className="py-2.5 pr-3 pl-5 text-left font-medium text-ink-2">
                Direct cost
              </th>
              <td className="num px-3 py-2.5 text-right text-ink">{formatMoney(estimate.directCost)}</td>
              <td colSpan={cols - 5} />
            </tr>
            {estimate.markups.map((m) => (
              <tr key={m.name}>
                <th scope="row" colSpan={4} className="py-1.5 pr-3 pl-5 text-left font-normal text-muted">
                  {m.name} <span className="num text-faint">{formatPercent(m.percent)}</span>
                </th>
                <td className="num px-3 py-1.5 text-right text-ink-2">{formatMoney(m.amount)}</td>
                <td colSpan={cols - 5} />
              </tr>
            ))}
            <tr className="border-t border-rule">
              <th scope="row" colSpan={4} className="py-3 pr-3 pl-5 text-left font-semibold text-ink">
                Total
              </th>
              <td className="num px-3 py-3 text-right text-[14px] font-semibold text-ink">{formatMoney(estimate.totalCost)}</td>
              <td colSpan={cols - 5} />
            </tr>
          </tfoot>
        </table>
      </div>
    </>
  )
}

export function BreakdownPage() {
  return <EstimateGate>{(estimate) => <BreakdownTable estimate={estimate} />}</EstimateGate>
}
