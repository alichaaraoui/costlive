import { useEffect } from 'react'
import { Outlet, useParams, useSearchParams } from 'react-router'
import { EmbeddedDashboard } from '../dashboard/EmbeddedDashboard'
import { AppShell } from './AppShell'
import { ProjectProvider } from './ProjectContext'

/** `/projects/:id/*`: one live connection per project; `?embed=revit` switches to the dock layout. */
export function ProjectRoute() {
  const { id = '' } = useParams()
  const [params] = useSearchParams()
  const embed = params.get('embed') === 'revit'

  useEffect(() => {
    document.documentElement.dataset.embed = embed ? 'revit' : ''
  }, [embed])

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
