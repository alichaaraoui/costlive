// Mirror of the REST types in spec 04 §2 (API-only, live in src/CostLive.Api/Features/*).
import type { ConnectorStatus, DesignStage, Guid, IsoDateTime } from './contracts'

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
  /** M9 (spec 02 range by stage). Missing until the API sends it; the UI assumes SchematicDesign. */
  designStage?: DesignStage | null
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
  /** M9: design stage drives the accuracy range. */
  designStage?: DesignStage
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

// ---------------------------------------------------------------------------------------------
// Planned REST types (M10–M11). The dashboard calls these through web/src/api/pending.ts; until
// the API serves them, the screens show designed placeholders. Shapes are the dashboard's
// proposal; spec 04 is authoritative once the endpoints land.

export interface LibraryVersionDto {
  id: Guid
  libraryId: Guid
  version: number
  label: string
  /** yyyy-mm-dd */
  costIndexDate: string
  itemCount: number
  createdAt: IsoDateTime
  createdBy?: string | null
  isPinned: boolean
  isSample: boolean
}

export interface RateImportRowIssue {
  row: number
  column: string
  message: string
}

export interface RateImportPreview {
  importId: Guid
  fileName: string
  rows: number
  added: number
  changed: number
  removed: number
  issues: RateImportRowIssue[]
}

export interface MilestoneDto {
  id: Guid
  name: string
  stage: DesignStage
  revision: number
  totalCost: number
  costPerSf?: number | null
  frozenAt: IsoDateTime
  frozenBy?: string | null
}

export interface CreateMilestone {
  name: string
  stage: DesignStage
}

export interface MilestoneComparison {
  a: MilestoneDto
  b: MilestoneDto
  divisions: { code: string; name: string; a: number; b: number; delta: number }[]
}

export type ExportFormat = 'pdf' | 'xlsx'

export type MemberRole = 'owner' | 'architect' | 'viewer' | 'gc'

export interface MemberDto {
  id: Guid
  name: string
  email: string
  role: MemberRole
  invitedAt?: IsoDateTime | null
  isPending: boolean
}

export interface ShareLinkDto {
  id: Guid
  label: string
  role: MemberRole
  url: string
  createdAt: IsoDateTime
  expiresAt?: IsoDateTime | null
}

export interface BenchmarkDto {
  buildingType: string
  lowPerSf: number
  medianPerSf: number
  highPerSf: number
  isSample: boolean
}
