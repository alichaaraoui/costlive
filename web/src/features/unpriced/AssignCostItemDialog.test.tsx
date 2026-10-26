import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import type { CostItemDto } from '../../types/api'
import type { UnpricedTypeDto } from '../../types/contracts'
import { filterItemsForCategory, quantitySourceForUnit } from '../../lib/categories'
import { AssignCostItemDialog } from './AssignCostItemDialog'
import { DEMO_PROJECT_ID } from '../../test/fixtures/demoEstimate'

const item = (code: string, description: string, unit: string, rate: number): CostItemDto => ({
  code,
  uniformat: code.slice(0, 5),
  description,
  unit,
  rate,
  wasteFactor: 0,
})

const library: CostItemDto[] = [
  item('A1010.10', 'Spread footings, cast-in-place', 'CY', 650),
  item('B1010.30', 'Concrete column', 'CY', 1150),
  item('B1010.40', 'Steel column, wide flange', 'LF', 185),
  item('B2010.20', 'Exterior wall, CMU', 'SF', 28.5),
  item('B2010.40', 'Exterior wall, metal panel on studs', 'SF', 42),
  item('B2020.10', 'Window, fixed/operable, average', 'EA', 1250),
  item('C1010.10', 'Partition, gypsum on metal studs', 'SF', 14),
  item('C1020.10', 'Interior door, single', 'EA', 1850),
  item('C2010.20', 'Railing', 'LF', 185),
  item('D30.ALW', 'HVAC allowance', 'GSF', 32),
]

const codes = (items: CostItemDto[]) => items.map((i) => i.code)

describe('filterItemsForCategory', () => {
  it('keeps only units valid for the category and never GSF', () => {
    expect(codes(filterItemsForCategory(library, 'OST_Walls'))).toEqual(['B2010.20', 'B2010.40', 'C1010.10'])
    expect(codes(filterItemsForCategory(library, 'OST_Doors'))).toEqual(['B2020.10', 'C1020.10'])
    expect(codes(filterItemsForCategory(library, 'OST_Windows'))).toEqual(['B2020.10', 'C1020.10'])
    expect(codes(filterItemsForCategory(library, 'OST_StairsRailing'))).toEqual(['B1010.40', 'C2010.20'])
    expect(codes(filterItemsForCategory(library, 'OST_StructuralFoundation'))).toEqual(['A1010.10', 'B1010.30'])
    expect(codes(filterItemsForCategory(library, 'OST_StructuralColumns'))).toEqual([
      'A1010.10',
      'B1010.30',
      'B1010.40',
      'C2010.20',
    ])
    expect(filterItemsForCategory(library, 'OST_Furniture')).toEqual([])
  })

  it('picks the quantity source from the unit', () => {
    expect(quantitySourceForUnit('SF')).toBe('Area')
    expect(quantitySourceForUnit('CY')).toBe('Volume')
    expect(quantitySourceForUnit('LF')).toBe('Length')
    expect(quantitySourceForUnit('EA')).toBe('Count')
    expect(quantitySourceForUnit('GSF')).toBeNull()
  })
})

describe('AssignCostItemDialog', () => {
  const sip: UnpricedTypeDto = {
    category: 'OST_Walls',
    familyName: 'Basic Wall',
    typeName: 'SIP Panel 6in',
    count: 3,
    elementIds: [100142, 100143, 100144],
  }
  let fetchMock: ReturnType<typeof vi.fn>

  beforeEach(() => {
    fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      if (url.startsWith('/api/cost-libraries/lib-1/items')) {
        return new Response(JSON.stringify(library), { status: 200, headers: { 'content-type': 'application/json' } })
      }
      if (url === `/api/projects/${DEMO_PROJECT_ID}/mapping-rules` && init?.method === 'POST') {
        const body = JSON.parse(String(init.body)) as Record<string, unknown>
        return new Response(JSON.stringify({ id: 30, scope: 'project', priority: 1000, ...body }), {
          status: 201,
          headers: { 'content-type': 'application/json' },
        })
      }
      return new Response('{}', { status: 404, headers: { 'content-type': 'application/json' } })
    })
    vi.stubGlobal('fetch', fetchMock)
  })

  afterEach(() => vi.unstubAllGlobals())

  function renderDialog(type: UnpricedTypeDto, onSaved = vi.fn(), onClose = vi.fn()) {
    const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    render(
      <QueryClientProvider client={qc}>
        <AssignCostItemDialog
          projectId={DEMO_PROJECT_ID}
          libraryId="lib-1"
          isSampleLibrary
          type={type}
          onSaved={onSaved}
          onClose={onClose}
        />
      </QueryClientProvider>,
    )
    return { onSaved, onClose }
  }

  it('lists only SF items for a wall type', async () => {
    renderDialog(sip)
    expect(await screen.findByText('Exterior wall, CMU')).toBeInTheDocument()
    expect(screen.getByText('Partition, gypsum on metal studs')).toBeInTheDocument()
    expect(screen.queryByText('Interior door, single')).not.toBeInTheDocument()
    expect(screen.queryByText('Railing')).not.toBeInTheDocument()
    expect(screen.queryByText('HVAC allowance')).not.toBeInTheDocument()
    expect(screen.getAllByRole('radio')).toHaveLength(3)
  })

  it('lists only EA items for a door type', async () => {
    renderDialog({ ...sip, category: 'OST_Doors', familyName: 'Single-Flush', typeName: 'Pocket 36x84' })
    expect(await screen.findByText('Interior door, single')).toBeInTheDocument()
    expect(screen.getAllByRole('radio')).toHaveLength(2)
  })

  it('POSTs an exact-type rule with the quantity source from the unit', async () => {
    const user = userEvent.setup()
    const { onSaved, onClose } = renderDialog(sip)
    await user.click(await screen.findByRole('radio', { name: /metal panel on studs/i }))
    await user.click(screen.getByRole('button', { name: 'Assign to this type' }))

    await waitFor(() => expect(onSaved).toHaveBeenCalledWith(sip))
    expect(onClose).toHaveBeenCalled()
    const post = fetchMock.mock.calls.find(([, init]) => (init as RequestInit | undefined)?.method === 'POST')!
    expect(JSON.parse(String((post[1] as RequestInit).body))).toEqual({
      category: 'OST_Walls',
      typeNameEquals: 'SIP Panel 6in',
      costItemCode: 'B2010.40',
      quantitySource: 'Area',
    })
  })
})
