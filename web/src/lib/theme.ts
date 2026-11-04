import { useCallback, useEffect, useState } from 'react'

export type ThemeChoice = 'system' | 'light' | 'dark'

const KEY = 'costlive-theme'

function read(): ThemeChoice {
  try {
    const v = localStorage.getItem(KEY)
    return v === 'light' || v === 'dark' ? v : 'system'
  } catch {
    return 'system'
  }
}

/** Apply the stored choice before first paint (called from main.tsx). */
export function applyStoredTheme() {
  apply(read())
}

function apply(choice: ThemeChoice) {
  const root = document.documentElement
  if (choice === 'system') delete root.dataset.theme
  else root.dataset.theme = choice
}

function systemDark() {
  return typeof window.matchMedia === 'function' && window.matchMedia('(prefers-color-scheme: dark)').matches
}

/** Theme toggle: system → light → dark. `resolved` is what is on screen. */
export function useTheme() {
  const [choice, setChoice] = useState<ThemeChoice>(read)
  const [sysDark, setSysDark] = useState(systemDark)

  useEffect(() => {
    if (typeof window.matchMedia !== 'function') return
    const mq = window.matchMedia('(prefers-color-scheme: dark)')
    const on = () => setSysDark(mq.matches)
    mq.addEventListener?.('change', on)
    return () => mq.removeEventListener?.('change', on)
  }, [])

  const set = useCallback((c: ThemeChoice) => {
    setChoice(c)
    apply(c)
    try {
      if (c === 'system') localStorage.removeItem(KEY)
      else localStorage.setItem(KEY, c)
    } catch {
      // private mode: the choice lasts for this page only
    }
  }, [])

  const resolved: 'light' | 'dark' = choice === 'system' ? (sysDark ? 'dark' : 'light') : choice
  return { choice, resolved, set, toggle: () => set(resolved === 'dark' ? 'light' : 'dark') }
}
