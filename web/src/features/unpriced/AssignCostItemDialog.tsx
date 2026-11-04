import { useDeferredValue, useMemo, useState } from 'react'
import type { CostItemDto, CreateMappingRule } from '../../types/api'
import type { UnpricedTypeDto } from '../../types/contracts'
import { useCostItems, useCreateMappingRule } from '../../api/queries'
import { ApiError } from '../../api/client'
import { allowedUnits, categoryLabel, filterItemsForCategory, quantitySourceForUnit } from '../../lib/categories'
import { formatRate } from '../../lib/format'
import { Modal } from '../../components/Modal'
import { Button } from '../../components/Button'
import { SearchIcon, SpinnerIcon } from '../../components/Icons'
import { ErrorState } from '../../components/EmptyState'
import { SampleBadge } from '../../components/SampleBadge'

const quantityLabel: Record<string, string> = {
  Area: 'area (SF)',
  Volume: 'volume (CY)',
  Length: 'length (LF)',
  Count: 'count (EA)',
}

/** Build the POST body for an exact-type rule; the quantity source follows from the item's unit. */
export function buildMappingRule(type: UnpricedTypeDto, item: CostItemDto): CreateMappingRule | null {
  const quantitySource = quantitySourceForUnit(item.unit)
  if (!quantitySource) return null
  return { category: type.category, typeNameEquals: type.typeName, costItemCode: item.code, quantitySource }
}

export function AssignCostItemDialog({
  projectId,
  libraryId,
  versionId,
  isSampleLibrary,
  type,
  onClose,
  onSaved,
}: {
  projectId: string
  libraryId: string | undefined
  /** M10: the project's pinned library version (latest when missing). */
  versionId?: string | null
  isSampleLibrary?: boolean
  type: UnpricedTypeDto
  onClose: () => void
  onSaved: (type: UnpricedTypeDto) => void
}) {
  const [search, setSearch] = useState('')
  const deferred = useDeferredValue(search.trim())
  const [selected, setSelected] = useState<string | null>(null)
  const items = useCostItems(libraryId, deferred, versionId)
  const save = useCreateMappingRule(projectId)

  const units = allowedUnits(type.category)
  const options = useMemo(() => filterItemsForCategory(items.data ?? [], type.category), [items.data, type.category])
  const chosen = options.find((i) => i.code === selected) ?? null
  const qs = chosen ? quantitySourceForUnit(chosen.unit) : null

  const submit = () => {
    if (!chosen) return
    const body = buildMappingRule(type, chosen)
    if (!body) return
    save.mutate(body, {
      onSuccess: () => {
        onSaved(type)
        onClose()
      },
    })
  }

  const saveError = save.error instanceof ApiError ? save.error.messages.join(' ') : save.error?.message

  return (
    <Modal
      open
      onClose={onClose}
      title="Assign a cost item"
      description={
        <>
          <span className="font-medium text-ink">{type.typeName}</span>
          <span className="text-muted">
            {' '}
            · {categoryLabel(type.category)} · {type.familyName} · {type.count} {type.count === 1 ? 'element' : 'elements'}
          </span>
        </>
      }
      footer={
        <>
          {saveError && (
            <p role="alert" className="mr-auto text-xs text-over">
              {saveError}
            </p>
          )}
          <Button variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          <Button variant="primary" disabled={!chosen || !qs || save.isPending} onClick={submit}>
            {save.isPending && <SpinnerIcon size={14} />}
            Assign to this type
          </Button>
        </>
      }
    >
      <label className="relative block">
        <span className="sr-only">Search cost items</span>
        <SearchIcon className="pointer-events-none absolute top-1/2 left-3 -translate-y-1/2 text-muted" />
        <input
          data-autofocus
          type="search"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          placeholder="Search by description or code"
          className="field pl-9"
        />
      </label>
      <div className="mt-2 flex items-center justify-between gap-2 text-[12px] text-muted">
        <span>
          Showing items priced per {units.length > 0 ? units.join(' or ') : '—'} for {categoryLabel(type.category).toLowerCase()}
        </span>
        {isSampleLibrary && <SampleBadge compact />}
      </div>

      <div className="mt-3">
        {items.isError && !items.data ? (
          <ErrorState compact title="Couldn’t load cost items" message={items.error.message} onRetry={() => void items.refetch()} />
        ) : items.isLoading ? (
          <div className="flex items-center gap-2 py-6 text-[13px] text-muted">
            <SpinnerIcon size={14} /> Loading cost items…
          </div>
        ) : options.length === 0 ? (
          <p className="py-6 text-center text-[13px] text-muted">
            {units.length === 0 ? 'This category can’t be priced yet.' : 'No matching cost items.'}
          </p>
        ) : (
          <ul role="radiogroup" aria-label="Cost items" className="flex max-h-[300px] flex-col gap-1 overflow-y-auto">
            {options.map((item) => {
              const isSel = item.code === selected
              return (
                <li key={item.code} role="none">
                  <button
                    type="button"
                    role="radio"
                    aria-checked={isSel}
                    onClick={() => setSelected(item.code)}
                    className={`flex w-full items-center gap-3 rounded-[7px] border px-3 py-2 text-left transition-colors ${isSel ? 'border-accent bg-accent-wash' : 'border-transparent hover:bg-sheet-2'}`}
                  >
                    <span className="min-w-0 flex-1">
                      <span className="block truncate text-[13px] font-medium text-ink">{item.description}</span>
                      <span className="block mono text-[11px] text-faint">
                        {item.code} · {item.uniformat}
                      </span>
                    </span>
                    <span className="shrink-0 text-right num text-[13px] text-ink-2">
                      {formatRate(item.rate)}
                      <span className="text-muted">/{item.unit}</span>
                    </span>
                  </button>
                </li>
              )
            })}
          </ul>
        )}
      </div>

      {chosen && qs && (
        <p className="mt-3 rounded-[7px] bg-sheet-2 px-3 py-2 text-xs text-ink-2">
          Every <span className="font-medium text-ink">{type.typeName}</span> will be priced by {quantityLabel[qs]} at{' '}
          {formatRate(chosen.rate)}/{chosen.unit} (base rate, before location factor). Applies to this project only.
        </p>
      )}
    </Modal>
  )
}
