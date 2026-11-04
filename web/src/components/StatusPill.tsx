import type { HubState } from '../live/useLiveEstimate'
import type { ConnectorStatus } from '../types/contracts'
import { formatRelativeTime } from '../lib/format'

export type PillTone = 'live' | 'waiting' | 'disconnected' | 'connecting'

export interface PillContent {
  tone: PillTone
  /** `Revit connected`, `Waiting for Revit`, `Revit disconnected`, `Connecting…`, `Offline`. */
  state: string
  model?: string | null
  /** `updated 12s ago` */
  seen?: string | null
  /** Everything in one line, for screen readers and narrow layouts. */
  label: string
}

export function statusPillContent(
  connector: ConnectorStatus | null | undefined,
  hubState: HubState,
  now: number,
  lastActivityAt?: string | null,
): PillContent {
  const make = (tone: PillTone, state: string, model?: string | null, seen?: string | null): PillContent => ({
    tone,
    state,
    model,
    seen,
    label: [state, model, seen].filter(Boolean).join(' · '),
  })
  if (hubState === 'offline' && !connector) return make('disconnected', 'Offline')
  if (hubState === 'connecting' && !connector) return make('connecting', 'Connecting…')
  if (connector?.connected) {
    const at = lastActivityAt ?? connector.lastSeenAt
    return make('live', 'Revit connected', connector.modelTitle, at ? `updated ${formatRelativeTime(at, now)}` : null)
  }
  if (connector && (connector.lastSeenAt || connector.modelTitle))
    return make(
      'disconnected',
      'Revit disconnected',
      connector.modelTitle,
      connector.lastSeenAt ? `last seen ${formatRelativeTime(connector.lastSeenAt, now)}` : null,
    )
  return make('waiting', 'Waiting for Revit')
}

const dot: Record<PillTone, string> = {
  live: 'bg-good',
  waiting: 'bg-faint',
  disconnected: 'bg-near-fill',
  connecting: 'bg-faint',
}

/** Live connection: `● Revit connected · Demo Building.rvt · updated 2s ago`. Pulses while reconnecting. */
export function StatusPill({
  connector,
  hubState,
  now,
  lastActivityAt,
  compact = false,
  hideModel = false,
}: {
  connector: ConnectorStatus | null | undefined
  hubState: HubState
  now: number
  lastActivityAt?: string | null
  /** State only (plus the model on wide screens). */
  compact?: boolean
  /** Leave the model title out (the embedded pane already names the project). */
  hideModel?: boolean
}) {
  const c = statusPillContent(connector, hubState, now, lastActivityAt)
  const reconnecting = hubState === 'reconnecting'
  const label = reconnecting ? `Reconnecting… · ${c.label}` : c.label
  return (
    <span
      role="status"
      aria-live="polite"
      aria-label={label}
      title={label}
      data-tone={c.tone}
      className={`inline-flex h-8 max-w-full min-w-0 shrink-0 items-center gap-2 rounded-full border border-rule bg-sheet pl-2.5 text-[12.5px] ${compact ? 'max-sm:pr-2.5 sm:pr-3' : 'pr-3'} ${reconnecting ? 'animate-pulse-soft' : ''}`}
    >
      <span className="relative flex size-2 shrink-0" aria-hidden="true">
        {c.tone === 'live' && !reconnecting && <span className="animate-ring absolute inline-flex size-full rounded-full bg-good" />}
        <span className={`relative inline-flex size-2 rounded-full ${dot[c.tone]}`} />
      </span>
      <span aria-hidden="true" className="flex min-w-0 items-baseline gap-1.5 truncate">
        <span className={`font-medium text-ink ${compact ? 'max-sm:hidden' : ''}`}>{reconnecting ? 'Reconnecting…' : c.state}</span>
        {c.model && !hideModel && (
          <span className={`truncate text-ink-2 ${compact ? 'hidden xl:inline' : ''}`}>
            <span className="text-faint">· </span>
            {c.model}
          </span>
        )}
        {c.seen && (
          <span className={`truncate text-muted ${compact ? 'hidden lg:inline' : ''}`}>
            <span className="text-faint">· </span>
            {c.seen}
          </span>
        )}
      </span>
    </span>
  )
}
