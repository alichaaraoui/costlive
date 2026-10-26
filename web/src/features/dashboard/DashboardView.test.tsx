import { describe, expect, it, vi } from 'vitest'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { MemoryRouter } from 'react-router'
import type { ProjectDetail } from '../../types/api'
import type { ConnectorStatus, EstimateDto } from '../../types/contracts'
import { DEMO_PROJECT_ID, demoEstimate } from '../../test/fixtures/demoEstimate'
import { DashboardView, type DashboardViewProps } from './DashboardView'
import { EmbeddedDashboard } from './EmbeddedDashboard'
import { TopBar } from './TopBar'

const now = Date.parse('2026-10-25T14:35:08Z')

const connected: ConnectorStatus = {
  projectId: DEMO_PROJECT_ID,
  connected: true,
  modelTitle: 'Demo Building.rvt',
  revitVersion: 'fake',
  lastSeenAt: '2026-10-25T14:35:06Z',
}

const project: ProjectDetail = {
  id: DEMO_PROJECT_ID,
  name: 'Demo Building',
  buildingType: 'mixed-use',
  budget: 9_800_000,
  locationFactor: { id: 'loc-clt', regionCode: 'US-NC-CLT', name: 'Charlotte, NC', factor: 0.92, isSample: true },
  costLibrary: { id: 'lib-1', name: 'Sample Library 2026', source: 'sample', isSample: true },
  connector: connected,
}

function renderView(overrides: Partial<DashboardViewProps> = {}) {
  const props: DashboardViewProps = {
    projectId: DEMO_PROJECT_ID,
    project,
    estimate: demoEstimate,
    connector: connected,
    hubState: 'live',
    liveError: null,
    onRetryLive: vi.fn(),
    feed: [],
    timeline: undefined,
    timelineLoading: false,
    timelineError: null,
    onRetryTimeline: vi.fn(),
    canSelect: true,
    onSelect: vi.fn(),
    now,
    ...overrides,
  }
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(
    <QueryClientProvider client={qc}>
      <MemoryRouter>
        <DashboardView {...props} />
      </MemoryRouter>
    </QueryClientProvider>,
  )
  return props
}

describe('DashboardView with the Demo Building estimate', () => {
  it('renders the hero row', () => {
    renderView()
    const total = screen.getByTestId('total-cost')
    expect(total).toHaveTextContent('$9.56M')
    expect(total).toHaveAttribute('title', '$9,558,684')
    expect(screen.getByText('$217.24')).toBeInTheDocument()
    expect(screen.getByText('44,000 SF GFA')).toBeInTheDocument()
    expect(screen.getByText('Under by $241k')).toBeInTheDocument()
    expect(screen.getByText('99.5%')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /1 type unpriced/ })).toHaveTextContent('(3 elements)')
  })

  it('renders divisions sorted by code with markups and total', () => {
    renderView()
    const card = screen.getByRole('region', { name: 'Cost by division' })
    const names = within(card)
      .getAllByRole('button', { expanded: false })
      .map((b) => b.querySelector('span span')?.textContent)
    expect(names).toEqual([
      'Foundations',
      'Superstructure',
      'Exterior Enclosure',
      'Roofing',
      'Interior Construction',
      'Stairs',
      'Interior Finishes',
      'Plumbing',
      'HVAC',
      'Fire Protection',
      'Electrical',
    ])
    expect(within(card).getByText('$7,101,527')).toBeInTheDocument()
    expect(within(card).getByText('General Conditions')).toBeInTheDocument()
    expect(within(card).getByText('$9,558,684')).toBeInTheDocument()
  })

  it('expands a division into its lines and selects elements', async () => {
    const user = userEvent.setup()
    const props = renderView()
    await user.click(screen.getByRole('button', { name: /Exterior Enclosure/ }))
    const table = screen.getByRole('table', { name: 'Exterior Enclosure line items' })
    expect(within(table).getByText('Exterior wall, brick veneer on backup')).toBeInTheDocument()
    expect(within(table).getByText('$34.96')).toBeInTheDocument()
    await user.click(within(table).getByRole('button', { name: /Select 1 Curtain wall/ }))
    expect(props.onSelect).toHaveBeenCalledWith([100025])
  })

  it('lists the top 5 drivers and the unpriced SIP walls', () => {
    renderView()
    const drivers = screen.getByRole('region', { name: 'Top cost drivers' })
    expect(within(drivers).getAllByRole('listitem')).toHaveLength(5)
    expect(within(drivers).getAllByRole('listitem')[0]).toHaveTextContent('Elevated concrete slab')
    const unpriced = screen.getByRole('region', { name: 'Unpriced types' })
    expect(within(unpriced).getByText('SIP Panel 6in')).toBeInTheDocument()
    expect(within(unpriced).getByRole('button', { name: 'Assign…' })).toBeEnabled()
  })

  it('shows the offline banner and disables selection when Revit disconnects', () => {
    renderView({
      connector: { ...connected, connected: false, lastSeenAt: '2026-10-25T14:32:08Z' },
      canSelect: false,
    })
    expect(screen.getByRole('alert')).toHaveTextContent('Revit disconnected. Showing the last estimate from 3 min ago.')
    const drivers = screen.getByRole('region', { name: 'Top cost drivers' })
    for (const b of within(drivers).getAllByRole('button')) expect(b).toBeDisabled()
  })

  it('shows the no-model empty state at revision 0', () => {
    const empty: EstimateDto = {
      ...demoEstimate,
      revision: 0,
      totalCost: 0,
      directCost: 0,
      divisions: [],
      topDrivers: [],
      unpriced: [],
      lastChange: null,
    }
    renderView({ estimate: empty })
    expect(screen.getByText('Open your model in Revit and click Connect')).toBeInTheDocument()
  })

  it('shows skeletons while loading and an error with retry when the server is unreachable', async () => {
    const user = userEvent.setup()
    renderView({ estimate: null, hubState: 'connecting' })
    expect(screen.getByLabelText('Loading estimate')).toBeInTheDocument()

    document.body.innerHTML = ''
    const props = renderView({ estimate: null, hubState: 'offline', liveError: new Error('Failed to fetch') })
    expect(screen.getByText('Can’t reach the CostLive server')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Retry' }))
    expect(props.onRetryLive).toHaveBeenCalled()
  })
})

describe('TopBar and embedded mode', () => {
  it('shows the live status pill and SAMPLE DATA badge', () => {
    render(
      <MemoryRouter>
        <TopBar projectName="Demo Building" connector={connected} hubState="live" now={now} isSampleData />
      </MemoryRouter>,
    )
    expect(screen.getByRole('status')).toHaveTextContent('Revit live · Demo Building.rvt · just now')
    expect(screen.getByText('Sample data')).toBeInTheDocument()
  })

  it('renders the compact layout without timeline or settings', () => {
    render(
      <EmbeddedDashboard
        projectId={DEMO_PROJECT_ID}
        projectName="Demo Building"
        estimate={demoEstimate}
        connector={connected}
        hubState="live"
        liveError={null}
        onRetryLive={vi.fn()}
        canSelect
        onSelect={vi.fn()}
        now={now}
      />,
    )
    expect(screen.getByTestId('total-cost')).toHaveTextContent('$9.56M')
    expect(screen.getByText('1 type unpriced')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: /Open full dashboard/ })).toHaveAttribute(
      'href',
      `${window.location.origin}/projects/${DEMO_PROJECT_ID}`,
    )
    expect(screen.queryByText('Cost over time')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Project settings' })).not.toBeInTheDocument()
  })
})
