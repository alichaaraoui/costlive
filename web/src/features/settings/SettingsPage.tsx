import { useId, useMemo, useState, type ReactNode } from 'react'
import { Copy, Link2, UserPlus } from 'lucide-react'
import type { MarkupDto, MemberRole, ProjectDetail, UpdateProject } from '../../types/api'
import type { DesignStage } from '../../types/contracts'
import { useLocationFactors, useMarkups, useSaveMarkups, useUpdateProject } from '../../api/queries'
import { isNotAvailable, useCreateShareLink, useMembers, useShareLinks } from '../../api/pending'
import { ApiError } from '../../api/client'
import { escalationPercent, formatDate, formatPercent, formatSignedPercent, formatStage } from '../../lib/format'
import { PageHeader } from '../../components/Card'
import { Button, IconButton } from '../../components/Button'
import { ArrowDownIcon, ArrowUpIcon, PlusIcon, SpinnerIcon, TrashIcon } from '../../components/Icons'
import { ErrorState } from '../../components/EmptyState'
import { SampleBadge } from '../../components/SampleBadge'
import { Skeleton } from '../../components/Skeleton'
import { ComingTag } from '../../components/ui'
import { useProjectContext } from '../shell/ProjectContext'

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

const STAGES: { value: DesignStage; range: [number, number] }[] = [
  { value: 'Concept', range: [-0.2, 0.3] },
  { value: 'SchematicDesign', range: [-0.15, 0.2] },
  { value: 'DesignDevelopment', range: [-0.1, 0.15] },
  { value: 'ConstructionDocuments', range: [-0.05, 0.1] },
]

/** A settings group: title and explanation on the left, controls on the right. */
function Group({ title, description, children, aside }: { title: string; description: ReactNode; children: ReactNode; aside?: ReactNode }) {
  return (
    <section className="grid gap-x-10 gap-y-4 border-t border-rule py-7 first:border-t-0 first:pt-0 md:grid-cols-[minmax(0,260px)_minmax(0,1fr)]">
      <div>
        <div className="flex items-center gap-2">
          <h2 className="text-[14px] font-semibold text-ink">{title}</h2>
          {aside}
        </div>
        <p className="mt-1 text-[13px] leading-relaxed text-muted">{description}</p>
      </div>
      <div className="min-w-0 max-w-[560px]">{children}</div>
    </section>
  )
}

const labelCls = 'mb-1.5 block text-[12.5px] font-medium text-ink-2'
const hintCls = 'mt-1.5 text-[12px] text-muted'

function EstimateSettings({ project }: { project: ProjectDetail }) {
  const ids = { budget: useId(), near: useId(), location: useId(), gfa: useId(), stage: useId(), midpoint: useId(), escRate: useId() }
  const ctx = useProjectContext()
  const factors = useLocationFactors()
  const markupsQ = useMarkups(project.id)
  const update = useUpdateProject(project.id)
  const saveMarkups = useSaveMarkups(project.id)

  const [budget, setBudget] = useState(project.budget != null ? project.budget.toLocaleString('en-US') : '')
  const [gfa, setGfa] = useState(project.gfaOverrideSf != null ? project.gfaOverrideSf.toLocaleString('en-US') : '')
  const [stage, setStage] = useState<DesignStage>(project.designStage ?? 'SchematicDesign')
  const savedNear = project.budgetNearPercent ?? 0.03
  const [near, setNear] = useState(trimPct(savedNear * 100))
  const [midpoint, setMidpoint] = useState(project.escalationMidpoint ?? '')
  const [escRate, setEscRate] = useState(project.escalationRate != null ? trimPct(project.escalationRate * 100) : '')
  const [locationId, setLocationId] = useState(project.locationFactor.id)
  const [rows, setRows] = useState<MarkupRow[] | null>(null)
  const loadedRows = useMemo(() => (markupsQ.data ? toRows(markupsQ.data) : null), [markupsQ.data])
  const markupRows = rows ?? loadedRows
  const [formError, setFormError] = useState<string | null>(null)
  const [saved, setSaved] = useState(false)

  const setRow = (i: number, patch: Partial<MarkupRow>) => setRows((markupRows ?? []).map((r, j) => (j === i ? { ...r, ...patch } : r)))
  const move = (i: number, dir: -1 | 1) => {
    const next = [...(markupRows ?? [])]
    const j = i + dir
    if (j < 0 || j >= next.length) return
    ;[next[i], next[j]] = [next[j]!, next[i]!]
    setRows(next)
  }

  const saving = update.isPending || saveMarkups.isPending
  const mutationError = update.error ?? saveMarkups.error
  const errorText = formError ?? (mutationError instanceof ApiError ? mutationError.messages.join(' ') : (mutationError?.message ?? null))

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    setFormError(null)
    setSaved(false)

    const body: UpdateProject = {}
    const trimmed = budget.replace(/[$,\s]/g, '')
    if (trimmed === '') {
      if (project.budget != null) body.clearBudget = true
    } else {
      const n = Number(trimmed)
      if (!Number.isFinite(n) || n < 0) return setFormError('Budget must be a positive number.')
      if (n !== project.budget) body.budget = n
    }
    const g = gfa.replace(/[,\s]/g, '')
    if (g === '') {
      if (project.gfaOverrideSf != null) body.clearGfaOverride = true
    } else {
      const n = Number(g)
      if (!Number.isFinite(n) || n <= 0) return setFormError('Gross floor area must be a positive number of square feet.')
      if (n !== project.gfaOverrideSf) body.gfaOverrideSf = n
    }
    if (locationId !== project.locationFactor.id) body.locationFactorId = locationId
    if (stage !== (project.designStage ?? 'SchematicDesign')) body.designStage = stage
    const nearN = Number(near)
    if (near.trim() === '' || !Number.isFinite(nearN) || nearN < 0 || nearN >= 100) return setFormError('Near budget band must be a percent from 0 to below 100.')
    if (toFraction(near) !== savedNear) body.budgetNearPercent = toFraction(near)
    if (midpoint === '' && escRate.trim() === '') {
      if (project.escalationMidpoint != null || project.escalationRate != null) body.clearEscalation = true
    } else {
      const r = Number(escRate)
      if (midpoint === '' || escRate.trim() === '') return setFormError('Escalation needs both the construction midpoint and the annual rate.')
      if (!Number.isFinite(r) || r < 0 || r >= 100) return setFormError('Escalation rate must be a percent from 0 to below 100.')
      if (midpoint !== project.escalationMidpoint || toFraction(escRate) !== project.escalationRate) {
        body.escalationMidpoint = midpoint
        body.escalationRate = toFraction(escRate)
      }
    }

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
      setRows(null)
      setSaved(true)
      ctx.notify({ tone: 'info', title: 'Settings saved', body: 'The estimate re-prices through the live connection.', duration: 3500 })
    } catch {
      // shown via errorText
    }
  }

  const selectedFactor = factors.data?.find((f) => f.id === locationId) ?? project.locationFactor
  const stageRange = STAGES.find((s) => s.value === stage)!.range
  const indexDate = project.libraryVersion?.costIndexDate ?? ctx.estimate?.costIndexDate ?? null
  const escPreview =
    indexDate && midpoint && escRate.trim() !== '' && Number.isFinite(Number(escRate)) ? escalationPercent(indexDate, midpoint, toFraction(escRate)) : null

  return (
    <form onSubmit={submit} noValidate>
      <Group title="Budget" description={`The target the estimate is measured against. Near budget means within ${formatPercent(savedNear, 0)} under it.`}>
        <label htmlFor={ids.budget} className={labelCls}>
          Construction budget
        </label>
        <div className="relative max-w-[280px]">
          <span className="pointer-events-none absolute top-1/2 left-3 -translate-y-1/2 text-[13px] text-muted">$</span>
          <input
            id={ids.budget}
            inputMode="decimal"
            value={budget}
            onChange={(e) => setBudget(e.target.value)}
            placeholder="No budget"
            className="field num pl-6"
          />
        </div>
        <p className={hintCls}>Leave empty to clear the budget.</p>
        <label htmlFor={ids.near} className={`${labelCls} mt-4`}>
          Near budget band
        </label>
        <div className="relative max-w-[120px]">
          <input id={ids.near} inputMode="decimal" value={near} onChange={(e) => setNear(e.target.value)} className="field num pr-7 text-right" />
          <span className="pointer-events-none absolute top-1/2 right-3 -translate-y-1/2 text-[13px] text-muted">%</span>
        </div>
        <p className={hintCls}>Totals this close under the budget show as Near.</p>
      </Group>

      <Group title="Design stage" description="Sets how wide the accuracy range is. Narrow it as the design firms up.">
        <label htmlFor={ids.stage} className={labelCls}>
          Stage
        </label>
        <select id={ids.stage} value={stage} onChange={(e) => setStage(e.target.value as DesignStage)} className="field max-w-[280px]">
          {STAGES.map((s) => (
            <option key={s.value} value={s.value}>
              {formatStage(s.value)}
            </option>
          ))}
        </select>
        <p className={`${hintCls} num`}>
          Range {formatSignedPercent(stageRange[0], 0)} / {formatSignedPercent(stageRange[1], 0)} around the estimate.
        </p>
      </Group>

      <Group
        title="Escalation"
        description="Escalates rates from the library’s cost index date to the midpoint of construction. While set, it replaces the fixed Escalation markup."
      >
        <div className="flex flex-wrap gap-3">
          <div>
            <label htmlFor={ids.midpoint} className={labelCls}>
              Construction midpoint
            </label>
            <input id={ids.midpoint} type="date" value={midpoint} onChange={(e) => setMidpoint(e.target.value)} className="field num w-[180px]" />
          </div>
          <div>
            <label htmlFor={ids.escRate} className={labelCls}>
              Annual rate
            </label>
            <div className="relative w-[120px]">
              <input id={ids.escRate} inputMode="decimal" value={escRate} onChange={(e) => setEscRate(e.target.value)} placeholder="None" className="field num pr-7 text-right" />
              <span className="pointer-events-none absolute top-1/2 right-3 -translate-y-1/2 text-[13px] text-muted">%</span>
            </div>
          </div>
        </div>
        <p className={`${hintCls} num`}>
          {escPreview != null && indexDate
            ? `Escalation ${formatSignedPercent(escPreview, 2)} from the cost index date, ${formatDate(`${indexDate}T12:00:00Z`)}.`
            : 'Leave both empty to use the fixed Escalation markup.'}
        </p>
      </Group>

      <Group
        title="Location"
        description="Multiplies every base rate in the cost library for the project’s region."
        aside={selectedFactor.isSample ? <SampleBadge compact /> : undefined}
      >
        <label htmlFor={ids.location} className={labelCls}>
          Location factor
        </label>
        {factors.isError ? (
          <ErrorState compact title="Couldn’t load locations" onRetry={() => void factors.refetch()} />
        ) : (
          <select id={ids.location} value={locationId} onChange={(e) => setLocationId(e.target.value)} disabled={!factors.data} className="field max-w-[420px]">
            {(factors.data ?? [project.locationFactor]).map((f) => (
              <option key={f.id} value={f.id}>
                {f.name} ({f.regionCode}) · ×{f.factor.toFixed(2)}
              </option>
            ))}
          </select>
        )}
      </Group>

      <Group title="Gross floor area" description="Normally taken from the model’s Areas or floors. Override it when the model is incomplete.">
        <label htmlFor={ids.gfa} className={labelCls}>
          GFA override
        </label>
        <div className="relative max-w-[280px]">
          <input id={ids.gfa} inputMode="decimal" value={gfa} onChange={(e) => setGfa(e.target.value)} placeholder="From the model" className="field num pr-10" />
          <span className="pointer-events-none absolute top-1/2 right-3 -translate-y-1/2 text-[12px] text-muted">SF</span>
        </div>
        <p className={hintCls}>Leave empty to use the model’s area.</p>
      </Group>

      <Group title="Markups" description="Applied in order on top of direct cost, each compounding on the running total.">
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
                <span className="num w-5 shrink-0 text-[11.5px] text-faint">{i + 1}</span>
                <input
                  aria-label={`Markup ${i + 1} name`}
                  value={r.name}
                  onChange={(e) => setRow(i, { name: e.target.value })}
                  className="field min-w-0 flex-1"
                />
                <div className="relative w-[88px] shrink-0">
                  <input
                    aria-label={`${r.name || `Markup ${i + 1}`} percent`}
                    inputMode="decimal"
                    value={r.percent}
                    onChange={(e) => setRow(i, { percent: e.target.value })}
                    className="field num pr-7 text-right"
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
            <li className="pl-6">
              <Button size="sm" variant="ghost" onClick={() => setRows([...markupRows, { key: ++rowKey, name: '', percent: '' }])}>
                <PlusIcon size={13} />
                Add markup
              </Button>
            </li>
          </ol>
        )}
      </Group>

      <div className="sticky bottom-4 z-10 mt-2 flex items-center justify-end gap-3 rounded-[10px] border border-rule bg-sheet/95 px-4 py-3 backdrop-blur">
        {errorText ? (
          <p role="alert" className="mr-auto text-[12.5px] text-over">
            {errorText}
          </p>
        ) : (
          <p className="mr-auto text-[12.5px] text-muted">{saved ? 'Saved. The estimate updates live.' : 'Changes re-price the estimate for everyone on the project.'}</p>
        )}
        <Button type="submit" variant="primary" disabled={saving}>
          {saving && <SpinnerIcon size={14} />}
          Save changes
        </Button>
      </div>
    </form>
  )
}

const roleLabel: Record<MemberRole, string> = { owner: 'Owner', architect: 'Architect', viewer: 'Viewer', gc: 'Contractor' }

function TeamSettings({ projectId }: { projectId: string }) {
  const members = useMembers(projectId)
  const links = useShareLinks(projectId)
  const createLink = useCreateShareLink(projectId)
  const ctx = useProjectContext()
  const membersPending = members.isError && isNotAvailable(members.error)
  const linksPending = links.isError && isNotAvailable(links.error)

  return (
    <>
      <Group
        title="Team"
        description="Who can see and edit this project’s estimate."
        aside={membersPending ? <ComingTag>Needs M11 accounts</ComingTag> : undefined}
      >
        {members.isLoading ? (
          <Skeleton className="h-24 w-full" />
        ) : membersPending || !members.data ? (
          <div className="rounded-[8px] border border-dashed border-rule-strong px-4 py-4">
            <p className="text-[13px] text-ink-2">Invite architects and your contractor by email, with owner, architect, viewer or contractor roles.</p>
            <p className="mt-1 text-[12px] text-muted">Available when accounts and organizations land (M11).</p>
            <Button size="sm" variant="secondary" disabled className="mt-3">
              <UserPlus size={13} aria-hidden="true" /> Invite member
            </Button>
          </div>
        ) : (
          <ul className="divide-y divide-rule rounded-[8px] border border-rule">
            {members.data.map((m) => (
              <li key={m.id} className="flex items-center gap-3 px-4 py-2.5">
                <span aria-hidden="true" className="flex size-7 items-center justify-center rounded-full bg-sheet-3 text-[11px] font-semibold text-ink-2">
                  {m.name.slice(0, 1)}
                </span>
                <span className="min-w-0 flex-1">
                  <span className="block truncate text-[13px] text-ink">{m.name}</span>
                  <span className="block truncate text-[11.5px] text-muted">{m.email}</span>
                </span>
                {m.isPending && <span className="text-[11.5px] text-muted">Invited</span>}
                <span className="text-[12px] text-ink-2">{roleLabel[m.role]}</span>
              </li>
            ))}
          </ul>
        )}
      </Group>

      <Group
        title="Share with your contractor"
        description="A link that lets a GC review the live estimate and propose rate changes without Revit (UC8)."
        aside={linksPending ? <ComingTag>Needs M11 sharing</ComingTag> : undefined}
      >
        {linksPending || !links.data ? (
          <div className="rounded-[8px] border border-dashed border-rule-strong px-4 py-4">
            <p className="text-[13px] text-ink-2">Share links are scoped to one project and can be revoked any time.</p>
            <Button size="sm" variant="secondary" disabled className="mt-3">
              <Link2 size={13} aria-hidden="true" /> Create share link
            </Button>
          </div>
        ) : (
          <div className="flex flex-col gap-3">
            {links.data.length > 0 && (
              <ul className="divide-y divide-rule rounded-[8px] border border-rule">
                {links.data.map((l) => (
                  <li key={l.id} className="flex items-center gap-3 px-4 py-2.5">
                    <span className="min-w-0 flex-1">
                      <span className="block truncate text-[13px] text-ink">{l.label}</span>
                      <span className="mono block truncate text-[11px] text-muted">{l.url}</span>
                    </span>
                    {l.expiresAt && <span className="text-[11.5px] whitespace-nowrap text-muted">Expires {formatDate(l.expiresAt)}</span>}
                    <IconButton
                      label="Copy link"
                      onClick={() => {
                        void navigator.clipboard?.writeText(l.url)
                        ctx.notify({ tone: 'info', title: 'Link copied', duration: 2000 })
                      }}
                    >
                      <Copy size={14} aria-hidden="true" />
                    </IconButton>
                  </li>
                ))}
              </ul>
            )}
            <div>
              <Button size="sm" variant="secondary" disabled={createLink.isPending} onClick={() => createLink.mutate({ label: 'Contractor review', role: 'gc' })}>
                {createLink.isPending ? <SpinnerIcon size={12} /> : <Link2 size={13} aria-hidden="true" />}
                Create share link
              </Button>
            </div>
          </div>
        )}
      </Group>
    </>
  )
}

export function SettingsPage() {
  const { project, projectId } = useProjectContext()
  return (
    <>
      <PageHeader title="Settings" description={project.data ? `${project.data.name} · ${project.data.costLibrary.name}` : 'Project settings'} />
      <div className="rounded-[10px] border border-rule bg-sheet px-6 py-7 sm:px-8">
        {project.isError ? (
          <ErrorState title="Couldn’t load project settings" message={project.error.message} onRetry={() => void project.refetch()} />
        ) : !project.data ? (
          <div className="flex flex-col gap-4" aria-busy="true">
            <Skeleton className="h-9 w-72" />
            <Skeleton className="h-9 w-72" />
            <Skeleton className="h-9 w-full" />
          </div>
        ) : (
          <>
            <EstimateSettings key={project.data.id} project={project.data} />
            <div className="mt-7 border-t border-rule pt-7">
              <TeamSettings projectId={projectId} />
            </div>
          </>
        )}
      </div>
    </>
  )
}
