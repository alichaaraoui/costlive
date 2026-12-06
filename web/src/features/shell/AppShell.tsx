import { hostOf } from '../../lib/host'
import { useEffect, useState, type ReactNode } from 'react'
import { Link, NavLink, Outlet, useLocation } from 'react-router'
import { Check, ChevronDown, Menu, X } from 'lucide-react'
import { useProjects } from '../../api/queries'
import { formatMoneyCompact } from '../../lib/format'
import { StatusPill } from '../../components/StatusPill'
import { Popover } from '../../components/Popover'
import { useProjectContext } from './ProjectContext'
import { Toasts } from './Toasts'
import { UserMenu } from '../auth/UserMenu'
import { useComments, useRateProposals, useShareLinks } from '../../api/sharing'

interface NavItem {
  to: string
  label: string
  /** Small count, only where there is something to act on. */
  count?: number
  end?: boolean
}

function useNav(): { main: NavItem[]; settings: NavItem } {
  const { projectId, estimate } = useProjectContext()
  const base = `/projects/${encodeURIComponent(projectId)}`
  const unpriced = estimate?.unpriced.length ?? 0
  // Review appears only once there is something to review or a link to review through.
  const proposals = useRateProposals(projectId).data
  const comments = useComments(projectId).data
  const links = useShareLinks(projectId).data
  const pending = proposals?.filter((p) => p.status === 'pending').length ?? 0
  const showReview = (proposals?.length ?? 0) > 0 || (comments?.length ?? 0) > 0 || (links?.length ?? 0) > 0
  const main: NavItem[] = [
    { to: base, label: 'Overview', end: true },
    { to: `${base}/breakdown`, label: 'Breakdown' },
    { to: `${base}/options`, label: 'Options' },
    { to: `${base}/systems`, label: 'Structure' },
    { to: `${base}/changes`, label: 'Changes' },
    { to: `${base}/library`, label: 'Library', count: unpriced || undefined },
    { to: `${base}/reports`, label: 'Reports' },
  ]
  if (showReview) main.push({ to: `${base}/review`, label: 'Review', count: pending || undefined })
  return { main, settings: { to: `${base}/settings`, label: 'Settings' } }
}

function RailLink({ item }: { item: NavItem }) {
  const { pathname } = useLocation()
  // Old Rates / Unpriced URLs redirect, but keep Library lit while they do.
  const libraryAlias = item.label === 'Library' && /\/(rates|unpriced)$/.test(pathname)
  return (
    <NavLink
      to={item.to}
      end={item.end}
      className={({ isActive }) =>
        `flex h-8 items-center gap-2 rounded-[6px] px-2.5 text-[14px] transition-colors ${
          isActive || libraryAlias ? 'bg-sheet-2 text-ink' : 'text-muted hover:text-ink'
        }`
      }
    >
      <span className="min-w-0 flex-1 truncate">{item.label}</span>
      {item.count != null && (
        <span className="num text-[12px] text-muted" aria-label={`${item.count} to review`}>
          {item.count}
        </span>
      )}
    </NavLink>
  )
}

function ProjectSwitcher() {
  const { project, projectId } = useProjectContext()
  const projects = useProjects()
  const name = project.data?.name ?? 'Loading…'
  return (
    <Popover
      label="Switch project"
      align="start"
      triggerClassName="inline-flex h-8 max-w-[280px] min-w-0 items-center gap-1.5 rounded-[6px] px-2 text-[14px] text-ink transition-colors hover:bg-sheet-2"
      trigger={
        <>
          <span className="truncate">{name}</span>
          <ChevronDown size={14} strokeWidth={1.6} className="shrink-0 text-muted" aria-hidden="true" />
        </>
      }
      panelClassName="w-[280px] p-1.5"
    >
      {(close) => (
        <div>
          <ul>
            {(projects.data ?? []).map((p) => (
              <li key={p.id}>
                <Link to={`/projects/${p.id}`} onClick={close} className="flex items-center gap-2.5 rounded-[6px] px-2.5 py-2 hover:bg-sheet-2">
                  <span className="min-w-0 flex-1">
                    <span className="block truncate text-[13.5px] text-ink">{p.name}</span>
                    <span className="num block text-[12px] text-muted">
                      {formatMoneyCompact(p.totalCost)} · {p.connector.connected ? `${hostOf(p.connector)} connected` : 'Not connected'}
                    </span>
                  </span>
                  {p.id.toLowerCase() === projectId.toLowerCase() && <Check size={15} strokeWidth={1.6} className="text-ink" aria-label="Current" />}
                </Link>
              </li>
            ))}
            {projects.isLoading && <li className="px-2.5 py-2 text-[12px] text-muted">Loading projects…</li>}
          </ul>
          <div className="mt-1 border-t border-rule pt-1">
            <Link to="/" onClick={close} className="block rounded-[6px] px-2.5 py-2 text-[13px] text-muted hover:bg-sheet-2 hover:text-ink">
              All projects
            </Link>
            <Link to="/projects/new" onClick={close} className="block rounded-[6px] px-2.5 py-2 text-[13px] text-muted hover:bg-sheet-2 hover:text-ink">
              New project
            </Link>
          </div>
        </div>
      )}
    </Popover>
  )
}

function Rail({ onNavigate }: { onNavigate?: () => void }) {
  const nav = useNav()
  const { estimate, project } = useProjectContext()
  const sample = estimate?.isSampleData ?? project.data?.costLibrary.isSample
  const library = estimate?.libraryName ?? project.data?.costLibrary.name
  return (
    <nav aria-label="Project" className="flex h-full flex-col px-4 pt-5 pb-5" onClick={(e) => (e.target as HTMLElement).closest('a') && onNavigate?.()}>
      <Link to="/" className="flex h-8 items-center px-2.5 text-[15px] tracking-[-0.01em] text-ink" aria-label="CostLive home">
        CostLive
      </Link>
      <div className="mt-8 flex flex-1 flex-col gap-0.5 overflow-y-auto">
        {nav.main.map((item) => (
          <RailLink key={item.to} item={item} />
        ))}
      </div>
      <div className="flex flex-col gap-4">
        <RailLink item={nav.settings} />
        {sample && (
          <p className="px-2.5 text-[12px] text-muted" title={`${library ?? 'Sample library'}${estimate?.costIndexDate ? ` · index ${estimate.costIndexDate}` : ''}. Illustrative rates, not a licensed cost database.`}>
            Sample rates
          </p>
        )}
      </div>
    </nav>
  )
}

export { ThemeToggle } from '../../components/ThemeToggle'

/** Only the project switcher, the connection dot and the account menu. */
function TopBar({ onMenu }: { onMenu: () => void }) {
  const { connector, live, now, estimate } = useProjectContext()
  return (
    <header className="no-print sticky top-0 z-30 bg-paper/95 backdrop-blur-sm">
      <div className="flex h-14 items-center gap-3 px-4 sm:px-6 lg:px-10">
        <button
          type="button"
          onClick={onMenu}
          aria-label="Open navigation"
          className="-ml-1 inline-flex size-8 items-center justify-center rounded-[6px] text-ink-2 hover:bg-sheet-2 lg:hidden"
        >
          <Menu size={18} strokeWidth={1.5} aria-hidden="true" />
        </button>
        <div className="-ml-2 min-w-0">
          <ProjectSwitcher />
        </div>
        <StatusPill connector={connector} hubState={live.hubState} now={now} lastActivityAt={estimate?.lastChange?.at ?? estimate?.computedAt} />
        <div className="ml-auto flex shrink-0 items-center">
          <UserMenu />
        </div>
      </div>
    </header>
  )
}

/** Sidebar (220 px from 1024 px, a drawer below) + quiet top bar + page. */
export function AppShell({ children }: { children?: ReactNode }) {
  const [drawer, setDrawer] = useState(false)
  const location = useLocation()
  const { toasts, dismiss, project } = useProjectContext()

  useEffect(() => setDrawer(false), [location.pathname])
  useEffect(() => {
    const name = project.data?.name
    document.title = name ? `${name} · CostLive` : 'CostLive'
  }, [project.data?.name])

  return (
    <div className="min-h-screen bg-paper lg:grid lg:grid-cols-[220px_minmax(0,1fr)]">
      <a href="#main" className="sr-only focus:not-sr-only focus:fixed focus:top-2 focus:left-2 focus:z-[70] focus:rounded-[6px] focus:bg-sheet focus:px-3 focus:py-2">
        Skip to content
      </a>
      <aside className="no-print sticky top-0 hidden h-screen border-r border-rule bg-paper lg:block">
        <Rail />
      </aside>
      {drawer && (
        <div className="fixed inset-0 z-50 lg:hidden" role="dialog" aria-modal="true" aria-label="Navigation">
          <div className="absolute inset-0 bg-[var(--overlay)]" onClick={() => setDrawer(false)} aria-hidden="true" />
          <div className="animate-drawer-in relative h-full w-[260px] bg-paper shadow-pop">
            <button
              type="button"
              onClick={() => setDrawer(false)}
              aria-label="Close navigation"
              className="absolute top-5 right-3 z-10 inline-flex size-8 items-center justify-center rounded-[6px] text-muted hover:bg-sheet-2"
            >
              <X size={17} strokeWidth={1.5} aria-hidden="true" />
            </button>
            <Rail onNavigate={() => setDrawer(false)} />
          </div>
        </div>
      )}
      <div className="min-w-0">
        <TopBar onMenu={() => setDrawer(true)} />
        <main id="main" className="mx-auto w-full max-w-[1200px] px-4 pt-8 pb-20 sm:px-6 lg:px-10">
          {children ?? <Outlet />}
        </main>
      </div>
      <Toasts toasts={toasts} onDismiss={dismiss} />
    </div>
  )
}
