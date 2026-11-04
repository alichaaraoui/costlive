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

/** A file the API sent (exports, templates). */
export interface DownloadedFile {
  blob: Blob
  fileName: string
}

/**
 * Replaces `fetch` for every API call. Demo mode installs one that answers from fixtures
 * (web/src/demo); it resolves with the parsed body or throws an `ApiError`.
 */
export type Transport = (method: Method, path: string, body: unknown) => Promise<unknown>

let transport: Transport | null = null

export function setTransport(t: Transport | null) {
  transport = t
}

async function request<T>(
  method: Method,
  path: string,
  body?: unknown,
  signal?: AbortSignal,
  as: 'json' | 'file' = 'json',
): Promise<T> {
  if (transport) return (await transport(method, path, body)) as T
  const form = typeof FormData !== 'undefined' && body instanceof FormData
  let res: Response
  try {
    res = await fetch(path, {
      method,
      // Multipart bodies set their own Content-Type (with the boundary).
      headers: body === undefined || form ? { Accept: 'application/json' } : { Accept: 'application/json', 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : form ? (body as FormData) : JSON.stringify(body),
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

  if (as === 'file') {
    const disposition = res.headers.get('content-disposition') ?? ''
    const star = /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1]
    const plain = /filename="?([^";]+)"?/i.exec(disposition)?.[1]
    const fileName = star ? decodeURIComponent(star) : (plain ?? path.split('?')[0]!.split('/').pop()!)
    return { blob: await res.blob(), fileName } as T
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
  /** POST multipart/form-data (file uploads). */
  upload: <T>(path: string, form: FormData) => request<T>('POST', path, form),
  /** GET a file; resolves with its bytes and the server's file name. */
  download: (path: string, signal?: AbortSignal) => request<DownloadedFile>('GET', path, undefined, signal, 'file'),
}

/** Hands a downloaded file to the browser as a download. */
export function saveFile(file: DownloadedFile) {
  const url = URL.createObjectURL(file.blob)
  const a = document.createElement('a')
  a.href = url
  a.download = file.fileName
  document.body.appendChild(a)
  a.click()
  a.remove()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}
