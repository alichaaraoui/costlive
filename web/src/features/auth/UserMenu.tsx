import { LogOut, Moon, Sun } from 'lucide-react'
import { roleLabel, useMe } from '../../api/account'
import { useSignOut } from '../../auth/useAuth'
import { useTheme } from '../../lib/theme'
import { Popover } from '../../components/Popover'
import { ThemeToggle } from '../../components/ThemeToggle'

/** Top-bar account menu: who is signed in, their firm and role, the theme, sign out (spec 05 §4a). */
export function UserMenu() {
  const me = useMe()
  const signOut = useSignOut()
  const { resolved, toggle } = useTheme()
  const dark = resolved === 'dark'
  const user = me.data
  // Signed-out or still loading: keep the theme reachable.
  if (!user) return <ThemeToggle />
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
      triggerClassName="inline-flex size-8 shrink-0 items-center justify-center rounded-full bg-sheet-2 text-[11.5px] font-medium text-ink-2 transition-colors hover:bg-sheet-3 hover:text-ink"
      trigger={<span aria-hidden="true">{initials || '?'}</span>}
      panelClassName="w-[260px] p-1.5"
    >
      {(close) => (
        <div>
          <div className="px-2.5 pt-2 pb-2.5">
            <p className="truncate text-[13.5px] text-ink">{user.displayName}</p>
            <p className="truncate text-[12px] text-muted">{user.email}</p>
            {org && (
              <p className="mt-2 truncate text-[12px] text-muted">
                {org.name} · {roleLabel[org.role]}
              </p>
            )}
          </div>
          <div className="border-t border-rule pt-1">
            <button
              type="button"
              onClick={toggle}
              aria-label={dark ? 'Switch to light theme' : 'Switch to dark theme'}
              className="flex w-full items-center gap-2 rounded-[6px] px-2.5 py-2 text-left text-[13px] text-ink-2 hover:bg-sheet-2 hover:text-ink"
            >
              {dark ? <Sun size={14} strokeWidth={1.5} aria-hidden="true" /> : <Moon size={14} strokeWidth={1.5} aria-hidden="true" />}
              {dark ? 'Light theme' : 'Dark theme'}
            </button>
            <button
              type="button"
              onClick={() => {
                close()
                void signOut()
              }}
              className="flex w-full items-center gap-2 rounded-[6px] px-2.5 py-2 text-left text-[13px] text-ink-2 hover:bg-sheet-2 hover:text-ink"
            >
              <LogOut size={14} strokeWidth={1.5} aria-hidden="true" />
              Sign out
            </button>
          </div>
        </div>
      )}
    </Popover>
  )
}
