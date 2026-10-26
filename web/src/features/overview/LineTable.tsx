import { useMemo } from 'react'
import { createColumnHelper, tableFeatures, useTable } from '@tanstack/react-table'
import type { LineDto } from '../../types/contracts'
import { formatMoney, formatQuantity, formatRate } from '../../lib/format'
import { CursorIcon } from '../../components/Icons'
import { Button } from '../../components/Button'

export interface SelectProps {
  onSelect: (ids: readonly number[]) => void
  canSelect: boolean
}

type Meta = SelectProps

const features = tableFeatures({})
const helper = createColumnHelper<typeof features, LineDto>()

function buildColumns(meta: Meta) {
  return helper.columns([
    helper.accessor('description', {
      header: 'Item',
      cell: (info) => {
        const line = info.row.original
        return (
          <div className="min-w-0">
            <div className="truncate text-text">{line.description}</div>
            <div className="text-[11px] text-muted tabular-nums">
              {line.costItemCode}
              {line.isAllowance && ' · allowance on GFA'}
            </div>
          </div>
        )
      },
    }),
    helper.accessor('quantity', {
      header: 'Quantity',
      cell: (info) => formatQuantity(info.getValue(), info.row.original.unit),
    }),
    helper.accessor('unitRate', {
      header: 'Unit rate',
      cell: (info) => formatRate(info.getValue()),
    }),
    helper.accessor('total', {
      header: 'Total',
      cell: (info) => <span className="font-medium text-text">{formatMoney(info.getValue())}</span>,
    }),
    helper.accessor('elementCount', {
      header: 'Elements',
      cell: (info) => (info.row.original.isAllowance ? '—' : info.getValue().toLocaleString('en-US')),
    }),
    helper.display({
      id: 'select',
      header: () => <span className="sr-only">Select in Revit</span>,
      cell: (info) => {
        const line = info.row.original
        if (line.isAllowance || line.elementIds.length === 0) return null
        return (
          <Button
            size="sm"
            variant="ghost"
            disabled={!meta.canSelect}
            onClick={() => meta.onSelect(line.elementIds)}
            aria-label={`Select ${line.elementCount} ${line.description} elements in Revit`}
            title={meta.canSelect ? 'Select these elements in Revit' : 'Revit is not connected'}
          >
            <CursorIcon size={13} />
            Select
          </Button>
        )
      },
    }),
  ])
}

const numericCols = new Set(['quantity', 'unitRate', 'total', 'elementCount'])

/** Lines of one division: description, quantity + unit, unit rate, total, element count, Select. */
export function LineTable({ lines, onSelect, canSelect, caption }: { lines: LineDto[]; caption: string } & SelectProps) {
  const columns = useMemo(() => buildColumns({ onSelect, canSelect }), [onSelect, canSelect])
  const table = useTable({ features, columns, data: lines })

  return (
    <div className="relative overflow-x-auto">
      <table className="w-full min-w-[560px] border-collapse text-[13px]">
        <caption className="sr-only">{caption}</caption>
        <thead>
          {table.getHeaderGroups().map((group) => (
            <tr key={group.id} className="border-b border-border">
              {group.headers.map((header) => (
                <th
                  key={header.id}
                  scope="col"
                  className={`px-3 py-2 text-[11px] font-medium tracking-[0.04em] text-muted uppercase ${numericCols.has(header.column.id) ? 'text-right' : 'text-left'} ${header.column.id === 'select' ? 'w-[88px]' : ''}`}
                >
                  {header.isPlaceholder ? null : <table.FlexRender header={header} />}
                </th>
              ))}
            </tr>
          ))}
        </thead>
        <tbody>
          {table.getRowModel().rows.map((row) => (
            <tr key={row.id} className="border-b border-border/70 last:border-b-0 hover:bg-surface-2/60">
              {row.getAllCells().map((cell) => (
                <td
                  key={cell.id}
                  className={`px-3 py-2 align-middle text-text-2 ${numericCols.has(cell.column.id) ? 'text-right whitespace-nowrap tabular-nums' : ''} ${cell.column.id === 'description' ? 'max-w-[280px]' : ''} ${cell.column.id === 'select' ? 'text-right' : ''}`}
                >
                  <table.FlexRender cell={cell} />
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}
