import { useId, type ReactNode } from 'react'

interface PanelProps {
  title?: ReactNode
  subtitle?: ReactNode
  action?: ReactNode
  children: ReactNode
  className?: string
  bodyClassName?: string
  id?: string
  /** Accessible name when the visible title is not plain text. */
  label?: string
}

/**
 * A sheet on the paper: hairline border, no shadow. The title is an uppercase eyebrow; the
 * subtitle says what the numbers mean in plain words.
 */
export function Card({ title, subtitle, action, children, className = '', bodyClassName = '', id, label }: PanelProps) {
  const autoId = useId()
  const headingId = id ? `${id}-title` : autoId
  return (
    <section
      id={id}
      aria-labelledby={title && !label ? headingId : undefined}
      aria-label={label}
      className={`min-w-0 rounded-[10px] border border-rule bg-sheet ${className}`}
    >
      {(title || action) && (
        <header className="flex items-start justify-between gap-4 px-5 pt-[18px] sm:px-6">
          <div className="min-w-0">
            {title && (
              <h2 id={headingId} className="eyebrow">
                {title}
              </h2>
            )}
            {subtitle && <p className="mt-1 text-[13px] text-muted">{subtitle}</p>}
          </div>
          {action && <div className="-mt-1 flex shrink-0 items-center gap-2">{action}</div>}
        </header>
      )}
      <div className={`px-5 pt-4 pb-5 sm:px-6 ${bodyClassName}`}>{children}</div>
    </section>
  )
}

/** Page heading: title, one line of context, actions on the right. */
export function PageHeader({
  title,
  description,
  actions,
  eyebrow,
}: {
  title: string
  description?: ReactNode
  actions?: ReactNode
  eyebrow?: ReactNode
}) {
  return (
    <div className="flex flex-wrap items-end justify-between gap-x-6 gap-y-3 pb-6">
      <div className="min-w-0">
        {eyebrow && <div className="eyebrow mb-2">{eyebrow}</div>}
        <h1 className="display text-[26px] leading-tight font-semibold text-ink">{title}</h1>
        {description && <p className="mt-1.5 max-w-[640px] text-[14px] text-muted">{description}</p>}
      </div>
      {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
    </div>
  )
}
