import { useEffect, useState } from 'react'
import type { EstimateDto, UnpricedTypeDto } from '../../types/contracts'
import { categoryLabel } from '../../lib/categories'
import { Card } from '../../components/Card'
import { Button } from '../../components/Button'
import { CursorIcon, SpinnerIcon } from '../../components/Icons'
import type { SelectProps } from '../overview/LineTable'
import { AssignCostItemDialog } from './AssignCostItemDialog'

export const unpricedKey = (t: Pick<UnpricedTypeDto, 'category' | 'familyName' | 'typeName'>) =>
  `${t.category}\u0000${t.familyName}\u0000${t.typeName}`

/**
 * One row per unpriced type. After a rule is saved the row shows a spinner until the next
 * EstimateUpdated arrives (then the type has left `unpriced`, or the spinner clears).
 */
export function UnpricedPanel({
  estimate,
  projectId,
  libraryId,
  isSampleLibrary,
  onSelect,
  canSelect,
}: {
  estimate: EstimateDto
  projectId: string
  libraryId: string | undefined
  isSampleLibrary?: boolean
} & SelectProps) {
  const [assigning, setAssigning] = useState<UnpricedTypeDto | null>(null)
  const [pending, setPending] = useState<Map<string, number>>(new Map())

  // Clear pending rows once a newer revision than the one at save time arrives.
  useEffect(() => {
    setPending((prev) => {
      if (prev.size === 0) return prev
      const next = new Map([...prev].filter(([, rev]) => estimate.revision <= rev))
      return next.size === prev.size ? prev : next
    })
  }, [estimate.revision])

  const rows = estimate.unpriced

  return (
    <Card
      id="unpriced"
      title="Unpriced types"
      subtitle={rows.length > 0 ? 'Assign a cost item to include them in the estimate' : undefined}
      bodyClassName="px-2! pb-2!"
    >
      {rows.length === 0 ? (
        <p className="px-3 py-4 text-[13px] text-muted">Every included element is priced.</p>
      ) : (
        <div className="relative overflow-x-auto">
          <table className="w-full min-w-[480px] text-[13px]">
            <caption className="sr-only">Unpriced types</caption>
            <thead>
              <tr className="border-b border-border text-[11px] tracking-[0.04em] text-muted uppercase">
                <th scope="col" className="px-3 py-2 text-left font-medium">Type</th>
                <th scope="col" className="px-3 py-2 text-left font-medium">Category</th>
                <th scope="col" className="px-3 py-2 text-right font-medium">Count</th>
                <th scope="col" className="px-3 py-2">
                  <span className="sr-only">Actions</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {rows.map((t) => {
                const key = unpricedKey(t)
                const isPending = pending.has(key)
                return (
                  <tr key={key} className="border-b border-border/70 last:border-0" aria-busy={isPending}>
                    <td className="px-3 py-2">
                      <div className="font-medium text-text">{t.typeName}</div>
                      <div className="text-[11px] text-muted">{t.familyName}</div>
                    </td>
                    <td className="px-3 py-2 text-text-2">{categoryLabel(t.category)}</td>
                    <td className="px-3 py-2 text-right text-text-2 tabular-nums">{t.count}</td>
                    <td className="px-3 py-2">
                      <div className="flex justify-end gap-1.5">
                        <Button
                          size="sm"
                          variant="ghost"
                          disabled={!canSelect || t.elementIds.length === 0}
                          onClick={() => onSelect(t.elementIds)}
                          aria-label={`Select ${t.count} ${t.typeName} elements in Revit`}
                          title={canSelect ? 'Select in Revit' : 'Revit is not connected'}
                        >
                          <CursorIcon size={13} />
                          Select
                        </Button>
                        {isPending ? (
                          <span className="inline-flex h-7 items-center gap-1.5 px-2.5 text-xs text-muted" role="status">
                            <SpinnerIcon size={13} />
                            Repricing…
                          </span>
                        ) : (
                          <Button size="sm" variant="secondary" onClick={() => setAssigning(t)}>
                            Assign…
                          </Button>
                        )}
                      </div>
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      )}

      {assigning && (
        <AssignCostItemDialog
          projectId={projectId}
          libraryId={libraryId}
          isSampleLibrary={isSampleLibrary}
          type={assigning}
          onClose={() => setAssigning(null)}
          onSaved={(t) => {
            const key = unpricedKey(t)
            setPending((prev) => new Map(prev).set(key, estimate.revision))
            // Fallback if no EstimateUpdated arrives (e.g. hub offline): stop spinning after 15 s.
            setTimeout(() => setPending((prev) => (prev.has(key) ? new Map([...prev].filter(([k]) => k !== key)) : prev)), 15_000)
          }}
        />
      )}
    </Card>
  )
}
