import { lazy, Suspense, type ComponentType } from 'react'
import { Navigate, type RouteObject } from 'react-router'
import { ProjectList } from './features/projects/ProjectList'
import { ProjectRoute } from './features/shell/ProjectRoute'
import { OverviewPage } from './features/overview/OverviewPage'
import { EmptyState } from './components/EmptyState'
import { DashboardSkeleton } from './features/dashboard/DashboardStates'
import { DEMO_PROJECT_ID } from './lib/demoFlag'

function page<K extends string>(load: () => Promise<Record<K, ComponentType>>, name: K) {
  const C: ComponentType = lazy(() => load().then((m) => ({ default: m[name] as ComponentType })))
  return (
    <Suspense fallback={<DashboardSkeleton />}>
      <C />
    </Suspense>
  )
}

function NotFound() {
  return (
    <main className="mx-auto max-w-[640px] px-4 py-16">
      <EmptyState title="Page not found">
        <a className="text-accent-ink hover:underline" href="/">
          Back to projects
        </a>
      </EmptyState>
    </main>
  )
}

/** Spec 05 §3. `?embed=revit` on a project route switches to the compact Revit layout. */
export const routes: RouteObject[] = [
  { path: '/', element: <ProjectList /> },
  { path: '/demo', element: <Navigate to={`/projects/${DEMO_PROJECT_ID}`} replace /> },
  {
    path: '/projects/:id',
    element: <ProjectRoute />,
    children: [
      { index: true, element: <OverviewPage /> },
      { path: 'breakdown', element: page(() => import('./features/breakdown/BreakdownPage'), 'BreakdownPage') },
      { path: 'options', element: page(() => import('./features/options/OptionsPage'), 'OptionsPage') },
      { path: 'changes', element: page(() => import('./features/changes/ChangesPage'), 'ChangesPage') },
      { path: 'unpriced', element: page(() => import('./features/unpriced/UnpricedPage'), 'UnpricedPage') },
      { path: 'rates', element: page(() => import('./features/rates/RatesPage'), 'RatesPage') },
      { path: 'reports', element: page(() => import('./features/reports/ReportsPage'), 'ReportsPage') },
      { path: 'settings', element: page(() => import('./features/settings/SettingsPage'), 'SettingsPage') },
      { path: '*', element: <NotFound /> },
    ],
  },
  { path: '*', element: <NotFound /> },
]
