import type { ButtonHTMLAttributes } from 'react'

type Variant = 'primary' | 'secondary' | 'ghost' | 'link'
type Size = 'sm' | 'md'

const variants: Record<Variant, string> = {
  primary: 'bg-accent text-accent-fg hover:bg-accent-hover border border-transparent',
  secondary: 'bg-paper text-ink border border-rule-strong hover:bg-sheet-2',
  ghost: 'bg-transparent text-ink-2 border border-transparent hover:bg-sheet-2 hover:text-ink',
  link: 'bg-transparent text-ink border border-transparent underline decoration-rule-strong underline-offset-4 hover:decoration-ink px-0!',
}

const sizes: Record<Size, string> = {
  sm: 'h-7 px-2.5 text-[12.5px] gap-1.5 rounded-[6px]',
  md: 'h-9 px-3.5 text-[13px] gap-2 rounded-[6px]',
}

export const buttonClass = (variant: Variant = 'secondary', size: Size = 'md', className = '') =>
  `inline-flex shrink-0 items-center justify-center font-medium whitespace-nowrap transition-[background-color,border-color,color] duration-150 disabled:cursor-not-allowed disabled:opacity-45 ${sizes[size]} ${variants[variant]} ${className}`

export function Button({
  variant = 'secondary',
  size = 'md',
  className = '',
  type = 'button',
  ...rest
}: ButtonHTMLAttributes<HTMLButtonElement> & { variant?: Variant; size?: Size }) {
  return <button type={type} className={buttonClass(variant, size, className)} {...rest} />
}

/** Square icon-only button; `label` is the accessible name and tooltip. */
export function IconButton({
  label,
  className = '',
  type = 'button',
  ...rest
}: ButtonHTMLAttributes<HTMLButtonElement> & { label: string }) {
  return (
    <button
      type={type}
      aria-label={label}
      title={label}
      className={`inline-flex size-8 shrink-0 items-center justify-center rounded-[7px] text-muted transition-colors hover:bg-sheet-2 hover:text-ink disabled:opacity-35 disabled:hover:bg-transparent ${className}`}
      {...rest}
    />
  )
}
