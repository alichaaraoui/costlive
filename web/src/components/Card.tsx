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
 * A section of the page. No box: one hairline above it, whitespace around it. The title is a
 * sentence-case heading; the subtitle says what the numbers mean in plain words.
 */
export function Card({ title, subtitle, action, children, className = '', bodyClassName = '', id, label }: PanelProps) {
  const autoId = useId()
  const headingId = id ? `${id}-title` : autoId
  return (
    <section
      id={id}
      aria-labelledby={title && !label ? headingId : undefined}
      aria-label={label}
      className={`min-w-0 border-t border-rule pt-5 ${className}`}
    >
      {(title || action) && (
        <header className="flex items-start justify-between gap-4">
          <div className="min-w-0">
            {title && (
              <h2 id={headingId} className="text-[14px] font-medium text-ink">
                {title}
              </h2>
            )}
            {subtitle && <p className="mt-0.5 text-[13px] text-muted">{subtitle}</p>}
          </div>
          {action && <div className="-mt-1 flex shrink-0 items-center gap-2">{action}</div>}
        </header>
      )}
      <div className={`pt-4 ${bodyClassName}`}>{children}</div>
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
    <div className="flex flex-wrap items-end justify-between gap-x-6 gap-y-3 pb-10">
      <div className="min-w-0">
        {eyebrow && <div className="eyebrow mb-1.5">{eyebrow}</div>}
        <h1 className="display text-[24px] leading-tight font-normal text-ink">{title}</h1>
        {description && <p className="mt-1.5 max-w-[620px] text-[14px] text-muted">{description}</p>}
      </div>
      {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
    </div>
  )
}
