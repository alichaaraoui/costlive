import { useEffect, useState, type ReactNode } from 'react'
import { Link, NavLink, Outlet, useLocation } from 'react-router'
import {
  BookOpen,
  Check,
  ChevronsUpDown,
  Columns3,
  FileText,
  History,
  LayoutGrid,
  ListTree,
  Menu,
  MessagesSquare,
  Moon,
  PuzzleIcon,
  Settings2,
  Sun,
  X,
} from 'lucide-react'
import { useProjects } from '../../api/queries'
import { budgetView } from '../../lib/budget'
import { useTheme } from '../../lib/theme'
import { formatMoneyCompact } from '../../lib/format'
import { LogoMark } from '../../components/Icons'
import { StatusPill } from '../../components/StatusPill'
import { StatusChip } from '../../components/ui'
import { SampleBadge } from '../../components/SampleBadge'
import { Popover } from '../../components/Popover'
import { useProjectContext } from './ProjectContext'
import { HeatmapControl } from './HeatmapControl'
import { Toasts } from './Toasts'
import { UserMenu } from '../auth/UserMenu'
import { useRateProposals } from '../../api/sharing'

interface NavItem {
  to: string
  label: string
  icon: typeof LayoutGrid
  badge?: number
}

function useNav(): { group: string; items: NavItem[] }[] {
  const { projectId, estimate } = useProjectContext()
  const base = `/projects/${encodeURIComponent(projectId)}`
  const unpriced = estimate?.unpriced.length ?? 0
  const options = estimate?.optionSets?.length ?? 0
  // M11: contractor rate proposals waiting for a decision (spec 05 §4 Review).
  const pending = useRateProposals(projectId).data?.filter((p) => p.status === 'pending').length ?? 0
  return [
    {
      group: 'Estimate',
      items: [
        { to: base, label: 'Overview', icon: LayoutGrid },
        { to: `${base}/breakdown`, label: 'Breakdown', icon: ListTree },
        { to: `${base}/options`, label: 'Options', icon: Columns3, badge: options || undefined },
        { to: `${base}/changes`, label: 'Changes', icon: History },
      ],
    },
    { group: 'Model', items: [{ to: `${base}/unpriced`, label: 'Unpriced', icon: PuzzleIcon, badge: unpriced || undefined }] },
    {
      group: 'Library',
      items: [
        { to: `${base}/rates`, label: 'Rates', icon: BookOpen },
        { to: `${base}/reports`, label: 'Reports', icon: FileText },
      ],
    },
    { group: 'Contractor', items: [{ to: `${base}/review`, label: 'Review', icon: MessagesSquare, badge: pending || undefined }] },
  ]
}

function RailLink({ item, collapsed, end = false }: { item: NavItem; collapsed: boolean; end?: boolean }) {
  const Icon = item.icon
  return (
    <NavLink
      to={item.to}
      end={end}
      title={collapsed ? item.label : undefined}
      className={({ isActive }) =>
        `group relative flex h-9 items-center gap-3 rounded-[7px] text-[13.5px] transition-colors ${collapsed ? 'justify-center px-0' : 'px-3'} ${
          isActive ? 'bg-sheet font-medium text-ink shadow-[0_0_0_1px_var(--rule)]' : 'text-ink-2 hover:bg-sheet-2 hover:text-ink'
        }`
      }
    >
      {({ isActive }) => (
        <>
          <Icon size={17} strokeWidth={isActive ? 1.9 : 1.6} className={isActive ? 'text-accent-ink' : 'text-muted group-hover:text-ink-2'} aria-hidden="true" />
          <span className={collapsed ? 'sr-only' : 'min-w-0 flex-1 truncate'}>{item.label}</span>
          {item.badge != null &&
            (collapsed ? (
              <span className="absolute top-1.5 right-2 size-1.5 rounded-full bg-near-fill" aria-label={`${item.badge}`} />
            ) : (
              <span className="num rounded-full bg-sheet-3 px-1.5 text-[11px] leading-[18px] font-medium text-ink-2">{item.badge}</span>
            ))}
        </>
      )}
    </NavLink>
  )
}

function ProjectSwitcher({ collapsed }: { collapsed: boolean }) {
  const { project, projectId } = useProjectContext()
  const projects = useProjects()
  const name = project.data?.name ?? 'Loading…'
  return (
    <Popover
      label="Switch project"
      align="start"
      triggerClassName={`flex w-full items-center gap-2.5 rounded-[8px] border border-rule bg-sheet text-left transition-colors hover:border-rule-strong ${collapsed ? 'h-10 justify-center' : 'h-12 px-2.5'}`}
      trigger={
        <>
          <span
            aria-hidden="true"
            className="display flex size-7 shrink-0 items-center justify-center rounded-[6px] bg-sheet-3 text-[12px] font-semibold text-ink-2"
          >
            {name.slice(0, 1)}
          </span>
          {!collapsed && (
            <>
              <span className="min-w-0 flex-1">
                <span className="block truncate text-[13px] font-semibold text-ink">{name}</span>
                <span className="block truncate text-[11.5px] text-muted">{project.data?.buildingType ?? 'Project'}</span>
              </span>
              <ChevronsUpDown size={14} className="shrink-0 text-muted" aria-hidden="true" />
            </>
          )}
        </>
      }
      panelClassName="w-[280px] p-1.5"
    >
      {(close) => (
        <div>
          <p className="eyebrow px-2.5 pt-2 pb-1.5">Projects</p>
          <ul>
            {(projects.data ?? []).map((p) => (
              <li key={p.id}>
                <Link
                  to={`/projects/${p.id}`}
                  onClick={close}
                  className="flex items-center gap-2.5 rounded-[6px] px-2.5 py-2 hover:bg-sheet-2"
                >
                  <span className="min-w-0 flex-1">
                    <span className="block truncate text-[13px] font-medium text-ink">{p.name}</span>
                    <span className="num block text-[11.5px] text-muted">
                      {formatMoneyCompact(p.totalCost)} · {p.connector.connected ? 'Revit connected' : 'Not connected'}
                    </span>
                  </span>
                  {p.id.toLowerCase() === projectId.toLowerCase() && <Check size={15} className="text-accent-ink" aria-label="Current" />}
                </Link>
              </li>
            ))}
            {projects.isLoading && <li className="px-2.5 py-2 text-[12px] text-muted">Loading projects…</li>}
          </ul>
          <div className="mt-1 border-t border-rule pt-1">
            <Link to="/" onClick={close} className="block rounded-[6px] px-2.5 py-2 text-[12.5px] text-ink-2 hover:bg-sheet-2">
              All projects
            </Link>
          </div>
        </div>
      )}
    </Popover>
  )
}

function Rail({ collapsed, onNavigate }: { collapsed: boolean; onNavigate?: () => void }) {
  const nav = useNav()
  const { projectId, estimate, project } = useProjectContext()
  const base = `/projects/${encodeURIComponent(projectId)}`
  return (
    <nav aria-label="Project" className="flex h-full flex-col gap-5 px-3 pt-4 pb-4" onClick={(e) => (e.target as HTMLElement).closest('a') && onNavigate?.()}>
      <Link to="/" className={`flex h-8 items-center gap-2.5 rounded-[6px] ${collapsed ? 'justify-center' : 'px-1.5'}`} aria-label="CostLive home">
        <LogoMark size={24} />
        {!collapsed && <span className="display text-[15px] font-semibold tracking-[-0.01em] text-ink">CostLive</span>}
      </Link>
      <ProjectSwitcher collapsed={collapsed} />
      <div className="flex flex-1 flex-col gap-5 overflow-y-auto">
        {nav.map((g) => (
          <div key={g.group}>
            {!collapsed && <p className="eyebrow mb-1.5 px-3 text-[10.5px]">{g.group}</p>}
            {collapsed && <div className="mx-auto mb-2 h-px w-6 bg-rule" aria-hidden="true" />}
            <div className="flex flex-col gap-0.5">
              {g.items.map((item, i) => (
                <RailLink key={item.to} item={item} collapsed={collapsed} end={g.group === 'Estimate' && i === 0} />
              ))}
            </div>
          </div>
        ))}
      </div>
      <div className="flex flex-col gap-3">
        <RailLink item={{ to: `${base}/settings`, label: 'Settings', icon: Settings2 }} collapsed={collapsed} />
        {!collapsed && (estimate?.libraryName || project.data) && (
          <div className="border-t border-rule px-3 pt-3 text-[11.5px] leading-snug text-muted">
            <div className="truncate">{estimate?.libraryName ?? project.data?.costLibrary.name}</div>
            <div className="mt-1.5 flex items-center gap-2">
              {(estimate?.isSampleData ?? project.data?.costLibrary.isSample) && <SampleBadge compact />}
              {estimate?.costIndexDate && <span className="num">Index {estimate.costIndexDate}</span>}
            </div>
          </div>
        )}
      </div>
    </nav>
  )
}

export function ThemeToggle() {
  const { resolved, toggle } = useTheme()
  const dark = resolved === 'dark'
  return (
    <button
      type="button"
      onClick={toggle}
      aria-label={dark ? 'Switch to light theme' : 'Switch to dark theme'}
      title={dark ? 'Light theme' : 'Dark theme'}
      className="inline-flex size-8 shrink-0 items-center justify-center rounded-[7px] border border-rule bg-sheet text-ink-2 transition-colors hover:border-rule-strong hover:text-ink"
    >
      {dark ? <Sun size={15} strokeWidth={1.7} aria-hidden="true" /> : <Moon size={15} strokeWidth={1.7} aria-hidden="true" />}
    </button>
  )
}

function TopBar({ onMenu }: { onMenu: () => void }) {
  const { connector, live, now, estimate, project, isDemo } = useProjectContext()
  const budget = estimate ? budgetView(estimate) : null
  return (
    <header className="no-print sticky top-0 z-30 border-b border-rule bg-paper/90 backdrop-blur-md">
      <div className="flex h-14 items-center gap-3 px-4 sm:px-6 lg:px-8">
        <button
          type="button"
          onClick={onMenu}
          aria-label="Open navigation"
          className="-ml-1 inline-flex size-8 items-center justify-center rounded-[7px] text-ink-2 hover:bg-sheet-2 md:hidden"
        >
          <Menu size={18} aria-hidden="true" />
        </button>
        <div className="flex min-w-0 items-baseline gap-2 md:hidden">
          <span className="truncate text-[14px] font-semibold text-ink">{project.data?.name ?? 'CostLive'}</span>
        </div>
        <StatusPill
          connector={connector}
          hubState={live.hubState}
          now={now}
          lastActivityAt={estimate?.lastChange?.at ?? estimate?.computedAt}
          compact
        />
        <div className="ml-auto flex shrink-0 items-center gap-2">
          {isDemo && (
            <span className="hidden h-[22px] items-center rounded-full bg-accent-wash px-2 text-[11px] font-semibold tracking-[0.06em] text-accent-ink uppercase sm:inline-flex" title="Running on fixtures with a simulated Revit feed">
              Demo
            </span>
          )}
          {budget && budget.status !== 'None' && (
            <span className="hidden sm:inline-flex">
              <StatusChip status={budget.status} label={budget.chip} />
            </span>
          )}
          <HeatmapControl />
          <ThemeToggle />
          <UserMenu />
        </div>
      </div>
    </header>
  )
}

/** Left rail (232px ≥ 1024, icons-only 68px from 768, drawer below) + top bar + page. */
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
    <div className="min-h-screen bg-paper md:grid md:grid-cols-[68px_minmax(0,1fr)] lg:grid-cols-[232px_minmax(0,1fr)]">
      <a href="#main" className="sr-only focus:not-sr-only focus:fixed focus:top-2 focus:left-2 focus:z-[70] focus:rounded-[6px] focus:bg-sheet focus:px-3 focus:py-2">
        Skip to content
      </a>
      <aside className="no-print sticky top-0 hidden h-screen border-r border-rule bg-paper md:block">
        <div className="hidden h-full lg:block">
          <Rail collapsed={false} />
        </div>
        <div className="h-full lg:hidden">
          <Rail collapsed />
        </div>
      </aside>
      {drawer && (
        <div className="fixed inset-0 z-50 md:hidden" role="dialog" aria-modal="true" aria-label="Navigation">
          <div className="absolute inset-0 bg-[var(--overlay)]" onClick={() => setDrawer(false)} aria-hidden="true" />
          <div className="animate-drawer-in relative h-full w-[272px] border-r border-rule bg-paper">
            <button
              type="button"
              onClick={() => setDrawer(false)}
              aria-label="Close navigation"
              className="absolute top-4 right-3 z-10 inline-flex size-8 items-center justify-center rounded-[7px] text-muted hover:bg-sheet-2"
            >
              <X size={17} aria-hidden="true" />
            </button>
            <Rail collapsed={false} onNavigate={() => setDrawer(false)} />
          </div>
        </div>
      )}
      <div className="min-w-0">
        <TopBar onMenu={() => setDrawer(true)} />
        <main id="main" className="mx-auto w-full max-w-[1280px] px-4 pt-7 pb-16 sm:px-6 lg:px-8">
          {children ?? <Outlet />}
        </main>
      </div>
      <Toasts toasts={toasts} onDismiss={dismiss} />
    </div>
  )
}
