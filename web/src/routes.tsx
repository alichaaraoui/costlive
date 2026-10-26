import type { RouteObject } from 'react-router'
import { ProjectList } from './features/projects/ProjectList'
import { ProjectDashboardPage } from './features/dashboard/ProjectDashboardPage'
import { EmptyState } from './components/EmptyState'

function NotFound() {
  return (
    <main className="mx-auto max-w-[640px] px-4 py-16">
      <EmptyState title="Page not found">
        <a className="text-accent hover:underline" href="/">
          Back to projects
        </a>
      </EmptyState>
    </main>
  )
}

/** Two routes (spec 05 §3). `?embed=revit` on the project route switches to the compact layout. */
export const routes: RouteObject[] = [
  { path: '/', element: <ProjectList /> },
  { path: '/projects/:id', element: <ProjectDashboardPage /> },
  { path: '*', element: <NotFound /> },
]
