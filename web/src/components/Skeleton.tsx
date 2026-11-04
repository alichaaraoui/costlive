export function Skeleton({ className = '' }: { className?: string }) {
  return <div aria-hidden="true" className={`animate-skeleton rounded-[5px] bg-sheet-3 ${className}`} />
}

/** Panel-shaped placeholder used while the estimate loads. */
export function SkeletonCard({ lines = 3, className = '' }: { lines?: number; className?: string }) {
  return (
    <div className={`rounded-[10px] border border-rule bg-sheet px-6 py-5 ${className}`} aria-busy="true">
      <Skeleton className="h-2.5 w-24" />
      <Skeleton className="mt-5 h-8 w-40" />
      {Array.from({ length: Math.max(0, lines - 2) }, (_, i) => (
        <Skeleton key={i} className="mt-3.5 h-3 w-full" />
      ))}
    </div>
  )
}
