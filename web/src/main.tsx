import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import '@fontsource-variable/inter'
import '@fontsource-variable/inter-tight'
import '@fontsource/ibm-plex-mono/400.css'
import '@fontsource/ibm-plex-mono/500.css'
import { App } from './App'
import { applyStoredTheme } from './lib/theme'
import { demoRequested } from './lib/demoFlag'
import './styles/tokens.css'

applyStoredTheme()

async function boot() {
  // Demo mode (?demo=1 or /demo): fixtures + simulated live feed, loaded only when asked for.
  if (demoRequested()) {
    const { installDemo } = await import('./demo')
    installDemo()
  }
  createRoot(document.getElementById('root')!).render(
    <StrictMode>
      <App />
    </StrictMode>,
  )
}

void boot()
