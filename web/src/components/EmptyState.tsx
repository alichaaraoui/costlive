import type { ReactNode } from 'react'
import { AlertIcon, RefreshIcon } from './Icons'
import { Button } from './Button'

export function EmptyState({
  title,
  children,
  icon,
  action,
}: {
  title: string
  children?: ReactNode
  icon?: ReactNode
  action?: ReactNode
}) {
  return (
    <div className="flex flex-col items-center px-6 py-12 text-center">
      {icon && <div className="mb-4 text-muted">{icon}</div>}
      <h2 className="text-base font-semibold text-text">{title}</h2>
      {children && <div className="mt-2 max-w-md text-[13px] text-text-2">{children}</div>}
      {action && <div className="mt-5">{action}</div>}
    </div>
  )
}

/** Card-level API error with retry (spec 05 §6). Never a blank screen. */
export function ErrorState({
  title = 'Couldn’t load this',
  message,
  onRetry,
  compact = false,
}: {
  title?: string
  message?: string
  onRetry?: () => void
  compact?: boolean
}) {
  return (
    <div role="alert" className={`flex ${compact ? 'items-center gap-3 py-2' : 'flex-col items-center px-6 py-10 text-center'}`}>
      <AlertIcon size={compact ? 16 : 20} className="shrink-0 text-up" />
      <div className={compact ? 'min-w-0 flex-1' : 'mt-3'}>
        <p className="text-[13px] font-semibold text-text">{title}</p>
        {message && <p className="mt-0.5 text-xs text-muted">{message}</p>}
      </div>
      {onRetry && (
        <div className={compact ? '' : 'mt-4'}>
          <Button variant="secondary" size="sm" onClick={onRetry}>
            <RefreshIcon size={14} />
            Retry
          </Button>
        </div>
      )}
    </div>
  )
}
