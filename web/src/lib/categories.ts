import type { CostItemDto, CostUnit, QuantitySource } from '../types/api'
import { Categories } from '../types/contracts'

const labels: Record<string, string> = {
  [Categories.Walls]: 'Walls',
  [Categories.Floors]: 'Floors',
  [Categories.Roofs]: 'Roofs',
  [Categories.Ceilings]: 'Ceilings',
  [Categories.Doors]: 'Doors',
  [Categories.Windows]: 'Windows',
  [Categories.StructuralColumns]: 'Structural Columns',
  [Categories.StructuralFraming]: 'Structural Framing',
  [Categories.StructuralFoundation]: 'Foundations',
  [Categories.Stairs]: 'Stairs',
  [Categories.Railings]: 'Railings',
}

/** `OST_Walls` → `Walls`. Unknown categories drop the `OST_` prefix. */
export function categoryLabel(category: string): string {
  return labels[category] ?? category.replace(/^OST_/, '')
}

/** Units a cost item may have to price elements of this category (spec 05 §5). */
const unitsByCategory: Record<string, readonly CostUnit[]> = {
  [Categories.Walls]: ['SF'],
  [Categories.Floors]: ['SF'],
  [Categories.Roofs]: ['SF'],
  [Categories.Ceilings]: ['SF'],
  [Categories.Doors]: ['EA'],
  [Categories.Windows]: ['EA'],
  [Categories.Stairs]: ['EA'],
  [Categories.Railings]: ['LF'],
  [Categories.StructuralFoundation]: ['CY'],
  [Categories.StructuralColumns]: ['CY', 'LF'],
  [Categories.StructuralFraming]: ['CY', 'LF'],
}

export function allowedUnits(category: string): readonly CostUnit[] {
  return unitsByCategory[category] ?? []
}

/** Quantity source implied by a cost item's unit (spec 02 §1: Area→SF, Volume→CY, Length→LF, Count→EA). */
export function quantitySourceForUnit(unit: string): QuantitySource | null {
  switch (unit) {
    case 'SF':
      return 'Area'
    case 'CY':
      return 'Volume'
    case 'LF':
      return 'Length'
    case 'EA':
      return 'Count'
    default:
      return null
  }
}

/** Cost items that can price this category: unit allowed, never GSF allowances. */
export function filterItemsForCategory(items: readonly CostItemDto[], category: string): CostItemDto[] {
  const units = allowedUnits(category) as readonly string[]
  return items.filter((i) => i.unit !== 'GSF' && units.includes(i.unit))
}
