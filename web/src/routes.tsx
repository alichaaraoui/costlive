import { lazy, Suspense, type ComponentType } from 'react'
import { Navigate, type RouteObject } from 'react-router'
import { ProjectList } from './features/projects/ProjectList'
import { ProjectRoute } from './features/shell/ProjectRoute'
import { OverviewPage } from './features/overview/OverviewPage'
import { EmptyState } from './components/EmptyState'
import { DashboardSkeleton } from './features/dashboard/DashboardStates'
import { DEMO_PROJECT_ID } from './lib/demoFlag'
import { AuthCallbackPage, InvitePage, RequireAuth } from './features/auth/AuthPages'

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
        <a className="text-ink underline decoration-rule-strong underline-offset-4 hover:decoration-ink" href="/">
          Back to projects
        </a>
      </EmptyState>
    </main>
  )
}

/** Spec 05 §3. `?embed=revit` on a project route switches to the compact Revit layout. */
export const routes: RouteObject[] = [
  // M11 (spec 05 §4a): public screens.
  { path: '/sign-in', element: page(() => import('./features/auth/SignInPage'), 'SignInPage') },
  { path: '/auth/callback', element: <AuthCallbackPage /> },
  { path: '/invite/:token', element: <InvitePage /> },
  { path: '/share/:token', element: page(() => import('./features/shared/SharedView'), 'SharedView') },
  { path: '/demo', element: <Navigate to={`/projects/${DEMO_PROJECT_ID}`} replace /> },
  {
    // Everything else needs a signed-in member (demo mode skips the check).
    element: <RequireAuth />,
    children: [
      { path: '/', element: <ProjectList /> },
      { path: '/projects/new', element: page(() => import('./features/projects/NewProjectPage'), 'NewProjectPage') },
      {
        path: '/projects/:id',
        element: <ProjectRoute />,
        children: [
          { index: true, element: <OverviewPage /> },
          { path: 'breakdown', element: page(() => import('./features/breakdown/BreakdownPage'), 'BreakdownPage') },
          { path: 'options', element: page(() => import('./features/options/OptionsPage'), 'OptionsPage') },
          { path: 'systems', element: page(() => import('./features/systems/SystemsPage'), 'SystemsPage') },
          { path: 'changes', element: page(() => import('./features/changes/ChangesPage'), 'ChangesPage') },
          { path: 'library', element: page(() => import('./features/library/LibraryPage'), 'LibraryPage') },
          // v2 routes: Rates and Unpriced are tabs of Library now.
          { path: 'unpriced', element: <Navigate to="../library?tab=mapping" relative="path" replace /> },
          { path: 'rates', element: <Navigate to="../library?tab=rates" relative="path" replace /> },
          { path: 'reports', element: page(() => import('./features/reports/ReportsPage'), 'ReportsPage') },
          { path: 'review', element: page(() => import('./features/review/ReviewPage'), 'ReviewPage') },
          { path: 'settings', element: page(() => import('./features/settings/SettingsPage'), 'SettingsPage') },
          { path: '*', element: <NotFound /> },
        ],
      },
    ],
  },
  { path: '*', element: <NotFound /> },
]
