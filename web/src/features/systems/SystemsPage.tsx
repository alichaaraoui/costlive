import type { EstimateDto, SystemComparisonDto, SystemOptionDto } from '../../types/contracts'
import { useSystems } from '../../api/queries'
import {
  formatArea,
  formatCarbon,
  formatMoney,
  formatMoneyCompact,
  formatPerSf,
  formatRate,
  formatSignedPercent,
} from '../../lib/format'
import { PageHeader } from '../../components/Card'
import { EmptyState } from '../../components/EmptyState'
import { Delta, ShareBar } from '../../components/ui'
import { EstimateGate } from '../dashboard/DashboardStates'

const SHORT: Record<string, string> = {
  SteelComposite: 'steel frame',
  MassTimber: 'mass timber',
  ConcreteFlatPlate: 'concrete flat plate',
  LightWoodFrame: 'light wood frame',
}

export function shortName(code: string | null | undefined): string {
  return code ? (SHORT[code] ?? code) : 'no frame yet'
}

/** "Mass timber instead of steel frame: +$120k, −180 tCO₂e" for the cheapest system that is not the modelled one. */
export function systemsHeadline(c: SystemComparisonDto): string | null {
  const alt = c.systems.find((s) => !s.isModelled)
  if (!alt || !c.modelledSystem) return null
  const modelled = c.systems.find((s) => s.isModelled)
  const base = modelled ?? { totalCost: c.modelledTotal, carbonKgCo2e: c.modelledCarbonKgCo2e }
  const d = alt.totalCost - base.totalCost
  const sign = Math.round(d) === 0 ? '' : d > 0 ? '+' : ''
  let text = `${alt.name} instead of ${shortName(c.modelledSystem)}: ${sign}${formatMoneyCompact(d)}`
  if (alt.carbonKgCo2e != null && base.carbonKgCo2e != null) {
    const dc = alt.carbonKgCo2e - base.carbonKgCo2e
    text += `, ${dc > 0 ? '+' : dc < 0 ? '−' : ''}${formatCarbon(Math.abs(dc))}`
  }
  return text
}

function Stat({ label, value, sub }: { label: string; value: string; sub?: string }) {
  return (
    <div className="min-w-0">
      <p className="eyebrow">{label}</p>
      <p className="num mt-1 text-[18px] text-ink">{value}</p>
      {sub && <p className="mt-0.5 text-[12px] text-muted">{sub}</p>}
    </div>
  )
}

function SystemTile({
  system,
  modelledTotal,
  tags,
  areaSf,
}: {
  system: SystemOptionDto
  modelledTotal: number
  tags: string[]
  areaSf: number
}) {
  const pct = modelledTotal > 0 ? system.deltaVsModel / modelledTotal : 0
  return (
    <article aria-label={system.name} className="flex min-w-0 flex-col border-t border-rule pt-5">
      <div className="flex flex-wrap items-baseline gap-x-2">
        <h3 className="text-[14px] text-ink">{system.name}</h3>
        {tags.map((t) => (
          <span key={t} className="text-[12px] text-muted">
            {t}
          </span>
        ))}
      </div>
      <p className="display num mt-2 text-[28px] leading-none font-normal text-ink" title={formatMoney(system.totalCost)}>
        {formatMoneyCompact(system.totalCost)}
      </p>
      <p className="num mt-1 text-[13px] text-muted">{formatPerSf(system.costPerSf)}</p>
      <p className="mt-2 text-[13px]">
        {Math.round(system.deltaVsModel) === 0 ? (
          <span className="text-muted">This is the model as drawn</span>
        ) : (
          <>
            <Delta value={system.deltaVsModel} />{' '}
            <span className="num text-muted">({formatSignedPercent(pct)}) vs as modelled</span>
          </>
        )}
      </p>

      <dl className="mt-4 grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-[12.5px]">
        <dt className="text-muted">Structure</dt>
        <dd className="num text-right text-ink-2">
          {formatMoneyCompact(system.structureCost)}
          <span className="text-muted">
            {' '}
            · {formatRate(system.ratePerSf)}/SF × {formatArea(areaSf)}
          </span>
        </dd>
        <dt className="text-muted">Foundations</dt>
        <dd className="num text-right text-ink-2">
          {Math.round(system.foundationDelta) === 0 ? 'no change' : <Delta value={system.foundationDelta} compact />}
        </dd>
        <dt className="text-muted">Embodied carbon</dt>
        <dd className="num text-right text-ink-2">
          {system.carbonKgCo2e == null ? '—' : formatCarbon(system.carbonKgCo2e)}
          {system.carbonDeltaKgCo2e != null && Math.round(system.carbonDeltaKgCo2e / 1000) !== 0 && (
            <span className="text-muted">
              {' '}
              ({system.carbonDeltaKgCo2e > 0 ? '+' : '−'}
              {formatCarbon(Math.abs(system.carbonDeltaKgCo2e))})
            </span>
          )}
        </dd>
      </dl>

      {system.caution && (
        <p className="mt-3 border-l-2 border-rule-strong pl-2 text-[12.5px] text-ink">Check: {system.caution}</p>
      )}

      <ul className="mt-3 flex list-disc flex-col gap-1 pl-4 text-[12.5px] leading-snug text-ink-2">
        {system.notes.map((n) => (
          <li key={n}>{n}</li>
        ))}
      </ul>
    </article>
  )
}

/** Cost and carbon on two scales, one row per system, so the trade-off reads at a glance. */
function TradeOff({ systems }: { systems: SystemOptionDto[] }) {
  const maxCost = Math.max(1, ...systems.map((s) => s.totalCost))
  const maxCarbon = Math.max(1, ...systems.map((s) => s.carbonKgCo2e ?? 0))
  const hasCarbon = systems.some((s) => s.carbonKgCo2e != null)
  return (
    <table className="w-full border-collapse text-[13px]">
      <caption className="eyebrow pb-2 text-left">Cost and carbon side by side</caption>
      <thead>
        <tr className="border-b border-rule text-left">
          <th scope="col" className="py-2 pr-3 text-[12.5px] font-normal text-muted">
            System
          </th>
          <th scope="col" className="px-3 py-2 text-[12.5px] font-normal text-muted">
            Total cost
          </th>
          {hasCarbon && (
            <th scope="col" className="px-3 py-2 text-[12.5px] font-normal text-muted">
              Embodied carbon (A1–A3)
            </th>
          )}
        </tr>
      </thead>
      <tbody>
        {systems.map((s) => (
          <tr key={s.code}>
            <th scope="row" className="py-2.5 pr-3 text-left font-normal text-ink">
              {s.name}
            </th>
            <td className="px-3 py-2.5">
              <div className="flex items-center gap-3">
                <ShareBar fraction={s.totalCost / maxCost} className="flex-1" />
                <span className="num w-[64px] text-right text-ink-2">{formatMoneyCompact(s.totalCost)}</span>
              </div>
            </td>
            {hasCarbon && (
              <td className="px-3 py-2.5">
                <div className="flex items-center gap-3">
                  <ShareBar fraction={(s.carbonKgCo2e ?? 0) / maxCarbon} className="flex-1" />
                  <span className="num w-[84px] text-right text-ink-2">
                    {s.carbonKgCo2e == null ? '—' : formatCarbon(s.carbonKgCo2e)}
                  </span>
                </div>
              </td>
            )}
          </tr>
        ))}
      </tbody>
    </table>
  )
}

function tagsFor(s: SystemOptionDto, all: SystemOptionDto[]): string[] {
  const tags: string[] = []
  if (s.isModelled) tags.push('Closest to the model')
  if (all.length > 1 && all[0] === s) tags.push('Lowest cost')
  const withCarbon = all.filter((x) => x.carbonKgCo2e != null)
  if (withCarbon.length > 1) {
    const low = [...withCarbon].sort((a, b) => a.carbonKgCo2e! - b.carbonKgCo2e!)[0]
    if (low === s) tags.push('Lowest carbon')
  }
  return tags
}

export function SystemsBody({ comparison }: { comparison: SystemComparisonDto }) {
  const c = comparison
  const headline = systemsHeadline(c)
  return (
    <div className="flex flex-col gap-10">
      <section aria-label="As modelled" className="grid gap-x-10 gap-y-5 border-t border-rule pt-6 sm:grid-cols-2 xl:grid-cols-4">
        <Stat label="As modelled" value={formatMoneyCompact(c.modelledTotal)} sub={formatPerSf(c.modelledCostPerSf)} />
        <Stat
          label="Structure in the model"
          value={formatMoneyCompact(c.modelledStructureCost)}
          sub={c.modelledSystem ? `Reads as ${shortName(c.modelledSystem)}` : 'No frame modelled yet'}
        />
        <Stat
          label="Floor the frame carries"
          value={formatArea(c.supportedAreaSf)}
          sub={`${c.levels} ${c.levels === 1 ? 'level' : 'levels'} in the model`}
        />
        <Stat
          label="Embodied carbon"
          value={c.modelledCarbonKgCo2e == null ? '—' : formatCarbon(c.modelledCarbonKgCo2e)}
          sub="Whole building, A1–A3"
        />
      </section>

      {c.systems.length === 0 ? (
        <div className="border-t border-rule">
          <EmptyState title="No frame to compare yet">{c.message}</EmptyState>
        </div>
      ) : (
        <>
          {headline && <p className="num text-[15px] text-ink-2">{headline}</p>}
          <div className="grid gap-x-10 gap-y-10 sm:grid-cols-2 xl:grid-cols-4">
            {c.systems.map((s) => (
              <SystemTile
                key={s.code}
                system={s}
                modelledTotal={c.modelledTotal}
                tags={tagsFor(s, c.systems)}
                areaSf={c.supportedAreaSf}
              />
            ))}
          </div>
          <TradeOff systems={c.systems} />
        </>
      )}

      <p className="max-w-[72ch] text-[12.5px] leading-relaxed text-muted">
        How this works: each system replaces the columns, beams and upper floor structure (Uniformat B10) with a system
        rate per square foot of the floor it carries, and scales the footings for a lighter or heavier building. Walls,
        roof covering, glazing, interiors, services and markups stay as modelled. The rates are anchored to the model:
        the system it reads as costs exactly what its own structure lines cost
        {c.calibrationFactor != null && c.calibrationFactor !== 1 && ` (sample rates × ${c.calibrationFactor.toFixed(2)})`}, and
        the others move by how much more or less they cost per square foot.
        {c.isSampleData && ' System rates and carbon factors are SAMPLE figures for early decisions, not a quote.'}
      </p>
    </div>
  )
}

function SystemsLoader({ estimate }: { estimate: EstimateDto }) {
  const { data, error, isPending } = useSystems(estimate.projectId, estimate.revision)
  return (
    <>
      <PageHeader
        title="Structural systems"
        description="Steel, mass timber, concrete or wood? The same building priced four ways, with carbon and the trade-offs that come with each frame."
      />
      {isPending ? (
        <p className="border-t border-rule pt-6 text-[13px] text-muted">Pricing the frames…</p>
      ) : error || !data ? (
        <div className="border-t border-rule">
          <EmptyState title="Couldn’t price the systems">
            The server didn’t return a comparison. It needs the M19 API; try again after the next model change.
          </EmptyState>
        </div>
      ) : (
        <SystemsBody comparison={data} />
      )}
    </>
  )
}

export function SystemsPage() {
  return <EstimateGate>{(estimate) => <SystemsLoader estimate={estimate} />}</EstimateGate>
}
