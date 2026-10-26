import { useEffect, useState } from 'react'
import { useParams, useSearchParams } from 'react-router'
import { useProject, useTimeline } from '../../api/queries'
import { useLiveEstimate } from '../../live/useLiveEstimate'
import { useNow } from '../../lib/useNow'
import { SettingsDrawer } from '../settings/SettingsDrawer'
import { DashboardView } from './DashboardView'
import { EmbeddedDashboard } from './EmbeddedDashboard'
import { TopBar } from './TopBar'

export function ProjectDashboardPage() {
  const { id = '' } = useParams()
  const [params] = useSearchParams()
  const embed = params.get('embed') === 'revit'

  const project = useProject(id)
  const live = useLiveEstimate(id)
  const timeline = useTimeline(id, !embed)
  const now = useNow(1000)
  const [settingsOpen, setSettingsOpen] = useState(false)

  const connector = live.connector ?? project.data?.connector ?? null
  const estimate = live.estimate
  const name = project.data?.name

  useEffect(() => {
    document.title = name ? `${name} · CostLive` : 'CostLive'
  }, [name])

  useEffect(() => {
    document.documentElement.dataset.embed = embed ? 'revit' : ''
  }, [embed])

  if (embed) {
    return (
      <EmbeddedDashboard
        projectId={id}
        projectName={name}
        estimate={estimate}
        connector={connector}
        hubState={live.hubState}
        liveError={live.error}
        onRetryLive={live.retry}
        canSelect={live.canSelect}
        onSelect={live.selectInRevit}
        now={now}
      />
    )
  }

  return (
    <>
      <TopBar
        projectName={name}
        buildingType={project.data?.buildingType}
        connector={connector}
        hubState={live.hubState}
        now={now}
        lastActivityAt={estimate?.lastChange?.at ?? estimate?.computedAt}
        isSampleData={estimate?.isSampleData ?? project.data?.costLibrary.isSample ?? false}
        onOpenSettings={project.data ? () => setSettingsOpen(true) : undefined}
      />
      <DashboardView
        projectId={id}
        project={project.data}
        projectError={project.error}
        onRetryProject={() => void project.refetch()}
        estimate={estimate}
        connector={connector}
        hubState={live.hubState}
        liveError={live.error}
        onRetryLive={live.retry}
        feed={live.feed}
        timeline={timeline.data}
        timelineLoading={timeline.isLoading}
        timelineError={timeline.error}
        onRetryTimeline={() => void timeline.refetch()}
        canSelect={live.canSelect}
        onSelect={live.selectInRevit}
        onOpenSettings={project.data ? () => setSettingsOpen(true) : undefined}
        now={now}
      />
      {project.data && <SettingsDrawer open={settingsOpen} onClose={() => setSettingsOpen(false)} project={project.data} />}
    </>
  )
}
