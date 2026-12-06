import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { uninstallDemo } from '../demo'
import { renderApp } from '../test/renderApp'
import { DEMO_PROJECT_ID, demoEstimateV1 } from '../test/fixtures/demoEstimate'

const base = `/projects/${DEMO_PROJECT_ID}`
const slow = { timeout: 3000 }

afterEach(() => uninstallDemo())

async function overviewReady() {
  return screen.findByTestId('total-cost', {}, slow)
}

describe('Overview (demo data)', () => {
  it('leads with the total, its range and the budget in one sentence', async () => {
    renderApp(base)
    const total = await overviewReady()
    expect(total).toHaveTextContent('$9.96M')
    expect(total).toHaveAttribute('title', '$9,956,591')
    const hero = screen.getByRole('region', { name: 'Estimated total' })
    expect(within(hero).getByTestId('range')).toHaveTextContent('Likely $8.46M – $11.95M · Schematic design')
    expect(within(hero).getByTestId('range')).toHaveAttribute('title', 'Likely between $8,463,102 and $11,947,909 at Schematic Design')
    expect(within(hero).getByText('+$46,344')).toBeInTheDocument()
    expect(screen.getByTestId('budget-headline')).toHaveTextContent('$143k under the $10.10M budget')
    expect(screen.getByText('Near budget')).toBeInTheDocument()
    expect(screen.getByRole('meter', { name: 'Estimate against budget' })).toHaveAttribute('aria-valuetext', expect.stringContaining('98.6%'))
  })

  it('keeps context to one quiet line: $/SF, priced share and the coverage link', async () => {
    renderApp(base)
    await overviewReady()
    const hero = screen.getByRole('region', { name: 'Estimated total' })
    expect(within(hero).getByTestId('context-line')).toHaveTextContent('$226.29 per SF · 98.8% priced')
    expect(within(hero).getByTestId('coverage')).toHaveTextContent('98.8%')
    expect(within(hero).getByRole('link', { name: '3 types unpriced (9 elements)' })).toHaveAttribute('href', `${base}/library?tab=mapping`)
    expect(within(hero).getByRole('button', { name: 'Color model by cost' })).toHaveTextContent('Color model in Revit')
    // Everything else lives on its own page now.
    expect(screen.queryByRole('region', { name: 'Top cost drivers' })).not.toBeInTheDocument()
    expect(screen.queryByText('Cost over time')).not.toBeInTheDocument()
    expect(screen.queryByText(/tCO₂e/)).not.toBeInTheDocument()
  })

  it('shows no coverage link once every type is priced', async () => {
    renderApp(base, (s) => {
      s.estimate = { ...s.estimate, unpriced: [], pricedCoverage: 1 }
    })
    await overviewReady()
    const hero = screen.getByRole('region', { name: 'Estimated total' })
    expect(within(hero).queryByRole('link', { name: /unpriced/ })).not.toBeInTheDocument()
  })

  it('lists divisions in UniFormat order, each linking to its lines', async () => {
    renderApp(base)
    await overviewReady()
    const card = screen.getByRole('region', { name: 'Cost by division' })
    const links = within(card).getAllByRole('link').filter((a) => a.getAttribute('href')?.includes('?open='))
    expect(links.map((a) => a.getAttribute('href')!.split('=')[1])).toEqual([
      'A10', 'B10', 'B20', 'B30', 'C10', 'C20', 'C30', 'D20', 'D30', 'D40', 'D50', 'G10',
    ])
    expect(within(card).getByText('$7,397,148')).toBeInTheDocument()
    expect(within(card).getByText('$9,956,591')).toBeInTheDocument()
  })

  it('updates live: new total and a toast when the budget is crossed', async () => {
    const { server } = renderApp(base)
    const total = await overviewReady()
    act(() => server.tick())
    await waitFor(() => expect(total).toHaveAttribute('title', `$${Math.round(server.estimate.totalCost).toLocaleString('en-US')}`))
    act(() => {
      for (let i = 0; i < 12 && server.estimate.budgetStatus !== 'Over'; i++) server.tick()
    })
    expect(server.estimate.budgetStatus).toBe('Over')
    const toasts = screen.getByRole('list', { name: 'Notifications' })
    expect(await within(toasts).findByText(/^Over budget by \$\d+k$/, {}, slow)).toBeInTheDocument()
    expect(screen.getByTestId('budget-headline')).toHaveTextContent(/^\$\d+k over the \$10\.10M budget$/)
    expect(screen.getByTestId('total-cost')).toHaveAttribute('title', `$${Math.round(server.estimate.totalCost).toLocaleString('en-US')}`)
  })

  it('shows the stale banner when Revit disconnects', async () => {
    renderApp(base, (s) => {
      s.connector = { ...s.connector, connected: false, lastSeenAt: new Date(Date.now() - 3 * 60_000).toISOString() }
    })
    await overviewReady()
    expect(await screen.findByText(/Revit disconnected\. Showing the last estimate from 3 min ago\./)).toBeInTheDocument()
    expect(screen.getByRole('status', { name: /Revit disconnected/ })).toHaveTextContent('Revit offline')
  })

  it('hides v2 extras gracefully when a v1 API leaves them out', async () => {
    renderApp(base, (s) => {
      s.estimate = demoEstimateV1
    })
    await overviewReady()
    expect(screen.queryByTestId('range')).not.toBeInTheDocument()
    // Budget status derived from variance when budgetStatus is missing.
    expect(screen.getByTestId('budget-headline')).toHaveTextContent('$143k under the $10.10M budget')
    expect(screen.getByText('Near budget')).toBeInTheDocument()
  })

  it('shows the no-model state for a project Revit never connected', async () => {
    renderApp('/projects/00000000-0000-0000-0000-00000000b003')
    expect(await screen.findByText('Open your model in Revit and click Connect', {}, slow)).toBeInTheDocument()
  })
})

describe('Breakdown', () => {
  it('top drivers view selects a driver’s elements in Revit and confirms it', async () => {
    const user = userEvent.setup()
    const { server } = renderApp(`${base}/breakdown`)
    await user.click(await screen.findByRole('button', { name: 'Top drivers' }, slow))
    const drivers = screen.getByRole('region', { name: 'Top cost drivers' })
    const items = within(drivers).getAllByRole('listitem')
    expect(items).toHaveLength(5)
    expect(items[0]).toHaveTextContent('Elevated slab assembly')
    const first = within(items[0]!).getByRole('button')
    await waitFor(() => expect(first).toBeEnabled())
    await user.click(first)
    expect(server.selections.at(-1)).toHaveLength(3)
    expect(await screen.findByText('Selecting 3 elements in Revit')).toBeInTheDocument()
  })

  it('top drivers cannot select while Revit is disconnected', async () => {
    renderApp(`${base}/breakdown?view=drivers`, (s) => {
      s.connector = { ...s.connector, connected: false, lastSeenAt: new Date(Date.now() - 3 * 60_000).toISOString() }
    })
    const drivers = await screen.findByRole('region', { name: 'Top cost drivers' }, slow)
    for (const b of within(drivers).getAllByRole('button')) expect(b).toBeDisabled()
  })

  it('shows carbon only when the column is switched on', async () => {
    const user = userEvent.setup()
    renderApp(`${base}/breakdown`)
    const carbon = await screen.findByRole('button', { name: 'Carbon' }, slow)
    expect(carbon).toHaveAttribute('aria-pressed', 'false')
    expect(screen.queryByRole('columnheader', { name: 'Carbon (t)' })).not.toBeInTheDocument()
    await user.click(carbon)
    expect(screen.getByRole('columnheader', { name: 'Carbon (t)' })).toBeInTheDocument()
    expect(screen.getByRole('option', { name: 'Most carbon' })).toBeInTheDocument()
  })
  it('expands a division, filters by source and searches', async () => {
    const user = userEvent.setup()
    renderApp(`${base}/breakdown`)
    const toggle = await screen.findByRole('button', { name: /Exterior Enclosure/ }, slow)
    expect(screen.queryByText('Curtain wall mullion, aluminum')).not.toBeInTheDocument()
    await user.click(toggle)
    expect(toggle).toHaveAttribute('aria-expanded', 'true')
    expect(screen.getByText('Curtain wall mullion, aluminum')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Room/ }))
    expect(screen.getByText('Floor finish, carpet tile')).toBeInTheDocument()
    expect(screen.queryByText('Curtain wall mullion, aluminum')).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /^All \d+/ }))
    await user.type(screen.getByRole('searchbox', { name: 'Search lines' }), 'mullion')
    await waitFor(() => expect(screen.queryByText('Floor finish, carpet tile')).not.toBeInTheDocument())
    expect(screen.getByText('Curtain wall mullion, aluminum')).toBeInTheDocument()
  })

  it('opens the division named in ?open=', async () => {
    renderApp(`${base}/breakdown?open=C30`)
    const toggle = await screen.findByRole('button', { name: /Interior Finishes/ }, slow)
    expect(toggle).toHaveAttribute('aria-expanded', 'true')
    expect(screen.getByText('Wall finish, paint (perimeter × height)')).toBeInTheDocument()
  })
})

describe('Options', () => {
  it('compares option sets side by side with per-division deltas', async () => {
    renderApp(`${base}/options`)
    const set = await screen.findByRole('region', { name: 'Design option set East facade' }, slow)
    expect(within(set).getByText('Metal panel instead of brick veneer: −$184k')).toBeInTheDocument()
    expect(within(set).getAllByText('−$184,187').length).toBeGreaterThan(0)
    expect(within(set).getByText('−$131k')).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Design option set Lobby roof' })).toBeInTheDocument()
  })
})

describe('Unpriced', () => {
  it('accepts a suggestion in one click and the type leaves the list after repricing', async () => {
    const user = userEvent.setup()
    const { server } = renderApp(`${base}/unpriced`)
    const accept = await screen.findByRole('button', { name: 'Accept Exterior wall assembly, metal panel on studs for SIP Panel 6in' }, slow)
    expect(screen.getByText('Strong match')).toBeInTheDocument()
    await user.click(accept)
    await waitFor(() => expect(screen.queryByText('SIP Panel 6in')).not.toBeInTheDocument(), slow)
    expect(server.estimate.unpriced.map((u) => u.typeName)).toEqual(['Entry Canopy 12ft', 'Bike Rack 6-Bike'])
  })
})

describe('Embedded Revit pane', () => {
  it('uses the same compact layout inside the Rhino panel (?embed=rhino)', async () => {
    renderApp(`${base}?embed=rhino`)
    expect(await overviewReady()).toHaveTextContent('$9.96M')
    expect(screen.getByRole('region', { name: 'Top cost drivers' })).toBeInTheDocument()
    expect(screen.queryByRole('navigation', { name: 'Project' })).not.toBeInTheDocument()
    expect(document.documentElement.dataset.embed).toBe('rhino')
  })

  it('shows total, budget, drivers and a working heatmap switch, without charts', async () => {
    const user = userEvent.setup()
    const { server } = renderApp(`${base}?embed=revit`)
    expect(await overviewReady()).toHaveTextContent('$9.96M')
    expect(screen.getByTestId('budget-headline')).toHaveTextContent('$143k under the $10.10M budget')
    expect(screen.getByRole('region', { name: 'Top cost drivers' })).toBeInTheDocument()
    expect(screen.getByText('Sample rates')).toBeInTheDocument()
    expect(screen.queryByText('Cost over time')).not.toBeInTheDocument()
    expect(screen.queryByRole('navigation', { name: 'Project' })).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: /Open full dashboard/ })).toHaveAttribute('href', `${window.location.origin}${base}`)

    const sw = screen.getByRole('switch', { name: 'Color model by cost' })
    await waitFor(() => expect(sw).toBeEnabled())
    await user.click(sw)
    await waitFor(() => expect(sw).toHaveAttribute('aria-checked', 'true'))
    expect(server.heatmap).toBe('cost')
    // The legend draws the buckets the hub returned (spec 04 §3), not a fixed ramp.
    const legend = await screen.findByRole('list', { name: 'Heatmap legend' })
    const buckets = server.heatmapFor('cost').buckets
    expect(within(legend).getAllByRole('listitem')).toHaveLength(buckets.length)
    expect(legend).toHaveTextContent(`${buckets[0]!.elementIds.length} elements`)
    await user.click(sw)
    await waitFor(() => expect(sw).toHaveAttribute('aria-checked', 'false'))
    expect(server.heatmap).toBeNull()
  })
})

describe('Shell, placeholders and settings', () => {
  it('navigates between screens from the rail', async () => {
    const user = userEvent.setup()
    renderApp(base)
    await overviewReady()
    const nav = screen.getAllByRole('navigation', { name: 'Project' })[0]!
    await user.click(within(nav).getByRole('link', { name: /Options/ }))
    expect(await screen.findByRole('heading', { name: 'Design options' }, slow)).toBeInTheDocument()
    await user.click(within(nav).getByRole('link', { name: /Library/ }))
    expect(await screen.findByRole('heading', { name: 'Library' }, slow)).toBeInTheDocument()
    expect(await screen.findByText('Pinned', {}, slow)).toBeInTheDocument()
    // Mapping is the Library's second tab; its count is the only badge in the rail.
    expect(within(nav).getByRole('link', { name: /Library/ })).toHaveTextContent('3')
    await user.click(screen.getByRole('button', { name: /Mapping/ }))
    expect(await screen.findByRole('list', { name: 'Unpriced types' }, slow)).toBeInTheDocument()
  })

  it('keeps the top bar to the project, the live dot and the account menu', async () => {
    renderApp(base)
    await overviewReady()
    const banner = screen.getByRole('banner')
    await waitFor(() => expect(within(banner).getByRole('button', { name: 'Switch project' })).toHaveTextContent('Demo Building'), slow)
    expect(await within(banner).findByRole('status', { name: /Revit connected/ }, slow)).toHaveTextContent('Live')
    expect(await within(banner).findByRole('button', { name: 'Account' }, slow)).toBeInTheDocument()
    expect(within(banner).queryByText(/Demo$/)).not.toBeInTheDocument()
    expect(within(banner).queryByText('Near budget')).not.toBeInTheDocument()
    expect(within(banner).queryByRole('button', { name: 'Color model by cost' })).not.toBeInTheDocument()
    expect(screen.getAllByText('Sample rates').length).toBeGreaterThan(0)
  })

  it('old Rates and Unpriced URLs open the Library tabs', async () => {
    const { router } = renderApp(`${base}/unpriced`)
    expect(await screen.findByRole('heading', { name: 'Library' }, slow)).toBeInTheDocument()
    expect(router.state.location.pathname).toBe(`${base}/library`)
    expect(router.state.location.search).toBe('?tab=mapping')
  })

  it('rates: upload → preview diff → commit a version → upgrade the project', async () => {
    const user = userEvent.setup()
    const { server } = renderApp(`${base}/rates`)
    const card = (await screen.findByRole('heading', { name: 'Import your rates' }, slow)).closest('section')!
    const file = new File(['xlsx'], 'firm-rates.xlsx', { type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' })
    await user.upload(card.querySelector('input[type="file"]') as HTMLInputElement, file)

    const review = (await screen.findByRole('heading', { name: 'Review the import' }, slow)).closest('section')!
    expect(review).toHaveTextContent('firm-rates.xlsx')
    const diff = within(review).getByRole('table', { name: /uploaded rate sheet/ })
    expect(within(diff).getAllByText('Changed').length).toBe(4)
    expect(within(diff).getByText('Added')).toBeInTheDocument()

    await user.click(within(review).getByRole('button', { name: 'Save as v1' }))
    expect(await screen.findByText('Saved as Demo Firm rates · v1', {}, slow)).toBeInTheDocument()
    const before = server.estimate.totalCost
    await user.click(screen.getByRole('button', { name: 'Upgrade project to v1' }))
    await waitFor(() => expect(server.project.libraryVersion?.id).toBe('libv-firm-1'), slow)
    expect(server.estimate.libraryName).toBe('Demo Firm rates · v1')
    expect(server.estimate.totalCost).toBeGreaterThan(before)
    expect(await screen.findByRole('button', { name: 'Project upgraded' }, slow)).toBeDisabled()
  })

  it('rates: a sheet with errors cannot be committed', async () => {
    const user = userEvent.setup()
    renderApp(`${base}/rates`)
    const card = (await screen.findByRole('heading', { name: 'Import your rates' }, slow)).closest('section')!
    await user.upload(card.querySelector('input[type="file"]') as HTMLInputElement, new File(['x'], 'rates-with-error.xlsx'))
    const review = (await screen.findByRole('heading', { name: 'Review the import' }, slow)).closest('section')!
    expect(within(review).getByText(/Unknown unit "bags"/)).toBeInTheDocument()
    expect(within(review).getByRole('button', { name: 'Save as v1' })).toBeDisabled()
  })

  it('reports: exports download, milestones freeze and compare with the current estimate', async () => {
    const user = userEvent.setup()
    const created: Blob[] = []
    const createObjectURL = vi.fn((b: Blob) => (created.push(b), 'blob:demo'))
    Object.assign(URL, { createObjectURL, revokeObjectURL: vi.fn() })
    const { server } = renderApp(`${base}/reports`)
    expect(await screen.findByRole('button', { name: /Print summary/ }, slow)).toBeEnabled()
    expect((await screen.findAllByText('SD 50% set', {}, slow)).length).toBeGreaterThan(0)

    await user.click(screen.getAllByRole('button', { name: /PDF/ })[0]!)
    await waitFor(() => expect(createObjectURL).toHaveBeenCalledTimes(1), slow)
    expect(created[0]!.type).toBe('application/pdf')

    await user.type(screen.getByLabelText('Name'), 'DD kickoff')
    await user.selectOptions(screen.getByLabelText('Stage'), 'DesignDevelopment')
    await user.click(screen.getByRole('button', { name: /Freeze current/ }))
    await waitFor(() => expect(server.milestones[0]?.name).toBe('DD kickoff'), slow)
    expect(server.milestones[0]?.stage).toBe('DesignDevelopment')

    await user.selectOptions(screen.getByLabelText('From milestone'), 'ms-sd50')
    const cmp = await screen.findByRole('table', { name: /SD 50% set compared with Current estimate/ }, slow)
    const totalRow = within(cmp).getByText('Total').closest('tr')!
    expect(totalRow).toHaveTextContent(/\+\$/)
  })

  it('settings save the budget and design stage through the API', async () => {
    const user = userEvent.setup()
    const { server } = renderApp(`${base}/settings`)
    const budget = await screen.findByLabelText('Construction budget', {}, slow)
    expect(budget).toHaveValue('10,100,000')
    await user.clear(budget)
    await user.type(budget, '9,800,000')
    await user.selectOptions(screen.getByLabelText('Stage'), 'DesignDevelopment')
    await user.click(screen.getByRole('button', { name: 'Save changes' }))
    await waitFor(() => expect(server.project.budget).toBe(9_800_000), slow)
    expect(server.project.designStage).toBe('DesignDevelopment')
    expect(server.estimate.range?.stage).toBe('DesignDevelopment')
    expect(server.estimate.budgetStatus).toBe('Over')
  })

  it('settings: escalation to the construction midpoint replaces the fixed markup', async () => {
    const user = userEvent.setup()
    const { server } = renderApp(`${base}/settings`)
    const midpoint = await screen.findByLabelText('Construction midpoint', {}, slow)
    await user.type(screen.getByLabelText('Annual rate'), '4')
    expect(screen.getByText(/Leave both empty/)).toBeInTheDocument()
    await user.type(midpoint, '2028-07-01')
    expect(screen.getByText(/Escalation \+7\.12% from the cost index date/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Save changes' }))
    await waitFor(() => expect(server.project.escalationRate).toBe(0.04), slow)
    expect(server.project.escalationMidpoint).toBe('2028-07-01')
    expect(server.estimate.markups.find((m) => m.name === 'Escalation')?.percent).toBe(0.0712)
  })

  it('switches theme from the account menu', async () => {
    const user = userEvent.setup()
    renderApp(base)
    await overviewReady()
    await user.click(await screen.findByRole('button', { name: 'Account' }, slow))
    await user.click(screen.getByRole('button', { name: 'Switch to dark theme' }))
    expect(document.documentElement.dataset.theme).toBe('dark')
    await user.click(screen.getByRole('button', { name: 'Switch to light theme' }))
    expect(document.documentElement.dataset.theme).toBe('light')
  })
})
