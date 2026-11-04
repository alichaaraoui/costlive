import { useCallback, useEffect, useSyncExternalStore } from 'react'
import { useLocation, useNavigate } from 'react-router'
import { useQueryClient } from '@tanstack/react-query'
import { fetchAuthConfig } from '../api/account'
import { resetLiveConnection } from '../live/connection'
import { clearSession, getSession, onUnauthorized, signInPath, subscribeSession, type Session } from './session'

/** The current user session (re-renders on sign-in / sign-out). */
export function useSession(): Session | null {
  const raw = useSyncExternalStore(subscribeSession, () => JSON.stringify(getSession()))
  return raw === 'null' ? null : (JSON.parse(raw) as Session)
}

/** A 401 on any call sends the user to sign-in with `next` = where they were (spec 05 §4a). */
export function useUnauthorizedRedirect() {
  const navigate = useNavigate()
  const location = useLocation()
  useEffect(
    () =>
      onUnauthorized((shared) => {
        if (shared) return
        navigate(signInPath(location.pathname + location.search), { replace: true })
      }),
    [navigate, location.pathname, location.search],
  )
}

/** Clears the session, cached data and the hub connection; ends the IdP session in OIDC mode. */
export function useSignOut() {
  const qc = useQueryClient()
  const navigate = useNavigate()
  return useCallback(async () => {
    const kind = getSession()?.kind
    clearSession()
    qc.clear()
    resetLiveConnection()
    if (kind === 'oidc') {
      try {
        const config = await fetchAuthConfig()
        const { oidcSignOut } = await import('./oidc')
        await oidcSignOut(config)
        return
      } catch {
        // fall through to the local sign-in page
      }
    }
    navigate('/sign-in', { replace: true })
  }, [qc, navigate])
}
