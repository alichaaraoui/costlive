import { useId, useState } from 'react'
import { FileDown, Printer, Snowflake } from 'lucide-react'
import type { DesignStage, EstimateDto } from '../../types/contracts'
import type { MilestoneDto } from '../../types/api'
import { isNotAvailable, useCreateMilestone, useMilestoneComparison, useMilestones } from '../../api/pending'
import {
  formatArea,
  formatDate,
  formatMoney,
  formatMoneyCompact,
  formatPercent,
  formatPerSf,
  formatRange,
  formatStage,
  formatStageShort,
  formatShare,
} from '../../lib/format'
import { Card, PageHeader } from '../../components/Card'
import { Button } from '../../components/Button'
import { Skeleton } from '../../components/Skeleton'
import { SpinnerIcon } from '../../components/Icons'
import { ComingTag, Delta } from '../../components/ui'
import { EstimateGate } from '../dashboard/DashboardStates'
import { useProjectContext } from '../shell/ProjectContext'

/** Printable summary, laid out like a drawing sheet with a title block. */
function SummarySheet({ estimate }: { estimate: EstimateDto }) {
  const { project, now } = useProjectContext()
  const p = project.data
  const gfa = estimate.grossFloorAreaSf
  return (
    <article aria-label="Estimate summary" className="print-area rounded-[10px] border border-rule bg-sheet">
      <div className="px-6 pt-6 pb-4 sm:px-8">
        <p className="eyebrow">Estimate summary</p>
        <h2 className="display mt-2 text-[24px] font-semibold text-ink">{p?.name ?? 'Project'}</h2>
        <p className="num mt-1 text-[13px] text-muted">
          {formatMoney(estimate.totalCost)} · {formatPerSf(estimate.costPerSf)}/SF · {formatArea(gfa)} GFA
          {estimate.range && ` · likely ${formatRange(estimate.range.low, estimate.range.high)}`}
        </p>
      </div>
      <div className="relative overflow-x-auto px-6 sm:px-8">
        <table className="w-full min-w-[520px] border-collapse text-[13px]">
          <caption className="sr-only">Cost by division</caption>
          <thead>
            <tr className="eyebrow border-y border-rule-strong text-left text-[10.5px]">
              <th scope="col" className="py-2 pr-3 font-semibold">Division</th>
              <th scope="col" className="px-3 py-2 text-right font-semibold">Total</th>
              <th scope="col" className="px-3 py-2 text-right font-semibold">$/SF</th>
              <th scope="col" className="py-2 pl-3 text-right font-semibold">Share</th>
            </tr>
          </thead>
          <tbody>
            {[...estimate.divisions]
              .sort((a, b) => a.code.localeCompare(b.code))
              .map((d) => (
                <tr key={d.code} className="border-b border-rule/70">
                  <td className="py-1.5 pr-3">
                    <span className="mono mr-2 text-[11.5px] text-muted">{d.code}</span>
                    <span className="text-ink">{d.name}</span>
                  </td>
                  <td className="num px-3 py-1.5 text-right text-ink">{formatMoney(d.total)}</td>
                  <td className="num px-3 py-1.5 text-right text-ink-2">{gfa > 0 ? formatPerSf(d.total / gfa) : '—'}</td>
                  <td className="num py-1.5 pl-3 text-right text-muted">{formatShare(d.total / estimate.directCost)}</td>
                </tr>
              ))}
            <tr className="border-b border-rule">
              <td className="py-2 pr-3 font-medium text-ink-2">Direct cost</td>
              <td className="num px-3 py-2 text-right text-ink">{formatMoney(estimate.directCost)}</td>
              <td className="num px-3 py-2 text-right text-ink-2">{gfa > 0 ? formatPerSf(estimate.directCost / gfa) : '—'}</td>
              <td />
            </tr>
            {estimate.markups.map((m) => (
              <tr key={m.name} className="border-b border-rule/70">
                <td className="py-1.5 pr-3 text-muted">
                  {m.name} <span className="num text-faint">{formatPercent(m.percent)}</span>
                </td>
                <td className="num px-3 py-1.5 text-right text-ink-2">{formatMoney(m.amount)}</td>
                <td />
                <td />
              </tr>
            ))}
            <tr>
              <td className="py-2.5 pr-3 font-semibold text-ink">Total</td>
              <td className="num px-3 py-2.5 text-right font-semibold text-ink">{formatMoney(estimate.totalCost)}</td>
              <td className="num px-3 py-2.5 text-right font-medium text-ink">{formatPerSf(estimate.costPerSf)}</td>
              <td />
            </tr>
          </tbody>
        </table>
      </div>
      {/* title block */}
      <dl className="mt-4 grid grid-cols-2 border-t border-rule-strong text-[11.5px] sm:grid-cols-[1.1fr_0.7fr_0.9fr_1.6fr_0.9fr] [&>div]:border-rule [&>div]:px-4 [&>div]:py-2.5 [&>div+div]:border-l max-sm:[&>div:nth-child(odd)]:border-l-0 max-sm:[&>div:nth-child(n+3)]:border-t">
        <div className="sm:pl-8">
          <dt className="eyebrow text-[9.5px]">Stage</dt>
          <dd className="mt-0.5 text-ink">{estimate.range ? formatStage(estimate.range.stage) : '—'}</dd>
        </div>
        <div>
          <dt className="eyebrow text-[9.5px]">Revision</dt>
          <dd className="num mt-0.5 text-ink">{estimate.revision}</dd>
        </div>
        <div>
          <dt className="eyebrow text-[9.5px]">Date</dt>
          <dd className="mt-0.5 text-ink">{formatDate(new Date(now).toISOString())}</dd>
        </div>
        <div>
          <dt className="eyebrow text-[9.5px]">Library</dt>
          <dd className="mt-0.5 truncate text-ink">{estimate.libraryName ?? p?.costLibrary.name ?? '—'}</dd>
        </div>
        <div>
          <dt className="eyebrow text-[9.5px]">Data</dt>
          <dd className="mt-0.5 text-ink">{estimate.isSampleData ? 'SAMPLE rates' : 'Project rates'}</dd>
        </div>
      </dl>
    </article>
  )
}

function Milestones({ estimate }: { estimate: EstimateDto }) {
  const { projectId } = useProjectContext()
  const list = useMilestones(projectId)
  const create = useCreateMilestone(projectId)
  const [name, setName] = useState('')
  const [stage, setStage] = useState<DesignStage>(estimate.range?.stage ?? 'SchematicDesign')
  const [a, setA] = useState<string | null>(null)
  const [b, setB] = useState<string | null>(null)
  const cmp = useMilestoneComparison(projectId, a, b)
  const ids = { name: useId(), stage: useId(), a: useId(), b: useId() }
  const pending = list.isError && isNotAvailable(list.error)
  const items: MilestoneDto[] = list.data ?? []

  return (
    <Card
      title="Milestones"
      subtitle="Freeze the estimate at SD, DD or CD and compare later"
      action={pending ? <ComingTag>Arrives with M10</ComingTag> : undefined}
    >
      {list.isLoading ? (
        <Skeleton className="h-24 w-full" />
      ) : (
        <>
          {pending ? (
            <p className="rounded-[8px] border border-dashed border-rule-strong px-4 py-3 text-[13px] text-muted">
              Frozen milestones keep a copy of the estimate as it stood, so you can show the client how cost moved between SD and DD.
            </p>
          ) : items.length === 0 ? (
            <p className="text-[13px] text-muted">No milestones yet.</p>
          ) : (
            <ol className="-mx-2 flex flex-col">
              {items.map((m) => (
                <li key={m.id} className="grid grid-cols-[64px_minmax(0,1fr)_auto] items-center gap-3 rounded-[6px] px-2 py-2">
                  <span className="inline-flex h-[20px] items-center justify-center rounded-full border border-rule px-1.5 text-[10.5px] font-semibold text-ink-2">
                    {formatStageShort(m.stage)}
                  </span>
                  <span className="min-w-0">
                    <span className="block truncate text-[13px] text-ink">{m.name}</span>
                    <span className="num block text-[11.5px] text-muted">
                      Rev {m.revision} · {formatDate(m.frozenAt)}
                    </span>
                  </span>
                  <span className="text-right">
                    <span className="num block text-[13px] font-medium text-ink">{formatMoneyCompact(m.totalCost)}</span>
                    <Delta value={estimate.totalCost - m.totalCost} compact className="text-[11.5px]" muted />
                  </span>
                </li>
              ))}
            </ol>
          )}
          <form
            className="mt-4 flex flex-wrap items-end gap-2 border-t border-rule pt-4"
            onSubmit={(e) => {
              e.preventDefault()
              if (!name.trim()) return
              create.mutate({ name: name.trim(), stage }, { onSuccess: () => setName('') })
            }}
          >
            <label htmlFor={ids.name} className="min-w-[160px] flex-1">
              <span className="mb-1 block text-[12px] text-ink-2">Name</span>
              <input id={ids.name} value={name} onChange={(e) => setName(e.target.value)} placeholder="e.g. DD 100% set" className="field" disabled={pending} />
            </label>
            <label htmlFor={ids.stage}>
              <span className="mb-1 block text-[12px] text-ink-2">Stage</span>
              <select id={ids.stage} value={stage} onChange={(e) => setStage(e.target.value as DesignStage)} className="field w-auto pr-8" disabled={pending}>
                {(['Concept', 'SchematicDesign', 'DesignDevelopment', 'ConstructionDocuments'] as const).map((s) => (
                  <option key={s} value={s}>
                    {formatStageShort(s)}
                  </option>
                ))}
              </select>
            </label>
            <Button type="submit" variant="secondary" disabled={pending || create.isPending || !name.trim()}>
              {create.isPending ? <SpinnerIcon size={13} /> : <Snowflake size={14} aria-hidden="true" />}
              Freeze current
            </Button>
          </form>
          {items.length >= 2 && (
            <div className="mt-5 border-t border-rule pt-4">
              <p className="mb-2 text-[12.5px] font-medium text-ink-2">Compare two milestones</p>
              <div className="grid grid-cols-[minmax(0,1fr)_auto_minmax(0,1fr)] items-center gap-2">
                <label htmlFor={ids.a} className="sr-only">From milestone</label>
                <select id={ids.a} value={a ?? ''} onChange={(e) => setA(e.target.value || null)} className="field h-8 pr-8">
                  <option value="">From…</option>
                  {items.map((m) => (
                    <option key={m.id} value={m.id}>
                      {m.name}
                    </option>
                  ))}
                </select>
                <span className="text-muted">→</span>
                <label htmlFor={ids.b} className="sr-only">To milestone</label>
                <select id={ids.b} value={b ?? ''} onChange={(e) => setB(e.target.value || null)} className="field h-8 pr-8">
                  <option value="">To…</option>
                  {items.map((m) => (
                    <option key={m.id} value={m.id}>
                      {m.name}
                    </option>
                  ))}
                </select>
              </div>
              {cmp.data && (
                <table className="mt-3 w-full border-collapse text-[12.5px]">
                  <caption className="sr-only">Milestone comparison by division</caption>
                  <tbody>
                    {cmp.data.divisions
                      .filter((d) => Math.abs(d.delta) > 0)
                      .map((d) => (
                        <tr key={d.code} className="border-b border-rule/70">
                          <td className="py-1.5 pr-2">
                            <span className="mono mr-2 text-[11px] text-muted">{d.code}</span>
                            {d.name}
                          </td>
                          <td className="py-1.5 text-right">
                            <Delta value={d.delta} compact />
                          </td>
                        </tr>
                      ))}
                    <tr>
                      <td className="pt-2 font-semibold text-ink">Total</td>
                      <td className="pt-2 text-right font-semibold">
                        <Delta value={cmp.data.b.totalCost - cmp.data.a.totalCost} compact />
                      </td>
                    </tr>
                  </tbody>
                </table>
              )}
            </div>
          )}
        </>
      )}
    </Card>
  )
}

export function ReportsPage() {
  return (
    <EstimateGate>
      {(estimate) => (
        <>
          <PageHeader
            title="Reports"
            description="A summary that matches the dashboard to the cent, ready for the client meeting."
            actions={
              <>
                <Button variant="secondary" onClick={() => window.print()}>
                  <Printer size={14} aria-hidden="true" /> Print summary
                </Button>
                <Button variant="secondary" disabled title="PDF export arrives with M10">
                  <FileDown size={14} aria-hidden="true" /> PDF
                </Button>
                <Button variant="secondary" disabled title="Excel export arrives with M10">
                  <FileDown size={14} aria-hidden="true" /> Excel
                </Button>
              </>
            }
          />
          <div className="grid grid-cols-1 items-start gap-5 xl:grid-cols-12">
            <div className="xl:col-span-8">
              <SummarySheet estimate={estimate} />
            </div>
            <div className="no-print flex flex-col gap-5 xl:col-span-4">
              <Milestones estimate={estimate} />
              <Card title="Exports" subtitle="One click PDF and Excel (UC9)" action={<ComingTag>Arrives with M10</ComingTag>}>
                <p className="text-[13px] text-muted">
                  PDF and Excel exports will carry the same divisions, lines and markups as this page. Until then, Print summary saves a clean PDF from the browser.
                </p>
              </Card>
            </div>
          </div>
        </>
      )}
    </EstimateGate>
  )
}
