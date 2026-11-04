import { render } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { routes } from '../routes'
import { installDemo, type DemoServer } from '../demo'

/**
 * Render the whole app on demo mode's in-browser server (fixtures + simulated hub), with the
 * simulated feed stopped: tests drive it with `server.tick()`.
 */
export function renderApp(path: string, prepare?: (server: DemoServer) => void) {
  const server = installDemo({ autoTick: false })
  prepare?.(server)
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: 30_000 } } })
  const router = createMemoryRouter(routes, { initialEntries: [path] })
  const utils = render(
    <QueryClientProvider client={qc}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  )
  return { server, router, ...utils }
}
