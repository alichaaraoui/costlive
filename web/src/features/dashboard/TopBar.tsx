import { Link } from 'react-router'
import type { HubState } from '../../live/useLiveEstimate'
import type { ConnectorStatus } from '../../types/contracts'
import { StatusPill } from '../../components/StatusPill'
import { SampleBadge } from '../../components/SampleBadge'
import { GearIcon, LogoMark } from '../../components/Icons'
import { Button } from '../../components/Button'

export function TopBar({
  projectName,
  buildingType,
  connector,
  hubState,
  now,
  lastActivityAt,
  isSampleData,
  onOpenSettings,
}: {
  projectName: string | undefined
  buildingType?: string | null
  connector: ConnectorStatus | null
  hubState: HubState
  now: number
  lastActivityAt?: string | null
  isSampleData: boolean
  onOpenSettings?: () => void
}) {
  return (
    <header className="sticky top-0 z-30 border-b border-border bg-bg/85 backdrop-blur-md">
      <div className="mx-auto flex h-14 max-w-[1320px] items-center gap-3 px-4 sm:px-6">
        <Link to="/" className="flex shrink-0 items-center gap-2 rounded-md text-[13px] font-semibold text-text" aria-label="CostLive projects">
          <LogoMark />
          <span className="hidden sm:inline">CostLive</span>
        </Link>
        <span className="hidden h-5 w-px bg-border-strong sm:block" aria-hidden="true" />
        <div className="flex min-w-0 items-baseline gap-2">
          <h1 className="truncate text-[15px] font-semibold text-text">{projectName ?? 'Loading project…'}</h1>
          {buildingType && <span className="hidden truncate text-xs text-muted capitalize md:inline">{buildingType}</span>}
        </div>
        <div className="ml-auto flex min-w-0 items-center gap-2">
          {isSampleData && <SampleBadge />}
          <StatusPill connector={connector} hubState={hubState} now={now} lastActivityAt={lastActivityAt} />
          {onOpenSettings && (
            <Button variant="ghost" size="md" onClick={onOpenSettings} aria-label="Project settings" className="px-2!">
              <GearIcon />
              <span className="hidden lg:inline">Settings</span>
            </Button>
          )}
        </div>
      </div>
    </header>
  )
}
