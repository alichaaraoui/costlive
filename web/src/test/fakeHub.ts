import type { HubConnectionLike } from '../live/connection'

type Handler = (...args: never[]) => void

/** In-memory stand-in for a SignalR HubConnection. */
export class FakeHub implements HubConnectionLike {
  handlers = new Map<string, Set<Handler>>()
  invocations: { method: string; args: unknown[] }[] = []
  invokeResults = new Map<string, (...args: unknown[]) => unknown>()
  startError: Error | null = null
  private reconnecting: ((e?: Error) => void)[] = []
  private reconnected: ((id?: string) => void)[] = []
  private closed: ((e?: Error) => void)[] = []

  start(): Promise<void> {
    return this.startError ? Promise.reject(this.startError) : Promise.resolve()
  }

  invoke<T = unknown>(method: string, ...args: unknown[]): Promise<T> {
    this.invocations.push({ method, args })
    const r = this.invokeResults.get(method)
    return Promise.resolve(r ? (r(...args) as T) : (undefined as T))
  }

  on(name: string, handler: Handler) {
    if (!this.handlers.has(name)) this.handlers.set(name, new Set())
    this.handlers.get(name)!.add(handler)
  }

  off(name: string, handler: Handler) {
    this.handlers.get(name)?.delete(handler)
  }

  onreconnecting(cb: (e?: Error) => void) {
    this.reconnecting.push(cb)
  }
  onreconnected(cb: (id?: string) => void) {
    this.reconnected.push(cb)
  }
  onclose(cb: (e?: Error) => void) {
    this.closed.push(cb)
  }

  /** Server → client event. */
  emit(name: string, ...args: unknown[]) {
    for (const h of this.handlers.get(name) ?? []) (h as (...a: unknown[]) => void)(...args)
  }
  dropAndReconnect() {
    for (const cb of this.reconnecting) cb()
    for (const cb of this.reconnected) cb('new-id')
  }
  calls(method: string) {
    return this.invocations.filter((i) => i.method === method)
  }
}
