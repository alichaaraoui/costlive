import type { HubState } from '../live/useLiveEstimate'
import type { ConnectorStatus } from '../types/contracts'
import { formatRelativeTime } from '../lib/format'

export type PillTone = 'live' | 'waiting' | 'disconnected' | 'connecting'

export function statusPillContent(
  connector: ConnectorStatus | null | undefined,
  hubState: HubState,
  now: number,
  lastActivityAt?: string | null,
): { tone: PillTone; label: string } {
  if (hubState === 'offline' && !connector) return { tone: 'disconnected', label: 'Offline' }
  if (hubState === 'connecting' && !connector) return { tone: 'connecting', label: 'Connecting…' }
  if (connector?.connected) {
    const parts = ['Revit live']
    if (connector.modelTitle) parts.push(connector.modelTitle)
    const seen = lastActivityAt ?? connector.lastSeenAt
    if (seen) parts.push(formatRelativeTime(seen, now))
    return { tone: 'live', label: parts.join(' · ') }
  }
  if (connector && (connector.lastSeenAt || connector.modelTitle)) return { tone: 'disconnected', label: 'Revit disconnected' }
  return { tone: 'waiting', label: 'Waiting for Revit' }
}

const dot: Record<PillTone, string> = {
  live: 'bg-down',
  waiting: 'bg-muted',
  disconnected: 'bg-warn-strong',
  connecting: 'bg-muted',
}

/** `Revit live · Demo Building.rvt · 2s ago` / `Waiting for Revit` / `Revit disconnected`. Pulses while reconnecting. */
export function StatusPill({
  connector,
  hubState,
  now,
  lastActivityAt,
}: {
  connector: ConnectorStatus | null | undefined
  hubState: HubState
  now: number
  lastActivityAt?: string | null
}) {
  const { tone, label } = statusPillContent(connector, hubState, now, lastActivityAt)
  const reconnecting = hubState === 'reconnecting'
  return (
    <span
      role="status"
      aria-live="polite"
      data-tone={tone}
      className={`inline-flex h-7 max-w-full min-w-0 items-center gap-2 rounded-full border border-border bg-surface px-3 text-xs font-medium text-text-2 ${reconnecting ? 'animate-pill-pulse' : ''}`}
    >
      <span className="relative flex size-2 shrink-0">
        {tone === 'live' && !reconnecting && (
          <span className="absolute inline-flex size-full animate-ping rounded-full bg-down opacity-40 motion-reduce:hidden" />
        )}
        <span className={`relative inline-flex size-2 rounded-full ${dot[tone]}`} />
      </span>
      <span className="truncate">{reconnecting ? `Reconnecting… · ${label}` : label}</span>
    </span>
  )
}
