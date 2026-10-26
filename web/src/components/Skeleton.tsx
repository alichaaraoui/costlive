export function Skeleton({ className = '' }: { className?: string }) {
  return <div aria-hidden="true" className={`animate-skeleton rounded-md bg-surface-3 ${className}`} />
}

/** Card-shaped placeholder used while the estimate loads. */
export function SkeletonCard({ lines = 3, className = '' }: { lines?: number; className?: string }) {
  return (
    <div className={`rounded-xl border border-border bg-surface p-5 shadow-card ${className}`} aria-busy="true">
      <Skeleton className="h-3 w-24" />
      <Skeleton className="mt-4 h-7 w-36" />
      {Array.from({ length: Math.max(0, lines - 2) }, (_, i) => (
        <Skeleton key={i} className="mt-3 h-3 w-full max-w-[220px]" />
      ))}
    </div>
  )
}
