import { useEffect } from 'react'
import { CircleAlert, CircleCheck, Info, TriangleAlert, X } from 'lucide-react'
import type { Toast } from './ProjectContext'

const icons = { info: Info, None: Info, Under: CircleCheck, Near: TriangleAlert, Over: CircleAlert }
const iconTone = { info: 'text-accent-ink', None: 'text-muted', Under: 'text-good', Near: 'text-near', Over: 'text-over' }
const edge = { info: 'before:bg-accent', None: 'before:bg-rule-strong', Under: 'before:bg-good', Near: 'before:bg-near-fill', Over: 'before:bg-over' }

function ToastItem({ toast, onDismiss }: { toast: Toast; onDismiss: (id: string) => void }) {
  const Icon = icons[toast.tone]
  useEffect(() => {
    const d = toast.duration ?? 6000
    if (d <= 0) return
    const t = setTimeout(() => onDismiss(toast.id), d)
    return () => clearTimeout(t)
  }, [toast.id, toast.duration, onDismiss])

  const urgent = toast.tone === 'Over' || toast.tone === 'Near'
  return (
    <li
      role={urgent ? 'alert' : 'status'}
      data-tone={toast.tone}
      className={`animate-toast-in pointer-events-auto relative flex w-full items-start gap-3 overflow-hidden rounded-[10px] border border-rule bg-sheet py-3 pr-2 pl-4 shadow-pop before:absolute before:inset-y-0 before:left-0 before:w-[3px] ${edge[toast.tone]}`}
    >
      <Icon size={17} strokeWidth={1.9} className={`mt-px shrink-0 ${iconTone[toast.tone]}`} aria-hidden="true" />
      <div className="min-w-0 flex-1">
        <p className="text-[13px] font-semibold text-ink">{toast.title}</p>
        {toast.body && <p className="mt-0.5 text-[12.5px] leading-snug text-muted">{toast.body}</p>}
      </div>
      <button
        type="button"
        aria-label="Dismiss"
        onClick={() => onDismiss(toast.id)}
        className="inline-flex size-7 shrink-0 items-center justify-center rounded-[6px] text-muted hover:bg-sheet-2 hover:text-ink"
      >
        <X size={14} aria-hidden="true" />
      </button>
    </li>
  )
}

/** Top-right stack (top-center in the narrow embedded pane). */
export function Toasts({ toasts, onDismiss, embedded = false }: { toasts: Toast[]; onDismiss: (id: string) => void; embedded?: boolean }) {
  return (
    <ol
      aria-label="Notifications"
      className={`pointer-events-none fixed z-[60] flex flex-col gap-2 ${embedded ? 'inset-x-2 top-2' : 'top-16 right-4 w-[min(380px,calc(100vw-32px))]'}`}
    >
      {toasts.map((t) => (
        <ToastItem key={t.id} toast={t} onDismiss={onDismiss} />
      ))}
    </ol>
  )
}
