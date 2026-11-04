import { LogOut } from 'lucide-react'
import { roleLabel, useMe } from '../../api/account'
import { useSignOut } from '../../auth/useAuth'
import { Popover } from '../../components/Popover'

/** Top-bar account menu: who is signed in, their firm and role, sign out (spec 05 §4a). */
export function UserMenu() {
  const me = useMe()
  const signOut = useSignOut()
  const user = me.data
  if (!user) return null
  const org = user.organization
  const initials = user.displayName
    .split(/\s+/)
    .map((w) => w[0])
    .join('')
    .slice(0, 2)
    .toUpperCase()
  return (
    <Popover
      label="Account"
      align="end"
      triggerClassName="inline-flex size-8 shrink-0 items-center justify-center rounded-full border border-rule bg-sheet-3 text-[11px] font-semibold text-ink-2 transition-colors hover:border-rule-strong hover:text-ink"
      trigger={<span aria-hidden="true">{initials || '?'}</span>}
      panelClassName="w-[260px] p-1.5"
    >
      {(close) => (
        <div>
          <div className="px-2.5 pt-2 pb-2.5">
            <p className="truncate text-[13px] font-semibold text-ink">{user.displayName}</p>
            <p className="truncate text-[12px] text-muted">{user.email}</p>
            {org && (
              <p className="mt-2 flex items-center justify-between gap-2 text-[12px]">
                <span className="truncate text-ink-2">{org.name}</span>
                <span className="shrink-0 rounded-full bg-sheet-3 px-2 leading-[20px] font-medium text-ink-2">{roleLabel[org.role]}</span>
              </p>
            )}
          </div>
          <div className="border-t border-rule pt-1">
            <button
              type="button"
              onClick={() => {
                close()
                void signOut()
              }}
              className="flex w-full items-center gap-2 rounded-[6px] px-2.5 py-2 text-left text-[12.5px] text-ink-2 hover:bg-sheet-2 hover:text-ink"
            >
              <LogOut size={14} aria-hidden="true" />
              Sign out
            </button>
          </div>
        </div>
      )}
    </Popover>
  )
}
