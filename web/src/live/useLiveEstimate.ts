import { useCallback, useEffect, useReducer } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { queryKeys } from '../api/queries'
import type { TimelinePoint } from '../types/api'
import { HubNames, type BudgetAlertDto, type ChangeSummary, type ConnectorStatus, type EstimateDto, type HeatmapDto } from '../types/contracts'
import { getLiveConnection, type ConnectionState } from './connection'

export type HubState = 'connecting' | 'live' | 'reconnecting' | 'offline'

export const FEED_LIMIT = 50
export const MAX_SELECT = 5000

export interface FeedItem extends ChangeSummary {
  revision: number
}

export interface LiveState {
  estimate: EstimateDto | null
  connector: ConnectorStatus | null
  hubState: HubState
  feed: FeedItem[]
  error: Error | null
  /** BudgetAlert events not yet dismissed, newest first (contracts §7.5). */
  alerts: BudgetAlertDto[]
}

export type HeatmapMetric = 'cost' | 'costPerSf'

export type LiveAction =
  | { type: 'reset' }
  | { type: 'hub'; state: HubState }
  | { type: 'watched'; estimate: EstimateDto }
  | { type: 'updated'; estimate: EstimateDto }
  | { type: 'connector'; status: ConnectorStatus }
  | { type: 'error'; error: Error }
  | { type: 'budgetAlert'; alert: BudgetAlertDto }
  | { type: 'dismissAlert'; revision: number }

export const initialLiveState: LiveState = {
  estimate: null,
  connector: null,
  hubState: 'connecting',
  feed: [],
  error: null,
  alerts: [],
}

/** Push a change to the front of the feed (newest first), dedupe by revision, keep FEED_LIMIT. */
export function pushFeed(feed: FeedItem[], item: FeedItem): FeedItem[] {
  if (feed.some((f) => f.revision === item.revision)) return feed
  return [item, ...feed].slice(0, FEED_LIMIT)
}

export function liveReducer(state: LiveState, action: LiveAction): LiveState {
  switch (action.type) {
    case 'reset':
      return initialLiveState
    case 'hub':
      return { ...state, hubState: action.state }
    case 'watched': {
      // The current estimate returned by WatchProject. An EstimateUpdated may have raced ahead of
      // it, so a strictly older revision is still ignored.
      const cur = state.estimate
      if (cur && action.estimate.revision < cur.revision) return { ...state, error: null }
      return { ...state, estimate: action.estimate, error: null }
    }
    case 'updated': {
      const cur = state.estimate
      if (cur && action.estimate.revision <= cur.revision) return state
      const change = action.estimate.lastChange
      const feed = change ? pushFeed(state.feed, { ...change, revision: action.estimate.revision }) : state.feed
      return { ...state, estimate: action.estimate, feed, error: null }
    }
    case 'connector':
      return { ...state, connector: action.status }
    case 'error':
      return { ...state, error: action.error }
    case 'budgetAlert':
      if (state.alerts.some((a) => a.revision === action.alert.revision)) return state
      return { ...state, alerts: [action.alert, ...state.alerts].slice(0, 5) }
    case 'dismissAlert':
      return { ...state, alerts: state.alerts.filter((a) => a.revision !== action.revision) }
  }
}

function toHubState(s: ConnectionState): HubState {
  switch (s) {
    case 'connected':
      return 'live'
    case 'reconnecting':
      return 'reconnecting'
    case 'connecting':
      return 'connecting'
    case 'disconnected':
      return 'offline'
  }
}

export interface UseLiveEstimate extends LiveState {
  /** RequestSelect in Revit. No-op when the connector or hub is offline. */
  selectInRevit: (elementIds: readonly number[]) => void
  canSelect: boolean
  retry: () => void
  /**
   * RequestHeatmap / ClearHeatmap (contracts §7.5). RequestHeatmap resolves with the HeatmapDto the
   * connector received (its buckets draw the legend), or null when the hub or Revit is offline.
   */
  requestHeatmap: (metric: HeatmapMetric) => Promise<HeatmapDto | null>
  clearHeatmap: () => Promise<boolean>
  dismissAlert: (revision: number) => void
}

/** Live estimate for one project over the shared SignalR connection (spec 05 §4). */
export function useLiveEstimate(projectId: string): UseLiveEstimate {
  const [state, dispatch] = useReducer(liveReducer, initialLiveState)
  const qc = useQueryClient()

  useEffect(() => {
    const live = getLiveConnection()
    const hub = live.hub
    let disposed = false
    let latestRevision = -1
    dispatch({ type: 'reset' })

    const watch = () => {
      hub
        .invoke<EstimateDto>(HubNames.WatchProject, projectId)
        .then((estimate) => {
          if (disposed) return
          latestRevision = Math.max(latestRevision, estimate.revision)
          dispatch({ type: 'watched', estimate })
          dispatch({ type: 'hub', state: 'live' })
        })
        .catch((e: unknown) => {
          if (!disposed) dispatch({ type: 'error', error: toError(e) })
        })
    }

    const onEstimate = (estimate: EstimateDto) => {
      if (disposed || estimate.projectId.toLowerCase() !== projectId.toLowerCase()) return
      if (estimate.revision <= latestRevision) return
      latestRevision = estimate.revision
      dispatch({ type: 'updated', estimate })
      appendTimeline(estimate)
    }

    const appendTimeline = (estimate: EstimateDto) => {
      const change = estimate.lastChange
      if (!change) return
      qc.setQueryData<TimelinePoint[]>(queryKeys.timeline(projectId), (points) => {
        if (!points) return points
        if (points.some((p) => p.revision === estimate.revision)) return points
        const point: TimelinePoint = {
          at: change.at,
          revision: estimate.revision,
          totalCost: estimate.totalCost,
          deltaCost: change.deltaCost,
          description: change.description,
          kind: 'delta',
        }
        return [...points, point].slice(-1000)
      })
    }

    const onConnector = (status: ConnectorStatus) => {
      if (disposed || status.projectId.toLowerCase() !== projectId.toLowerCase()) return
      dispatch({ type: 'connector', status })
    }

    const onBudgetAlert = (alert: BudgetAlertDto) => {
      if (disposed || alert.projectId.toLowerCase() !== projectId.toLowerCase()) return
      dispatch({ type: 'budgetAlert', alert })
    }

    hub.on(HubNames.EstimateUpdated, onEstimate as (...args: never[]) => void)
    hub.on(HubNames.ConnectorStatusChanged, onConnector as (...args: never[]) => void)
    hub.on(HubNames.BudgetAlert, onBudgetAlert as (...args: never[]) => void)

    const unsubscribe = live.subscribe((s) => {
      if (disposed) return
      if (s === 'connected') {
        // Initial connect and every reconnect: WatchProject again (group membership is per connection).
        watch()
      } else {
        dispatch({ type: 'hub', state: toHubState(s) })
      }
    })

    if (live.state === 'connected') {
      watch()
    } else {
      dispatch({ type: 'hub', state: toHubState(live.state === 'disconnected' ? 'connecting' : live.state) })
      live.ensureStarted().catch((e: unknown) => {
        if (!disposed) dispatch({ type: 'error', error: toError(e) })
      })
    }

    return () => {
      disposed = true
      unsubscribe()
      hub.off(HubNames.EstimateUpdated, onEstimate as (...args: never[]) => void)
      hub.off(HubNames.ConnectorStatusChanged, onConnector as (...args: never[]) => void)
      hub.off(HubNames.BudgetAlert, onBudgetAlert as (...args: never[]) => void)
      if (live.state === 'connected') hub.invoke(HubNames.UnwatchProject, projectId).catch(() => {})
    }
  }, [projectId, qc])

  const canSelect = state.hubState === 'live' && state.connector?.connected === true

  const selectInRevit = useCallback(
    (elementIds: readonly number[]) => {
      if (!canSelect || elementIds.length === 0) return
      getLiveConnection()
        .hub.invoke(HubNames.RequestSelect, projectId, elementIds.slice(0, MAX_SELECT))
        .catch(() => {})
    },
    [canSelect, projectId],
  )

  const retry = useCallback(() => {
    const live = getLiveConnection()
    if (live.state === 'connected') {
      live.hub
        .invoke<EstimateDto>(HubNames.WatchProject, projectId)
        .then((estimate) => {
          dispatch({ type: 'watched', estimate })
          dispatch({ type: 'hub', state: 'live' })
        })
        .catch((e: unknown) => dispatch({ type: 'error', error: toError(e) }))
    } else {
      live.ensureStarted().catch((e: unknown) => dispatch({ type: 'error', error: toError(e) }))
    }
  }, [projectId])

  const requestHeatmap = useCallback(
    (metric: HeatmapMetric) => {
      if (!canSelect) return Promise.resolve(null)
      return getLiveConnection()
        .hub.invoke<HeatmapDto | undefined>(HubNames.RequestHeatmap, projectId, metric)
        .then((dto): HeatmapDto => dto ?? { projectId, metric, buckets: [] })
        .catch(() => null)
    },
    [canSelect, projectId],
  )

  const clearHeatmap = useCallback(() => {
    if (state.hubState !== 'live') return Promise.resolve(false)
    return getLiveConnection()
      .hub.invoke(HubNames.ClearHeatmap, projectId)
      .then(() => true)
      .catch(() => false)
  }, [state.hubState, projectId])

  const dismissAlert = useCallback((revision: number) => dispatch({ type: 'dismissAlert', revision }), [])

  return { ...state, selectInRevit, canSelect, retry, requestHeatmap, clearHeatmap, dismissAlert }
}

function toError(e: unknown): Error {
  return e instanceof Error ? e : new Error(String(e))
}
