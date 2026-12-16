import { useId, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router'
import type { EscalationBasis, MarkupDto, ProjectDetail, UpdateProject } from '../../types/api'
import type { DesignStage } from '../../types/contracts'
import { LocationSelect, locationHint } from '../projects/LocationSelect'
import { useLocationFactors, useMarkups, useSaveMarkups, useUpdateProject } from '../../api/queries'
import { ApiError } from '../../api/client'
import { escalationPercent, marketEscalationPercent, formatDate, formatPercent, formatSignedPercent, formatStage } from '../../lib/format'
import { PageHeader } from '../../components/Card'
import { Button, IconButton } from '../../components/Button'
import { Segmented } from '../../components/ui'
import { ArrowDownIcon, ArrowUpIcon, PlusIcon, SpinnerIcon, TrashIcon } from '../../components/Icons'
import { ErrorState } from '../../components/EmptyState'
import { SampleBadge } from '../../components/SampleBadge'
import { Skeleton } from '../../components/Skeleton'
import { useProjectContext } from '../shell/ProjectContext'
import { Group, hintCls, labelCls } from './parts'
import { TeamSettings } from './TeamSettings'
import { DeviceSettings } from './DeviceSettings'
import { ShareLinkSettings } from './ShareLinkSettings'
import { DeleteProject } from './DeleteProject'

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
  const [basis, setBasis] = useState<EscalationBasis>(project.escalationBasis ?? 'flat')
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
    if (basis !== (project.escalationBasis ?? 'flat')) body.escalationBasis = basis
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
  const market = project.marketEscalation
  const rateOk = midpoint !== '' && escRate.trim() !== '' && Number.isFinite(Number(escRate))
  const useMarket = basis === 'market' && market?.knownThrough != null && market.knownPercent != null
  const escPreview = !rateOk
    ? null
    : useMarket
      ? midpoint === project.escalationMidpoint
        ? marketEscalationPercent(market.knownPercent!, market.knownThrough!, midpoint, toFraction(escRate))
        : null
      : indexDate
        ? escalationPercent(indexDate, midpoint, toFraction(escRate))
        : null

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
        <label className="mt-3 flex items-start gap-2 text-[13px]">
          <input type="checkbox" checked={basis === 'market'} onChange={(e) => setBasis(e.target.checked ? 'market' : 'flat')} className="mt-0.5" />
          <span>
            Use published price indexes up to today
            <span className="block text-[12px] text-muted">
              BLS construction labor cost (ECI) and nonresidential materials (PPI), 40% labor. The annual rate covers only the months after the latest data.
            </span>
          </span>
        </label>
        <p className={`${hintCls} num`}>
          {useMarket
            ? escPreview != null
              ? `Escalation ${formatSignedPercent(escPreview, 2)}: published ${formatSignedPercent(market.knownPercent!, 2)} to ${formatDate(`${market.knownThrough}T12:00:00Z`)}, then the annual rate.`
              : `Published indexes: ${formatSignedPercent(market.knownPercent!, 2)} to ${formatDate(`${market.knownThrough}T12:00:00Z`)}. Save to see the total with the new midpoint.`
            : basis === 'market' && rateOk
              ? 'Save to apply published indexes.'
              : escPreview != null && indexDate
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
          <LocationSelect
            id={ids.location}
            value={locationId}
            onChange={setLocationId}
            factors={factors.data}
            fallback={project.locationFactor}
            className="field max-w-[420px]"
          />
        )}
        <p className={hintCls}>{locationHint(selectedFactor)}</p>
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
                <span className="num w-5 shrink-0 text-[11.5px] text-muted">{i + 1}</span>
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

      <div className="sticky bottom-0 z-10 mt-2 flex items-center justify-end gap-3 border-t border-rule bg-paper/95 py-4 backdrop-blur">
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

type Tab = 'estimate' | 'team' | 'devices' | 'share'
const TABS: { value: Tab; label: string }[] = [
  { value: 'estimate', label: 'Estimate' },
  { value: 'team', label: 'Team' },
  { value: 'devices', label: 'Devices' },
  { value: 'share', label: 'Share links' },
]

export function SettingsPage() {
  const { project, projectId } = useProjectContext()
  const [params, setParams] = useSearchParams()
  const tab: Tab = TABS.some((t) => t.value === params.get('tab')) ? (params.get('tab') as Tab) : 'estimate'
  return (
    <>
      <PageHeader
        title="Settings"
        description={project.data ? `${project.data.name} · ${project.data.costLibrary.name}` : 'Project settings'}
        actions={
          <Segmented
            label="Settings section"
            size="md"
            value={tab}
            options={TABS}
            onChange={(v) => setParams(v === 'estimate' ? {} : { tab: v }, { replace: true })}
          />
        }
      />
      <div className="border-t border-rule pt-8">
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
            {tab === 'estimate' && (
              <>
                <EstimateSettings key={project.data.id} project={project.data} />
                <DeleteProject projectId={projectId} projectName={project.data.name} />
              </>
            )}
            {tab === 'team' && <TeamSettings />}
            {tab === 'devices' && <DeviceSettings projectId={projectId} projectName={project.data.name} />}
            {tab === 'share' && <ShareLinkSettings projectId={projectId} />}
          </>
        )}
      </div>
    </>
  )
}
