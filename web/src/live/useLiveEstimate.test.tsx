import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { act, renderHook, waitFor } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import type { ReactNode } from 'react'
import { setHubConnectionFactory } from './connection'
import { FEED_LIMIT, initialLiveState, liveReducer, useLiveEstimate } from './useLiveEstimate'
import { FakeHub } from '../test/fakeHub'
import { DEMO_PROJECT_ID, demoEstimate as demoV2, nextEstimate } from '../test/fixtures/demoEstimate'
import { HubNames, type ConnectorStatus } from '../types/contracts'
import { queryKeys } from '../api/queries'
import type { TimelinePoint } from '../types/api'

/** The Demo Building at revision 1 (the fixture itself sits at a later revision). */
const demoEstimate = { ...demoV2, revision: 1 }

let hub: FakeHub
let qc: QueryClient

function wrapper({ children }: { children: ReactNode }) {
  return <QueryClientProvider client={qc}>{children}</QueryClientProvider>
}

beforeEach(() => {
  hub = new FakeHub()
  hub.invokeResults.set(HubNames.WatchProject, () => demoEstimate)
  setHubConnectionFactory(() => hub)
  qc = new QueryClient({ defaultOptions: { queries: { retry: false } } })
})

afterEach(() => {
  setHubConnectionFactory(null)
})

async function renderLive() {
  const r = renderHook(() => useLiveEstimate(DEMO_PROJECT_ID), { wrapper })
  await waitFor(() => expect(r.result.current.hubState).toBe('live'))
  return r
}

describe('useLiveEstimate', () => {
  it('watches the project on connect and sets the returned estimate', async () => {
    const { result } = await renderLive()
    expect(hub.calls(HubNames.WatchProject)).toEqual([{ method: 'WatchProject', args: [DEMO_PROJECT_ID] }])
    expect(result.current.estimate?.revision).toBe(1)
    expect(result.current.estimate?.totalCost).toBe(9956590.77)
  })

  it('replaces the estimate with newer revisions and ignores older ones', async () => {
    const { result } = await renderLive()

    act(() => hub.emit(HubNames.EstimateUpdated, nextEstimate(demoEstimate, 5, 5617.13)))
    expect(result.current.estimate?.revision).toBe(5)

    act(() => hub.emit(HubNames.EstimateUpdated, nextEstimate(demoEstimate, 3, -100)))
    act(() => hub.emit(HubNames.EstimateUpdated, nextEstimate(demoEstimate, 5, 999)))
    expect(result.current.estimate?.revision).toBe(5)
    expect(result.current.estimate?.lastChange?.deltaCost).toBe(5617.13)
    expect(result.current.feed.map((f) => f.revision)).toEqual([5])

    act(() => hub.emit(HubNames.EstimateUpdated, nextEstimate(demoEstimate, 6, -2000)))
    expect(result.current.estimate?.revision).toBe(6)
    expect(result.current.feed.map((f) => f.revision)).toEqual([6, 5])
  })

  it('ignores estimates for other projects', async () => {
    const { result } = await renderLive()
    act(() => hub.emit(HubNames.EstimateUpdated, { ...nextEstimate(demoEstimate, 9, 1), projectId: 'other' }))
    expect(result.current.estimate?.revision).toBe(1)
  })

  it('caps the change feed at 50, newest first', async () => {
    const { result } = await renderLive()
    act(() => {
      for (let rev = 2; rev <= 80; rev++) hub.emit(HubNames.EstimateUpdated, nextEstimate(demoEstimate, rev, rev))
    })
    expect(result.current.feed).toHaveLength(FEED_LIMIT)
    expect(result.current.feed[0]!.revision).toBe(80)
    expect(result.current.feed[FEED_LIMIT - 1]!.revision).toBe(31)
  })

  it('appends live changes to the cached timeline', async () => {
    qc.setQueryData<TimelinePoint[]>(queryKeys.timeline(DEMO_PROJECT_ID), [
      { at: demoEstimate.computedAt, revision: 1, totalCost: demoEstimate.totalCost, deltaCost: demoEstimate.totalCost, kind: 'snapshot' },
    ])
    await renderLive()
    act(() => hub.emit(HubNames.EstimateUpdated, nextEstimate(demoEstimate, 2, 5617.13)))
    const points = qc.getQueryData<TimelinePoint[]>(queryKeys.timeline(DEMO_PROJECT_ID))!
    expect(points.map((p) => p.revision)).toEqual([1, 2])
    expect(points[1]!.totalCost).toBe(9962207.9)
  })

  it('tracks connector status and gates selection on it', async () => {
    const { result } = await renderLive()
    expect(result.current.canSelect).toBe(false)
    result.current.selectInRevit([100000])
    expect(hub.calls(HubNames.RequestSelect)).toHaveLength(0)

    const status: ConnectorStatus = {
      projectId: DEMO_PROJECT_ID,
      connected: true,
      modelTitle: 'Demo Building.rvt',
      revitVersion: 'fake',
      lastSeenAt: '2026-10-25T14:32:08Z',
    }
    act(() => hub.emit(HubNames.ConnectorStatusChanged, status))
    expect(result.current.connector?.modelTitle).toBe('Demo Building.rvt')
    expect(result.current.canSelect).toBe(true)

    act(() => result.current.selectInRevit([100020, 100021]))
    expect(hub.calls(HubNames.RequestSelect)).toEqual([{ method: 'RequestSelect', args: [DEMO_PROJECT_ID, [100020, 100021]] }])
  })

  it('pulses through reconnecting and watches again after reconnect', async () => {
    const { result } = await renderLive()
    act(() => hub.dropAndReconnect())
    await waitFor(() => expect(hub.calls(HubNames.WatchProject)).toHaveLength(2))
    await waitFor(() => expect(result.current.hubState).toBe('live'))
    expect(result.current.estimate?.revision).toBe(1)
  })

  it('collects BudgetAlert events for this project and dismisses them', async () => {
    const { result } = await renderLive()
    const alert = {
      projectId: DEMO_PROJECT_ID,
      revision: 7,
      status: 'Over' as const,
      totalCost: 10_314_000,
      budget: 10_100_000,
      variance: 214_000,
      at: '2026-10-25T14:40:00Z',
    }
    act(() => hub.emit(HubNames.BudgetAlert, alert))
    act(() => hub.emit(HubNames.BudgetAlert, { ...alert, projectId: 'other', revision: 8 }))
    act(() => hub.emit(HubNames.BudgetAlert, alert))
    expect(result.current.alerts.map((a) => a.revision)).toEqual([7])
    act(() => result.current.dismissAlert(7))
    expect(result.current.alerts).toEqual([])
  })

  it('requests and clears the heatmap only while Revit is connected', async () => {
    const { result } = await renderLive()
    expect(await result.current.requestHeatmap('cost')).toBeNull()
    expect(hub.calls(HubNames.RequestHeatmap)).toHaveLength(0)
    act(() =>
      hub.emit(HubNames.ConnectorStatusChanged, { projectId: DEMO_PROJECT_ID, connected: true, modelTitle: 'Demo Building.rvt' }),
    )
    const buckets = [{ color: '#FFFFB2', from: 10, to: 20, elementIds: [1, 2] }]
    hub.invokeResults.set(HubNames.RequestHeatmap, (projectId, metric) => ({ projectId, metric, buckets }))
    expect(await result.current.requestHeatmap('costPerSf')).toEqual({ projectId: DEMO_PROJECT_ID, metric: 'costPerSf', buckets })
    expect(hub.calls(HubNames.RequestHeatmap)).toEqual([{ method: 'RequestHeatmap', args: [DEMO_PROJECT_ID, 'costPerSf'] }])
    expect(await result.current.clearHeatmap()).toBe(true)
    expect(hub.calls(HubNames.ClearHeatmap)).toEqual([{ method: 'ClearHeatmap', args: [DEMO_PROJECT_ID] }])
  })

  it('reports an error when the hub cannot start', async () => {
    hub.startError = new Error('connection refused')
    const { result } = renderHook(() => useLiveEstimate(DEMO_PROJECT_ID), { wrapper })
    await waitFor(() => expect(result.current.error?.message).toBe('connection refused'))
    expect(result.current.hubState).toBe('offline')
    expect(result.current.estimate).toBeNull()
  })
})

describe('liveReducer', () => {
  it('ignores an older WatchProject result that lost a race with EstimateUpdated', () => {
    let s = liveReducer(initialLiveState, { type: 'updated', estimate: nextEstimate(demoEstimate, 4, 10) })
    s = liveReducer(s, { type: 'watched', estimate: demoEstimate })
    expect(s.estimate?.revision).toBe(4)
  })
})
