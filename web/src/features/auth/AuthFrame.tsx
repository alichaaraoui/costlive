import type { ReactNode } from 'react'
import { LogoMark } from '../../components/Icons'
import { ThemeToggle } from '../shell/AppShell'

/** Centered sheet on the paper for sign-in, invite and callback screens. */
export function AuthFrame({ title, description, children }: { title: string; description?: ReactNode; children: ReactNode }) {
  return (
    <div className="min-h-screen bg-paper">
      <header className="border-b border-rule">
        <div className="mx-auto flex h-14 max-w-[1040px] items-center gap-2.5 px-4 sm:px-6">
          <LogoMark size={24} />
          <span className="display text-[15px] font-semibold text-ink">CostLive</span>
          <span className="ml-auto">
            <ThemeToggle />
          </span>
        </div>
      </header>
      <main className="mx-auto max-w-[480px] px-4 py-12 sm:py-16">
        <h1 className="display text-[26px] leading-tight font-semibold text-ink">{title}</h1>
        {description && <p className="mt-1.5 text-[14px] text-muted">{description}</p>}
        <div className="mt-7 rounded-[10px] border border-rule bg-sheet px-5 py-5 sm:px-6">{children}</div>
      </main>
    </div>
  )
}
