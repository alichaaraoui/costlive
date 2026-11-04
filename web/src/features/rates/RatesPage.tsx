import { useDeferredValue, useId, useMemo, useRef, useState } from 'react'
import { Download, FileSpreadsheet, Search, Upload } from 'lucide-react'
import type { LibraryVersionDto, RateImportIssue, RateImportPreview, RateImportStatus } from '../../types/api'
import { useCostItems } from '../../api/queries'
import { downloadRateTemplate, useCommitRateImport, useLibraryVersions, usePinLibraryVersion, usePreviewRateImport } from '../../api/reporting'
import { ApiError } from '../../api/client'
import { formatCount, formatDate, formatRate } from '../../lib/format'
import { Card, PageHeader } from '../../components/Card'
import { Button } from '../../components/Button'
import { ErrorState } from '../../components/EmptyState'
import { SpinnerIcon } from '../../components/Icons'
import { SampleBadge } from '../../components/SampleBadge'
import { Skeleton } from '../../components/Skeleton'
import { Segmented, Stat } from '../../components/ui'
import { useProjectContext } from '../shell/ProjectContext'

const pillCls = 'inline-flex h-[20px] items-center rounded-full px-2 text-[10.5px] font-semibold tracking-[0.06em] uppercase'

const errorText = (e: unknown) => (e instanceof ApiError ? e.messages.join(' ') : e instanceof Error ? e.message : 'Something went wrong')

const indexDateLabel = (d: string) => formatDate(`${d}T12:00:00Z`)

function Versions({ projectId }: { projectId: string }) {
  const { notify } = useProjectContext()
  const versions = useLibraryVersions(projectId)
  const pin = usePinLibraryVersion(projectId)
  if (versions.isLoading) return <Skeleton className="h-28 w-full" />
  if (versions.isError) return <ErrorState compact title="Couldn’t load versions" message={versions.error.message} onRetry={() => void versions.refetch()} />
  const list = versions.data ?? []
  const pinned = list.find((v) => v.isPinned)
  const libraries = new Set(list.map((v) => v.libraryId)).size

  const use = (v: LibraryVersionDto) =>
    pin.mutate(v.id, {
      onSuccess: () => notify({ tone: 'info', title: `Pricing with ${v.label}`, body: 'The estimate re-prices through the live connection.', duration: 4000 }),
      onError: (e) => notify({ tone: 'Over', title: 'Couldn’t switch rates', body: errorText(e), duration: 7000 }),
    })

  return (
    <ol className="-mx-2 flex flex-col">
      {list.map((v) => {
        // Newer: a later version of the pinned library, or the latest of another library created after it.
        const newer = !!pinned && (v.libraryId === pinned.libraryId ? v.version > pinned.version : v.isLatest && v.createdAt > pinned.createdAt)
        return (
          <li key={v.id} className="flex items-center gap-4 rounded-[6px] px-2 py-2.5">
            <span className="mono w-8 shrink-0 text-[12px] text-muted">v{v.version}</span>
            <span className="min-w-0 flex-1">
              <span className="flex items-center gap-2">
                <span className="truncate text-[13px] text-ink">{libraries > 1 ? v.label : v.sourceNote}</span>
                {v.isSample && <SampleBadge compact />}
              </span>
              <span className="num block text-[11.5px] text-muted">
                Index {indexDateLabel(v.costIndexDate)} · {formatCount(v.itemCount)} items · {formatDate(v.createdAt)}
              </span>
            </span>
            {v.isPinned ? (
              <span className={`${pillCls} bg-accent-wash text-accent-ink`}>Pinned</span>
            ) : (
              <Button
                size="sm"
                variant={newer ? 'secondary' : 'ghost'}
                disabled={pin.isPending}
                onClick={() => use(v)}
                title={newer ? `Re-price this project with ${v.label}` : `Go back to ${v.label}`}
              >
                {pin.isPending && pin.variables === v.id && <SpinnerIcon size={12} />}
                {newer ? 'Upgrade' : 'Use'}
              </Button>
            )}
          </li>
        )
      })}
    </ol>
  )
}

const statusStyle: Record<RateImportStatus | 'removed', { label: string; cls: string }> = {
  added: { label: 'Added', cls: 'bg-accent-wash text-accent-ink' },
  changed: { label: 'Changed', cls: 'bg-near-wash text-near' },
  unchanged: { label: 'Same', cls: 'border border-rule text-muted' },
  invalid: { label: 'Error', cls: 'bg-over-wash text-over' },
  removed: { label: 'Removed', cls: 'bg-over-wash text-over' },
}

type PreviewFilter = 'changes' | 'issues' | 'all'

function IssueLine({ issue }: { issue: RateImportIssue }) {
  return (
    <li className={`text-[12px] ${issue.severity === 'error' ? 'text-over' : 'text-near'}`}>
      {issue.row > 0 && <span className="num mr-1.5 text-muted">Row {issue.row}</span>}
      {issue.message}
    </li>
  )
}

function PreviewTable({ preview }: { preview: RateImportPreview }) {
  const [filter, setFilter] = useState<PreviewFilter>(preview.errorCount > 0 ? 'issues' : 'changes')
  const rows = preview.items.filter((r) =>
    filter === 'all' ? true : filter === 'issues' ? r.issues.length > 0 : r.status !== 'unchanged',
  )
  const removed = filter === 'issues' ? [] : preview.removedItems
  const sheetIssues = preview.issues.filter((i) => i.row === 0 || !preview.items.some((r) => r.row === i.row))
  return (
    <div>
      {sheetIssues.length > 0 && (
        <ul className="mb-3 flex flex-col gap-1 rounded-[8px] border border-rule bg-sheet-2/60 px-3 py-2.5">
          {sheetIssues.map((i, k) => (
            <IssueLine key={k} issue={i} />
          ))}
        </ul>
      )}
      <div className="mb-2 flex items-center justify-between gap-3">
        <Segmented
          label="Show rows"
          value={filter}
          onChange={setFilter}
          options={[
            { value: 'changes', label: 'Changes' },
            { value: 'issues', label: `Issues (${preview.errorCount + preview.warningCount})` },
            { value: 'all', label: 'All rows' },
          ]}
        />
        <span className="num text-[11.5px] text-muted">{formatCount(preview.rows)} rows read</span>
      </div>
      <div className="relative max-h-[340px] overflow-auto rounded-[8px] border border-rule">
        <table className="w-full min-w-[380px] border-collapse text-[12.5px]">
          <caption className="sr-only">Rows in the uploaded rate sheet</caption>
          <thead className="sticky top-0 bg-sheet">
            <tr className="eyebrow border-b border-rule text-left text-[10px]">
              <th scope="col" className="py-2 pr-2 pl-3 font-semibold">Code</th>
              <th scope="col" className="px-2 py-2 font-semibold">Description</th>
              <th scope="col" className="px-2 py-2 text-right font-semibold">Rate</th>
              <th scope="col" className="py-2 pr-3 pl-2 text-right font-semibold">Status</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((r) => (
              <tr key={r.row} className="border-b border-rule/70 align-top last:border-0">
                <td className="mono py-1.5 pr-2 pl-3 text-[11.5px] whitespace-nowrap text-muted">{r.code ?? `Row ${r.row}`}</td>
                <td className="px-2 py-1.5 text-ink">
                  {r.description ?? <span className="text-faint">No description</span>}
                  {r.issues.length > 0 && (
                    <ul className="mt-0.5 flex flex-col gap-0.5">
                      {r.issues.map((i, k) => (
                        <IssueLine key={k} issue={{ ...i, row: 0 }} />
                      ))}
                    </ul>
                  )}
                </td>
                <td className="num px-2 py-1.5 text-right whitespace-nowrap text-ink-2">
                  {r.rate == null ? (
                    '—'
                  ) : (
                    <>
                      {r.status === 'changed' && r.oldRate != null && r.oldRate !== r.rate && (
                        <span className="block text-[11.5px] text-faint line-through">{formatRate(r.oldRate)}</span>
                      )}
                      {formatRate(r.rate)}
                      {r.unit && <span className="text-faint">/{r.unit}</span>}
                    </>
                  )}
                </td>
                <td className="py-1.5 pr-3 pl-2 text-right">
                  <span className={`${pillCls} ${statusStyle[r.status].cls}`}>{statusStyle[r.status].label}</span>
                </td>
              </tr>
            ))}
            {removed.map((r) => (
              <tr key={`removed-${r.code}`} className="border-b border-rule/70 last:border-0">
                <td className="mono py-1.5 pr-2 pl-3 text-[11.5px] whitespace-nowrap text-muted">{r.code}</td>
                <td className="px-2 py-1.5 text-muted">{r.description}</td>
                <td className="num px-2 py-1.5 text-right whitespace-nowrap text-faint line-through">
                  {formatRate(r.rate)}/{r.unit}
                </td>
                <td className="py-1.5 pr-3 pl-2 text-right">
                  <span className={`${pillCls} ${statusStyle.removed.cls}`}>{statusStyle.removed.label}</span>
                </td>
              </tr>
            ))}
            {rows.length === 0 && removed.length === 0 && (
              <tr>
                <td colSpan={4} className="px-3 py-6 text-center text-muted">
                  {filter === 'issues' ? 'No issues in this sheet.' : 'Nothing changes: every row matches the current version.'}
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>
    </div>
  )
}

const today = () => new Date().toISOString().slice(0, 10)

function ImportCard({ projectId, libraryId }: { projectId: string; libraryId: string | undefined }) {
  const { notify } = useProjectContext()
  const ids = { file: useId(), mode: useId(), date: useId() }
  const input = useRef<HTMLInputElement>(null)
  const [replace, setReplace] = useState(true)
  const [indexDate, setIndexDate] = useState(today)
  const [dragging, setDragging] = useState(false)
  const [templateBusy, setTemplateBusy] = useState(false)
  const preview = usePreviewRateImport(libraryId)
  const commit = useCommitRateImport(projectId, libraryId)
  const pin = usePinLibraryVersion(projectId)
  const p = preview.data
  const saved = commit.data

  const upload = (file: File | undefined) => {
    if (!file) return
    commit.reset()
    preview.mutate({ file, mode: replace ? 'replace' : 'merge', costIndexDate: indexDate || today() })
  }
  const reset = () => {
    preview.reset()
    commit.reset()
    pin.reset()
    if (input.current) input.current.value = ''
  }
  const template = async () => {
    if (!libraryId) return
    setTemplateBusy(true)
    try {
      await downloadRateTemplate(libraryId)
    } catch (e) {
      notify({ tone: 'Over', title: 'Couldn’t download the template', body: errorText(e), duration: 6000 })
    } finally {
      setTemplateBusy(false)
    }
  }

  const steps = (
    <ol className="mt-5 grid gap-3 text-[12.5px] sm:grid-cols-3">
      {[
        ['Upload', 'An .xlsx sheet with your rates'],
        ['Preview', 'Validation per row, before and after'],
        ['Commit', 'Saved as a new library version'],
      ].map(([t, d], i) => {
        const at = saved ? 2 : p ? 1 : 0
        return (
          <li key={t} className="flex gap-2.5">
            <span
              className={`num flex size-5 shrink-0 items-center justify-center rounded-full border text-[11px] ${
                i === at ? 'border-accent bg-accent-wash text-accent-ink' : 'border-rule-strong text-muted'
              }`}
            >
              {i + 1}
            </span>
            <span>
              <span className="block font-medium text-ink">{t}</span>
              <span className="text-muted">{d}</span>
            </span>
          </li>
        )
      })}
    </ol>
  )

  if (saved) {
    return (
      <Card title="Import your rates" subtitle="Use your firm’s or your contractor’s costs (UC7)">
        <div className="rounded-[9px] border border-rule bg-sheet-2/50 px-5 py-5">
          <p className="text-[13.5px] font-medium text-ink">Saved as {saved.label}</p>
          <p className="num mt-1 text-[12.5px] text-muted">
            {formatCount(saved.itemCount)} items · index {indexDateLabel(saved.costIndexDate)}. This project still prices with its pinned version until you upgrade it.
          </p>
          <div className="mt-4 flex flex-wrap gap-2">
            <Button
              variant="primary"
              disabled={pin.isPending || pin.isSuccess}
              onClick={() =>
                pin.mutate(saved.id, {
                  onSuccess: () => notify({ tone: 'info', title: `Pricing with ${saved.label}`, body: 'The estimate re-prices through the live connection.', duration: 4000 }),
                })
              }
            >
              {pin.isPending && <SpinnerIcon size={13} />}
              {pin.isSuccess ? 'Project upgraded' : `Upgrade project to v${saved.version}`}
            </Button>
            <Button variant="ghost" onClick={reset}>
              Done
            </Button>
          </div>
          {pin.isError && (
            <p role="alert" className="mt-3 text-[12.5px] text-over">
              {errorText(pin.error)}
            </p>
          )}
        </div>
        {steps}
      </Card>
    )
  }

  if (p) {
    return (
      <Card
        title="Review the import"
        subtitle={
          <>
            <span className="text-ink-2">{p.fileName}</span> → {p.targetLibraryName} v{p.newVersion}
          </>
        }
        action={
          <Button size="sm" variant="ghost" onClick={reset}>
            Cancel
          </Button>
        }
      >
        <dl className="mb-4 grid grid-cols-3 gap-y-3 text-[12px] sm:grid-cols-6">
          {(
            [
              ['Added', p.added, 'text-ink'],
              ['Changed', p.changed, 'text-ink'],
              ['Removed', p.removed, 'text-ink'],
              ['Same', p.unchanged, 'text-muted'],
              ['Errors', p.errorCount, p.errorCount > 0 ? 'text-over' : 'text-muted'],
              ['Warnings', p.warningCount, p.warningCount > 0 ? 'text-near' : 'text-muted'],
            ] as const
          ).map(([label, n, cls]) => (
            <div key={label}>
              <dt className="eyebrow text-[9.5px]">{label}</dt>
              <dd className={`num mt-0.5 text-[18px] font-medium ${cls}`}>{formatCount(n)}</dd>
            </div>
          ))}
        </dl>
        <PreviewTable preview={p} />
        <div className="mt-4 flex flex-wrap items-center justify-between gap-3 border-t border-rule pt-4">
          <p className={`text-[12.5px] ${p.canCommit ? 'text-muted' : 'text-over'}`}>
            {p.canCommit
              ? `Index ${indexDateLabel(p.costIndexDate)} · ${p.mode === 'replace' ? 'items missing from the sheet are removed' : 'items missing from the sheet are kept'}`
              : `Fix ${p.errorCount} ${p.errorCount === 1 ? 'error' : 'errors'} in the sheet and upload it again.`}
          </p>
          <Button variant="primary" disabled={!p.canCommit || commit.isPending} onClick={() => commit.mutate(p.importId)}>
            {commit.isPending && <SpinnerIcon size={13} />}
            Save as v{p.newVersion}
          </Button>
        </div>
        {commit.isError && (
          <p role="alert" className="mt-3 text-[12.5px] text-over">
            {errorText(commit.error)}
          </p>
        )}
        {steps}
      </Card>
    )
  }

  return (
    <Card
      title="Import your rates"
      subtitle="Use your firm’s or your contractor’s costs (UC7)"
      action={
        <Button size="sm" variant="ghost" onClick={() => void template()} disabled={!libraryId || templateBusy}>
          {templateBusy ? <SpinnerIcon size={12} /> : <Download size={13} aria-hidden="true" />} Template
        </Button>
      }
    >
      <div
        onDragOver={(e) => {
          e.preventDefault()
          setDragging(true)
        }}
        onDragLeave={() => setDragging(false)}
        onDrop={(e) => {
          e.preventDefault()
          setDragging(false)
          upload(e.dataTransfer.files[0])
        }}
        className={`flex flex-col items-center rounded-[9px] border border-dashed px-6 py-8 text-center transition-colors ${
          dragging ? 'border-accent bg-accent-wash/60' : 'border-rule-strong bg-sheet-2/50'
        }`}
      >
        <FileSpreadsheet size={28} strokeWidth={1.3} className="text-faint" aria-hidden="true" />
        <p className="mt-3 text-[13.5px] font-medium text-ink">Drop an Excel rate sheet</p>
        <p className="mt-1 max-w-[340px] text-[12.5px] text-muted">
          Columns: code, description, unit, rate (UniFormat, waste and carbon optional). You’ll see every added, changed and invalid row before anything is priced.
        </p>
        <input
          ref={input}
          id={ids.file}
          type="file"
          accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
          className="sr-only"
          onChange={(e) => upload(e.target.files?.[0])}
        />
        <Button size="sm" variant="secondary" className="mt-4" disabled={!libraryId || preview.isPending} onClick={() => input.current?.click()}>
          {preview.isPending ? <SpinnerIcon size={12} /> : <Upload size={13} aria-hidden="true" />} {preview.isPending ? 'Reading…' : 'Choose file'}
        </Button>
        {preview.isError && (
          <p role="alert" className="mt-3 text-[12.5px] text-over">
            {errorText(preview.error)}
          </p>
        )}
      </div>
      <div className="mt-4 flex flex-wrap items-end gap-x-5 gap-y-3">
        <label htmlFor={ids.date}>
          <span className="mb-1 block text-[12px] text-ink-2">Cost index date</span>
          <input id={ids.date} type="date" value={indexDate} onChange={(e) => setIndexDate(e.target.value)} className="field num h-8 w-[160px]" />
        </label>
        <label htmlFor={ids.mode} className="flex items-center gap-2 pb-1.5 text-[12.5px] text-ink-2">
          <input id={ids.mode} type="checkbox" checked={replace} onChange={(e) => setReplace(e.target.checked)} className="size-3.5 accent-[var(--accent)]" />
          The sheet is the whole library (remove items it leaves out)
        </label>
      </div>
      {steps}
    </Card>
  )
}

function ItemBrowser({ libraryId, versionId, usedCodes }: { libraryId: string | undefined; versionId: string | undefined; usedCodes: ReadonlySet<string> }) {
  const [search, setSearch] = useState('')
  const deferred = useDeferredValue(search.trim())
  const items = useCostItems(libraryId, deferred, versionId)
  return (
    <Card title="Cost items" subtitle="Base rates of the pinned version, before the location factor" bodyClassName="px-0! pb-0!">
      <div className="px-5 pb-3 sm:px-6">
        <label className="relative block max-w-[360px]">
          <span className="sr-only">Search cost items</span>
          <Search size={15} className="pointer-events-none absolute top-1/2 left-3 -translate-y-1/2 text-faint" aria-hidden="true" />
          <input type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Search by description or code" className="field pl-9" />
        </label>
      </div>
      {items.isError && !items.data ? (
        <div className="px-6 pb-5">
          <ErrorState compact title="Couldn’t load cost items" message={items.error.message} onRetry={() => void items.refetch()} />
        </div>
      ) : items.isLoading ? (
        <div className="flex flex-col gap-2 px-6 pb-5">
          <Skeleton className="h-8 w-full" />
          <Skeleton className="h-8 w-full" />
          <Skeleton className="h-8 w-full" />
        </div>
      ) : (
        <div className="relative max-h-[520px] overflow-auto border-t border-rule">
          <table className="w-full min-w-[560px] border-collapse text-[13px]">
            <caption className="sr-only">Cost items</caption>
            <thead className="sticky top-0 bg-sheet">
              <tr className="eyebrow border-b border-rule text-left text-[10.5px]">
                <th scope="col" className="py-2.5 pr-3 pl-6 font-semibold">Code</th>
                <th scope="col" className="px-3 py-2.5 font-semibold">Description</th>
                <th scope="col" className="px-3 py-2.5 text-right font-semibold">Rate</th>
                <th scope="col" className="py-2.5 pr-6 pl-3 text-right font-semibold">In use</th>
              </tr>
            </thead>
            <tbody>
              {(items.data ?? []).map((i) => (
                <tr key={i.code} className="border-b border-rule/70 last:border-0">
                  <td className="mono py-2 pr-3 pl-6 text-[12px] whitespace-nowrap text-muted">{i.code}</td>
                  <td className="px-3 py-2 text-ink">{i.description}</td>
                  <td className="num px-3 py-2 text-right whitespace-nowrap text-ink-2">
                    {formatRate(i.rate)}
                    <span className="text-faint">/{i.unit}</span>
                  </td>
                  <td className="py-2 pr-6 pl-3 text-right text-[12px] text-muted">{usedCodes.has(i.code) ? 'Yes' : ''}</td>
                </tr>
              ))}
              {items.data?.length === 0 && (
                <tr>
                  <td colSpan={4} className="px-6 py-8 text-center text-muted">
                    No matching cost items.
                  </td>
                </tr>
              )}
            </tbody>
          </table>
        </div>
      )}
    </Card>
  )
}

export function RatesPage() {
  const { projectId, project, estimate } = useProjectContext()
  const p = project.data
  const version = p?.libraryVersion
  const used = useMemo(() => new Set(estimate?.divisions.flatMap((d) => d.lines.map((l) => l.costItemCode)) ?? []), [estimate])
  const indexDate = version?.costIndexDate ?? estimate?.costIndexDate
  return (
    <>
      <PageHeader title="Rates" description="The cost library pricing this project and where its numbers come from." />
      <div className="flex flex-col gap-5">
        <section aria-label="Current library" className="grid grid-cols-1 rounded-[10px] border border-rule bg-sheet sm:grid-cols-3 [&>*]:border-rule [&>*]:px-6 [&>*]:py-5 max-sm:[&>*+*]:border-t sm:[&>*+*]:border-l">
          <Stat
            label="Library"
            value={<span className="text-[18px]">{p?.costLibrary.name ?? '—'}</span>}
            sub={
              <span className="flex items-center gap-2">
                {version ? `Version ${version.version}${version.isLatest ? ' (latest)' : ''}` : (estimate?.libraryName ?? p?.costLibrary.source)}
                {(version?.isSample ?? p?.costLibrary.isSample) && <SampleBadge compact />}
              </span>
            }
          />
          <Stat
            label="Cost index date"
            value={<span className="text-[18px]">{indexDate ? indexDateLabel(indexDate) : '—'}</span>}
            sub={p?.escalationMidpoint ? `Escalated to the ${indexDateLabel(p.escalationMidpoint)} midpoint` : 'Rates are current as of this date'}
          />
          <Stat
            label="Location factor"
            value={<span className="text-[18px]">×{p?.locationFactor.factor.toFixed(2) ?? '—'}</span>}
            sub={p ? `${p.locationFactor.name} (${p.locationFactor.regionCode})` : undefined}
          />
        </section>
        <div className="grid grid-cols-1 items-start gap-5 xl:grid-cols-12">
          <div className="xl:col-span-7">
            <ItemBrowser libraryId={p?.costLibrary.id} versionId={version?.id} usedCodes={used} />
          </div>
          <div className="flex flex-col gap-5 xl:col-span-5">
            <ImportCard projectId={projectId} libraryId={p?.costLibrary.id} />
            <Card title="Library versions" subtitle="Versions never change; the project prices with the pinned one">
              <Versions projectId={projectId} />
            </Card>
          </div>
        </div>
      </div>
    </>
  )
}
