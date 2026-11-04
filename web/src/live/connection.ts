import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { HubNames } from '../types/contracts'
import { getAccessToken } from '../auth/session'

/** The subset of `@microsoft/signalr` HubConnection this app uses (lets tests pass a fake). */
export interface HubConnectionLike {
  start(): Promise<void>
  invoke<T = unknown>(methodName: string, ...args: unknown[]): Promise<T>
  on(methodName: string, handler: (...args: never[]) => void): void
  off(methodName: string, handler: (...args: never[]) => void): void
  onreconnecting(callback: (error?: Error) => void): void
  onreconnected(callback: (connectionId?: string) => void): void
  onclose(callback: (error?: Error) => void): void
}

export type ConnectionState = 'connecting' | 'connected' | 'reconnecting' | 'disconnected'

export const RECONNECT_DELAYS_MS = [0, 2000, 5000, 10000, 30000]

type Factory = () => HubConnectionLike

const defaultFactory: Factory = () =>
  new HubConnectionBuilder()
    // Spec 04 §6: the bearer goes as the access token (query string on WebSockets/SSE).
    .withUrl(HubNames.Path, { accessTokenFactory: () => getAccessToken() ?? '' })
    .withAutomaticReconnect(RECONNECT_DELAYS_MS)
    .configureLogging(LogLevel.Warning)
    .build() as unknown as HubConnectionLike

/**
 * One HubConnection per tab (spec 05 §4). Wraps start-with-retry (automatic reconnect does not
 * cover the very first start) and fans connection state out to subscribers.
 */
export class LiveConnection {
  readonly hub: HubConnectionLike
  private _state: ConnectionState = 'disconnected'
  private listeners = new Set<(state: ConnectionState, reconnected: boolean) => void>()
  private starting: Promise<void> | null = null
  private retryTimer: ReturnType<typeof setTimeout> | null = null
  private attempt = 0

  constructor(hub: HubConnectionLike) {
    this.hub = hub
    hub.onreconnecting(() => this.set('reconnecting', false))
    hub.onreconnected(() => this.set('connected', true))
    hub.onclose(() => {
      this.set('disconnected', false)
      this.scheduleRetry()
    })
  }

  get state(): ConnectionState {
    return this._state
  }

  /** Subscribe to state changes. `reconnected` is true when a dropped connection came back. */
  subscribe(listener: (state: ConnectionState, reconnected: boolean) => void): () => void {
    this.listeners.add(listener)
    return () => {
      this.listeners.delete(listener)
    }
  }

  /** Start if not started. Resolves when connected; rejects on a failed attempt (a retry is scheduled). */
  ensureStarted(): Promise<void> {
    if (this._state === 'connected') return Promise.resolve()
    if (this.starting) return this.starting
    if (this.retryTimer) {
      clearTimeout(this.retryTimer)
      this.retryTimer = null
    }
    this.set('connecting', false)
    this.starting = this.hub
      .start()
      .then(() => {
        this.attempt = 0
        this.starting = null
        this.set('connected', false)
      })
      .catch((err: unknown) => {
        this.starting = null
        this.set('disconnected', false)
        this.scheduleRetry()
        throw err
      })
    return this.starting
  }

  private scheduleRetry() {
    if (this.retryTimer || this.listeners.size === 0) return
    const delays = RECONNECT_DELAYS_MS.slice(1)
    const delay = delays[Math.min(this.attempt, delays.length - 1)] ?? 30000
    this.attempt++
    this.retryTimer = setTimeout(() => {
      this.retryTimer = null
      if (this.listeners.size > 0) this.ensureStarted().catch(() => {})
    }, delay)
  }

  dispose() {
    if (this.retryTimer) clearTimeout(this.retryTimer)
    this.retryTimer = null
    this.listeners.clear()
  }

  private set(state: ConnectionState, reconnected: boolean) {
    this._state = state
    for (const l of [...this.listeners]) l(state, reconnected)
  }
}

let factory: Factory = defaultFactory
let instance: LiveConnection | null = null

export function getLiveConnection(): LiveConnection {
  instance ??= new LiveConnection(factory())
  return instance
}

/**
 * Drop the current connection so the next getLiveConnection() connects with the current
 * credential (after sign-in, sign-out, or entering/leaving a share link).
 */
export function resetLiveConnection() {
  const old = instance
  instance = null
  old?.dispose()
  const stop = (old?.hub as { stop?: () => Promise<void> } | undefined)?.stop
  if (stop) void stop.call(old!.hub).catch(() => {})
}

/** Tests: swap the HubConnection factory and drop the current instance. */
export function setHubConnectionFactory(f: Factory | null) {
  instance?.dispose()
  instance = null
  factory = f ?? defaultFactory
}
