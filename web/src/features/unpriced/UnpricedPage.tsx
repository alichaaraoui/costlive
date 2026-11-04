import { useEffect, useState } from 'react'
import { CircleCheck, MousePointer2, Sparkles } from 'lucide-react'
import type { CreateMappingRule } from '../../types/api'
import type { EstimateDto, MappingSuggestionDto, UnpricedTypeDto } from '../../types/contracts'
import { useCreateMappingRule } from '../../api/queries'
import { ApiError } from '../../api/client'
import { allowedUnits, categoryLabel, quantitySourceForUnit } from '../../lib/categories'
import { formatCoverage, formatPercent } from '../../lib/format'
import { PageHeader } from '../../components/Card'
import { Button } from '../../components/Button'
import { SpinnerIcon } from '../../components/Icons'
import { EmptyState } from '../../components/EmptyState'
import { EstimateGate } from '../dashboard/DashboardStates'
import { useProjectContext } from '../shell/ProjectContext'
import { unpricedSummary } from '../overview/KpiStrip'
import { AssignCostItemDialog } from './AssignCostItemDialog'

export const unpricedKey = (t: Pick<UnpricedTypeDto, 'category' | 'familyName' | 'typeName'>) =>
  `${t.category}\u0000${t.familyName}\u0000${t.typeName}`

/** Exact-type rule from a suggestion; quantity source from the category's first allowed unit. */
export function ruleFromSuggestion(type: UnpricedTypeDto, s: MappingSuggestionDto): CreateMappingRule | null {
  const unit = allowedUnits(type.category)[0]
  const quantitySource = unit ? quantitySourceForUnit(unit) : null
  if (!quantitySource) return null
  return { category: type.category, typeNameEquals: type.typeName, costItemCode: s.costItemCode, quantitySource }
}

function Confidence({ value }: { value: number }) {
  const steps = 4
  const on = Math.max(1, Math.round(value * steps))
  const word = value >= 0.75 ? 'Strong match' : value >= 0.5 ? 'Likely match' : 'Weak match'
  return (
    <span className="flex items-center gap-2" title={`${formatPercent(value, 0)} confidence`}>
      <span className="flex gap-[3px]" aria-hidden="true">
        {Array.from({ length: steps }, (_, i) => (
          <span key={i} className={`h-[10px] w-[4px] rounded-[1px] ${i < on ? 'bg-series' : 'bg-series-track'}`} />
        ))}
      </span>
      <span className="text-[11.5px] text-muted">
        {word} <span className="num">· {formatPercent(value, 0)}</span>
      </span>
    </span>
  )
}

function TypeRow({
  type,
  pending,
  onAccept,
  onChoose,
  accepting,
}: {
  type: UnpricedTypeDto
  pending: boolean
  accepting: string | null
  onAccept: (s: MappingSuggestionDto) => void
  onChoose: () => void
}) {
  const ctx = useProjectContext()
  const suggestions = type.suggestions ?? []
  return (
    <li
      aria-busy={pending}
      className={`grid gap-x-8 gap-y-4 border-t border-rule px-6 py-5 first:border-t-0 lg:grid-cols-[minmax(0,5fr)_minmax(0,7fr)] ${pending ? 'opacity-60' : ''}`}
    >
      <div className="min-w-0">
        <p className="eyebrow">{categoryLabel(type.category)}</p>
        <p className="mt-1.5 text-[15px] font-semibold text-ink">{type.typeName}</p>
        <p className="text-[12.5px] text-muted">{type.familyName}</p>
        <div className="mt-3 flex items-center gap-3 text-[12.5px]">
          <span className="num text-ink-2">
            {type.count} {type.count === 1 ? 'element' : 'elements'} not in the estimate
          </span>
          <button
            type="button"
            disabled={!ctx.live.canSelect || type.elementIds.length === 0}
            onClick={() => ctx.select(type.elementIds, type.typeName)}
            aria-label={`Select ${type.count} ${type.typeName} elements in Revit`}
            className="inline-flex items-center gap-1 font-medium text-accent-ink enabled:hover:underline disabled:text-faint"
          >
            <MousePointer2 size={12} aria-hidden="true" />
            Select
          </button>
        </div>
      </div>
      <div className="min-w-0">
        {pending ? (
          <p className="flex h-full items-center gap-2 text-[13px] text-muted" role="status">
            <SpinnerIcon size={14} /> Repricing the model…
          </p>
        ) : (
          <>
            {suggestions.length > 0 ? (
              <>
                <p className="mb-2 flex items-center gap-1.5 text-[12px] font-medium text-ink-2">
                  <Sparkles size={13} className="text-accent-ink" aria-hidden="true" />
                  Suggested cost items
                </p>
                <ul className="flex flex-col gap-2">
                  {suggestions.map((s, i) => (
                    <li key={s.costItemCode} className="flex flex-wrap items-center gap-x-4 gap-y-2 rounded-[8px] border border-rule px-3.5 py-2.5">
                      <div className="min-w-0 flex-1">
                        <p className="text-[13px] text-ink">
                          {s.description} <span className="mono text-[11px] text-faint">{s.costItemCode}</span>
                        </p>
                        <div className="mt-1 flex flex-wrap items-center gap-x-3 gap-y-1">
                          <Confidence value={s.confidence} />
                          <span className="text-[11.5px] text-faint">{s.reason}</span>
                        </div>
                      </div>
                      <Button
                        size="sm"
                        variant={i === 0 ? 'primary' : 'secondary'}
                        disabled={accepting != null}
                        onClick={() => onAccept(s)}
                        aria-label={`Accept ${s.description} for ${type.typeName}`}
                      >
                        {accepting === s.costItemCode ? <SpinnerIcon size={12} /> : <CircleCheck size={13} aria-hidden="true" />}
                        Accept
                      </Button>
                    </li>
                  ))}
                </ul>
                <button type="button" onClick={onChoose} className="mt-2.5 text-[12.5px] font-medium text-accent-ink hover:underline">
                  Choose a different item…
                </button>
              </>
            ) : (
              <div className="flex h-full flex-col items-start justify-center gap-2 rounded-[8px] border border-dashed border-rule-strong px-4 py-3">
                <p className="text-[13px] text-muted">
                  {type.suggestions == null ? 'Pick the cost item that prices this type.' : 'No close match in the library.'}
                </p>
                <Button size="sm" variant="secondary" onClick={onChoose}>
                  Assign…
                </Button>
              </div>
            )}
          </>
        )}
      </div>
    </li>
  )
}

function UnpricedBody({ estimate }: { estimate: EstimateDto }) {
  const ctx = useProjectContext()
  const save = useCreateMappingRule(ctx.projectId)
  const [assigning, setAssigning] = useState<UnpricedTypeDto | null>(null)
  const [accepting, setAccepting] = useState<{ key: string; code: string } | null>(null)
  const [pending, setPending] = useState<Map<string, number>>(new Map())
  const [error, setError] = useState<string | null>(null)

  // Clear pending rows once a newer revision than the one at save time arrives.
  useEffect(() => {
    setPending((prev) => {
      if (prev.size === 0) return prev
      const next = new Map([...prev].filter(([, rev]) => estimate.revision <= rev))
      return next.size === prev.size ? prev : next
    })
  }, [estimate.revision])

  const markPending = (t: UnpricedTypeDto) => {
    const key = unpricedKey(t)
    setPending((prev) => new Map(prev).set(key, estimate.revision))
    // Fallback if no EstimateUpdated arrives (e.g. hub offline): stop spinning after 15 s.
    setTimeout(() => setPending((prev) => (prev.has(key) ? new Map([...prev].filter(([k]) => k !== key)) : prev)), 15_000)
  }

  const accept = (t: UnpricedTypeDto, s: MappingSuggestionDto) => {
    const body = ruleFromSuggestion(t, s)
    if (!body) return setAssigning(t)
    setError(null)
    setAccepting({ key: unpricedKey(t), code: s.costItemCode })
    save.mutate(body, {
      onSuccess: () => {
        markPending(t)
        ctx.notify({ tone: 'info', title: `${t.typeName} priced as ${s.description}`, body: 'Saved as a project rule. The estimate updates in a moment.', duration: 4000 })
      },
      onError: (e) => setError(e instanceof ApiError ? e.messages.join(' ') : e.message),
      onSettled: () => setAccepting(null),
    })
  }

  const rows = estimate.unpriced
  const elements = rows.reduce((s, u) => s + u.count, 0)

  return (
    <>
      <PageHeader
        title="Unpriced types"
        description="Types the estimate can’t price yet. Accept a suggestion or pick a cost item; the rule is remembered for this project."
      />
      <section aria-label="Coverage" className="mb-5 flex flex-wrap items-end gap-x-10 gap-y-4 rounded-[10px] border border-rule bg-sheet px-6 py-5">
        <div>
          <p className="eyebrow">Model priced</p>
          <p className="display num mt-2 text-[40px] leading-none font-medium tracking-[-0.03em] text-ink">{formatCoverage(estimate.pricedCoverage)}</p>
        </div>
        <div className="min-w-[220px] flex-1 pb-1">
          <p className="text-[13.5px] text-ink-2">
            {rows.length === 0 ? (
              'Every included element is priced.'
            ) : (
              <>
                <span className="font-medium text-ink">{formatCoverage(estimate.pricedCoverage)} of the model is priced.</span>{' '}
                {unpricedSummary(estimate)} are left out of the total.
              </>
            )}
          </p>
          <div className="mt-3 flex h-1.5 overflow-hidden rounded-full bg-sheet-3" aria-hidden="true">
            <span className="h-full rounded-full bg-series" style={{ width: `${estimate.pricedCoverage * 100}%` }} />
          </div>
          <p className="num mt-1.5 text-[11.5px] text-muted">
            Target: 90% or more after a 10-minute mapping pass · {elements} unpriced of {estimate.elementCount} elements
          </p>
        </div>
      </section>
      {error && (
        <p role="alert" className="mb-3 text-[13px] text-over">
          {error}
        </p>
      )}
      {rows.length === 0 ? (
        <div className="rounded-[10px] border border-rule bg-sheet">
          <EmptyState
            title="Nothing to map"
            icon={<CircleCheck size={36} strokeWidth={1.2} aria-hidden="true" />}
          >
            New types you add in Revit appear here if no rule prices them.
          </EmptyState>
        </div>
      ) : (
        <ul aria-label="Unpriced types" className="rounded-[10px] border border-rule bg-sheet">
          {rows.map((t) => {
            const key = unpricedKey(t)
            return (
              <TypeRow
                key={key}
                type={t}
                pending={pending.has(key)}
                accepting={accepting?.key === key ? accepting.code : null}
                onAccept={(s) => accept(t, s)}
                onChoose={() => setAssigning(t)}
              />
            )
          })}
        </ul>
      )}
      {assigning && (
        <AssignCostItemDialog
          projectId={ctx.projectId}
          libraryId={ctx.project.data?.costLibrary.id}
          versionId={ctx.project.data?.libraryVersion?.id}
          isSampleLibrary={ctx.project.data?.costLibrary.isSample}
          type={assigning}
          onClose={() => setAssigning(null)}
          onSaved={(t) => markPending(t)}
        />
      )}
    </>
  )
}

export function UnpricedPage() {
  return <EstimateGate>{(estimate) => <UnpricedBody estimate={estimate} />}</EstimateGate>
}
