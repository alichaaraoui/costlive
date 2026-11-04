import { useId, useState } from 'react'
import { UserPlus } from 'lucide-react'
import type { InviteCreated, OrgRole } from '../../types/api'
import { roleAtLeast, roleLabel, useChangeMemberRole, useInviteMember, useMe, useMembers, useRemoveMember, useRevokeInvite } from '../../api/account'
import { formatDate } from '../../lib/format'
import { Button, IconButton } from '../../components/Button'
import { SpinnerIcon, TrashIcon } from '../../components/Icons'
import { ErrorState } from '../../components/EmptyState'
import { Skeleton } from '../../components/Skeleton'
import { errorText, Group, hintCls, labelCls, OnceValue } from './parts'

const ROLES: OrgRole[] = ['owner', 'architect', 'viewer']
const roleHint: Record<OrgRole, string> = {
  owner: 'Everything, including the team',
  architect: 'Edit estimates, rates, devices and share links',
  viewer: 'Read estimates and comment',
}

/** Settings → Team: the firm's members and invites (spec 04 §6.5). Owners manage; others read. */
export function TeamSettings() {
  const me = useMe()
  const role = me.data?.organization?.role ?? null
  const isOwner = roleAtLeast(role, 'owner')
  const members = useMembers()
  const invite = useInviteMember()
  const revoke = useRevokeInvite()
  const changeRole = useChangeMemberRole()
  const remove = useRemoveMember()
  const ids = { email: useId(), role: useId() }
  const [email, setEmail] = useState('')
  const [newRole, setNewRole] = useState<OrgRole>('architect')
  const [created, setCreated] = useState<InviteCreated | null>(null)
  const actionError = changeRole.error ?? remove.error ?? revoke.error

  const firm = me.data?.organization?.name ?? 'your firm'

  return (
    <>
      <Group title="Members" description={`Everyone at ${firm}. Roles apply to every project in the firm.`}>
        {members.isError ? (
          <ErrorState compact title="Couldn’t load the team" message={errorText(members.error)} onRetry={() => void members.refetch()} />
        ) : !members.data ? (
          <Skeleton className="h-28 w-full" />
        ) : (
          <ul className="divide-y divide-rule rounded-[8px] border border-rule" aria-label="Members">
            {members.data.map((m) => {
              const self = m.userId != null && m.userId === me.data?.id
              return (
                <li key={m.id} className="flex flex-wrap items-center gap-x-3 gap-y-1.5 px-4 py-2.5">
                  <span aria-hidden="true" className="flex size-7 shrink-0 items-center justify-center rounded-full bg-sheet-3 text-[11px] font-semibold text-ink-2">
                    {(m.name || m.email).slice(0, 1).toUpperCase()}
                  </span>
                  <span className="min-w-0 flex-1">
                    <span className="block truncate text-[13px] text-ink">
                      {m.isPending ? m.email : m.name}
                      {self && <span className="text-muted"> (you)</span>}
                    </span>
                    <span className="block truncate text-[11.5px] text-muted">
                      {m.isPending ? `Invited ${m.invitedAt ? formatDate(m.invitedAt) : ''}` : m.email}
                    </span>
                  </span>
                  {isOwner && !m.isPending && !self ? (
                    <select
                      aria-label={`Role of ${m.name}`}
                      value={m.role}
                      disabled={changeRole.isPending}
                      onChange={(e) => changeRole.mutate({ userId: m.userId ?? m.id, role: e.target.value as OrgRole })}
                      className="field h-8! w-[120px] text-[12.5px]"
                    >
                      {ROLES.map((r) => (
                        <option key={r} value={r}>
                          {roleLabel[r]}
                        </option>
                      ))}
                    </select>
                  ) : (
                    <span className="text-[12px] text-ink-2">
                      {roleLabel[m.role]}
                      {m.isPending && <span className="text-muted"> · pending</span>}
                    </span>
                  )}
                  {isOwner && !self && (
                    <IconButton
                      label={m.isPending ? `Revoke invite for ${m.email}` : `Remove ${m.name}`}
                      onClick={() => (m.isPending ? revoke.mutate(m.id) : remove.mutate(m.userId ?? m.id))}
                    >
                      <TrashIcon size={14} />
                    </IconButton>
                  )}
                </li>
              )
            })}
          </ul>
        )}
        {actionError && (
          <p role="alert" className="mt-2 text-[12.5px] text-over">
            {errorText(actionError)}
          </p>
        )}
      </Group>

      <Group
        title="Invite"
        description="Invites are links. CostLive doesn’t send email yet: copy the link and send it yourself. It’s valid for 14 days."
      >
        {!isOwner ? (
          <p className="text-[13px] text-muted">Only owners can invite people. Ask an owner of {firm}.</p>
        ) : (
          <form
            onSubmit={(e) => {
              e.preventDefault()
              if (!email.trim()) return
              setCreated(null)
              invite.mutate(
                { email: email.trim(), role: newRole },
                {
                  onSuccess: (r) => {
                    setCreated(r)
                    setEmail('')
                  },
                },
              )
            }}
          >
            <div className="flex flex-wrap items-end gap-2">
              <div className="min-w-[220px] flex-1">
                <label htmlFor={ids.email} className={labelCls}>
                  Email
                </label>
                <input id={ids.email} type="email" value={email} onChange={(e) => setEmail(e.target.value)} placeholder="name@firm.com" className="field" />
              </div>
              <div>
                <label htmlFor={ids.role} className={labelCls}>
                  Role
                </label>
                <select id={ids.role} value={newRole} onChange={(e) => setNewRole(e.target.value as OrgRole)} className="field w-[140px]">
                  {ROLES.map((r) => (
                    <option key={r} value={r}>
                      {roleLabel[r]}
                    </option>
                  ))}
                </select>
              </div>
              <Button type="submit" variant="secondary" disabled={invite.isPending || !email.trim()}>
                {invite.isPending ? <SpinnerIcon size={13} /> : <UserPlus size={13} aria-hidden="true" />}
                Create invite
              </Button>
            </div>
            <p className={hintCls}>{roleHint[newRole]}.</p>
            {invite.error && (
              <p role="alert" className="mt-2 text-[12.5px] text-over">
                {errorText(invite.error)}
              </p>
            )}
          </form>
        )}
        {created && (
          <div className="mt-4">
            <OnceValue
              label={`Invite link for ${created.member.email}`}
              value={created.url}
              note="Send this link to them. They sign in with this email address to join."
            />
          </div>
        )}
      </Group>
    </>
  )
}
