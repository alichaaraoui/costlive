import { useEffect } from 'react'
import { Outlet, useParams, useSearchParams } from 'react-router'
import { EmbeddedDashboard } from '../dashboard/EmbeddedDashboard'
import { AppShell } from './AppShell'
import { ProjectProvider } from './ProjectContext'

/** `/projects/:id/*`: one live connection per project; `?embed=revit` or `?embed=rhino` switches to the dock layout. */
export function ProjectRoute() {
  const { id = '' } = useParams()
  const [params] = useSearchParams()
  const host = params.get('embed')
  const embed = host === 'revit' || host === 'rhino'

  useEffect(() => {
    document.documentElement.dataset.embed = embed ? (host ?? '') : ''
  }, [embed, host])

  return (
    <ProjectProvider key={id} projectId={id} embed={embed}>
      {embed ? (
        <EmbeddedDashboard />
      ) : (
        <AppShell>
          <Outlet />
        </AppShell>
      )}
    </ProjectProvider>
  )
}
