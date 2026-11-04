import type { ProblemDetails } from '../types/api'

/** A failed API call. Carries the ProblemDetails body when the server sent one. */
export class ApiError extends Error {
  readonly status: number
  readonly problem: ProblemDetails | null

  constructor(status: number, message: string, problem: ProblemDetails | null = null) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.problem = problem
  }

  /** Flattened validation messages (400 `errors`), or the detail/title. */
  get messages(): string[] {
    const errs = this.problem?.errors
    if (errs) return Object.values(errs).flat()
    return [this.message]
  }
}

export type Method = 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE'

/**
 * Replaces `fetch` for every API call. Demo mode installs one that answers from fixtures
 * (web/src/demo); it resolves with the parsed body or throws an `ApiError`.
 */
export type Transport = (method: Method, path: string, body: unknown) => Promise<unknown>

let transport: Transport | null = null

export function setTransport(t: Transport | null) {
  transport = t
}

async function request<T>(method: Method, path: string, body?: unknown, signal?: AbortSignal): Promise<T> {
  if (transport) return (await transport(method, path, body)) as T
  let res: Response
  try {
    res = await fetch(path, {
      method,
      headers: body === undefined ? { Accept: 'application/json' } : { Accept: 'application/json', 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body),
      signal,
    })
  } catch (e) {
    if (e instanceof DOMException && e.name === 'AbortError') throw e
    throw new ApiError(0, 'Can’t reach the CostLive server.')
  }

  if (!res.ok) {
    let problem: ProblemDetails | null = null
    const type = res.headers.get('content-type') ?? ''
    if (type.includes('json')) {
      try {
        problem = (await res.json()) as ProblemDetails
      } catch {
        problem = null
      }
    }
    const message = problem?.detail ?? problem?.title ?? `Request failed (${res.status})`
    throw new ApiError(res.status, message, problem)
  }

  if (res.status === 204) return undefined as T
  const text = await res.text()
  return (text ? JSON.parse(text) : undefined) as T
}

export const api = {
  get: <T>(path: string, signal?: AbortSignal) => request<T>('GET', path, undefined, signal),
  post: <T>(path: string, body: unknown) => request<T>('POST', path, body),
  put: <T>(path: string, body: unknown) => request<T>('PUT', path, body),
  patch: <T>(path: string, body: unknown) => request<T>('PATCH', path, body),
  delete: <T = void>(path: string) => request<T>('DELETE', path),
}
