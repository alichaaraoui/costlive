import { useDeferredValue, useMemo, useState } from 'react'
import { FileSpreadsheet, Search, Upload } from 'lucide-react'
import { useCostItems } from '../../api/queries'
import { isNotAvailable, useLibraryVersions } from '../../api/pending'
import { formatDate, formatRate } from '../../lib/format'
import { Card, PageHeader } from '../../components/Card'
import { Button } from '../../components/Button'
import { ErrorState } from '../../components/EmptyState'
import { SampleBadge } from '../../components/SampleBadge'
import { Skeleton } from '../../components/Skeleton'
import { ComingTag, Stat } from '../../components/ui'
import { useProjectContext } from '../shell/ProjectContext'

function Versions({ libraryId }: { libraryId: string | undefined }) {
  const versions = useLibraryVersions(libraryId)
  if (versions.isLoading) return <Skeleton className="h-28 w-full" />
  if (versions.isError && isNotAvailable(versions.error)) {
    return (
      <div className="rounded-[8px] border border-dashed border-rule-strong px-4 py-4">
        <p className="text-[13px] text-ink-2">Libraries become versioned: every import is a new, immutable version, and the project pins one so totals never shift unannounced.</p>
        <p className="mt-1 text-[12px] text-muted">Arrives with versioned cost libraries (M10).</p>
      </div>
    )
  }
  if (versions.isError) return <ErrorState compact title="Couldn’t load versions" onRetry={() => void versions.refetch()} />
  return (
    <ol className="-mx-2 flex flex-col">
      {(versions.data ?? []).map((v) => (
        <li key={v.id} className="flex items-center gap-4 rounded-[6px] px-2 py-2.5">
          <span className="mono w-8 shrink-0 text-[12px] text-muted">v{v.version}</span>
          <span className="min-w-0 flex-1">
            <span className="block truncate text-[13px] text-ink">{v.label}</span>
            <span className="num block text-[11.5px] text-muted">
              Index {v.costIndexDate} · {v.itemCount} items · {formatDate(v.createdAt)}
            </span>
          </span>
          {v.isPinned ? (
            <span className="inline-flex h-[20px] items-center rounded-full bg-accent-wash px-2 text-[10.5px] font-semibold tracking-[0.06em] text-accent-ink uppercase">Pinned</span>
          ) : (
            <Button size="sm" variant="ghost" disabled title="Pinning a version arrives with M10">
              Pin
            </Button>
          )}
        </li>
      ))}
    </ol>
  )
}

function ImportCard() {
  return (
    <Card title="Import your rates" subtitle="Use your firm’s or your contractor’s costs (UC7)" action={<ComingTag>Arrives with M10</ComingTag>}>
      <div aria-disabled="true" className="flex flex-col items-center rounded-[9px] border border-dashed border-rule-strong bg-sheet-2/50 px-6 py-8 text-center">
        <FileSpreadsheet size={28} strokeWidth={1.3} className="text-faint" aria-hidden="true" />
        <p className="mt-3 text-[13.5px] font-medium text-ink">Drop an Excel rate sheet</p>
        <p className="mt-1 max-w-[340px] text-[12.5px] text-muted">Columns: code, description, unit, rate. You’ll see every added, changed and invalid row before anything is priced.</p>
        <Button size="sm" variant="secondary" disabled className="mt-4">
          <Upload size={13} aria-hidden="true" /> Choose file
        </Button>
      </div>
      <ol className="mt-5 grid gap-3 text-[12.5px] sm:grid-cols-3">
        {[
          ['Upload', 'An .xlsx sheet with your rates'],
          ['Preview', 'Validation per row, before and after'],
          ['Commit', 'Saved as a new library version'],
        ].map(([t, d], i) => (
          <li key={t} className="flex gap-2.5">
            <span className="num flex size-5 shrink-0 items-center justify-center rounded-full border border-rule-strong text-[11px] text-muted">{i + 1}</span>
            <span>
              <span className="block font-medium text-ink">{t}</span>
              <span className="text-muted">{d}</span>
            </span>
          </li>
        ))}
      </ol>
    </Card>
  )
}

function ItemBrowser({ libraryId, usedCodes }: { libraryId: string | undefined; usedCodes: ReadonlySet<string> }) {
  const [search, setSearch] = useState('')
  const deferred = useDeferredValue(search.trim())
  const items = useCostItems(libraryId, deferred)
  return (
    <Card title="Cost items" subtitle="Base rates before the location factor" bodyClassName="px-0! pb-0!">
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
  const { project, estimate } = useProjectContext()
  const p = project.data
  const used = useMemo(() => new Set(estimate?.divisions.flatMap((d) => d.lines.map((l) => l.costItemCode)) ?? []), [estimate])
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
                {estimate?.libraryName ?? p?.costLibrary.source}
                {p?.costLibrary.isSample && <SampleBadge compact />}
              </span>
            }
          />
          <Stat label="Cost index date" value={<span className="text-[18px]">{estimate?.costIndexDate ? formatDate(`${estimate.costIndexDate}T12:00:00Z`) : '—'}</span>} sub="Rates are current as of this date" />
          <Stat
            label="Location factor"
            value={<span className="text-[18px]">×{p?.locationFactor.factor.toFixed(2) ?? '—'}</span>}
            sub={p ? `${p.locationFactor.name} (${p.locationFactor.regionCode})` : undefined}
          />
        </section>
        <div className="grid grid-cols-1 items-start gap-5 xl:grid-cols-12">
          <div className="xl:col-span-7">
            <ItemBrowser libraryId={p?.costLibrary.id} usedCodes={used} />
          </div>
          <div className="flex flex-col gap-5 xl:col-span-5">
            <ImportCard />
            <Card title="Library versions" subtitle="Which version priced which estimate">
              <Versions libraryId={p?.costLibrary.id} />
            </Card>
          </div>
        </div>
      </div>
    </>
  )
}
