// Demo mode: `?demo=1` (or the `/demo` route) runs the whole app on fixtures with a simulated
// live feed. The flag sticks for the tab (sessionStorage) so in-app navigation keeps it;
// `?demo=0` turns it off.
const KEY = 'costlive-demo'

/** The Demo Building's id in fixtures and demo mode. */
export const DEMO_PROJECT_ID = '00000000-0000-0000-0000-00000000b001'

let active = false

export function demoRequested(loc: Pick<Location, 'search' | 'pathname'> = window.location): boolean {
  const q = new URLSearchParams(loc.search).get('demo')
  const route = loc.pathname === '/demo'
  try {
    if (q === '0') sessionStorage.removeItem(KEY)
    if (q === '1' || route) sessionStorage.setItem(KEY, '1')
    return q !== '0' && (q === '1' || route || sessionStorage.getItem(KEY) === '1')
  } catch {
    return q === '1' || route
  }
}

export function setDemoActive(v: boolean) {
  active = v
}

export function isDemoActive(): boolean {
  return active
}
