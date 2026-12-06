import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import '@fontsource-variable/instrument-sans'
import { App } from './App'
import { applyStoredTheme } from './lib/theme'
import { demoRequested } from './lib/demoFlag'
import './styles/tokens.css'

applyStoredTheme()

async function boot() {
  // Demo mode (?demo=1 or /demo): fixtures + simulated live feed, loaded only when asked for.
  // `&host=rhino` tells the same model as a Rhino massing file.
  if (demoRequested()) {
    const { installDemo } = await import('./demo')
    installDemo({ host: new URLSearchParams(window.location.search).get('host') === 'rhino' ? 'Rhino' : undefined })
  }
  createRoot(document.getElementById('root')!).render(
    <StrictMode>
      <App />
    </StrictMode>,
  )
}

void boot()
