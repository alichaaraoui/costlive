import { useId, useMemo, useState } from 'react'
import { Link } from 'react-router'
import { Check, MessageSquare, X } from 'lucide-react'
import type { ProjectCommentDto, RateProposalDto } from '../../types/contracts'
import { roleAtLeast, useMyRole } from '../../api/account'
import { useAddComment, useComments, useDecideProposal, useRateOverrides, useRateProposals, useRemoveOverride } from '../../api/sharing'
import { formatPercent, formatRate, formatRelativeTime } from '../../lib/format'
import { Card, PageHeader } from '../../components/Card'
import { Button } from '../../components/Button'
import { SpinnerIcon } from '../../components/Icons'
import { EmptyState, ErrorState } from '../../components/EmptyState'
import { Skeleton } from '../../components/Skeleton'
import { Segmented } from '../../components/ui'
import { useProjectContext } from '../shell/ProjectContext'
import { errorText, StateTag } from '../settings/parts'

type Filter = 'pending' | 'decided'

/** What a comment points at, in words. */
export function targetLabel(c: Pick<ProjectCommentDto, 'targetKind' | 'targetCode'>, names?: ReadonlyMap<string, string>): string {
  if (c.targetKind === 'project' || !c.targetCode) return 'Whole estimate'
  const name = names?.get(c.targetCode)
  return `${c.targetKind === 'division' ? 'Division' : 'Line'} ${c.targetCode}${name ? ` · ${name}` : ''}`
}

const changeOf = (p: RateProposalDto) => (p.currentRate > 0 ? (p.proposedRate - p.currentRate) / p.currentRate : 0)

function ProposalRow({ p, canDecide, overrideActive, projectId }: { p: RateProposalDto; canDecide: boolean; overrideActive: boolean; projectId: string }) {
  const decide = useDecideProposal(projectId)
  const removeOverride = useRemoveOverride(projectId)
  const noteId = useId()
  const [note, setNote] = useState('')
  const change = changeOf(p)
  return (
    <li className="py-5">
      <div className="flex flex-wrap items-start justify-between gap-x-4 gap-y-2">
        <div className="min-w-0">
          <p className="text-[13.5px] font-medium text-ink">
            <span className="mono text-[12px] text-muted">{p.costItemCode}</span> {p.description}
          </p>
          <p className="num mt-1 text-[13px] text-ink-2">
            {formatRate(p.currentRate)} → <span className="font-medium text-ink">{formatRate(p.proposedRate)}</span> / {p.unit}{' '}
            <span className={change < 0 ? 'text-dec' : 'text-inc'}>
              ({change > 0 ? '+' : change < 0 ? '−' : ''}
              {formatPercent(Math.abs(change), 1)})
            </span>
          </p>
          <p className="mt-1 text-[12px] text-muted">
            {p.authorName}
            {p.authorKind === 'guest' ? ' (contractor)' : ''} · {formatRelativeTime(p.createdAt)}
          </p>
          {p.note && <p className="mt-2 max-w-[560px] text-[13px] leading-relaxed text-ink-2">“{p.note}”</p>}
        </div>
        {p.status === 'pending' ? (
          <StateTag tone="ok">Waiting</StateTag>
        ) : (
          <StateTag tone="off">{p.status === 'accepted' ? 'Accepted' : 'Rejected'}</StateTag>
        )}
      </div>

      {p.status === 'pending' && canDecide && (
        <div className="mt-3 flex flex-wrap items-center gap-2">
          <label htmlFor={noteId} className="sr-only">
            Note for {p.costItemCode}
          </label>
          <input
            id={noteId}
            value={note}
            onChange={(e) => setNote(e.target.value)}
            placeholder="Note to the contractor (optional)"
            className="field h-8! max-w-[320px] flex-1 text-[12.5px]"
          />
          <Button size="sm" variant="primary" disabled={decide.isPending} onClick={() => decide.mutate({ id: p.id, decision: 'accept', note })}>
            {decide.isPending && decide.variables?.decision === 'accept' ? <SpinnerIcon size={12} /> : <Check size={13} aria-hidden="true" />}
            Accept {p.costItemCode}
          </Button>
          <Button size="sm" variant="secondary" disabled={decide.isPending} onClick={() => decide.mutate({ id: p.id, decision: 'reject', note })}>
            <X size={13} aria-hidden="true" />
            Reject
          </Button>
        </div>
      )}
      {decide.error && (
        <p role="alert" className="mt-2 text-[12.5px] text-over">
          {errorText(decide.error)}
        </p>
      )}
      {p.status !== 'pending' && (
        <div className="mt-2 flex flex-wrap items-center gap-x-3 gap-y-1 text-[12px] text-muted">
          <span>
            {p.status === 'accepted' ? 'Accepted' : 'Rejected'}
            {p.decidedBy ? ` by ${p.decidedBy}` : ''}
            {p.decidedAt ? ` ${formatRelativeTime(p.decidedAt)}` : ''}
            {p.decisionNote ? `: “${p.decisionNote}”` : ''}
          </span>
          {p.status === 'accepted' && overrideActive && (
            <>
              <span className="text-ink-2">Project rate override active.</span>
              {canDecide && (
                <Button size="sm" variant="link" disabled={removeOverride.isPending} onClick={() => removeOverride.mutate(p.costItemCode)}>
                  Remove override
                </Button>
              )}
            </>
          )}
        </div>
      )}
    </li>
  )
}

function CommentList({ comments, names }: { comments: readonly ProjectCommentDto[]; names: ReadonlyMap<string, string> }) {
  if (comments.length === 0) return <p className="text-[13px] text-muted">No comments yet.</p>
  return (
    <ol className="flex flex-col gap-4" aria-label="Comments">
      {comments.map((c) => (
        <li key={c.id} className="flex gap-3">
          <span aria-hidden="true" className="flex size-7 shrink-0 items-center justify-center rounded-full bg-sheet-3 text-[11px] font-medium text-ink-2">
            {c.authorName.slice(0, 1).toUpperCase()}
          </span>
          <div className="min-w-0">
            <p className="text-[12px] text-muted">
              <span className="font-medium text-ink">{c.authorName}</span>
              {c.authorKind === 'guest' ? ' · contractor' : ''} · {formatRelativeTime(c.createdAt)}
            </p>
            <p className="mt-0.5 text-[11.5px] text-muted">{targetLabel(c, names)}</p>
            <p className="mt-1 text-[13px] leading-relaxed whitespace-pre-wrap text-ink-2">{c.body}</p>
          </div>
        </li>
      ))}
    </ol>
  )
}

/** `/projects/:id/review`: contractor comments and rate proposals, decided by architects (UC8, spec 05). */
export function ReviewPage() {
  const { projectId, estimate } = useProjectContext()
  const role = useMyRole()
  const canDecide = roleAtLeast(role, 'architect')
  const proposals = useRateProposals(projectId)
  const comments = useComments(projectId)
  const overrides = useRateOverrides(projectId)
  const addComment = useAddComment(projectId)
  const bodyId = useId()
  const [body, setBody] = useState('')
  const [filter, setFilter] = useState<Filter>('pending')

  const names = useMemo(() => {
    const m = new Map<string, string>()
    for (const d of estimate?.divisions ?? []) {
      m.set(d.code, d.name)
      for (const l of d.lines) m.set(l.costItemCode, l.description)
    }
    return m
  }, [estimate])
  const active = new Set((overrides.data ?? []).map((o) => o.costItemCode))
  const pending = (proposals.data ?? []).filter((p) => p.status === 'pending')
  const decided = (proposals.data ?? []).filter((p) => p.status !== 'pending')
  const shown = filter === 'pending' ? pending : decided

  return (
    <>
      <PageHeader
        title="Review"
        description="Comments and proposed rates from your contractor’s share link. Accepting a rate overrides it for this project only and re-prices the estimate."
        actions={
          <Link to={`/projects/${encodeURIComponent(projectId)}/settings?tab=share`} className="text-[13px] text-ink underline decoration-rule-strong underline-offset-4 hover:decoration-ink">
            Manage share links
          </Link>
        }
      />
      <div className="grid gap-6 lg:grid-cols-[minmax(0,1fr)_minmax(0,380px)]">
        <Card
          title="Rate proposals"
          subtitle={pending.length > 0 ? `${pending.length} waiting for a decision` : 'Nothing waiting'}
          action={
            <Segmented
              label="Proposal filter"
              value={filter}
              onChange={setFilter}
              options={[
                { value: 'pending', label: `Waiting ${pending.length}` },
                { value: 'decided', label: `Decided ${decided.length}` },
              ]}
            />
          }
          bodyClassName="px-0! pb-0!"
        >
          {proposals.isError ? (
            <div className="pb-5">
              <ErrorState compact title="Couldn’t load proposals" message={errorText(proposals.error)} onRetry={() => void proposals.refetch()} />
            </div>
          ) : !proposals.data ? (
            <div className="pb-5">
              <Skeleton className="h-24 w-full" />
            </div>
          ) : shown.length === 0 ? (
            <EmptyState compact title={filter === 'pending' ? 'No proposals waiting' : 'No decisions yet'}>
              Create a share link under Settings → Share links and send it to your contractor.
            </EmptyState>
          ) : (
            <ul className="divide-y divide-rule border-t border-rule" aria-label="Rate proposals">
              {shown.map((p) => (
                <ProposalRow key={p.id} p={p} canDecide={canDecide} overrideActive={active.has(p.costItemCode)} projectId={projectId} />
              ))}
            </ul>
          )}
        </Card>

        <Card title="Comments" subtitle="From the share link and your team">
          {comments.isError ? (
            <ErrorState compact title="Couldn’t load comments" message={errorText(comments.error)} onRetry={() => void comments.refetch()} />
          ) : !comments.data ? (
            <Skeleton className="h-24 w-full" />
          ) : (
            <CommentList comments={comments.data} names={names} />
          )}
          <form
            className="mt-5 border-t border-rule pt-4"
            onSubmit={(e) => {
              e.preventDefault()
              if (!body.trim()) return
              addComment.mutate({ targetKind: 'project', body: body.trim() }, { onSuccess: () => setBody('') })
            }}
          >
            <label htmlFor={bodyId} className="mb-1.5 block text-[12.5px] font-medium text-ink-2">
              Reply on the estimate
            </label>
            <textarea id={bodyId} value={body} onChange={(e) => setBody(e.target.value)} rows={3} maxLength={2000} className="field h-auto! py-2" />
            {addComment.error && (
              <p role="alert" className="mt-2 text-[12.5px] text-over">
                {errorText(addComment.error)}
              </p>
            )}
            <Button type="submit" size="sm" variant="secondary" className="mt-2" disabled={addComment.isPending || !body.trim()}>
              {addComment.isPending ? <SpinnerIcon size={12} /> : <MessageSquare size={13} aria-hidden="true" />}
              Post comment
            </Button>
          </form>
        </Card>
      </div>
    </>
  )
}
