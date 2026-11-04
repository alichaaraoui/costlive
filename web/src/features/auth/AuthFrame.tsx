import type { ReactNode } from 'react'
import { ThemeToggle } from '../shell/AppShell'

/** Centered sheet on the paper for sign-in, invite and callback screens. */
export function AuthFrame({ title, description, children }: { title: string; description?: ReactNode; children: ReactNode }) {
  return (
    <div className="min-h-screen bg-paper">
      <header>
        <div className="mx-auto flex h-14 max-w-[1040px] items-center gap-2.5 px-4 sm:px-6">
          <span className="text-[15px] tracking-[-0.01em] text-ink">CostLive</span>
          <span className="ml-auto">
            <ThemeToggle />
          </span>
        </div>
      </header>
      <main className="mx-auto max-w-[480px] px-4 py-12 sm:py-16">
        <h1 className="display text-[24px] leading-tight font-normal text-ink">{title}</h1>
        {description && <p className="mt-1.5 text-[14px] text-muted">{description}</p>}
        <div className="mt-8 border-t border-rule pt-8">{children}</div>
      </main>
    </div>
  )
}
