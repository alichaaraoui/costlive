import { useId, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router'
import { useQueryClient } from '@tanstack/react-query'
import { ArrowRight, Building2, KeyRound } from 'lucide-react'
import { accountKeys, devSignIn, fetchMe, roleLabel, useAuthConfig, useCreateOrganization, useDevUsers, useMe } from '../../api/account'
import { ApiError } from '../../api/client'
import { safeNext, setSession } from '../../auth/session'
import { useSession } from '../../auth/useAuth'
import { resetLiveConnection } from '../../live/connection'
import { Button } from '../../components/Button'
import { ErrorState } from '../../components/EmptyState'
import { SpinnerIcon } from '../../components/Icons'
import { Skeleton } from '../../components/Skeleton'
import { AuthFrame } from './AuthFrame'

const errorText = (e: unknown) => (e instanceof ApiError ? e.messages.join(' ') : e instanceof Error ? e.message : 'Something went wrong.')

/**
 * `/sign-in` (spec 05 §4a). Dev mode: pick a seeded user. OIDC mode: continue to the identity
 * provider. A signed-in user without a firm creates one here.
 */
export function SignInPage() {
  const [params] = useSearchParams()
  const next = safeNext(params.get('next'))
  const signedIn = useSession() !== null
  const me = useMe(signedIn)

  if (signedIn && me.data && !me.data.organization) return <CreateFirm next={next} />
  return <ChooseSignIn next={next} />
}

function ChooseSignIn({ next }: { next: string }) {
  const config = useAuthConfig()
  const devMode = config.data?.mode === 'dev'
  const users = useDevUsers(devMode)
  const navigate = useNavigate()
  const qc = useQueryClient()
  const [busy, setBusy] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const signInAs = async (email: string) => {
    setBusy(email)
    setError(null)
    try {
      const r = await devSignIn(email)
      setSession({ accessToken: r.accessToken, expiresAt: Date.parse(r.expiresAt), kind: 'dev' })
      resetLiveConnection()
      qc.removeQueries({ predicate: (q) => q.queryKey[0] !== accountKeys.authConfig[0] })
      const me = await fetchMe()
      qc.setQueryData(accountKeys.me, me)
      if (me.organization) navigate(next, { replace: true })
    } catch (e) {
      setError(errorText(e))
    } finally {
      setBusy(null)
    }
  }

  const sso = async () => {
    if (!config.data) return
    setBusy('sso')
    setError(null)
    try {
      const { startOidcSignIn } = await import('../../auth/oidc')
      await startOidcSignIn(config.data, next)
    } catch (e) {
      setError(errorText(e))
      setBusy(null)
    }
  }

  return (
    <AuthFrame title="Sign in" description="Live construction cost for your Revit and Rhino models.">
      {config.isError ? (
        <ErrorState title="Can’t reach the CostLive server" message={errorText(config.error)} onRetry={() => void config.refetch()} />
      ) : config.isLoading ? (
        <div className="flex flex-col gap-2" aria-busy="true">
          <Skeleton className="h-12 w-full" />
          <Skeleton className="h-12 w-full" />
        </div>
      ) : devMode ? (
        <div>
          <p className="eyebrow">Dev sign-in</p>
          <p className="mt-1 text-[13px] text-muted">Local development: pick a seeded user. No password, no identity provider.</p>
          {users.isError ? (
            <div className="mt-4">
              <ErrorState compact title="Couldn’t load dev users" message={errorText(users.error)} onRetry={() => void users.refetch()} />
            </div>
          ) : !users.data ? (
            <Skeleton className="mt-4 h-24 w-full" />
          ) : (
            <ul className="mt-4 divide-y divide-rule border-y border-rule" aria-label="Dev users">
              {users.data.map((u) => (
                <li key={u.email}>
                  <button
                    type="button"
                    onClick={() => void signInAs(u.email)}
                    disabled={busy !== null}
                    className="group flex w-full items-center gap-3 px-4 py-3 text-left transition-colors hover:bg-sheet-2 disabled:opacity-60"
                    aria-label={`Sign in as ${u.displayName}`}
                  >
                    <span aria-hidden="true" className="flex size-8 shrink-0 items-center justify-center rounded-full bg-sheet-3 text-[12px] font-medium text-ink-2">
                      {u.displayName.slice(0, 1)}
                    </span>
                    <span className="min-w-0 flex-1">
                      <span className="block truncate text-[13.5px] font-medium text-ink">{u.displayName}</span>
                      <span className="block truncate text-[12px] text-muted">
                        {u.email} · {u.organizationName} · {roleLabel[u.role]}
                      </span>
                    </span>
                    {busy === u.email ? <SpinnerIcon size={15} /> : <ArrowRight size={15} className="text-muted group-hover:text-ink" aria-hidden="true" />}
                  </button>
                </li>
              ))}
              {users.data.length === 0 && <li className="px-4 py-3 text-[13px] text-muted">No seeded users. Run the API in Development to seed Demo Firm.</li>}
            </ul>
          )}
        </div>
      ) : (
        <div>
          <p className="text-[13px] text-ink-2">Your firm signs in through single sign-on.</p>
          <Button variant="primary" className="mt-4 w-full" onClick={() => void sso()} disabled={busy !== null}>
            {busy === 'sso' ? <SpinnerIcon size={14} /> : <KeyRound size={14} aria-hidden="true" />}
            Continue with single sign-on
          </Button>
        </div>
      )}
      {error && (
        <p role="alert" className="mt-4 text-[12.5px] text-over">
          {error}
        </p>
      )}
      <p className="mt-5 border-t border-rule pt-4 text-[12px] text-muted">
        Just looking?{' '}
        <a href="/demo?demo=1" className="text-ink underline decoration-rule-strong underline-offset-4 hover:decoration-ink">
          Open the demo
        </a>{' '}
        with sample data, no account needed.
      </p>
    </AuthFrame>
  )
}

function CreateFirm({ next }: { next: string }) {
  const id = useId()
  const [name, setName] = useState('')
  const create = useCreateOrganization()
  const navigate = useNavigate()
  return (
    <AuthFrame title="Set up your firm" description="You’re signed in but not part of a firm yet. Create one, or ask a colleague for an invite link.">
      <form
        onSubmit={(e) => {
          e.preventDefault()
          if (!name.trim()) return
          create.mutate(name.trim(), { onSuccess: () => navigate(next, { replace: true }) })
        }}
      >
        <label htmlFor={id} className="mb-1.5 block text-[12.5px] font-medium text-ink-2">
          Firm name
        </label>
        <input id={id} value={name} onChange={(e) => setName(e.target.value)} placeholder="e.g. Studio North Architects" className="field" />
        {create.error && (
          <p role="alert" className="mt-2 text-[12.5px] text-over">
            {errorText(create.error)}
          </p>
        )}
        <Button type="submit" variant="primary" className="mt-4 w-full" disabled={create.isPending || !name.trim()}>
          {create.isPending ? <SpinnerIcon size={14} /> : <Building2 size={14} aria-hidden="true" />}
          Create firm
        </Button>
      </form>
    </AuthFrame>
  )
}
