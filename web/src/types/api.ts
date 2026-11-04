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
  /** M9 (spec 02 §13): drives the accuracy range. Missing from older APIs; the UI assumes SchematicDesign. */
  designStage?: DesignStage | null
  /** M9: budget "near" band as a fraction (0.03 = within 3% under budget). */
  budgetNearPercent?: number | null
  /** M10 (spec 04 §7): the pinned library version that prices the project. */
  libraryVersion?: LibraryVersionDto | null
  /** M10 (spec 02 §17): midpoint of construction, yyyy-mm-dd. */
  escalationMidpoint?: string | null
  /** M10: annual escalation rate, fraction. */
  escalationRate?: number | null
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
  /** M9: fraction in [0, 1). */
  budgetNearPercent?: number
  /** M10: set midpoint and rate together (yyyy-mm-dd, fraction in [0, 1)). */
  escalationMidpoint?: string
  escalationRate?: number
  /** M10: back to the fixed Escalation markup. */
  clearEscalation?: boolean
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
  /** M9 layer rules: layer material contains; finish rules: finish text contains (spec 02 §10). */
  materialContains?: string | null
  /** M9 layer rules only: a LayerFunctions name. */
  layerFunction?: string | null
  /** M9 finish rules only. */
  roomFinish?: 'Floor' | 'Wall' | 'Ceiling' | 'Base' | null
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
  /** M9: kgCO2e (A1–A3) per unit; missing when unknown. */
  carbonFactor?: number | null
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
// M10 · rates and reporting (spec 04 §7–9; C# in src/CostLive.Api/Features/Reporting/ReportingTypes.cs).

export interface LibraryVersionDto {
  id: Guid
  libraryId: Guid
  libraryName: string
  version: number
  /** `Sample Library 2026 · v1`, also `EstimateDto.libraryName`. */
  label: string
  /** yyyy-mm-dd */
  costIndexDate: string
  sourceNote: string
  itemCount: number
  createdAt: IsoDateTime
  createdBy?: string | null
  isPinned: boolean
  isLatest: boolean
  isSample: boolean
}

export interface PinLibraryVersion {
  versionId: Guid
}

export type ImportMode = 'replace' | 'merge'
export type IssueSeverity = 'error' | 'warning'

export interface RateImportIssue {
  /** Excel row number; 0 = the sheet as a whole. */
  row: number
  column: string
  severity: IssueSeverity
  message: string
}

export type RateImportStatus = 'added' | 'changed' | 'unchanged' | 'invalid'

export interface RateImportRow {
  row: number
  code?: string | null
  uniformat?: string | null
  description?: string | null
  unit?: string | null
  rate?: number | null
  wasteFactor?: number | null
  carbonFactor?: number | null
  notes?: string | null
  status: RateImportStatus
  oldRate?: number | null
  issues: RateImportIssue[]
}

export interface RemovedItemDto {
  code: string
  description: string
  unit: string
  rate: number
}

export interface RateImportPreview {
  importId: Guid
  libraryId: Guid
  /** Missing when the commit will create the firm's own copy of a shared library. */
  targetLibraryId?: Guid | null
  targetLibraryName: string
  baseVersion?: number | null
  newVersion: number
  fileName: string
  mode: ImportMode
  costIndexDate: string
  sourceNote: string
  rows: number
  added: number
  changed: number
  unchanged: number
  removed: number
  errorCount: number
  warningCount: number
  canCommit: boolean
  items: RateImportRow[]
  removedItems: RemovedItemDto[]
  issues: RateImportIssue[]
}

export type MilestoneStage = DesignStage | 'Custom'

export interface MilestoneDto {
  id: Guid
  name: string
  stage: MilestoneStage
  revision: number
  totalCost: number
  costPerSf?: number | null
  frozenAt: IsoDateTime
  frozenBy?: string | null
  libraryName?: string | null
  isSampleData: boolean
}

export interface CreateMilestone {
  name: string
  stage: MilestoneStage
}

/** One side of a comparison: a milestone, or the live estimate (`id: "current"`). */
export interface ComparedEstimate {
  id: string
  name: string
  stage: MilestoneStage
  revision: number
  totalCost: number
  costPerSf?: number | null
  at: IsoDateTime
}

export interface LineComparison {
  costItemCode: string
  description: string
  unit: string
  quantityA: number
  quantityB: number
  a: number
  b: number
  delta: number
}

export interface DivisionComparison {
  code: string
  name: string
  a: number
  b: number
  delta: number
  lines: LineComparison[]
}

export interface MilestoneComparison {
  a: ComparedEstimate
  b: ComparedEstimate
  directDelta: number
  totalDelta: number
  divisions: DivisionComparison[]
  markups: { name: string; a: number; b: number; delta: number }[]
}

export type ExportFormat = 'pdf' | 'xlsx'

export interface BenchmarkDto {
  buildingType: string
  name: string
  lowPerSf: number
  medianPerSf: number
  highPerSf: number
  isSample: boolean
  sourceNote: string
}

/** National range × the project's location factor, and where the current $/SF sits. */
export interface ProjectBenchmarkDto extends BenchmarkDto {
  locationFactor: number
  projectCostPerSf?: number | null
  position?: 'below' | 'within' | 'above' | null
}

// ---------------------------------------------------------------------------------------------
// Planned REST types (M11). The dashboard calls these through web/src/api/pending.ts; until
// the API serves them, the screens show designed placeholders. Shapes are the dashboard's
// proposal; spec 04 is authoritative once the endpoints land.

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
