import type { HubConnectionLike } from '../live/connection'
import { HubNames } from '../types/contracts'
import type { DemoServer } from './demoServer'

type Handler = (...args: never[]) => void

/** A HubConnection that talks to the in-browser DemoServer instead of /hubs/live. */
export class DemoHub implements HubConnectionLike {
  private handlers = new Map<string, Set<Handler>>()
  private server: DemoServer

  constructor(server: DemoServer) {
    this.server = server
    server.subscribe((event, payload) => {
      for (const h of this.handlers.get(event) ?? []) (h as (p: unknown) => void)(payload)
    })
  }

  start(): Promise<void> {
    this.server.start()
    return new Promise((resolve) => setTimeout(resolve, 250))
  }

  invoke<T = unknown>(method: string, ...args: unknown[]): Promise<T> {
    const s = this.server
    switch (method) {
      case HubNames.WatchProject:
        // Only the Demo Building is live; other demo projects never had a model connected.
        if (String(args[0]).toLowerCase() !== s.projectId) return Promise.resolve(emptyEstimate(String(args[0])) as T)
        setTimeout(() => {
          for (const h of this.handlers.get(HubNames.ConnectorStatusChanged) ?? []) (h as (p: unknown) => void)(s.connector)
        }, 0)
        return Promise.resolve(s.estimate as T)
      case HubNames.RequestSelect:
        s.selections.push((args[1] as number[]) ?? [])
        return Promise.resolve(undefined as T)
      case HubNames.RequestHeatmap:
        // Spec 04 §3: the hub returns the HeatmapDto it sent to the connector (the legend draws its buckets).
        return Promise.resolve(s.heatmapFor(String(args[1] ?? 'cost')) as T)
      case HubNames.ClearHeatmap:
        s.heatmap = null
        return Promise.resolve(undefined as T)
      default:
        return Promise.resolve(undefined as T)
    }
  }

  on(name: string, handler: Handler) {
    if (!this.handlers.has(name)) this.handlers.set(name, new Set())
    this.handlers.get(name)!.add(handler)
  }

  off(name: string, handler: Handler) {
    this.handlers.get(name)?.delete(handler)
  }

  onreconnecting() {}
  onreconnected() {}
  onclose() {}
}

function emptyEstimate(projectId: string) {
  return {
    projectId,
    revision: 0,
    computedAt: new Date().toISOString(),
    isSampleData: true,
    directCost: 0,
    markups: [],
    totalCost: 0,
    grossFloorAreaSf: 0,
    pricedCoverage: 1,
    elementCount: 0,
    divisions: [],
    topDrivers: [],
    unpriced: [],
    warnings: [],
  }
}
