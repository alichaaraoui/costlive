import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import type { UseQueryResult } from '@tanstack/react-query'
import { useProject, useTimeline } from '../../api/queries'
import { useSharingEvents } from '../../api/sharing'
import { useLiveEstimate, type HeatmapMetric, type UseLiveEstimate } from '../../live/useLiveEstimate'
import { useNow } from '../../lib/useNow'
import { isDemoActive } from '../../lib/demoFlag'
import { budgetView } from '../../lib/budget'
import { hostOf } from '../../lib/host'
import { formatCount, formatMoney, formatMoneyCompact } from '../../lib/format'
import type { ProjectDetail, TimelinePoint } from '../../types/api'
import type { BudgetStatus, ConnectorStatus, EstimateDto, HeatmapBucketDto } from '../../types/contracts'

export interface Toast {
  id: string
  tone: 'info' | BudgetStatus
  title: string
  body?: string
  /** ms; 0 keeps it until dismissed. */
  duration?: number
  onDismiss?: () => void
}

export interface ProjectContextValue {
  projectId: string
  embed: boolean
  isDemo: boolean
  project: UseQueryResult<ProjectDetail>
  timeline: UseQueryResult<TimelinePoint[]>
  live: UseLiveEstimate
  estimate: EstimateDto | null
  connector: ConnectorStatus | null
  now: number
  /** Select in Revit (or Rhino), with a confirmation toast. */
  select: (ids: readonly number[], what?: string) => void
  heatmap: {
    metric: HeatmapMetric | null
    /** Buckets of the last RequestHeatmap (cheapest first); they draw the legend. */
    buckets: HeatmapBucketDto[]
    busy: boolean
    apply: (metric: HeatmapMetric) => void
    clear: () => void
  }
  toasts: Toast[]
  notify: (t: Omit<Toast, 'id'> & { id?: string }) => void
  dismiss: (id: string) => void
}

const Ctx = createContext<ProjectContextValue | null>(null)

export function useProjectContext(): ProjectContextValue {
  const v = useContext(Ctx)
  if (!v) throw new Error('useProjectContext outside ProjectProvider')
  return v
}

const heatKey = (id: string) => `costlive-heatmap-${id}`

export function ProjectProvider({ projectId, embed, children }: { projectId: string; embed: boolean; children: ReactNode }) {
  const project = useProject(projectId)
  const live = useLiveEstimate(projectId)
  useSharingEvents(projectId) // M11: CommentAdded / RateProposalUpdated
  const timeline = useTimeline(projectId, !embed)
  const now = useNow(1000)
  const [toasts, setToasts] = useState<Toast[]>([])
  const [heatBusy, setHeatBusy] = useState(false)
  const [heatBuckets, setHeatBuckets] = useState<HeatmapBucketDto[]>([])
  const [heatMetric, setHeatMetric] = useState<HeatmapMetric | null>(() => {
    try {
      const v = sessionStorage.getItem(heatKey(projectId))
      return v === 'cost' || v === 'costPerSf' ? v : null
    } catch {
      return null
    }
  })

  const connector = live.connector ?? project.data?.connector ?? null
  const estimate = live.estimate

  const dismiss = useCallback((id: string) => {
    setToasts((ts) => {
      const t = ts.find((x) => x.id === id)
      t?.onDismiss?.()
      return ts.filter((x) => x.id !== id)
    })
  }, [])

  const notify = useCallback((t: Omit<Toast, 'id'> & { id?: string }) => {
    const id = t.id ?? `t-${Date.now()}-${Math.random().toString(36).slice(2, 6)}`
    setToasts((ts) => [{ ...t, id }, ...ts.filter((x) => x.id !== id)].slice(0, 4))
  }, [])

  // BudgetAlert events (contracts §7.5) become toasts; dismissing one clears the alert.
  const shown = useRef(new Set<number>())
  const { alerts, dismissAlert } = live
  useEffect(() => {
    for (const a of alerts) {
      if (shown.current.has(a.revision)) continue
      shown.current.add(a.revision)
      const v = budgetView({ budget: a.budget, variance: a.variance, totalCost: a.totalCost, budgetStatus: a.status })
      notify({
        id: `alert-${a.revision}`,
        tone: a.status,
        title:
          a.status === 'Under'
            ? 'Back under budget'
            : a.status === 'Near'
              ? `Near budget · ${formatMoneyCompact(Math.abs(a.variance))} left`
              : v.headline,
        body: `Estimate is ${formatMoney(a.totalCost)} against a ${formatMoney(a.budget)} budget.`,
        duration: a.status === 'Over' ? 12_000 : 8000,
        onDismiss: () => dismissAlert(a.revision),
      })
    }
  }, [alerts, dismissAlert, notify])

  const { selectInRevit, canSelect, requestHeatmap, clearHeatmap } = live
  const select = useCallback(
    (ids: readonly number[], what?: string) => {
      if (!canSelect || ids.length === 0) return
      selectInRevit(ids)
      notify({
        tone: 'info',
        title: `Selecting ${formatCount(ids.length)} ${ids.length === 1 ? 'element' : 'elements'} in ${hostOf(connector)}`,
        body: what,
        duration: 3000,
      })
    },
    [canSelect, selectInRevit, notify, connector],
  )

  const persistHeat = (m: HeatmapMetric | null) => {
    setHeatMetric(m)
    try {
      if (m) sessionStorage.setItem(heatKey(projectId), m)
      else sessionStorage.removeItem(heatKey(projectId))
    } catch {
      // ignore
    }
  }

  const heatmap = {
    metric: heatMetric,
    buckets: heatBuckets,
    busy: heatBusy,
    apply: (metric: HeatmapMetric) => {
      setHeatBusy(true)
      void requestHeatmap(metric).then((dto) => {
        setHeatBusy(false)
        if (dto) {
          setHeatBuckets(dto.buckets)
          persistHeat(metric)
          notify({
            tone: 'info',
            title: `${hostOf(connector)} view colored by ${metric === 'cost' ? 'cost' : 'cost per SF'}`,
            body: 'Darker elements cost more. Clear colors to restore the view.',
            duration: 4000,
          })
        } else notify({ tone: 'Over', title: 'Couldn’t color the model', body: `${hostOf(connector)} is not connected.`, duration: 5000 })
      })
    },
    clear: () => {
      setHeatBusy(true)
      void clearHeatmap().then(() => {
        setHeatBusy(false)
        setHeatBuckets([])
        persistHeat(null)
      })
    },
  }

  const value: ProjectContextValue = {
    projectId,
    embed,
    isDemo: isDemoActive(),
    project,
    timeline,
    live,
    estimate,
    connector,
    now,
    select,
    heatmap,
    toasts,
    notify,
    dismiss,
  }

  return <Ctx.Provider value={value}>{children}</Ctx.Provider>
}

/** Memoized map of line totals by cost item code (for row flashes). */
export function useLineTotals(estimate: EstimateDto | null): ReadonlyMap<string, number> {
  return useMemo(() => {
    const m = new Map<string, number>()
    for (const d of estimate?.divisions ?? []) {
      m.set(d.code, d.total)
      for (const l of d.lines) m.set(l.costItemCode, l.total)
    }
    return m
  }, [estimate])
}
