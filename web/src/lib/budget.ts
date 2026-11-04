import type { BudgetStatus, EstimateDto } from '../types/contracts'
import { formatMoneyCompact } from './format'

export const NEAR_BAND = 0.03

export interface BudgetView {
  status: BudgetStatus
  /** Plain language: `Over budget by $214k`, `Under budget by $143k`, `No budget set`. */
  headline: string
  /** One calm sentence for the overview: `$143k under the $10.10M budget`, `$214k over the $10.10M budget`. */
  sentence: string
  /** Short chip text: `Over budget`, `Near budget`, `On budget`, `No budget`. */
  chip: string
  budget: number | null
  variance: number | null
  /** total / budget (1.02 = 2% over). */
  used: number | null
}

/**
 * Budget status from the estimate. Uses `budgetStatus` when the API sends it (contracts §7.4);
 * a v1 API leaves it out, so derive it from `variance` with the default 3% near band.
 */
export function budgetView(e: Pick<EstimateDto, 'budget' | 'variance' | 'totalCost' | 'budgetStatus'>): BudgetView {
  const budget = e.budget ?? null
  if (budget == null || budget <= 0) {
    return { status: 'None', headline: 'No budget set', sentence: 'No budget set', chip: 'No budget', budget: null, variance: null, used: null }
  }
  const variance = e.variance ?? e.totalCost - budget
  const status: BudgetStatus =
    e.budgetStatus && e.budgetStatus !== 'None'
      ? e.budgetStatus
      : variance > 0
        ? 'Over'
        : e.totalCost >= budget * (1 - NEAR_BAND)
          ? 'Near'
          : 'Under'
  const amount = formatMoneyCompact(Math.abs(variance))
  const headline =
    Math.round(variance) === 0
      ? 'Exactly on budget'
      : variance > 0
        ? `Over budget by ${amount}`
        : status === 'Near'
          ? `Near budget: ${amount} left`
          : `Under budget by ${amount}`
  const chip = status === 'Over' ? 'Over budget' : status === 'Near' ? 'Near budget' : 'Under budget'
  const of = formatMoneyCompact(budget)
  const sentence =
    Math.round(variance) === 0
      ? `Exactly on the ${of} budget`
      : variance > 0
        ? `${amount} over the ${of} budget`
        : `${amount} under the ${of} budget`
  return { status, headline, sentence, chip, budget, variance, used: e.totalCost / budget }
}

/** Tailwind classes per status. Color is never the only signal: chips also carry an icon and words. */
export const statusTone: Record<BudgetStatus, { text: string; wash: string; fill: string }> = {
  None: { text: 'text-muted', wash: 'bg-sheet-2', fill: 'bg-rule-strong' },
  Under: { text: 'text-good', wash: 'bg-good-wash', fill: 'bg-good' },
  Near: { text: 'text-near', wash: 'bg-near-wash', fill: 'bg-near-fill' },
  Over: { text: 'text-over', wash: 'bg-over-wash', fill: 'bg-over' },
}
