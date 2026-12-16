import type { LocationFactorDto } from '../../types/api'

interface Props {
  id: string
  value: string
  onChange: (id: string) => void
  factors: LocationFactorDto[] | undefined
  /** Shown while the list loads, so the select is never empty. */
  fallback?: LocationFactorDto
  className?: string
}

/** Groups factors for the picker: SAMPLE rows first, then metros by state (spec 04 /api/location-factors order). */
export function groupLocations(factors: LocationFactorDto[]): { label: string; items: LocationFactorDto[] }[] {
  const groups = new Map<string, LocationFactorDto[]>()
  for (const f of factors) {
    const label = f.isSample ? 'Sample factors' : (f.state ?? 'Other')
    groups.set(label, [...(groups.get(label) ?? []), f])
  }
  return [...groups].map(([label, items]) => ({ label, items }))
}

/** Location picker grouped by state; metros come from BLS wage data (spec 12 §5.1). */
export function LocationSelect({ id, value, onChange, factors, fallback, className = 'field' }: Props) {
  const list = factors ?? (fallback ? [fallback] : [])
  return (
    <select id={id} value={value} onChange={(e) => onChange(e.target.value)} disabled={!factors} className={className}>
      {groupLocations(list).map((g) => (
        <optgroup key={g.label} label={g.label}>
          {g.items.map((f) => (
            <option key={f.id} value={f.id}>
              {f.name} · ×{f.factor.toFixed(2)}
            </option>
          ))}
        </optgroup>
      ))}
    </select>
  )
}

/** One-line explanation of where a factor comes from. */
export function locationHint(f: LocationFactorDto): string {
  if (f.isSample || f.laborFactor == null) return 'Illustrative SAMPLE factor. Pick a metro for a factor from published wage data.'
  const share = Math.round((f.laborShare ?? 0) * 100)
  const where = f.basis === 'state' ? `${f.state} average (too few trades reported for this metro)` : 'metro wages'
  return `Labor ×${f.laborFactor.toFixed(2)} from ${f.sourceNote ?? 'BLS wage data'}, ${where}. Labor is taken as ${share}% of cost; materials and equipment are not adjusted.`
}
