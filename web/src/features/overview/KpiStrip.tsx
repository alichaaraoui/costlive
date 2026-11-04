import { Link } from 'react-router'
import type { EstimateDto } from '../../types/contracts'
import { useBenchmark } from '../../api/reporting'
import { useProjectContext } from '../shell/ProjectContext'
import {
  formatArea,
  formatCarbon,
  formatCarbonPerSf,
  formatCount,
  formatCoverage,
  formatPerSf,
} from '../../lib/format'
import { Stat } from '../../components/ui'
import { SampleBadge } from '../../components/SampleBadge'

export function unpricedSummary(estimate: EstimateDto): string {
  const types = estimate.unpriced.length
  const elements = estimate.unpriced.reduce((s, u) => s + u.count, 0)
  return `${types} ${types === 1 ? 'type' : 'types'} unpriced (${elements} ${elements === 1 ? 'element' : 'elements'})`
}

/** Four context figures on one sheet, separated by hairlines. */
export function KpiStrip({ estimate, unpricedHref, buildingType }: { estimate: EstimateDto; unpricedHref: string; buildingType?: string | null }) {
  const { projectId } = useProjectContext()
  const bench = useBenchmark(projectId, buildingType)
  const b = bench.data
  const carbon = estimate.carbon
  return (
    <section
      aria-label="Key figures"
      className="grid grid-cols-1 rounded-[10px] border border-rule bg-sheet sm:grid-cols-2 xl:grid-cols-4 [&>*]:border-rule [&>*]:px-6 [&>*]:py-5 max-sm:[&>*+*]:border-t sm:max-xl:[&>*:nth-child(even)]:border-l sm:max-xl:[&>*:nth-child(n+3)]:border-t xl:[&>*+*]:border-l"
    >
      <Stat
        label="Cost per SF"
        value={formatPerSf(estimate.costPerSf)}
        sub={
          <>
            <span className="num">{formatArea(estimate.grossFloorAreaSf)} GFA</span>
            {b && estimate.costPerSf != null && (
              <span className="mt-0.5 block whitespace-nowrap">
                <span className="num">
                  Benchmark {formatPerSf(b.lowPerSf).replace('.00', '')}–{formatPerSf(b.highPerSf).replace('.00', '')}
                </span>{' '}
                {b.isSample && <span className="text-[10px] font-semibold tracking-[0.08em] uppercase">· Sample</span>}
              </span>
            )}
          </>
        }
      />
      <Stat
        label="Model priced"
        value={<span data-testid="coverage">{formatCoverage(estimate.pricedCoverage)}</span>}
        sub={
          estimate.unpriced.length > 0 ? (
            <Link to={unpricedHref} className="font-medium text-accent-ink hover:underline">
              {unpricedSummary(estimate)} →
            </Link>
          ) : (
            'Every included element is priced'
          )
        }
      />
      <Stat
        label="Embodied carbon"
        value={carbon ? formatCarbon(carbon.totalKgCo2e) : '—'}
        sub={
          carbon ? (
            <span className="flex items-center gap-2">
              <span className="num">{formatCarbonPerSf(carbon.kgCo2ePerSf)} · A1–A3</span>
              {carbon.isSampleData && <SampleBadge compact />}
            </span>
          ) : (
            'Arrives with carbon factors (M9)'
          )
        }
      />
      <Stat
        label="Elements"
        value={formatCount(estimate.elementCount)}
        sub={
          <span className="num">
            Revision {formatCount(estimate.revision)} · {formatCount(estimate.elementCount - estimate.unpriced.reduce((s, u) => s + u.count, 0))} priced
          </span>
        }
      />
    </section>
  )
}
