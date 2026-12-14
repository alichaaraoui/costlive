import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { routes } from '../routes'
import { ApiError, setTransport, type Transport } from '../api/client'
import { uninstallDemo } from '../demo'
import { setHubConnectionFactory } from '../live/connection'
import { setDemoActive } from '../lib/demoFlag'
import { getSession, setSession, setShareToken } from '../auth/session'
import { FakeHub } from '../test/fakeHub'
import { renderApp } from '../test/renderApp'
import { DEMO_PROJECT_ID } from '../test/fixtures/demoEstimate'

const base = `/projects/${DEMO_PROJECT_ID}`
const slow = { timeout: 3000 }

/** The real routes on a hand-written transport (not demo mode), so RequireAuth applies. */
function renderWith(path: string, transport: Transport) {
  setTransport(transport)
  setHubConnectionFactory(() => new FakeHub())
  setDemoActive(false)
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  const router = createMemoryRouter(routes, { initialEntries: [path] })
  render(
    <QueryClientProvider client={qc}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  )
  return router
}

const org = { id: 'o1', name: 'Demo Firm', slug: 'demo', role: 'owner' as const }
const me = { id: 'u1', email: 'demo@costlive.local', displayName: 'Demo User', organization: org, organizations: [org] }

beforeEach(() => localStorage.clear())
afterEach(() => {
  uninstallDemo()
  setShareToken(null)
  localStorage.clear()
})

describe('Sign-in (M11)', () => {
  it('Dev sign-in: picking a seeded user stores the token and opens the workspace', async () => {
    const user = userEvent.setup()
    const calls: string[] = []
    const router = renderWith('/sign-in', async (method, path) => {
      calls.push(`${method} ${path}`)
      if (path === '/api/auth/config') return { mode: 'dev' }
      if (path === '/api/dev/users')
        return [
          { email: 'demo@costlive.local', displayName: 'Demo User', organizationName: 'Demo Firm', role: 'owner' },
          { email: 'architect@costlive.local', displayName: 'Alex Architect', organizationName: 'Demo Firm', role: 'architect' },
        ]
      if (path === '/api/dev/sign-in') return { accessToken: 'jwt-123', expiresAt: new Date(Date.now() + 3_600_000).toISOString(), user: me }
      if (path === '/api/me') return me
      if (path === '/api/projects') return []
      throw new ApiError(404, 'nope')
    })
    const list = await screen.findByRole('list', { name: 'Dev users' }, slow)
    expect(within(list).getByText(/architect@costlive\.local · Demo Firm · Architect/)).toBeInTheDocument()
    await user.click(within(list).getByRole('button', { name: 'Sign in as Demo User' }))
    await waitFor(() => expect(router.state.location.pathname).toBe('/'), slow)
    expect(getSession()?.accessToken).toBe('jwt-123')
    expect(calls).toContain('POST /api/dev/sign-in')
    expect(await screen.findByText('No projects yet', {}, slow)).toBeInTheDocument()
  })

  it('a project route without a session goes to sign-in with next', async () => {
    const router = renderWith(base, async (_m, path) => {
      if (path === '/api/auth/config') return { mode: 'oidc', authority: 'https://auth.example', clientId: 'client_1' }
      throw new ApiError(404, 'nope')
    })
    await waitFor(() => expect(router.state.location.pathname).toBe('/sign-in'))
    expect(router.state.location.search).toBe(`?next=${encodeURIComponent(base)}`)
    expect(await screen.findByRole('button', { name: /Continue with single sign-on/ }, slow)).toBeInTheDocument()
  })

  it('a 401 clears the session and redirects to sign-in', async () => {
    setSession({ accessToken: 'expired', expiresAt: Date.now() + 3_600_000, kind: 'dev' })
    const router = renderWith('/', async (_m, path) => {
      if (path === '/api/me') throw new ApiError(401, 'Unauthorized')
      if (path === '/api/auth/config') return { mode: 'dev' }
      if (path === '/api/dev/users') return []
      throw new ApiError(404, 'nope')
    })
    await waitFor(() => expect(router.state.location.pathname).toBe('/sign-in'), slow)
    expect(getSession()).toBeNull()
    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
  })

  it('a signed-in user without a firm creates one', async () => {
    const user = userEvent.setup()
    setSession({ accessToken: 't', expiresAt: Date.now() + 3_600_000, kind: 'oidc' })
    let created = ''
    renderWith('/sign-in', async (method, path, body) => {
      if (path === '/api/me') return { ...me, organization: null, organizations: [] }
      if (path === '/api/organizations' && method === 'POST') {
        created = (body as { name: string }).name
        return me
      }
      if (path === '/api/projects') return []
      throw new ApiError(404, 'nope')
    })
    await user.type(await screen.findByLabelText('Firm name', {}, slow), 'Studio North')
    await user.click(screen.getByRole('button', { name: 'Create firm' }))
    await waitFor(() => expect(created).toBe('Studio North'))
  })
})

describe('Settings: team, devices, share links (M11, demo)', () => {
  it('team lists members and an owner creates an invite link', async () => {
    const user = userEvent.setup()
    const { server } = renderApp(`${base}/settings?tab=team`)
    const members = await screen.findByRole('list', { name: 'Members' }, slow)
    expect(within(members).getByText('Alex Architect')).toBeInTheDocument()
    expect(within(members).getByText('pa@studio.example')).toBeInTheDocument()
    await user.type(screen.getByLabelText('Email'), 'new@studio.example')
    await user.selectOptions(screen.getByLabelText('Role'), 'viewer')
    await user.click(screen.getByRole('button', { name: /Create invite/ }))
    const link = await screen.findByRole('textbox', { name: 'Invite link for new@studio.example' }, slow)
    expect((link as HTMLInputElement).value).toMatch(/\/invite\/cli_/)
    expect(server.members.at(-1)).toMatchObject({ email: 'new@studio.example', role: 'viewer', isPending: true })
  })

  it('an owner deletes the project after typing its name', async () => {
    const user = userEvent.setup()
    const { server, router } = renderApp(`${base}/settings`)
    await user.click(await screen.findByRole('button', { name: 'Delete project…' }, slow))
    const confirm = screen.getByRole('button', { name: 'Delete permanently' })
    expect(confirm).toBeDisabled()
    await user.type(screen.getByLabelText(/to confirm/), 'wrong name')
    expect(confirm).toBeDisabled()
    await user.clear(screen.getByLabelText(/to confirm/))
    await user.type(screen.getByLabelText(/to confirm/), server.project.name)
    await user.click(confirm)
    await waitFor(() => expect(router.state.location.pathname).toBe('/'))
    expect(server.deleted).toBe(true)
  })

  it('devices: a new token is shown once with a copy button, then listed by prefix; revoke works', async () => {
    const user = userEvent.setup()
    const { server } = renderApp(`${base}/settings?tab=devices`)
    await user.type(await screen.findByLabelText('Device name', {}, slow), 'Render box')
    await user.click(screen.getByRole('button', { name: /Create token/ }))
    const token = (await screen.findByRole('textbox', { name: 'Token for Render box' }, slow)) as HTMLInputElement
    expect(token.value).toMatch(/^cld_.{43}$/)
    expect(screen.getByRole('button', { name: 'Copy' })).toBeInTheDocument()
    const list = await screen.findByRole('list', { name: 'Device tokens' })
    await waitFor(() => expect(within(list).getByText('Render box')).toBeInTheDocument())
    expect(list).toHaveTextContent(token.value.slice(0, 8))
    expect(list).not.toHaveTextContent(token.value)
    await user.click(within(list).getByRole('button', { name: 'Revoke Studio workstation' }))
    await waitFor(() => expect(server.devices.find((d) => d.id === 'dev-1')?.revokedAt).toBeTruthy())
  })

  it('share links: create with expiry and permissions shows the link once', async () => {
    const user = userEvent.setup()
    const { server } = renderApp(`${base}/settings?tab=share`)
    const label = await screen.findByLabelText('Label', {}, slow)
    await user.clear(label)
    await user.type(label, 'Precon review')
    await user.selectOptions(screen.getByLabelText('Expires after'), '7')
    await user.click(screen.getByRole('checkbox', { name: 'Can propose rates' }))
    await user.click(screen.getByRole('button', { name: /Create share link/ }))
    expect(await screen.findByRole('textbox', { name: 'Share link: Precon review' }, slow)).toHaveValue(`${window.location.origin}/share/demo?demo=1`)
    expect(server.shareLinks[0]).toMatchObject({ label: 'Precon review', canComment: true, canProposeRates: false })
    const days = (Date.parse(server.shareLinks[0]!.expiresAt!) - Date.now()) / 86_400_000
    expect(Math.round(days)).toBe(7)
  })
})

describe('Review panel (M11, demo)', () => {
  it('shows the pending badge and accepting a proposal overrides the rate and re-prices', async () => {
    const user = userEvent.setup()
    const { server } = renderApp(`${base}/review`)
    const nav = screen.getAllByRole('navigation', { name: 'Project' })[0]!
    await waitFor(() => expect(within(nav).getByRole('link', { name: /Review/ })).toHaveTextContent('1'), slow)
    const before = server.estimate.totalCost
    await user.click(await screen.findByRole('button', { name: 'Accept B2010.30' }, slow))
    await waitFor(() => expect(server.proposals.find((p) => p.id === 'rp-1')?.status).toBe('accepted'), slow)
    expect(server.overrides).toEqual([expect.objectContaining({ costItemCode: 'B2010.30', rate: 38.5, libraryRate: 41.86 })])
    expect(server.estimate.totalCost).toBeLessThan(before)
    await user.click(screen.getByRole('button', { name: /Decided/ }))
    expect(await screen.findByText('Project rate override active.', {}, slow)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Remove override' }))
    await waitFor(() => expect(server.overrides).toHaveLength(0), slow)
  })

  it('a comment from the share link arrives live', async () => {
    const { server } = renderApp(`${base}/review`)
    await screen.findByRole('list', { name: 'Comments' }, slow)
    server.addComment({ targetKind: 'line', targetCode: 'B2020.21', body: 'Glass spec is triple glazed?', authorName: 'Dana' }, true)
    expect(await screen.findByText('Glass spec is triple glazed?', {}, slow)).toBeInTheDocument()
  })
})

describe('Shared GC view (M11, demo)', () => {
  it('renders the live estimate read-only and posts a rate proposal as a guest', async () => {
    const user = userEvent.setup()
    const { server } = renderApp('/share/demo')
    expect(await screen.findByTestId('shared-total', {}, slow)).toHaveTextContent('$9.96M')
    expect(screen.getByRole('heading', { name: 'Demo Building' })).toBeInTheDocument()
    expect(screen.getByText('Sample rates, not a licensed cost database')).toBeInTheDocument()
    expect(screen.queryByRole('navigation', { name: 'Project' })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /^B20\s*Exterior Enclosure/ }))
    await user.click(screen.getByRole('button', { name: 'Propose a rate for B2010.40' }))
    const dialog = await screen.findByRole('dialog', { name: 'Propose a rate' })
    await user.type(within(dialog).getByLabelText(/Your rate per SF/), '35.25')
    await user.type(within(dialog).getByLabelText('Your name and company'), 'Dana Ruiz')
    await user.click(within(dialog).getByRole('button', { name: 'Send proposal' }))
    await waitFor(() => expect(server.proposals[0]).toMatchObject({ costItemCode: 'B2010.40', proposedRate: 35.25, authorKind: 'guest', authorName: 'Dana Ruiz' }), slow)
    const list = await screen.findByRole('list', { name: 'Proposed rates' })
    expect(within(list).getByText(/\$38\.64 → \$35\.25/)).toBeInTheDocument()
  })
})
