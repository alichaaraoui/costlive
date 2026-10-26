import type { ReactNode } from 'react'
import { AlertIcon, InfoIcon } from './Icons'

type Tone = 'warn' | 'error' | 'info'

const tones: Record<Tone, string> = {
  warn: 'border-warn-border bg-warn-wash text-warn',
  error: 'border-up/30 bg-up-wash text-up',
  info: 'border-border bg-surface-2 text-text-2',
}

export function Banner({ tone = 'info', children, action }: { tone?: Tone; children: ReactNode; action?: ReactNode }) {
  return (
    <div
      role={tone === 'info' ? 'status' : 'alert'}
      className={`flex items-center gap-3 rounded-lg border px-4 py-2.5 text-[13px] font-medium ${tones[tone]}`}
    >
      {tone === 'info' ? <InfoIcon className="shrink-0" /> : <AlertIcon className="shrink-0" />}
      <div className="min-w-0 flex-1">{children}</div>
      {action && <div className="shrink-0">{action}</div>}
    </div>
  )
}
