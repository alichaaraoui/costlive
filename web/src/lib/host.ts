import { Categories, ConnectorHosts, type ConnectorHost, type ConnectorStatus, type EstimateDto, type UnpricedTypeDto } from '../types/contracts'

/** The design tool a model comes from (spec 01 §9). Older connectors and APIs send no host: Revit. */
export function hostOf(connector: Pick<ConnectorStatus, 'host'> | null | undefined): ConnectorHost {
  return connector?.host === ConnectorHosts.Rhino ? ConnectorHosts.Rhino : ConnectorHosts.Revit
}

/**
 * A Rhino object no layer rule classified (spec 11 §4 step 6): sent as `OST_GenericModel` with
 * `typeName` = layer leaf and `familyName` = parent layer path.
 */
export function isUnclassified(host: ConnectorHost, type: Pick<UnpricedTypeDto, 'category'>): boolean {
  return host === ConnectorHosts.Rhino && type.category === Categories.GenericModel
}

/** Full layer path of an unclassified Rhino object: `Site::Paving`. Top-level layers have no parent (`Rhino`, `Block`). */
export function layerPath(type: Pick<UnpricedTypeDto, 'familyName' | 'typeName'>): string {
  const parent = type.familyName
  return !parent || parent === 'Rhino' || parent === 'Block' ? type.typeName : `${parent}::${type.typeName}`
}

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`

/**
 * The coverage link text: `3 types unpriced (9 elements)`. On a Rhino model, unclassified objects
 * are counted first in their own words: `2 objects unclassified`, then any other unpriced types.
 */
export function unpricedSummary(estimate: Pick<EstimateDto, 'unpriced'>, host: ConnectorHost = ConnectorHosts.Revit): string {
  const unclassified = estimate.unpriced.filter((u) => isUnclassified(host, u))
  const rest = estimate.unpriced.filter((u) => !isUnclassified(host, u))
  const parts: string[] = []
  if (unclassified.length > 0)
    parts.push(`${plural(unclassified.reduce((s, u) => s + u.count, 0), 'object', 'objects')} unclassified`)
  if (rest.length > 0 || parts.length === 0)
    parts.push(`${plural(rest.length, 'type', 'types')} unpriced (${plural(rest.reduce((s, u) => s + u.count, 0), 'element', 'elements')})`)
  return parts.join(', ')
}
