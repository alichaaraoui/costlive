import { useEffect, useId, useRef, useState, type ReactNode } from 'react'

/**
 * Minimal disclosure popover: a button that opens a panel below it. Escape and outside
 * clicks close it; focus returns to the trigger.
 */
export function Popover({
  trigger,
  label,
  children,
  align = 'end',
  triggerClassName = '',
  panelClassName = '',
  placement = 'bottom',
}: {
  trigger: ReactNode | ((open: boolean) => ReactNode)
  label: string
  children: ReactNode | ((close: () => void) => ReactNode)
  align?: 'start' | 'end'
  triggerClassName?: string
  panelClassName?: string
  placement?: 'bottom' | 'top'
}) {
  const [open, setOpen] = useState(false)
  const root = useRef<HTMLDivElement>(null)
  const btn = useRef<HTMLButtonElement>(null)
  const id = useId()

  useEffect(() => {
    if (!open) return
    const onDown = (e: MouseEvent) => {
      if (!root.current?.contains(e.target as Node)) setOpen(false)
    }
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        setOpen(false)
        btn.current?.focus()
      }
    }
    document.addEventListener('mousedown', onDown)
    document.addEventListener('keydown', onKey)
    return () => {
      document.removeEventListener('mousedown', onDown)
      document.removeEventListener('keydown', onKey)
    }
  }, [open])

  const close = () => {
    setOpen(false)
    btn.current?.focus()
  }

  return (
    <div ref={root} className="relative">
      <button
        ref={btn}
        type="button"
        aria-expanded={open}
        aria-controls={id}
        aria-label={label}
        onClick={() => setOpen((o) => !o)}
        className={triggerClassName}
      >
        {typeof trigger === 'function' ? trigger(open) : trigger}
      </button>
      {open && (
        <div
          id={id}
          role="dialog"
          aria-label={label}
          className={`animate-fade-up absolute z-50 rounded-[10px] border border-rule bg-sheet shadow-pop ${placement === 'bottom' ? 'top-[calc(100%+6px)]' : 'bottom-[calc(100%+6px)]'} ${align === 'end' ? 'right-0' : 'left-0'} ${panelClassName}`}
        >
          {typeof children === 'function' ? children(close) : children}
        </div>
      )}
    </div>
  )
}
