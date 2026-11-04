import type { ReactNode } from 'react'
import { AlertIcon, RefreshIcon } from './Icons'
import { Button } from './Button'

export function EmptyState({
  title,
  children,
  icon,
  action,
  compact = false,
}: {
  title: string
  children?: ReactNode
  icon?: ReactNode
  action?: ReactNode
  compact?: boolean
}) {
  return (
    <div className={`flex flex-col items-center text-center ${compact ? 'px-4 py-8' : 'px-6 py-14'}`}>
      {icon && <div className="mb-4 text-faint">{icon}</div>}
      <h2 className={`${compact ? 'text-[14px]' : 'display text-[18px]'} font-semibold text-ink`}>{title}</h2>
      {children && <div className="mt-2 max-w-[440px] text-[13px] leading-relaxed text-muted">{children}</div>}
      {action && <div className="mt-5">{action}</div>}
    </div>
  )
}

/** Panel-level API error with retry (spec 05 §6). Never a blank screen. */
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
      <AlertIcon size={compact ? 16 : 20} className="shrink-0 text-over" />
      <div className={compact ? 'min-w-0 flex-1' : 'mt-3'}>
        <p className="text-[13px] font-semibold text-ink">{title}</p>
        {message && <p className="mt-0.5 text-[12px] text-muted">{message}</p>}
      </div>
      {onRetry && (
        <div className={compact ? '' : 'mt-4'}>
          <Button variant="secondary" size="sm" onClick={onRetry}>
            <RefreshIcon size={13} />
            Retry
          </Button>
        </div>
      )}
    </div>
  )
}
