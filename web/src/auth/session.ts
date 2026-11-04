// The dashboard's credential (spec 05 §4a): a signed-in user's access token (Dev sign-in or OIDC),
// or, on /share/:token, the contractor's share-link token. Every REST call and the SignalR
// connection read it through getAccessToken().

export type SessionKind = 'dev' | 'oidc'

export interface Session {
  accessToken: string
  /** Epoch ms. */
  expiresAt: number
  kind: SessionKind
}

const SESSION_KEY = 'costlive.session'
const SHARE_KEY = 'costlive.share'

let shareToken: string | null = null
const listeners = new Set<() => void>()

function read(): Session | null {
  try {
    const raw = localStorage.getItem(SESSION_KEY)
    if (!raw) return null
    const s = JSON.parse(raw) as Session
    return typeof s?.accessToken === 'string' && typeof s.expiresAt === 'number' ? s : null
  } catch {
    return null
  }
}

/** The stored session when it has not expired (with a 30 s margin). */
export function getSession(now = Date.now()): Session | null {
  const s = read()
  return s && s.expiresAt - 30_000 > now ? s : null
}

export function hasSession(): boolean {
  return getSession() !== null
}

export function setSession(s: Session) {
  try {
    localStorage.setItem(SESSION_KEY, JSON.stringify(s))
  } catch {
    // private mode: the session lasts as long as nothing reads it again
  }
  notify()
}

export function clearSession() {
  try {
    localStorage.removeItem(SESSION_KEY)
  } catch {
    // ignore
  }
  notify()
}

/** Share mode: the shared GC view sends its link token instead of a user session. */
export function setShareToken(token: string | null) {
  shareToken = token
  try {
    if (token) sessionStorage.setItem(SHARE_KEY, token)
    else sessionStorage.removeItem(SHARE_KEY)
  } catch {
    // ignore
  }
}

export function isShareMode(): boolean {
  return shareToken !== null
}

/** Bearer for REST and the hub: the share token in share mode, else the user session's token. */
export function getAccessToken(): string | null {
  return shareToken ?? getSession()?.accessToken ?? null
}

export function subscribeSession(l: () => void): () => void {
  listeners.add(l)
  return () => listeners.delete(l)
}

function notify() {
  for (const l of [...listeners]) l()
}

// 401 handling --------------------------------------------------------------------------------

type UnauthorizedHandler = (shared: boolean) => void
const unauthorized = new Set<UnauthorizedHandler>()

/** Components inside the router register here (navigate to sign-in, or show "link expired"). */
export function onUnauthorized(h: UnauthorizedHandler): () => void {
  unauthorized.add(h)
  return () => unauthorized.delete(h)
}

/** Called by the API client on a 401. */
export function handleUnauthorized() {
  const shared = isShareMode()
  if (!shared) clearSession()
  if (unauthorized.size > 0) {
    for (const h of [...unauthorized]) h(shared)
    return
  }
  if (!shared && typeof window !== 'undefined' && !window.location.pathname.startsWith('/sign-in')) {
    window.location.assign(signInPath(window.location.pathname + window.location.search))
  }
}

export function signInPath(next: string): string {
  return next && next !== '/' ? `/sign-in?next=${encodeURIComponent(next)}` : '/sign-in'
}

/** Only same-origin app paths are allowed as a post-sign-in target. */
export function safeNext(next: string | null | undefined): string {
  return next && next.startsWith('/') && !next.startsWith('//') && !next.startsWith('/sign-in') ? next : '/'
}
