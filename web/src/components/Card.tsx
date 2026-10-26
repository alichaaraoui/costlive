import { useId, type ReactNode } from 'react'

interface CardProps {
  title?: ReactNode
  subtitle?: ReactNode
  action?: ReactNode
  children: ReactNode
  className?: string
  bodyClassName?: string
  id?: string
}

export function Card({ title, subtitle, action, children, className = '', bodyClassName = '', id }: CardProps) {
  const autoId = useId()
  const headingId = id ? `${id}-title` : autoId
  return (
    <section
      id={id}
      aria-labelledby={title ? headingId : undefined}
      className={`rounded-xl border border-border bg-surface shadow-card ${className}`}
    >
      {(title || action) && (
        <header className="flex items-start justify-between gap-3 px-5 pt-4">
          <div className="min-w-0">
            {title && (
              <h2 id={headingId} className="text-[13px] font-semibold tracking-[0.01em] text-text">
                {title}
              </h2>
            )}
            {subtitle && <p className="mt-0.5 text-xs text-muted">{subtitle}</p>}
          </div>
          {action && <div className="shrink-0">{action}</div>}
        </header>
      )}
      <div className={`px-5 pt-3 pb-5 ${bodyClassName}`}>{children}</div>
    </section>
  )
}
