// OIDC sign-in (authorization code + PKCE) with oidc-client-ts, loaded only when the API runs in
// Oidc mode (spec 04 §6.1). The access token becomes the dashboard's session.
import type { AuthConfig } from '../types/api'
import { setSession } from './session'

type UserManagerType = import('oidc-client-ts').UserManager

let manager: Promise<UserManagerType> | null = null
let managerKey = ''

async function userManager(config: AuthConfig): Promise<UserManagerType> {
  if (!config.authority || !config.clientId) throw new Error('Single sign-on is not configured on the server (Auth:Authority, Auth:ClientId).')
  const key = `${config.authority}|${config.clientId}|${config.scope ?? ''}`
  if (!manager || key !== managerKey) {
    managerKey = key
    manager = import('oidc-client-ts').then(
      ({ UserManager, WebStorageStateStore }) =>
        new UserManager({
          authority: config.authority!,
          client_id: config.clientId!,
          redirect_uri: `${window.location.origin}/auth/callback`,
          post_logout_redirect_uri: `${window.location.origin}/sign-in`,
          response_type: 'code',
          scope: config.scope || 'openid profile email',
          extraQueryParams: config.audience ? { audience: config.audience } : undefined,
          userStore: new WebStorageStateStore({ store: window.localStorage }),
          automaticSilentRenew: false,
        }),
    )
  }
  return manager
}

/** Redirects to the identity provider; returns to /auth/callback, then to `next`. */
export async function startOidcSignIn(config: AuthConfig, next: string) {
  const um = await userManager(config)
  await um.signinRedirect({ state: { next } })
}

/** Completes the redirect: stores the access token as the session and returns where to go. */
export async function completeOidcSignIn(config: AuthConfig): Promise<string> {
  const um = await userManager(config)
  const user = await um.signinRedirectCallback()
  setSession({
    accessToken: user.access_token,
    expiresAt: (user.expires_at ?? Math.floor(Date.now() / 1000) + 3600) * 1000,
    kind: 'oidc',
  })
  const state = user.state as { next?: string } | undefined
  return state?.next ?? '/'
}

/** Ends the IdP session too when the provider supports it; the local session is already gone. */
export async function oidcSignOut(config: AuthConfig) {
  try {
    const um = await userManager(config)
    await um.removeUser()
    await um.signoutRedirect()
  } catch {
    window.location.assign('/sign-in')
  }
}
