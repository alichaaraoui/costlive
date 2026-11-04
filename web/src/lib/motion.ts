import { useEffect, useRef, useState } from 'react'

export function prefersReducedMotion(): boolean {
  return typeof window.matchMedia === 'function' && window.matchMedia('(prefers-reduced-motion: reduce)').matches
}

/**
 * A number that eases to `target` when it changes (live total, hero figures). Jumps straight
 * there under prefers-reduced-motion, on first render, and in tests (no rAF in jsdom paths).
 */
export function useTweenedNumber(target: number, durationMs = 650): number {
  const [value, setValue] = useState(target)
  const from = useRef(target)
  const raf = useRef<number | null>(null)

  useEffect(() => {
    const start = from.current
    if (start === target) return
    if (prefersReducedMotion() || typeof requestAnimationFrame !== 'function' || import.meta.env.MODE === 'test') {
      from.current = target
      setValue(target)
      return
    }
    const t0 = performance.now()
    const step = (t: number) => {
      const k = Math.min(1, (t - t0) / durationMs)
      const eased = 1 - Math.pow(1 - k, 3)
      const v = start + (target - start) * eased
      from.current = v
      setValue(v)
      if (k < 1) raf.current = requestAnimationFrame(step)
    }
    raf.current = requestAnimationFrame(step)
    return () => {
      if (raf.current != null) cancelAnimationFrame(raf.current)
    }
  }, [target, durationMs])

  return value
}

/**
 * Keys whose value changed since the previous render's map (e.g. line totals by cost item).
 * Returns a set that stays populated for `holdMs` so rows can flash.
 */
export function useChangedKeys(values: ReadonlyMap<string, number>, holdMs = 1600): ReadonlySet<string> {
  const prev = useRef<ReadonlyMap<string, number> | null>(null)
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null)
  const [changed, setChanged] = useState<ReadonlySet<string>>(new Set())

  useEffect(() => {
    const before = prev.current
    prev.current = values
    if (!before) return
    const next = new Set<string>()
    for (const [k, v] of values) {
      const old = before.get(k)
      if (old === undefined || Math.abs(old - v) > 0.005) next.add(k)
    }
    if (next.size === 0) return
    setChanged(next)
    if (timer.current) clearTimeout(timer.current)
    timer.current = setTimeout(() => setChanged(new Set()), holdMs)
  }, [values, holdMs])

  useEffect(() => () => {
    if (timer.current) clearTimeout(timer.current)
  }, [])

  return changed
}
