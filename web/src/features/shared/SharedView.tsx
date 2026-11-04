import { Fragment, useEffect, useId, useMemo, useState } from 'react'
import { useParams } from 'react-router'
import { ChevronRight, Link2Off, MessageSquare, Tag } from 'lucide-react'
import type { ShareSession } from '../../types/api'
import type { DivisionDto, EstimateDto, LineDto, RateProposalDto } from '../../types/contracts'
import { ApiError } from '../../api/client'
import {
  rememberGuestName,
  storedGuestName,
  useAddComment,
  useComments,
  useProposeRate,
  useRateProposals,
  useShareSession,
  useSharingEvents,
} from '../../api/sharing'
import { onUnauthorized, setShareToken } from '../../auth/session'
import { resetLiveConnection } from '../../live/connection'
import { useLiveEstimate } from '../../live/useLiveEstimate'
import { useNow } from '../../lib/useNow'
import { budgetView } from '../../lib/budget'
import { formatArea, formatDate, formatMoney, formatMoneyCompact, formatPerSf, formatPercent, formatQuantity, formatRate, formatRelativeTime, formatShare } from '../../lib/format'
import { Card } from '../../components/Card'
import { Button, IconButton } from '../../components/Button'
import { EmptyState, ErrorState } from '../../components/EmptyState'
import { LogoMark, SpinnerIcon } from '../../components/Icons'
import { Modal } from '../../components/Modal'
import { SampleBadge } from '../../components/SampleBadge'
import { Skeleton } from '../../components/Skeleton'
import { StatusChip } from '../../components/ui'
import { ThemeToggle } from '../shell/AppShell'
import { targetLabel } from '../review/ReviewPage'
import { errorText, StateTag } from '../settings/parts'

type Target = { kind: 'project' } | { kind: 'division'; division: DivisionDto } | { kind: 'line'; line: LineDto }

/**
 * `/share/:token`: the contractor's view of one project (UC8, spec 05 §4b). No account: the link's
 * token is the bearer for REST and the hub. Read-only estimate, plus comments and proposed rates
 * when the link allows them.
 */
export function SharedView() {
  const { token = '' } = useParams()
  // Share mode before the first request goes out; cleared when leaving the view.
  useState(() => {
    setShareToken(token)
    resetLiveConnection()
    return token
  })
  const [revoked, setRevoked] = useState(false)
  useEffect(() => {
    setShareToken(token)
    const off = onUnauthorized((shared) => shared && setRevoked(true))
    return () => {
      off()
      setShareToken(null)
      resetLiveConnection()
    }
  }, [token])

  const session = useShareSession(token)
  useEffect(() => {
    document.title = session.data ? `${session.data.projectName} · Shared estimate · CostLive` : 'Shared estimate · CostLive'
  }, [session.data])

  const unauthorized = revoked || (session.error instanceof ApiError && (session.error.status === 401 || session.error.status === 404))

  return (
    <div className="min-h-screen bg-paper">
      {unauthorized ? (
        <SharedFrame>
          <EmptyState title="This link has expired or was revoked" icon={<Link2Off size={28} aria-hidden="true" />}>
            Ask the architect who shared it for a new link.
          </EmptyState>
        </SharedFrame>
      ) : session.isError ? (
        <SharedFrame>
          <ErrorState title="Couldn’t open the shared estimate" message={errorText(session.error)} onRetry={() => void session.refetch()} />
        </SharedFrame>
      ) : !session.data ? (
        <SharedFrame>
          <div className="flex flex-col gap-4" aria-busy="true">
            <Skeleton className="h-10 w-72" />
            <Skeleton className="h-40 w-full" />
          </div>
        </SharedFrame>
      ) : (
        <SharedEstimate session={session.data} />
      )}
    </div>
  )
}

function SharedHeader({ session, live }: { session?: ShareSession; live?: string }) {
  return (
    <header className="sticky top-0 z-30 border-b border-rule bg-paper/90 backdrop-blur-md">
      <div className="mx-auto flex h-14 max-w-[1280px] items-center gap-3 px-4 sm:px-6 lg:px-8">
        <LogoMark size={24} />
        <span className="display text-[15px] font-semibold text-ink">CostLive</span>
        {session && (
          <span className="hidden min-w-0 truncate text-[12.5px] text-muted sm:inline">
            Shared by {session.organizationName}
          </span>
        )}
        <span className="ml-auto flex items-center gap-2">
          {live && <span className="hidden text-[12px] text-muted sm:inline">{live}</span>}
          <ThemeToggle />
        </span>
      </div>
    </header>
  )
}

function SharedFrame({ children }: { children: React.ReactNode }) {
  return (
    <>
      <SharedHeader />
      <main className="mx-auto max-w-[720px] px-4 py-12">
        <div className="rounded-[10px] border border-rule bg-sheet px-6 py-6">{children}</div>
      </main>
    </>
  )
}

function SharedEstimate({ session }: { session: ShareSession }) {
  const { projectId } = session
  const live = useLiveEstimate(projectId)
  useSharingEvents(projectId)
  const comments = useComments(projectId)
  const proposals = useRateProposals(projectId)
  const now = useNow(5000)
  const [target, setTarget] = useState<Target | null>(null)
  const [proposeFor, setProposeFor] = useState<LineDto | null>(null)
  const estimate = live.estimate

  const names = useMemo(() => {
    const m = new Map<string, string>()
    for (const d of estimate?.divisions ?? []) {
      m.set(d.code, d.name)
      for (const l of d.lines) m.set(l.costItemCode, l.description)
    }
    return m
  }, [estimate])

  const liveLabel =
    live.hubState === 'live'
      ? estimate
        ? `Live · updated ${formatRelativeTime(estimate.lastChange?.at ?? estimate.computedAt, now)}`
        : 'Live'
      : live.hubState === 'reconnecting'
        ? 'Reconnecting…'
        : live.hubState === 'offline'
          ? 'Offline'
          : 'Connecting…'

  return (
    <>
      <SharedHeader session={session} live={liveLabel} />
      <main className="mx-auto w-full max-w-[1280px] px-4 pt-7 pb-16 sm:px-6 lg:px-8">
        <div className="flex flex-wrap items-end justify-between gap-x-6 gap-y-3 pb-6">
          <div className="min-w-0">
            <div className="eyebrow mb-2">Shared estimate · {session.label}</div>
            <h1 className="display text-[26px] leading-tight font-semibold text-ink">{session.projectName}</h1>
            <p className="mt-1.5 max-w-[680px] text-[14px] text-muted">
              {session.organizationName} shared this live estimate with you. It updates as they design in Revit.{' '}
              {session.canProposeRates
                ? 'Comment on any line, or propose a rate where your pricing differs.'
                : session.canComment
                  ? 'You can comment on any line.'
                  : 'This link is read-only.'}
            </p>
          </div>
          <div className="flex items-center gap-2">
            {estimate?.isSampleData && <SampleBadge />}
            {session.expiresAt && <span className="text-[12px] text-muted">Link valid until {formatDate(session.expiresAt)}</span>}
          </div>
        </div>

        {!estimate ? (
          live.error ? (
            <ErrorState title="Couldn’t load the estimate" message={live.error.message} onRetry={live.retry} />
          ) : (
            <Skeleton className="h-64 w-full" />
          )
        ) : (
          <div className="grid gap-6 lg:grid-cols-[minmax(0,1fr)_minmax(0,360px)]">
            <div className="flex min-w-0 flex-col gap-6">
              <Summary estimate={estimate} />
              <Divisions
                estimate={estimate}
                canComment={session.canComment}
                canPropose={session.canProposeRates}
                onComment={setTarget}
                onPropose={setProposeFor}
                proposals={proposals.data ?? []}
              />
            </div>
            <div className="flex min-w-0 flex-col gap-6">
              {session.canProposeRates && <ProposalsCard proposals={proposals.data} error={proposals.error} />}
              <Card
                title="Comments"
                subtitle="Visible to the architect’s team"
                action={
                  session.canComment ? (
                    <Button size="sm" variant="secondary" onClick={() => setTarget({ kind: 'project' })}>
                      <MessageSquare size={13} aria-hidden="true" />
                      Comment
                    </Button>
                  ) : undefined
                }
              >
                {comments.isError ? (
                  <ErrorState compact title="Couldn’t load comments" message={errorText(comments.error)} onRetry={() => void comments.refetch()} />
                ) : !comments.data ? (
                  <Skeleton className="h-20 w-full" />
                ) : comments.data.length === 0 ? (
                  <p className="text-[13px] text-muted">No comments yet.</p>
                ) : (
                  <ol className="flex flex-col gap-4" aria-label="Comments">
                    {comments.data.map((c) => (
                      <li key={c.id}>
                        <p className="text-[12px] text-muted">
                          <span className="font-medium text-ink">{c.authorName}</span>
                          {c.authorKind === 'member' ? ` · ${session.organizationName}` : ''} · {formatRelativeTime(c.createdAt, now)}
                        </p>
                        <p className="mt-0.5 text-[11.5px] text-faint">{targetLabel(c, names)}</p>
                        <p className="mt-1 text-[13px] leading-relaxed whitespace-pre-wrap text-ink-2">{c.body}</p>
                      </li>
                    ))}
                  </ol>
                )}
              </Card>
            </div>
          </div>
        )}
      </main>
      <CommentDialog projectId={projectId} target={target} onClose={() => setTarget(null)} fallbackName={session.label} />
      <ProposeDialog projectId={projectId} line={proposeFor} onClose={() => setProposeFor(null)} />
    </>
  )
}

function Summary({ estimate }: { estimate: EstimateDto }) {
  const budget = budgetView(estimate)
  return (
    <section aria-label="Estimate summary" className="rounded-[10px] border border-rule bg-sheet px-5 py-5 sm:px-6">
      <div className="flex flex-wrap items-end gap-x-10 gap-y-4">
        <div>
          <div className="eyebrow">Estimated total</div>
          <div className="num display mt-2 text-[34px] leading-none font-semibold tracking-[-0.02em] text-ink" data-testid="shared-total" title={formatMoney(estimate.totalCost)}>
            {formatMoneyCompact(estimate.totalCost)}
          </div>
          {estimate.range && (
            <p className="num mt-2 text-[12.5px] text-muted">
              Likely {formatMoneyCompact(estimate.range.low)} – {formatMoneyCompact(estimate.range.high)}
            </p>
          )}
        </div>
        <div>
          <div className="eyebrow">Per SF</div>
          <div className="num mt-2 text-[20px] font-medium text-ink">{formatPerSf(estimate.costPerSf)}</div>
          <p className="mt-1 text-[12.5px] text-muted">{formatArea(estimate.grossFloorAreaSf)} GFA</p>
        </div>
        <div>
          <div className="eyebrow">Direct cost</div>
          <div className="num mt-2 text-[20px] font-medium text-ink">{formatMoney(estimate.directCost)}</div>
          <p className="mt-1 text-[12.5px] text-muted">before {estimate.markups.length} markups</p>
        </div>
        {budget.status !== 'None' && (
          <div className="ml-auto">
            <StatusChip status={budget.status} label={budget.chip} />
          </div>
        )}
      </div>
      <p className="mt-4 text-[12px] text-muted">
        Revision {estimate.revision}
        {estimate.libraryName ? ` · ${estimate.libraryName}` : ''}
        {estimate.costIndexDate ? ` · rates as of ${estimate.costIndexDate}` : ''}
      </p>
    </section>
  )
}

function Divisions({
  estimate,
  canComment,
  canPropose,
  onComment,
  onPropose,
  proposals,
}: {
  estimate: EstimateDto
  canComment: boolean
  canPropose: boolean
  onComment: (t: Target) => void
  onPropose: (l: LineDto) => void
  proposals: readonly RateProposalDto[]
}) {
  const [open, setOpen] = useState<ReadonlySet<string>>(() => new Set())
  const pendingCodes = new Set(proposals.filter((p) => p.status === 'pending').map((p) => p.costItemCode))
  const toggle = (code: string) =>
    setOpen((s) => {
      const n = new Set(s)
      if (n.has(code)) n.delete(code)
      else n.add(code)
      return n
    })
  const divisions = [...estimate.divisions].sort((a, b) => a.code.localeCompare(b.code))
  return (
    <Card title="Breakdown" subtitle="Divisions and lines as priced. Open a division to see its lines." bodyClassName="px-0! pb-0!">
      <div className="overflow-x-auto">
      <table className="w-full border-t border-rule text-[13px]">
        <thead className="sr-only">
          <tr>
            <th>Item</th>
            <th className="hidden sm:table-cell">Quantity</th>
            <th className="hidden sm:table-cell">Unit rate</th>
            <th>Total</th>
            <th>Actions</th>
          </tr>
        </thead>
        <tbody>
          {divisions.map((d) => {
            const isOpen = open.has(d.code)
            return (
              <Fragment key={d.code}>
                <tr className="border-t border-rule first:border-t-0">
                  <td className="py-2.5 pl-5 sm:pl-6">
                    <button
                      type="button"
                      aria-expanded={isOpen}
                      onClick={() => toggle(d.code)}
                      className="flex items-center gap-2 text-left font-medium text-ink hover:text-accent-ink"
                    >
                      <ChevronRight size={15} className={`shrink-0 text-muted transition-transform ${isOpen ? 'rotate-90' : ''}`} aria-hidden="true" />
                      <span className="mono text-[11.5px] text-muted">{d.code}</span>
                      {d.name}
                    </button>
                  </td>
                  <td className="hidden sm:table-cell" />
                  <td className="hidden sm:table-cell" />
                  <td className="num py-2.5 pr-3 text-right font-medium text-ink">
                    {formatMoney(d.total)}
                    <span className="block text-[11px] font-normal text-muted">{formatShare(estimate.directCost > 0 ? d.total / estimate.directCost : 0)}</span>
                  </td>
                  <td className="w-[88px] py-2.5 pr-3 text-right sm:pr-4">
                    {canComment && (
                      <IconButton label={`Comment on ${d.name}`} onClick={() => onComment({ kind: 'division', division: d })}>
                        <MessageSquare size={14} aria-hidden="true" />
                      </IconButton>
                    )}
                  </td>
                </tr>
                {isOpen &&
                  [...d.lines]
                    .sort((a, b) => b.total - a.total)
                    .map((l) => (
                      <tr key={l.costItemCode} className="border-t border-rule/70 text-[12.5px]">
                        <td className="py-2 pr-3 pl-[46px] sm:pl-[52px]">
                          <span className="block text-ink">{l.description}</span>
                          <span className="mono text-[11px] text-muted">{l.costItemCode}</span>
                          <span className="num ml-2 text-[11px] text-muted sm:hidden">
                            {formatQuantity(l.quantity, l.unit)} × {formatRate(l.unitRate)}
                          </span>
                          {pendingCodes.has(l.costItemCode) && <span className="ml-2 text-[11px] text-accent-ink">rate proposed</span>}
                        </td>
                        <td className="num hidden py-2 pr-3 text-right whitespace-nowrap text-ink-2 sm:table-cell">{formatQuantity(l.quantity, l.unit)}</td>
                        <td className="num hidden py-2 pr-3 text-right whitespace-nowrap text-ink-2 sm:table-cell">{formatRate(l.unitRate)}</td>
                        <td className="num py-2 pr-3 text-right whitespace-nowrap text-ink">{formatMoney(l.total)}</td>
                        <td className="py-2 pr-3 text-right whitespace-nowrap sm:pr-4">
                          {canComment && (
                            <IconButton label={`Comment on ${l.costItemCode}`} onClick={() => onComment({ kind: 'line', line: l })}>
                              <MessageSquare size={14} aria-hidden="true" />
                            </IconButton>
                          )}
                          {canPropose && !l.isAllowance && (
                            <IconButton label={`Propose a rate for ${l.costItemCode}`} onClick={() => onPropose(l)}>
                              <Tag size={14} aria-hidden="true" />
                            </IconButton>
                          )}
                        </td>
                      </tr>
                    ))}
              </Fragment>
            )
          })}
        </tbody>
      </table>
      </div>
    </Card>
  )
}

function ProposalsCard({ proposals, error }: { proposals: RateProposalDto[] | undefined; error: Error | null }) {
  return (
    <Card title="Proposed rates" subtitle="The architect accepts or rejects each one">
      {error ? (
        <ErrorState compact title="Couldn’t load proposals" message={errorText(error)} />
      ) : !proposals ? (
        <Skeleton className="h-16 w-full" />
      ) : proposals.length === 0 ? (
        <p className="text-[13px] text-muted">None yet. Use the tag button on a line to propose your rate.</p>
      ) : (
        <ul className="flex flex-col gap-3" aria-label="Proposed rates">
          {proposals.map((p) => (
            <li key={p.id} className="flex items-start justify-between gap-3">
              <div className="min-w-0">
                <p className="truncate text-[13px] text-ink">
                  <span className="mono text-[11.5px] text-muted">{p.costItemCode}</span> {p.description}
                </p>
                <p className="num text-[12px] text-muted">
                  {formatRate(p.currentRate)} → {formatRate(p.proposedRate)} / {p.unit}
                  {p.decisionNote ? ` · “${p.decisionNote}”` : ''}
                </p>
              </div>
              <StateTag tone={p.status === 'pending' ? 'ok' : 'off'}>{p.status === 'pending' ? 'Waiting' : p.status === 'accepted' ? 'Accepted' : 'Rejected'}</StateTag>
            </li>
          ))}
        </ul>
      )}
    </Card>
  )
}

function NameField({ id, value, onChange }: { id: string; value: string; onChange: (v: string) => void }) {
  return (
    <div className="mt-4">
      <label htmlFor={id} className="mb-1.5 block text-[12.5px] font-medium text-ink-2">
        Your name and company
      </label>
      <input id={id} value={value} maxLength={80} onChange={(e) => onChange(e.target.value)} placeholder="e.g. Dana Ruiz, Smith Builders" className="field" />
    </div>
  )
}

function CommentDialog({ projectId, target, onClose, fallbackName }: { projectId: string; target: Target | null; onClose: () => void; fallbackName: string }) {
  const add = useAddComment(projectId)
  const ids = { body: useId(), name: useId() }
  const [body, setBody] = useState('')
  const [name, setName] = useState(storedGuestName)
  const about =
    target?.kind === 'division' ? `${target.division.code} ${target.division.name}` : target?.kind === 'line' ? `${target.line.costItemCode} ${target.line.description}` : 'the whole estimate'
  const close = () => {
    setBody('')
    add.reset()
    onClose()
  }
  return (
    <Modal
      open={target !== null}
      onClose={close}
      title="Comment"
      description={`On ${about}`}
      footer={
        <>
          <Button variant="ghost" onClick={close}>
            Cancel
          </Button>
          <Button type="submit" form="shared-comment" variant="primary" disabled={add.isPending || !body.trim()}>
            {add.isPending && <SpinnerIcon size={13} />}
            Post comment
          </Button>
        </>
      }
    >
      <form
        id="shared-comment"
        onSubmit={(e) => {
          e.preventDefault()
          if (!target || !body.trim()) return
          rememberGuestName(name)
          add.mutate(
            {
              targetKind: target.kind,
              targetCode: target.kind === 'division' ? target.division.code : target.kind === 'line' ? target.line.costItemCode : null,
              body: body.trim(),
              authorName: name.trim() || fallbackName,
            },
            { onSuccess: close },
          )
        }}
      >
        <label htmlFor={ids.body} className="mb-1.5 block text-[12.5px] font-medium text-ink-2">
          Comment
        </label>
        <textarea id={ids.body} data-autofocus value={body} onChange={(e) => setBody(e.target.value)} rows={4} maxLength={2000} className="field h-auto! py-2" />
        <NameField id={ids.name} value={name} onChange={setName} />
        {add.error && (
          <p role="alert" className="mt-2 text-[12.5px] text-over">
            {errorText(add.error)}
          </p>
        )}
      </form>
    </Modal>
  )
}

function ProposeDialog({ projectId, line, onClose }: { projectId: string; line: LineDto | null; onClose: () => void }) {
  const propose = useProposeRate(projectId)
  const ids = { rate: useId(), note: useId(), name: useId() }
  const [rate, setRate] = useState('')
  const [note, setNote] = useState('')
  const [name, setName] = useState(storedGuestName)
  const [formError, setFormError] = useState<string | null>(null)
  const value = Number(rate.replace(/[$,\s]/g, ''))
  const change = line && Number.isFinite(value) && value > 0 && line.unitRate > 0 ? (value - line.unitRate) / line.unitRate : null
  const close = () => {
    setRate('')
    setNote('')
    setFormError(null)
    propose.reset()
    onClose()
  }
  return (
    <Modal
      open={line !== null}
      onClose={close}
      title="Propose a rate"
      description={line ? `${line.costItemCode} · ${line.description}` : undefined}
      footer={
        <>
          <Button variant="ghost" onClick={close}>
            Cancel
          </Button>
          <Button type="submit" form="shared-propose" variant="primary" disabled={propose.isPending}>
            {propose.isPending && <SpinnerIcon size={13} />}
            Send proposal
          </Button>
        </>
      }
    >
      {line && (
        <form
          id="shared-propose"
          onSubmit={(e) => {
            e.preventDefault()
            if (!Number.isFinite(value) || value <= 0) return setFormError('Enter a rate greater than 0.')
            setFormError(null)
            rememberGuestName(name)
            propose.mutate(
              { costItemCode: line.costItemCode, proposedRate: Math.round(value * 10000) / 10000, note: note.trim() || null, authorName: name.trim() || null },
              { onSuccess: close },
            )
          }}
        >
          <dl className="grid grid-cols-2 gap-3 rounded-[8px] border border-rule bg-sheet-2 px-4 py-3 text-[12.5px]">
            <div>
              <dt className="text-muted">Rate in this estimate</dt>
              <dd className="num mt-0.5 text-[15px] font-medium text-ink">
                {formatRate(line.unitRate)} / {line.unit}
              </dd>
            </div>
            <div>
              <dt className="text-muted">Quantity</dt>
              <dd className="num mt-0.5 text-[15px] font-medium text-ink">{formatQuantity(line.quantity, line.unit)}</dd>
            </div>
          </dl>
          <label htmlFor={ids.rate} className="mt-4 mb-1.5 block text-[12.5px] font-medium text-ink-2">
            Your rate per {line.unit}
          </label>
          <div className="relative max-w-[200px]">
            <span className="pointer-events-none absolute top-1/2 left-3 -translate-y-1/2 text-[13px] text-muted">$</span>
            <input id={ids.rate} data-autofocus inputMode="decimal" value={rate} onChange={(e) => setRate(e.target.value)} className="field num pl-6" />
          </div>
          <p className="num mt-1.5 text-[12px] text-muted">
            {change != null
              ? `${change > 0 ? '+' : change < 0 ? '−' : ''}${formatPercent(Math.abs(change), 1)} · line total about ${formatMoney(value * line.quantity)}`
              : 'The rate the line is priced at before markups.'}
          </p>
          <label htmlFor={ids.note} className="mt-4 mb-1.5 block text-[12.5px] font-medium text-ink-2">
            Why (optional)
          </label>
          <textarea id={ids.note} value={note} onChange={(e) => setNote(e.target.value)} rows={3} maxLength={1000} className="field h-auto! py-2" placeholder="e.g. Sub quote from Carolina Masonry, Oct 2026" />
          <NameField id={ids.name} value={name} onChange={setName} />
          {(formError || propose.error) && (
            <p role="alert" className="mt-2 text-[12.5px] text-over">
              {formError ?? errorText(propose.error)}
            </p>
          )}
        </form>
      )}
    </Modal>
  )
}
