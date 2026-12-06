import type { HubState } from '../live/useLiveEstimate'
import type { ConnectorStatus } from '../types/contracts'
import { formatRelativeTime } from '../lib/format'
import { hostOf } from '../lib/host'

export type PillTone = 'live' | 'waiting' | 'disconnected' | 'connecting'

export interface PillContent {
  tone: PillTone
  /** `Revit connected`, `Waiting for Revit`, `Revit disconnected`, `Connecting…`, `Offline` (`Rhino …` for Rhino models). */
  state: string
  /** One word for the quiet top bar: `Live`, `Revit offline`, `Waiting for Revit`, `Connecting…`. */
  short: string
  /** The model's design tool, shown after `Live` as quiet text (`Live · Rhino`); only while live. */
  host?: string | null
  model?: string | null
  /** `updated 12s ago` */
  seen?: string | null
  /** Everything in one line, for screen readers and the tooltip. */
  label: string
}

export function statusPillContent(
  connector: ConnectorStatus | null | undefined,
  hubState: HubState,
  now: number,
  lastActivityAt?: string | null,
): PillContent {
  const host = hostOf(connector)
  const make = (tone: PillTone, state: string, short: string, model?: string | null, seen?: string | null): PillContent => ({
    tone,
    state,
    short,
    host: tone === 'live' ? host : null,
    model,
    seen,
    label: [state, model, seen].filter(Boolean).join(' · '),
  })
  if (hubState === 'offline' && !connector) return make('disconnected', 'Offline', 'Offline')
  if (hubState === 'connecting' && !connector) return make('connecting', 'Connecting…', 'Connecting…')
  if (connector?.connected) {
    const at = lastActivityAt ?? connector.lastSeenAt
    return make('live', `${host} connected`, 'Live', connector.modelTitle, at ? `updated ${formatRelativeTime(at, now)}` : null)
  }
  if (connector && (connector.lastSeenAt || connector.modelTitle))
    return make(
      'disconnected',
      `${host} disconnected`,
      `${host} offline`,
      connector.modelTitle,
      connector.lastSeenAt ? `last seen ${formatRelativeTime(connector.lastSeenAt, now)}` : null,
    )
  return make('waiting', `Waiting for ${host}`, `Waiting for ${host}`)
}

const dot: Record<PillTone, string> = {
  live: 'bg-good',
  waiting: 'bg-faint',
  disconnected: 'bg-near-fill',
  connecting: 'bg-faint',
}

/**
 * Live connection as a small dot, one quiet word and the model's tool (`● Live · Rhino`). The full line
 * (`Revit connected · Demo Building.rvt · updated 2s ago`) is the accessible name and tooltip;
 * `detail` also shows the age beside it. Pulses while reconnecting.
 */
export function StatusPill({
  connector,
  hubState,
  now,
  lastActivityAt,
  detail = false,
}: {
  connector: ConnectorStatus | null | undefined
  hubState: HubState
  now: number
  lastActivityAt?: string | null
  /** Show the age (`updated 12s ago`) after the state word. */
  detail?: boolean
  /** v2 props, ignored: the pill is always the quiet form now. */
  compact?: boolean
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
      className={`inline-flex min-w-0 shrink-0 items-center gap-2 text-[12.5px] ${reconnecting ? 'animate-pulse-soft' : ''}`}
    >
      <span aria-hidden="true" className={`size-1.5 shrink-0 rounded-full ${dot[c.tone]}`} />
      <span aria-hidden="true" className="flex min-w-0 items-baseline gap-1.5 truncate">
        <span className="text-ink-2">{reconnecting ? 'Reconnecting…' : c.short}</span>
        {!reconnecting && c.host && <span className="text-muted">· {c.host}</span>}
        {detail && c.seen && <span className="truncate text-muted">{c.seen}</span>}
      </span>
    </span>
  )
}
