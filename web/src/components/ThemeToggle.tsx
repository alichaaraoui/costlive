import { Moon, Sun } from 'lucide-react'
import { useTheme } from '../lib/theme'

/** Quiet icon button that flips light / dark (spec 05 §2). */
export function ThemeToggle() {
  const { resolved, toggle } = useTheme()
  const dark = resolved === 'dark'
  return (
    <button
      type="button"
      onClick={toggle}
      aria-label={dark ? 'Switch to light theme' : 'Switch to dark theme'}
      title={dark ? 'Light theme' : 'Dark theme'}
      className="inline-flex size-8 shrink-0 items-center justify-center rounded-[6px] text-muted transition-colors hover:bg-sheet-2 hover:text-ink"
    >
      {dark ? <Sun size={15} strokeWidth={1.5} aria-hidden="true" /> : <Moon size={15} strokeWidth={1.5} aria-hidden="true" />}
    </button>
  )
}
