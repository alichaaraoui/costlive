import { SkeletonCard } from '../../components/Skeleton'
import { EmptyState } from '../../components/EmptyState'

export function DashboardSkeleton() {
  return (
    <div className="flex flex-col gap-4" aria-busy="true" aria-label="Loading estimate">
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        {[0, 1, 2, 3].map((i) => (
          <SkeletonCard key={i} />
        ))}
      </div>
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-12">
        <SkeletonCard lines={8} className="lg:col-span-8" />
        <SkeletonCard lines={6} className="lg:col-span-4" />
      </div>
    </div>
  )
}

/** revision = 0: nothing has been pushed for this project yet. */
export function NoModelYet() {
  return (
    <div className="rounded-xl border border-dashed border-border-strong bg-surface">
      <EmptyState
        title="Open your model in Revit and click Connect"
        icon={
          <svg width="40" height="40" viewBox="0 0 40 40" fill="none" aria-hidden="true">
            <rect x="6" y="10" width="28" height="22" rx="3" stroke="currentColor" strokeWidth="1.5" />
            <path d="M6 16h28M12 22h8M12 26h12" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" />
          </svg>
        }
      >
        <p>
          The estimate appears here a moment after the CostLive add-in sends the model. Changes you make in Revit update it
          live.
        </p>
        {import.meta.env.DEV && (
          <div className="mt-5 rounded-lg border border-border bg-surface-2 px-4 py-3 text-left">
            <p className="text-xs font-medium text-text-2">No Revit? Run the fake driver (Development):</p>
            <code className="mt-1.5 block overflow-x-auto font-mono text-xs whitespace-nowrap text-text">
              dotnet run --project tools/CostLive.FakeRevit -- --loop
            </code>
          </div>
        )}
      </EmptyState>
    </div>
  )
}
