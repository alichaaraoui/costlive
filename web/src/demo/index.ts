import { setTransport } from '../api/client'
import { setHubConnectionFactory } from '../live/connection'
import { setDemoActive } from '../lib/demoFlag'
import { DemoHub } from './demoHub'
import { DemoServer } from './demoServer'
import { createDemoTransport } from './demoTransport'

export { DemoServer, DEMO_TICK_MS } from './demoServer'
export { DemoHub } from './demoHub'

/**
 * Swap the REST transport and the hub for in-browser fakes. Returns the server driving them.
 * `autoTick: false` keeps the simulated feed still (tests call `server.tick()` themselves);
 * `host: 'Rhino'` plays the Rhino massing file instead of the Revit model.
 */
export function installDemo(options: { autoTick?: boolean; host?: 'Rhino' } = {}): DemoServer {
  const server = new DemoServer()
  if (options.host === 'Rhino') server.useRhinoHost()
  if (options.autoTick === false) server.start = () => {}
  setTransport(createDemoTransport(server))
  setHubConnectionFactory(() => new DemoHub(server))
  setDemoActive(true)
  return server
}

export function uninstallDemo() {
  setTransport(null)
  setHubConnectionFactory(null)
  setDemoActive(false)
}
