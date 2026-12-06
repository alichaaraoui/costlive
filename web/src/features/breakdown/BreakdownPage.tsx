import { Fragment, useDeferredValue, useEffect, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router'
import { ChevronRight, Search } from 'lucide-react'
import type { DivisionDto, EstimateDto, LineDto, LineSource } from '../../types/contracts'
import { formatMoney, formatTonnes, formatPercent, formatQuantity, formatRate, formatShare } from '../../lib/format'
import { useChangedKeys } from '../../lib/motion'
import { PageHeader } from '../../components/Card'
import { Segmented, SourceBadge } from '../../components/ui'
import { EstimateGate } from '../dashboard/DashboardStates'
import { TopDrivers } from '../drivers/TopDrivers'
import { useLineTotals, useProjectContext } from '../shell/ProjectContext'
import { hostOf } from '../../lib/host'
import type { ConnectorHost } from '../../types/contracts'

type SourceFilter = 'all' | LineSource
type Sort = 'code' | 'cost' | 'carbon'
type View = 'divisions' | 'drivers'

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

const quietLink =
  'text-[13px] text-muted underline decoration-transparent underline-offset-4 transition-colors hover:text-ink hover:decoration-ink aria-pressed:text-ink'

function LineRow({
  line,
  flash,
  canSelect,
  onSelect,
  host,
  showCarbon,
}: {
  line: LineDto
  flash: boolean
  canSelect: boolean
  onSelect: (ids: readonly number[], what?: string) => void
  host: ConnectorHost
  showCarbon: boolean
}) {
  return (
    <tr className={`text-[13px] ${flash ? 'animate-row-flash' : ''}`}>
      <td className="py-2 pr-3 pl-[60px]">
        <div className="text-ink">{line.description}</div>
        <div className="mono text-[12px] text-muted">{line.costItemCode}</div>
      </td>
      <td className="px-3 py-2">
        <SourceBadge source={lineSource(line)} />
      </td>
      <td className="num px-3 py-2 text-right whitespace-nowrap text-ink-2">{formatQuantity(line.quantity, line.unit)}</td>
      <td className="num px-3 py-2 text-right whitespace-nowrap text-ink-2">
        {formatRate(line.unitRate)}
        <span className="text-muted">/{line.unit}</span>
      </td>
      <td className="num px-3 py-2 text-right whitespace-nowrap text-ink">{formatMoney(line.total)}</td>
      {showCarbon && (
        <td className="num px-3 py-2 text-right whitespace-nowrap text-muted">
          {line.carbonKgCo2e != null ? formatTonnes(line.carbonKgCo2e) : '—'}
        </td>
      )}
      <td className="py-2 pr-0 pl-1 text-right">
        {line.elementIds.length > 0 && (
          <button
            type="button"
            disabled={!canSelect}
            onClick={() => onSelect(line.elementIds, line.description)}
            aria-label={`Select ${line.elementCount} ${line.description} in ${host}`}
            title={canSelect ? `Select ${line.elementCount} elements in ${host}` : `${host} is not connected`}
            className="num inline-flex h-7 items-center rounded-[6px] px-2 text-[12px] text-muted transition-colors enabled:hover:bg-sheet-2 enabled:hover:text-ink disabled:opacity-40"
          >
            Select {line.elementCount}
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
  const hasCarbon = estimate.divisions.some((d) => d.carbonKgCo2e != null)
  const [carbonOn, setCarbonOn] = useState(false)
  const showCarbon = hasCarbon && carbonOn
  const view: View = params.get('view') === 'drivers' ? 'drivers' : 'divisions'

  useEffect(() => {
    const target = params.get('open')
    if (!target) return
    document.getElementById(`div-${target}`)?.scrollIntoView?.({ block: 'start', behavior: 'smooth' })
    const next = new URLSearchParams(params)
    next.delete('open')
    setParams(next, { replace: true })
  }, [params, setParams])

  useEffect(() => {
    if (!showCarbon && sort === 'carbon') setSort('code')
  }, [showCarbon, sort])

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
  const setView = (v: View) => {
    const next = new URLSearchParams(params)
    if (v === 'drivers') next.set('view', 'drivers')
    else next.delete('view')
    setParams(next, { replace: true })
  }

  return (
    <>
      <PageHeader
        title="Breakdown"
        description="Every priced line by UniFormat division: quantity from the model, unit rate from the library."
        actions={
          <Segmented
            label="Breakdown view"
            size="md"
            value={view}
            onChange={setView}
            options={[
              { value: 'divisions', label: 'By division' },
              { value: 'drivers', label: 'Top drivers' },
            ]}
          />
        }
      />

      {view === 'drivers' ? (
        <div className="max-w-[760px]">
          <TopDrivers estimate={estimate} onSelect={ctx.select} canSelect={ctx.live.canSelect} host={hostOf(ctx.connector)} />
        </div>
      ) : (
        <>
          <div className="mb-6 flex flex-wrap items-center gap-x-6 gap-y-3">
            <label className="relative min-w-[220px] flex-1 sm:max-w-[300px]">
              <span className="sr-only">Search lines</span>
              <Search size={15} strokeWidth={1.5} className="pointer-events-none absolute top-1/2 left-3 -translate-y-1/2 text-muted" aria-hidden="true" />
              <input
                type="search"
                value={query}
                onChange={(e) => setQuery(e.target.value)}
                placeholder="Search item, code or division"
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
                        {s === 'all' ? 'All' : s} <span className="num text-muted">{counts[s]}</span>
                      </>
                    ),
                  }))}
              />
            </div>
            <div className="ml-auto flex items-center gap-5">
              <label className="flex items-center gap-2 text-[13px] text-muted">
                <span className="sr-only sm:not-sr-only">Sort</span>
                <select value={sort} onChange={(e) => setSort(e.target.value as Sort)} className="field h-8 w-auto border-transparent pr-8 pl-2 text-ink-2 hover:border-rule-strong">
                  <option value="code">UniFormat order</option>
                  <option value="cost">Highest cost</option>
                  {showCarbon && <option value="carbon">Most carbon</option>}
                </select>
              </label>
              {hasCarbon && (
                <button type="button" aria-pressed={carbonOn} onClick={() => setCarbonOn((c) => !c)} className={quietLink}>
                  Carbon
                </button>
              )}
              <button type="button" onClick={() => setOpen(allOpen ? new Set() : new Set(rows.map((d) => d.code)))} className={quietLink}>
                {allOpen ? 'Collapse all' : 'Expand all'}
              </button>
            </div>
          </div>

          <div className="relative overflow-x-auto">
            <table className="w-full min-w-[820px] border-collapse">
              <caption className="sr-only">Cost breakdown by division and line</caption>
              <thead>
                <tr className="border-b border-rule text-left text-[12.5px] text-muted">
                  <th scope="col" className="py-2.5 pr-3 pl-0 font-normal">Division / item</th>
                  <th scope="col" className="px-3 py-2.5 font-normal">Source</th>
                  <th scope="col" className="px-3 py-2.5 text-right font-normal">Quantity</th>
                  <th scope="col" className="px-3 py-2.5 text-right font-normal">Unit rate</th>
                  <th scope="col" className="px-3 py-2.5 text-right font-normal">Total</th>
                  {showCarbon && (
                    <th scope="col" className="px-3 py-2.5 text-right font-normal">
                      Carbon (t)
                    </th>
                  )}
                  <th scope="col" className="py-2.5 pr-0 pl-1 text-right font-normal">
                    <span className="sr-only">Select in model</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {rows.length === 0 && (
                  <tr>
                    <td colSpan={cols} className="px-5 py-12 text-center text-[13px] text-muted">
                      No lines match “{deferred}”.{' '}
                      <button
                        type="button"
                        className="text-ink underline decoration-rule-strong underline-offset-4 hover:decoration-ink"
                        onClick={() => (setQuery(''), setSource('all'))}
                      >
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
                            className="flex w-full items-center gap-3 rounded-[4px] py-3.5 pr-3 text-left transition-colors hover:bg-sheet-2"
                          >
                            <ChevronRight
                              size={14}
                              strokeWidth={1.5}
                              aria-hidden="true"
                              className={`shrink-0 text-muted transition-transform duration-150 ${isOpen ? 'rotate-90' : ''}`}
                            />
                            <span className="mono w-9 shrink-0 text-[12px] text-muted">{d.code}</span>
                            <span className="text-[14px] text-ink">{d.name}</span>
                            <span className="num text-[12px] text-muted">
                              {d.lines.length} {d.lines.length === 1 ? 'line' : 'lines'}
                            </span>
                          </button>
                        </th>
                        <td className="num px-3 py-3.5 text-right text-[14px] whitespace-nowrap text-ink">
                          {formatMoney(d.total)}
                          <span className="block text-[12px] text-muted">{formatShare(share)} of direct</span>
                        </td>
                        {showCarbon && (
                          <td className="num px-3 py-3.5 text-right text-[13px] whitespace-nowrap text-muted">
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
                            host={hostOf(ctx.connector)}
                            showCarbon={showCarbon}
                          />
                        ))}
                      {isOpen && <tr aria-hidden="true" className="h-2" />}
                    </Fragment>
                  )
                })}
              </tbody>
              <tfoot className="text-[13px]">
                <tr className="border-t border-rule">
                  <th scope="row" colSpan={4} className="pt-5 pb-1.5 pr-3 text-left font-normal text-muted">
                    Direct cost
                  </th>
                  <td className="num px-3 pt-5 pb-1.5 text-right text-ink-2">{formatMoney(estimate.directCost)}</td>
                  <td colSpan={cols - 5} />
                </tr>
                {estimate.markups.map((m) => (
                  <tr key={m.name}>
                    <th scope="row" colSpan={4} className="py-1.5 pr-3 text-left font-normal text-muted">
                      {m.name} <span className="num">{formatPercent(m.percent)}</span>
                    </th>
                    <td className="num px-3 py-1.5 text-right text-ink-2">{formatMoney(m.amount)}</td>
                    <td colSpan={cols - 5} />
                  </tr>
                ))}
                <tr>
                  <th scope="row" colSpan={4} className="pt-3 pr-3 text-left text-[14px] font-normal text-ink">
                    Total
                  </th>
                  <td className="num px-3 pt-3 text-right text-[15px] text-ink">{formatMoney(estimate.totalCost)}</td>
                  <td colSpan={cols - 5} />
                </tr>
              </tfoot>
            </table>
          </div>
        </>
      )}
    </>
  )
}

export function BreakdownPage() {
  return <EstimateGate>{(estimate) => <BreakdownTable estimate={estimate} />}</EstimateGate>
}
