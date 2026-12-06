import { afterEach, describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { uninstallDemo } from '../demo'
import { renderApp } from '../test/renderApp'
import { DEMO_PROJECT_ID } from '../test/fixtures/demoEstimate'

const base = `/projects/${DEMO_PROJECT_ID}`
const slow = { timeout: 3000 }

afterEach(() => uninstallDemo())

describe('Rhino model (demo data, host=rhino)', () => {
  it('shows the host beside the live state in the top bar', async () => {
    renderApp(base, (s) => s.useRhinoHost())
    await screen.findByTestId('total-cost', {}, slow)
    const banner = screen.getByRole('banner')
    const status = await within(banner).findByRole('status', { name: /^Rhino connected · Massing\.3dm/ }, slow)
    expect(status).toHaveTextContent('Live· Rhino')
  })

  it('says Revit when the connector sends no host', async () => {
    renderApp(base)
    await screen.findByTestId('total-cost', {}, slow)
    const status = await within(screen.getByRole('banner')).findByRole('status', { name: /^Revit connected/ }, slow)
    expect(status).toHaveTextContent('Live· Revit')
  })

  it('offers to select in Rhino, not Revit, in the Rhino panel', async () => {
    renderApp(`${base}?embed=rhino`, (s) => s.useRhinoHost())
    const drivers = await screen.findByRole('region', { name: 'Top cost drivers' }, slow)
    await waitFor(() => expect(within(drivers).getAllByRole('button')[0]).toHaveAccessibleName(/Select \d+ elements in Rhino$/), slow)
    expect(screen.queryByText(/in Revit/)).not.toBeInTheDocument()
  })

  it('counts unclassified objects on the overview and links to their layers in Mapping', async () => {
    const user = userEvent.setup()
    renderApp(base, (s) => s.useRhinoHost())
    await screen.findByTestId('total-cost', {}, slow)
    const hero = screen.getByRole('region', { name: 'Estimated total' })
    const link = within(hero).getByRole('link', { name: /^2 objects unclassified/ })
    expect(link).toHaveTextContent('2 objects unclassified, 2 types unpriced (7 elements)')
    expect(link).toHaveAttribute('href', `${base}/library?tab=mapping`)
    expect(within(hero).getByRole('button', { name: 'Color model by cost' })).toHaveTextContent('Color model in Rhino')

    await user.click(link)
    const list = await screen.findByRole('list', { name: 'Unpriced types' }, slow)
    await waitFor(() => expect(within(list).getAllByText('Unclassified layer')).toHaveLength(2))
    expect(within(list).getByText('Site::Paving')).toBeInTheDocument()
    expect(within(list).getByText('Site::Planting::Lawn')).toBeInTheDocument()
    expect(within(list).getAllByText('1 object not in the estimate')).toHaveLength(2)
    expect(within(list).getAllByRole('button', { name: /in Rhino$/ }).length).toBeGreaterThan(0)
  })
})
