import type { ReactNode } from 'react'
import { AlertIcon, InfoIcon } from './Icons'

type Tone = 'warn' | 'error' | 'info'

const tones: Record<Tone, string> = {
  warn: 'bg-near-wash text-ink',
  error: 'bg-over-wash text-ink',
  info: 'bg-sheet-2 text-ink-2',
}
const iconTone: Record<Tone, string> = { warn: 'text-near', error: 'text-over', info: 'text-muted' }

export function Banner({ tone = 'info', children, action }: { tone?: Tone; children: ReactNode; action?: ReactNode }) {
  return (
    <div
      role={tone === 'info' ? 'status' : 'alert'}
      className={`animate-fade-up flex items-center gap-3 rounded-[6px] px-4 py-2.5 text-[13px] ${tones[tone]}`}
    >
      {tone === 'info' ? (
        <InfoIcon className={`shrink-0 ${iconTone[tone]}`} />
      ) : (
        <AlertIcon className={`shrink-0 ${iconTone[tone]}`} />
      )}
      <div className="min-w-0 flex-1">{children}</div>
      {action && <div className="shrink-0">{action}</div>}
    </div>
  )
}
