import { useState, type ReactNode } from 'react'
import { Check, Copy } from 'lucide-react'
import { ApiError } from '../../api/client'
import { IconButton } from '../../components/Button'

/** A settings group: title and explanation on the left, controls on the right. */
export function Group({ title, description, children, aside }: { title: string; description: ReactNode; children: ReactNode; aside?: ReactNode }) {
  return (
    <section className="grid gap-x-10 gap-y-4 border-t border-rule py-7 first:border-t-0 first:pt-0 md:grid-cols-[minmax(0,260px)_minmax(0,1fr)]">
      <div>
        <div className="flex items-center gap-2">
          <h2 className="text-[14px] font-semibold text-ink">{title}</h2>
          {aside}
        </div>
        <p className="mt-1 text-[13px] leading-relaxed text-muted">{description}</p>
      </div>
      <div className="min-w-0 max-w-[560px]">{children}</div>
    </section>
  )
}

export const labelCls = 'mb-1.5 block text-[12.5px] font-medium text-ink-2'
export const hintCls = 'mt-1.5 text-[12px] text-muted'

export const errorText = (e: unknown): string =>
  e instanceof ApiError ? e.messages.join(' ') : e instanceof Error ? e.message : 'Something went wrong.'

/** Writes text to the clipboard; resolves false when the browser refuses. */
export async function copyText(text: string): Promise<boolean> {
  try {
    await navigator.clipboard.writeText(text)
    return true
  } catch {
    return false
  }
}

/**
 * A secret or link shown once after it is created: read-only, selectable, with a copy button.
 * The API keeps only a hash, so closing it loses the value.
 */
export function OnceValue({ label, value, note }: { label: string; value: string; note: ReactNode }) {
  const [copied, setCopied] = useState(false)
  return (
    <div role="status" className="rounded-[8px] border border-accent-wash-2 bg-accent-wash px-4 py-3">
      <p className="text-[12.5px] font-medium text-accent-ink">{label}</p>
      <div className="mt-2 flex items-center gap-1.5">
        <input
          readOnly
          aria-label={label}
          value={value}
          onFocus={(e) => e.currentTarget.select()}
          className="field mono min-w-0 flex-1 text-[12px]"
        />
        <IconButton
          label={copied ? 'Copied' : 'Copy'}
          onClick={() =>
            void copyText(value).then((ok) => {
              setCopied(ok)
              if (ok) setTimeout(() => setCopied(false), 2000)
            })
          }
        >
          {copied ? <Check size={14} aria-hidden="true" /> : <Copy size={14} aria-hidden="true" />}
        </IconButton>
      </div>
      <p className="mt-2 text-[12px] text-ink-2">{note}</p>
    </div>
  )
}

/** Small neutral status tag (active / revoked / expired). */
export function StateTag({ tone, children }: { tone: 'ok' | 'off'; children: ReactNode }) {
  return (
    <span
      className={`inline-flex h-[20px] shrink-0 items-center rounded-full px-2 text-[11px] font-medium ${
        tone === 'ok' ? 'bg-good-wash text-good' : 'border border-rule-strong text-muted'
      }`}
    >
      {children}
    </span>
  )
}
