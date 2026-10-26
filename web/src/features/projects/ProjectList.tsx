import { Link, Navigate, useSearchParams } from 'react-router'
import { useProjects } from '../../api/queries'
import { formatMoney, formatMoneyCompact, formatPerSf } from '../../lib/format'
import { useNow } from '../../lib/useNow'
import { StatusPill } from '../../components/StatusPill'
import { EmptyState, ErrorState } from '../../components/EmptyState'
import { Skeleton } from '../../components/Skeleton'
import { ChevronIcon, LogoMark } from '../../components/Icons'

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
    <>
      <header className="border-b border-border bg-bg">
        <div className="mx-auto flex h-14 max-w-[960px] items-center gap-2 px-4 sm:px-6">
          <LogoMark />
          <span className="text-[13px] font-semibold text-text">CostLive</span>
        </div>
      </header>
      <main className="mx-auto max-w-[960px] px-4 py-8 sm:px-6">
        <h1 className="text-xl font-semibold tracking-[-0.01em] text-text">Projects</h1>
        <p className="mt-1 text-[13px] text-muted">Live estimates from your Revit models.</p>

        <div className="mt-6 overflow-hidden rounded-xl border border-border bg-surface shadow-card">
          {projects.isError ? (
            <ErrorState title="Couldn’t load projects" message={projects.error.message} onRetry={() => void projects.refetch()} />
          ) : projects.isLoading ? (
            <ul aria-busy="true">
              {[0, 1, 2].map((i) => (
                <li key={i} className="flex items-center gap-4 border-b border-border px-5 py-4 last:border-0">
                  <Skeleton className="h-4 w-48" />
                  <Skeleton className="ml-auto h-4 w-24" />
                </li>
              ))}
            </ul>
          ) : !projects.data || projects.data.length === 0 ? (
            <EmptyState title="No projects yet">Create a project through the API, then connect a model from Revit.</EmptyState>
          ) : (
            <ul>
              {projects.data.map((p) => (
                <li key={p.id} className="border-b border-border last:border-0">
                  <Link
                    to={`/projects/${p.id}`}
                    className="grid grid-cols-[1fr_auto] items-center gap-x-4 gap-y-2 px-5 py-4 hover:bg-surface-2 md:grid-cols-[minmax(0,1fr)_120px_100px_minmax(0,260px)_16px]"
                  >
                    <span className="min-w-0">
                      <span className="block truncate text-[14px] font-medium text-text">{p.name}</span>
                      {p.buildingType && <span className="block text-xs text-muted capitalize">{p.buildingType}</span>}
                    </span>
                    <span className="text-right text-[14px] font-semibold text-text tabular-nums" title={formatMoney(p.totalCost)}>
                      {formatMoneyCompact(p.totalCost)}
                    </span>
                    <span className="hidden text-right text-[13px] text-text-2 tabular-nums md:block">
                      {formatPerSf(p.costPerSf)}
                      <span className="text-muted">/SF</span>
                    </span>
                    <span className="col-span-2 min-w-0 md:col-span-1">
                      <StatusPill connector={p.connector} hubState="live" now={now} />
                    </span>
                    <ChevronIcon className="hidden text-muted md:block" />
                  </Link>
                </li>
              ))}
            </ul>
          )}
        </div>
      </main>
    </>
  )
}
