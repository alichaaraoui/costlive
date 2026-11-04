import { Link, Navigate, useSearchParams } from 'react-router'
import { ChevronRight } from 'lucide-react'
import { useProjects } from '../../api/queries'
import { formatMoney, formatMoneyCompact, formatPerSf, formatRelativeTime } from '../../lib/format'
import { useNow } from '../../lib/useNow'
import { StatusPill } from '../../components/StatusPill'
import { EmptyState, ErrorState } from '../../components/EmptyState'
import { Skeleton } from '../../components/Skeleton'
import { LogoMark } from '../../components/Icons'
import { ThemeToggle } from '../shell/AppShell'
import { UserMenu } from '../auth/UserMenu'

/** `/`: project list (name, total, $/SF, connector status). With one project, redirect to it. */
export function ProjectList() {
  const projects = useProjects()
  const [params] = useSearchParams()
  const now = useNow(5000)

  if (projects.data?.length === 1) {
    const qs = params.toString()
    return <Navigate to={`/projects/${projects.data[0]!.id}${qs ? `?${qs}` : ''}`} replace />
  }

  return (
    <div className="min-h-screen bg-paper">
      <header className="border-b border-rule">
        <div className="mx-auto flex h-14 max-w-[1040px] items-center gap-2.5 px-4 sm:px-6">
          <LogoMark size={24} />
          <span className="display text-[15px] font-semibold text-ink">CostLive</span>
          <span className="ml-auto flex items-center gap-2">
            <ThemeToggle />
            <UserMenu />
          </span>
        </div>
      </header>
      <main className="mx-auto max-w-[1040px] px-4 py-10 sm:px-6">
        <p className="eyebrow">Workspace</p>
        <h1 className="display mt-2 text-[28px] font-semibold text-ink">Projects</h1>
        <p className="mt-1.5 text-[14px] text-muted">Live estimates from your Revit models.</p>

        <div className="mt-7 overflow-hidden rounded-[10px] border border-rule bg-sheet">
          {projects.isError ? (
            <ErrorState title="Couldn’t load projects" message={projects.error.message} onRetry={() => void projects.refetch()} />
          ) : projects.isLoading ? (
            <ul aria-busy="true">
              {[0, 1, 2].map((i) => (
                <li key={i} className="flex items-center gap-4 border-b border-rule px-6 py-5 last:border-0">
                  <Skeleton className="h-4 w-48" />
                  <Skeleton className="ml-auto h-4 w-24" />
                </li>
              ))}
            </ul>
          ) : !projects.data || projects.data.length === 0 ? (
            <EmptyState title="No projects yet">
              Create a project through the API, then connect a model from Revit. Or{' '}
              <a href="/demo?demo=1" className="font-medium text-accent-ink hover:underline">
                open the demo
              </a>
              .
            </EmptyState>
          ) : (
            <>
              <div className="eyebrow hidden grid-cols-[minmax(0,1fr)_120px_100px_minmax(0,280px)_16px] gap-x-5 border-b border-rule px-6 py-2.5 text-[10.5px] md:grid">
                <span>Project</span>
                <span className="text-right">Estimate</span>
                <span className="text-right">Per SF</span>
                <span>Revit</span>
                <span />
              </div>
              <ul>
                {projects.data.map((p) => (
                  <li key={p.id} className="border-b border-rule last:border-0">
                    <Link
                      to={`/projects/${p.id}`}
                      className="group grid grid-cols-[1fr_auto] items-center gap-x-5 gap-y-2 px-6 py-4 hover:bg-sheet-2 md:grid-cols-[minmax(0,1fr)_120px_100px_minmax(0,280px)_16px]"
                    >
                      <span className="min-w-0">
                        <span className="block truncate text-[14px] font-medium text-ink">{p.name}</span>
                        <span className="block text-[12px] text-muted">
                          {p.buildingType ?? 'Project'} · updated {formatRelativeTime(p.updatedAt, now)}
                        </span>
                      </span>
                      <span className="num text-right text-[15px] font-medium text-ink" title={formatMoney(p.totalCost)}>
                        {formatMoneyCompact(p.totalCost)}
                      </span>
                      <span className="num hidden text-right text-[13px] text-ink-2 md:block">{formatPerSf(p.costPerSf)}</span>
                      <span className="col-span-2 min-w-0 md:col-span-1">
                        <StatusPill connector={p.connector} hubState="live" now={now} />
                      </span>
                      <ChevronRight size={16} className="hidden text-faint group-hover:text-ink md:block" aria-hidden="true" />
                    </Link>
                  </li>
                ))}
              </ul>
            </>
          )}
        </div>
      </main>
    </div>
  )
}
