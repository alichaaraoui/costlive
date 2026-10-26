// Mirror of the REST types in spec 04 §2 (API-only, live in src/CostLive.Api/Features/*).
import type { ConnectorStatus, Guid, IsoDateTime } from './contracts'

export interface CostLibraryDto {
  id: Guid
  name: string
  source: string
  isSample: boolean
}

export interface LocationFactorDto {
  id: Guid
  regionCode: string
  name: string
  factor: number
  isSample: boolean
}

export interface ProjectSummary {
  id: Guid
  name: string
  buildingType?: string | null
  totalCost: number
  costPerSf?: number | null
  updatedAt: IsoDateTime
  connector: ConnectorStatus
}

export interface ProjectDetail {
  id: Guid
  name: string
  buildingType?: string | null
  budget?: number | null
  gfaOverrideSf?: number | null
  locationFactor: LocationFactorDto
  costLibrary: CostLibraryDto
  connector: ConnectorStatus
}

export interface CreateProject {
  name: string
  buildingType?: string | null
  locationFactorId: Guid
  costLibraryId: Guid
  budget?: number | null
}

export interface UpdateProject {
  name?: string
  budget?: number
  clearBudget?: boolean
  gfaOverrideSf?: number
  clearGfaOverride?: boolean
  locationFactorId?: Guid
  costLibraryId?: Guid
}

export type TimelineKind = 'snapshot' | 'delta' | 'pricing'

export interface TimelinePoint {
  at: IsoDateTime
  revision: number
  totalCost: number
  deltaCost: number
  description?: string | null
  kind: TimelineKind | (string & {})
}

export interface MarkupDto {
  name: string
  /** Fraction: 0.08 = 8%. */
  percent: number
  sortOrder: number
}

export type QuantitySource = 'Area' | 'Volume' | 'Length' | 'Count'

export interface MappingRuleDto {
  id: number
  scope: 'firm' | 'project'
  category: string
  typeNameEquals?: string | null
  typeNameContains?: string | null
  familyNameContains?: string | null
  paramKey?: string | null
  paramValue?: string | null
  quantitySource: QuantitySource
  costItemCode: string
  priority: number
}

export interface CreateMappingRule {
  category: string
  typeNameEquals: string
  costItemCode: string
  quantitySource: QuantitySource
}

export type CostUnit = 'SF' | 'CY' | 'LF' | 'EA' | 'GSF'

export interface CostItemDto {
  code: string
  uniformat: string
  description: string
  unit: CostUnit | (string & {})
  rate: number
  wasteFactor: number
}

/** RFC 7807 ProblemDetails, with ASP.NET validation `errors`. */
export interface ProblemDetails {
  type?: string
  title?: string
  status?: number
  detail?: string
  instance?: string
  errors?: Record<string, string[]>
}
