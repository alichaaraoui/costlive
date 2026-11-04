import type { EstimateDto, OptionDto, OptionSetDto } from '../../types/contracts'
import { formatMoney, formatMoneyCompact, formatSignedPercent } from '../../lib/format'
import { PageHeader } from '../../components/Card'
import { EmptyState } from '../../components/EmptyState'
import { Delta } from '../../components/ui'
import { EstimateGate } from '../dashboard/DashboardStates'

/** Diverging bar around a hairline zero: a decrease grows left, an increase grows right. One grey; the sign is in the number. */
function DivergingBar({ value, max }: { value: number; max: number }) {
  const w = max > 0 ? Math.min(1, Math.abs(value) / max) * 50 : 0
  return (
    <span className="relative block h-[9px] w-full" aria-hidden="true">
      <span className="absolute inset-y-0 left-1/2 w-px bg-rule-strong" />
      {value !== 0 && (
        <span
          className="absolute top-[3px] h-[3px] bg-series"
          style={value < 0 ? { right: '50%', width: `${w}%` } : { left: '50%', width: `${w}%` }}
        />
      )}
    </span>
  )
}

function OptionTile({ option, primary, lowest }: { option: OptionDto; primary: OptionDto | undefined; lowest: boolean }) {
  const pct = primary && primary.total > 0 ? option.deltaVsPrimary / primary.total : 0
  const tag = option.isPrimary ? 'Primary' : lowest ? 'Lowest' : null
  return (
    <div className="flex min-w-0 flex-col">
      <div className="flex items-baseline gap-2">
        <h3 className="text-[14px] text-ink">{option.name}</h3>
        {tag && <span className="text-[12px] text-muted">{tag}</span>}
      </div>
      <p className="display num mt-2 text-[28px] leading-none font-normal text-ink" title={formatMoney(option.total)}>
        {formatMoneyCompact(option.total)}
      </p>
      <p className="mt-2 text-[13px]">
        {option.isPrimary ? (
          <span className="text-muted">In the current estimate</span>
        ) : (
          <>
            <Delta value={option.deltaVsPrimary} />{' '}
            <span className="num text-muted">({formatSignedPercent(pct)}) vs primary</span>
          </>
        )}
      </p>
      <p className="num mt-1 text-[12px] text-muted">
        {option.elementCount} {option.elementCount === 1 ? 'element' : 'elements'} in this option
      </p>
    </div>
  )
}

/** Plain-language summary: "Metal panel instead of Brick veneer: −$184k". */
export function optionHeadline(set: OptionSetDto): string | null {
  const primary = set.options.find((o) => o.isPrimary)
  const alts = set.options.filter((o) => !o.isPrimary)
  if (!primary || alts.length === 0) return null
  const best = [...alts].sort((a, b) => a.deltaVsPrimary - b.deltaVsPrimary)[0]!
  const d = best.deltaVsPrimary
  const sign = Math.round(d) === 0 ? '' : d > 0 ? '+' : ''
  return `${best.name} instead of ${primary.name.toLowerCase()}: ${sign}${formatMoneyCompact(d)}`
}

function OptionSet({ set }: { set: OptionSetDto }) {
  const primary = set.options.find((o) => o.isPrimary)
  const alts = set.options.filter((o) => !o.isPrimary)
  const lowest = [...set.options].sort((a, b) => a.total - b.total)[0]
  const codes = new Map<string, string>()
  for (const o of alts) for (const d of o.divisions) codes.set(d.code, d.name)
  const rows = [...codes.entries()].sort(([a], [b]) => a.localeCompare(b))
  const max = Math.max(1, ...alts.flatMap((o) => o.divisions.map((d) => Math.abs(d.delta))))
  const headline = optionHeadline(set)

  return (
    <section aria-label={`Design option set ${set.name}`} className="border-t border-rule pt-8">
      <header>
        <h2 className="eyebrow">Option set</h2>
        <p className="display mt-1 text-[20px] font-normal text-ink">{set.name}</p>
        {headline && <p className="num mt-1 text-[14px] text-ink-2">{headline}</p>}
      </header>
      <div className="grid gap-x-12 gap-y-8 pt-8 sm:grid-cols-2 xl:grid-cols-3">
        {set.options.map((o) => (
          <OptionTile key={o.name} option={o} primary={primary} lowest={set.options.length > 1 && o === lowest && !o.isPrimary} />
        ))}
      </div>
      {alts.length > 0 && rows.length > 0 && (
        <div className="relative overflow-x-auto pt-10 pb-2">
          <table className="w-full min-w-[520px] border-collapse text-[13px]">
            <caption className="eyebrow pb-2 text-left">Where the difference comes from (direct cost vs {primary?.name ?? 'primary'})</caption>
            <thead>
              <tr className="border-b border-rule text-left">
                <th scope="col" className="py-2 pr-3 text-[12.5px] font-normal text-muted">
                  Division
                </th>
                {alts.map((o) => (
                  <th key={o.name} scope="col" className="px-3 py-2 text-right text-[12.5px] font-normal text-muted">
                    {o.name}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {rows.map(([code, name]) => (
                <tr key={code}>
                  <th scope="row" className="py-2.5 pr-3 text-left font-normal">
                    <span className="mono mr-2 text-[11.5px] text-muted">{code}</span>
                    <span className="text-ink">{name}</span>
                  </th>
                  {alts.map((o) => {
                    const d = o.divisions.find((x) => x.code === code)?.delta ?? 0
                    return (
                      <td key={o.name} className="px-3 py-2.5">
                        <div className="ml-auto flex max-w-[260px] items-center gap-3">
                          <span className="w-full min-w-[60px] flex-1">
                            <DivergingBar value={d} max={max} />
                          </span>
                          <Delta value={d} compact className="inline-block w-[72px] text-right text-[12.5px]" />
                        </div>
                      </td>
                    )
                  })}
                </tr>
              ))}
              <tr>
                <th scope="row" className="border-t border-rule pt-3 pr-3 text-left font-normal text-ink">
                  Total with markups
                </th>
                {alts.map((o) => (
                  <td key={o.name} className="border-t border-rule px-3 pt-3 text-right">
                    <Delta value={o.deltaVsPrimary} />
                  </td>
                ))}
              </tr>
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}

function OptionsBody({ estimate }: { estimate: EstimateDto }) {
  const sets = estimate.optionSets ?? []
  return (
    <>
      <PageHeader
        title="Design options"
        description="Each Revit design option priced against the primary, so you can see what a move costs before you commit to it."
      />
      {sets.length === 0 ? (
        <div className="border-t border-rule">
          <EmptyState
            title={estimate.optionSets == null ? 'Option pricing isn’t on this server yet' : 'No design options in this model'}
            icon={
              <svg width="52" height="40" viewBox="0 0 52 40" fill="none" aria-hidden="true">
                <rect x="2" y="6" width="20" height="28" rx="2" stroke="currentColor" strokeWidth="1.2" />
                <rect x="30" y="6" width="20" height="28" rx="2" stroke="currentColor" strokeWidth="1.2" strokeDasharray="3 3" />
                <path d="M22 20h8" stroke="currentColor" strokeWidth="1.2" />
              </svg>
            }
          >
            {estimate.optionSets == null
              ? 'Design option comparison arrives with the M9 estimate. The model’s main option is priced as usual.'
              : 'Add a design option set in Revit (Manage › Design Options). Each option is priced here side by side with the primary.'}
          </EmptyState>
        </div>
      ) : (
        <div className="flex flex-col gap-14">
          {sets.map((s) => (
            <OptionSet key={s.name} set={s} />
          ))}
        </div>
      )}
    </>
  )
}

export function OptionsPage() {
  return <EstimateGate>{(estimate) => <OptionsBody estimate={estimate} />}</EstimateGate>
}
