import { useId, useState } from 'react'
import { Link2 } from 'lucide-react'
import type { ShareLinkCreated, ShareLinkDto } from '../../types/api'
import { roleAtLeast, useMyRole } from '../../api/account'
import { useCreateShareLink, useRevokeShareLink, useShareLinks } from '../../api/sharing'
import { formatDate, formatRelativeTime } from '../../lib/format'
import { Button } from '../../components/Button'
import { SpinnerIcon } from '../../components/Icons'
import { ErrorState } from '../../components/EmptyState'
import { Skeleton } from '../../components/Skeleton'
import { errorText, Group, labelCls, OnceValue, StateTag } from './parts'

const EXPIRY = [
  { days: 7, label: '7 days' },
  { days: 30, label: '30 days' },
  { days: 90, label: '90 days' },
  { days: 0, label: 'Never' },
]

function linkState(l: ShareLinkDto, now = Date.now()): { tone: 'ok' | 'off'; label: string } {
  if (l.revokedAt) return { tone: 'off', label: 'Revoked' }
  if (l.expiresAt && Date.parse(l.expiresAt) <= now) return { tone: 'off', label: 'Expired' }
  return { tone: 'ok', label: 'Active' }
}

/** Settings → Share links: GC review links for this project (UC8, spec 04 §10). Architects and owners. */
export function ShareLinkSettings({ projectId }: { projectId: string }) {
  const role = useMyRole()
  const canManage = roleAtLeast(role, 'architect')
  const links = useShareLinks(projectId, canManage)
  const create = useCreateShareLink(projectId)
  const revoke = useRevokeShareLink(projectId)
  const ids = { label: useId(), expiry: useId() }
  const [label, setLabel] = useState('Contractor review')
  const [days, setDays] = useState(30)
  const [canComment, setCanComment] = useState(true)
  const [canPropose, setCanPropose] = useState(true)
  const [created, setCreated] = useState<ShareLinkCreated | null>(null)

  if (!canManage) {
    return (
      <Group title="Share links" description="Links that let a contractor review this estimate without an account.">
        <p className="text-[13px] text-muted">Architects and owners create share links.</p>
      </Group>
    )
  }

  return (
    <>
      <Group
        title="Share with your contractor"
        description="A link that opens this project’s live estimate, read-only, without an account. The contractor can comment and propose rates; you accept or reject them under Review."
      >
        <form
          onSubmit={(e) => {
            e.preventDefault()
            if (!label.trim()) return
            setCreated(null)
            create.mutate(
              { label: label.trim(), expiresInDays: days, canComment, canProposeRates: canPropose },
              { onSuccess: (r) => setCreated(r) },
            )
          }}
        >
          <div className="flex flex-wrap items-end gap-2">
            <div className="min-w-[200px] flex-1">
              <label htmlFor={ids.label} className={labelCls}>
                Label
              </label>
              <input id={ids.label} value={label} onChange={(e) => setLabel(e.target.value)} placeholder="e.g. Smith Builders precon" className="field" />
            </div>
            <div>
              <label htmlFor={ids.expiry} className={labelCls}>
                Expires after
              </label>
              <select id={ids.expiry} value={days} onChange={(e) => setDays(Number(e.target.value))} className="field w-[130px]">
                {EXPIRY.map((x) => (
                  <option key={x.days} value={x.days}>
                    {x.label}
                  </option>
                ))}
              </select>
            </div>
          </div>
          <div className="mt-3 flex flex-wrap gap-x-5 gap-y-2 text-[13px] text-ink-2">
            <label className="inline-flex items-center gap-2">
              <input type="checkbox" checked={canComment} onChange={(e) => setCanComment(e.target.checked)} className="size-4 accent-[var(--accent)]" />
              Can comment
            </label>
            <label className="inline-flex items-center gap-2">
              <input type="checkbox" checked={canPropose} onChange={(e) => setCanPropose(e.target.checked)} className="size-4 accent-[var(--accent)]" />
              Can propose rates
            </label>
          </div>
          <Button type="submit" variant="secondary" className="mt-4" disabled={create.isPending || !label.trim()}>
            {create.isPending ? <SpinnerIcon size={13} /> : <Link2 size={13} aria-hidden="true" />}
            Create share link
          </Button>
          {create.error && (
            <p role="alert" className="mt-2 text-[12.5px] text-over">
              {errorText(create.error)}
            </p>
          )}
        </form>
        {created && (
          <div className="mt-4">
            <OnceValue
              label={`Share link: ${created.link.label}`}
              value={created.url}
              note="Copy it now: the link can’t be shown again. Anyone with it can see this project’s estimate until it expires or you revoke it."
            />
          </div>
        )}
      </Group>

      <Group title="Links" description="Revoke a link to cut off access right away.">
        {links.isError ? (
          <ErrorState compact title="Couldn’t load share links" message={errorText(links.error)} onRetry={() => void links.refetch()} />
        ) : !links.data ? (
          <Skeleton className="h-24 w-full" />
        ) : links.data.length === 0 ? (
          <p className="text-[13px] text-muted">No share links for this project yet.</p>
        ) : (
          <ul className="divide-y divide-rule rounded-[8px] border border-rule" aria-label="Share links">
            {links.data.map((l) => {
              const st = linkState(l)
              const perms = [l.canComment && 'comments', l.canProposeRates && 'rate proposals'].filter(Boolean).join(' and ')
              return (
                <li key={l.id} className="flex flex-wrap items-center gap-x-3 gap-y-1 px-4 py-2.5">
                  <span className="min-w-0 flex-1">
                    <span className="flex items-center gap-2">
                      <span className="truncate text-[13px] text-ink">{l.label}</span>
                      <StateTag tone={st.tone}>{st.label}</StateTag>
                    </span>
                    <span className="block text-[11.5px] text-muted">
                      <span className="mono">{l.prefix}…</span> · {perms ? `read + ${perms}` : 'read only'} ·{' '}
                      {l.expiresAt ? `expires ${formatDate(l.expiresAt)}` : 'never expires'}
                      {l.lastUsedAt ? ` · opened ${formatRelativeTime(l.lastUsedAt)}` : ' · not opened yet'}
                    </span>
                  </span>
                  {st.label === 'Active' && (
                    <Button size="sm" variant="ghost" disabled={revoke.isPending} onClick={() => revoke.mutate(l.id)} aria-label={`Revoke ${l.label}`}>
                      Revoke
                    </Button>
                  )}
                </li>
              )
            })}
          </ul>
        )}
      </Group>
    </>
  )
}
