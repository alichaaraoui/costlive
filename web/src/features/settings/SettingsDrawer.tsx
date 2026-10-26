import { useId, useMemo, useState } from 'react'
import type { MarkupDto, ProjectDetail, UpdateProject } from '../../types/api'
import { useLocationFactors, useMarkups, useSaveMarkups, useUpdateProject } from '../../api/queries'
import { ApiError } from '../../api/client'
import { Modal } from '../../components/Modal'
import { Button } from '../../components/Button'
import { ArrowDownIcon, ArrowUpIcon, PlusIcon, SpinnerIcon, TrashIcon } from '../../components/Icons'
import { ErrorState } from '../../components/EmptyState'
import { SampleBadge } from '../../components/SampleBadge'
import { Skeleton } from '../../components/Skeleton'

interface MarkupRow {
  key: number
  name: string
  /** Percent as typed, e.g. "8" or "2.5". */
  percent: string
}

let rowKey = 0
const toRows = (markups: readonly MarkupDto[]): MarkupRow[] =>
  [...markups]
    .sort((a, b) => a.sortOrder - b.sortOrder)
    .map((m) => ({ key: ++rowKey, name: m.name, percent: trimPct(m.percent * 100) }))

function trimPct(n: number): string {
  return String(Math.round(n * 1000) / 1000)
}

/** Percent text → fraction with at most 5 decimals (0.08 = 8%). */
function toFraction(text: string): number {
  return Math.round(Number(text) * 1000) / 100000
}

const inputCls =
  'h-9 w-full rounded-lg border border-border-strong bg-surface px-3 text-[13px] text-text placeholder:text-muted tabular-nums disabled:opacity-60'
const labelCls = 'mb-1.5 block text-xs font-medium text-text-2'

export function SettingsDrawer({
  open,
  onClose,
  project,
}: {
  open: boolean
  onClose: () => void
  project: ProjectDetail
}) {
  return (
    <Modal open={open} onClose={onClose} title="Project settings" description={project.name} variant="drawer">
      {open && <SettingsForm project={project} onClose={onClose} />}
    </Modal>
  )
}

function SettingsForm({ project, onClose }: { project: ProjectDetail; onClose: () => void }) {
  const ids = { budget: useId(), location: useId() }
  const factors = useLocationFactors()
  const markupsQ = useMarkups(project.id)
  const update = useUpdateProject(project.id)
  const saveMarkups = useSaveMarkups(project.id)

  const [budget, setBudget] = useState(project.budget != null ? String(project.budget) : '')
  const [locationId, setLocationId] = useState(project.locationFactor.id)
  const [rows, setRows] = useState<MarkupRow[] | null>(null)
  const loadedRows = useMemo(() => (markupsQ.data ? toRows(markupsQ.data) : null), [markupsQ.data])
  const markupRows = rows ?? loadedRows
  const [formError, setFormError] = useState<string | null>(null)

  const setRow = (i: number, patch: Partial<MarkupRow>) =>
    setRows((markupRows ?? []).map((r, j) => (j === i ? { ...r, ...patch } : r)))
  const move = (i: number, dir: -1 | 1) => {
    const next = [...(markupRows ?? [])]
    const j = i + dir
    if (j < 0 || j >= next.length) return
    ;[next[i], next[j]] = [next[j]!, next[i]!]
    setRows(next)
  }

  const saving = update.isPending || saveMarkups.isPending
  const mutationError = update.error ?? saveMarkups.error
  const errorText =
    formError ?? (mutationError instanceof ApiError ? mutationError.messages.join(' ') : mutationError?.message ?? null)

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    setFormError(null)

    const body: UpdateProject = {}
    const trimmed = budget.replace(/[$,\s]/g, '')
    if (trimmed === '') {
      if (project.budget != null) body.clearBudget = true
    } else {
      const n = Number(trimmed)
      if (!Number.isFinite(n) || n < 0) return setFormError('Budget must be a positive number.')
      if (n !== project.budget) body.budget = n
    }
    if (locationId !== project.locationFactor.id) body.locationFactorId = locationId

    let markupsBody: MarkupDto[] | null = null
    if (rows) {
      for (const r of rows) {
        const p = Number(r.percent)
        if (!r.name.trim()) return setFormError('Every markup needs a name.')
        if (r.percent.trim() === '' || !Number.isFinite(p) || p < 0 || p > 100)
          return setFormError(`${r.name || 'Markup'}: percent must be between 0 and 100.`)
      }
      markupsBody = rows.map((r, i) => ({ name: r.name.trim(), percent: toFraction(r.percent), sortOrder: i + 1 }))
    }

    try {
      if (Object.keys(body).length > 0) await update.mutateAsync(body)
      if (markupsBody) await saveMarkups.mutateAsync(markupsBody)
      onClose()
    } catch {
      // shown via errorText
    }
  }

  const selectedFactor = factors.data?.find((f) => f.id === locationId) ?? project.locationFactor

  return (
    <form onSubmit={submit} className="flex flex-col gap-7" noValidate>
      <section>
        <label htmlFor={ids.budget} className={labelCls}>
          Budget
        </label>
        <div className="relative">
          <span className="pointer-events-none absolute top-1/2 left-3 -translate-y-1/2 text-[13px] text-muted">$</span>
          <input
            id={ids.budget}
            data-autofocus
            inputMode="decimal"
            value={budget}
            onChange={(e) => setBudget(e.target.value)}
            placeholder="No budget"
            className={`${inputCls} pl-6`}
          />
        </div>
        <p className="mt-1.5 text-xs text-muted">Leave empty to clear the budget.</p>
      </section>

      <section>
        <div className="mb-1.5 flex items-center justify-between">
          <label htmlFor={ids.location} className="text-xs font-medium text-text-2">
            Location factor
          </label>
          {selectedFactor.isSample && <SampleBadge compact />}
        </div>
        {factors.isError ? (
          <ErrorState compact title="Couldn’t load locations" onRetry={() => void factors.refetch()} />
        ) : (
          <select
            id={ids.location}
            value={locationId}
            onChange={(e) => setLocationId(e.target.value)}
            disabled={!factors.data}
            className={inputCls}
          >
            {(factors.data ?? [project.locationFactor]).map((f) => (
              <option key={f.id} value={f.id}>
                {f.name} ({f.regionCode}) · ×{f.factor.toFixed(2)}
              </option>
            ))}
          </select>
        )}
        <p className="mt-1.5 text-xs text-muted">Multiplies every base rate in the cost library.</p>
      </section>

      <section>
        <div className="mb-2 flex items-baseline justify-between">
          <h3 className="text-xs font-medium text-text-2">Markups</h3>
          <span className="text-[11px] text-muted">Applied in order, compounding</span>
        </div>
        {markupsQ.isError && !markupRows ? (
          <ErrorState compact title="Couldn’t load markups" onRetry={() => void markupsQ.refetch()} />
        ) : !markupRows ? (
          <div className="flex flex-col gap-2">
            <Skeleton className="h-9 w-full" />
            <Skeleton className="h-9 w-full" />
          </div>
        ) : (
          <ol className="flex flex-col gap-2">
            {markupRows.map((r, i) => (
              <li key={r.key} className="flex items-center gap-1.5">
                <input
                  aria-label={`Markup ${i + 1} name`}
                  value={r.name}
                  onChange={(e) => setRow(i, { name: e.target.value })}
                  className={`${inputCls} min-w-0 flex-1`}
                />
                <div className="relative w-[84px] shrink-0">
                  <input
                    aria-label={`${r.name || `Markup ${i + 1}`} percent`}
                    inputMode="decimal"
                    value={r.percent}
                    onChange={(e) => setRow(i, { percent: e.target.value })}
                    className={`${inputCls} pr-7 text-right`}
                  />
                  <span className="pointer-events-none absolute top-1/2 right-3 -translate-y-1/2 text-[13px] text-muted">%</span>
                </div>
                <IconButton label={`Move ${r.name} up`} disabled={i === 0} onClick={() => move(i, -1)}>
                  <ArrowUpIcon size={14} />
                </IconButton>
                <IconButton label={`Move ${r.name} down`} disabled={i === markupRows.length - 1} onClick={() => move(i, 1)}>
                  <ArrowDownIcon size={14} />
                </IconButton>
                <IconButton label={`Remove ${r.name}`} onClick={() => setRows(markupRows.filter((_, j) => j !== i))}>
                  <TrashIcon size={14} />
                </IconButton>
              </li>
            ))}
            <li>
              <Button
                size="sm"
                variant="ghost"
                onClick={() => setRows([...markupRows, { key: ++rowKey, name: '', percent: '' }])}
              >
                <PlusIcon size={13} />
                Add markup
              </Button>
            </li>
          </ol>
        )}
      </section>

      <div className="sticky bottom-0 -mx-5 -mb-4 flex items-center justify-end gap-2 border-t border-border bg-surface px-5 py-3">
        {errorText && (
          <p role="alert" className="mr-auto text-xs text-up">
            {errorText}
          </p>
        )}
        <Button variant="ghost" onClick={onClose}>
          Cancel
        </Button>
        <Button type="submit" variant="primary" disabled={saving}>
          {saving && <SpinnerIcon size={14} />}
          Save
        </Button>
      </div>
    </form>
  )
}

function IconButton({
  label,
  children,
  ...rest
}: { label: string; children: React.ReactNode } & React.ButtonHTMLAttributes<HTMLButtonElement>) {
  return (
    <button
      type="button"
      aria-label={label}
      title={label}
      className="inline-flex size-8 shrink-0 items-center justify-center rounded-md text-muted hover:bg-surface-2 hover:text-text disabled:opacity-30 disabled:hover:bg-transparent"
      {...rest}
    >
      {children}
    </button>
  )
}
