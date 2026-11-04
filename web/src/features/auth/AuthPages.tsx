import { useEffect, useRef, useState } from 'react'
import { Navigate, Outlet, useLocation, useNavigate, useParams } from 'react-router'
import { useQueryClient } from '@tanstack/react-query'
import { Check, MailOpen } from 'lucide-react'
import { accountKeys, acceptInvite, devSignIn, fetchAuthConfig, roleLabel, useAuthConfig, useInvitePreview, useMe } from '../../api/account'
import { ApiError } from '../../api/client'
import { setSession, signInPath } from '../../auth/session'
import { useSession, useUnauthorizedRedirect } from '../../auth/useAuth'
import { resetLiveConnection } from '../../live/connection'
import { isDemoActive } from '../../lib/demoFlag'
import { formatDate } from '../../lib/format'
import { Button } from '../../components/Button'
import { ErrorState } from '../../components/EmptyState'
import { SpinnerIcon } from '../../components/Icons'
import { Skeleton } from '../../components/Skeleton'
import { DashboardSkeleton } from '../dashboard/DashboardStates'
import { AuthFrame } from './AuthFrame'

const errorText = (e: unknown) => (e instanceof ApiError ? e.messages.join(' ') : e instanceof Error ? e.message : 'Something went wrong.')

/**
 * Layout route for everything behind sign-in (`/`, `/projects/*`). Demo mode skips it. No session →
 * `/sign-in?next=…`; a user without a firm → the create-firm step on `/sign-in`.
 */
export function RequireAuth() {
  const location = useLocation()
  const session = useSession()
  const demo = isDemoActive()
  useUnauthorizedRedirect()
  const me = useMe(!demo && session !== null)

  if (demo) return <Outlet />
  if (!session) return <Navigate to={signInPath(location.pathname + location.search)} replace />
  if (me.isError) {
    return (
      <main className="mx-auto max-w-[640px] px-4 py-16">
        <ErrorState title="Couldn’t load your account" message={errorText(me.error)} onRetry={() => void me.refetch()} />
      </main>
    )
  }
  if (!me.data) return <DashboardSkeleton />
  if (!me.data.organization) return <Navigate to={signInPath(location.pathname + location.search)} replace />
  return <Outlet />
}

/** `/auth/callback`: finishes the OIDC redirect (authorization code + PKCE). */
export function AuthCallbackPage() {
  const navigate = useNavigate()
  const [error, setError] = useState<string | null>(null)
  const started = useRef(false)
  useEffect(() => {
    if (started.current) return
    started.current = true
    void (async () => {
      try {
        const config = await fetchAuthConfig()
        const { completeOidcSignIn } = await import('../../auth/oidc')
        const next = await completeOidcSignIn(config)
        resetLiveConnection()
        navigate(next.startsWith('/') && !next.startsWith('//') ? next : '/', { replace: true })
      } catch (e) {
        setError(errorText(e))
      }
    })()
  }, [navigate])
  return (
    <AuthFrame title={error ? 'Sign-in didn’t finish' : 'Signing you in…'}>
      {error ? (
        <ErrorState compact title="The identity provider’s answer couldn’t be used" message={error} onRetry={() => navigate('/sign-in', { replace: true })} />
      ) : (
        <div className="flex items-center gap-3 text-[13px] text-muted">
          <SpinnerIcon size={15} /> Checking the response from your identity provider.
        </div>
      )}
    </AuthFrame>
  )
}

/** `/invite/:token`: preview the invite, sign in if needed, accept. */
export function InvitePage() {
  const { token = '' } = useParams()
  const preview = useInvitePreview(token)
  const config = useAuthConfig()
  const session = useSession()
  const me = useMe(session !== null)
  const qc = useQueryClient()
  const navigate = useNavigate()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const accept = async () => {
    setBusy(true)
    setError(null)
    try {
      if (!session) {
        if (config.data?.mode !== 'dev') {
          const { startOidcSignIn } = await import('../../auth/oidc')
          await startOidcSignIn(config.data!, `/invite/${token}`)
          return
        }
        const r = await devSignIn(preview.data!.email)
        setSession({ accessToken: r.accessToken, expiresAt: Date.parse(r.expiresAt), kind: 'dev' })
        resetLiveConnection()
      }
      const updated = await acceptInvite(token)
      qc.clear()
      qc.setQueryData(accountKeys.me, updated)
      navigate('/', { replace: true })
    } catch (e) {
      setError(errorText(e))
      setBusy(false)
    }
  }

  const p = preview.data
  const wrongUser = !!session && !!me.data && !!p && me.data.email.toLowerCase() !== p.email.toLowerCase()
  return (
    <AuthFrame title="Join your team" description="An invite to a firm on CostLive.">
      {preview.isError ? (
        <ErrorState
          compact
          title={preview.error instanceof ApiError && preview.error.status === 404 ? 'This invite link isn’t valid' : 'Couldn’t load the invite'}
          message={preview.error instanceof ApiError && preview.error.status === 404 ? 'Ask the person who invited you for a new link.' : errorText(preview.error)}
        />
      ) : !p ? (
        <Skeleton className="h-28 w-full" />
      ) : (
        <div>
          <div className="flex items-start gap-3">
            <span className="flex size-9 shrink-0 items-center justify-center rounded-full bg-accent-wash text-accent-ink" aria-hidden="true">
              <MailOpen size={16} />
            </span>
            <div className="min-w-0">
              <p className="text-[14px] font-semibold text-ink">{p.organizationName}</p>
              <p className="mt-0.5 text-[13px] text-ink-2">
                {p.email} joins as <span className="font-medium">{roleLabel[p.role]}</span>
              </p>
              <p className="mt-0.5 text-[12px] text-muted">
                {p.status === 'pending' ? `Valid until ${formatDate(p.expiresAt)}` : `This invite is ${p.status}.`}
              </p>
            </div>
          </div>
          {p.status === 'pending' && (
            <>
              {wrongUser && (
                <p className="mt-4 text-[12.5px] text-near">
                  You’re signed in as {me.data!.email}. The invite is for {p.email}; sign out and sign in with that email.
                </p>
              )}
              <Button variant="primary" className="mt-5 w-full" onClick={() => void accept()} disabled={busy || wrongUser || !config.data}>
                {busy ? <SpinnerIcon size={14} /> : <Check size={14} aria-hidden="true" />}
                {session ? 'Accept invite' : config.data?.mode === 'dev' ? `Sign in as ${p.email} and accept` : 'Sign in to accept'}
              </Button>
            </>
          )}
          {error && (
            <p role="alert" className="mt-3 text-[12.5px] text-over">
              {error}
            </p>
          )}
        </div>
      )}
    </AuthFrame>
  )
}
