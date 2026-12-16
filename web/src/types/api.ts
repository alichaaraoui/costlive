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
  /** LP4 (spec 12 §5.1): metro rows from BLS OEWS. Missing on SAMPLE rows and older APIs. */
  state?: string | null
  laborFactor?: number | null
  laborShare?: number | null
  basis?: 'metro' | 'state' | null
  sourceNote?: string | null
}

/** LP4 (spec 02 §17): what the market escalation basis uses. knownThrough null = no index data for the cost index date. */
export interface MarketEscalationDto {
  basis: EscalationBasis
  knownThrough?: string | null
  knownPercent?: number | null
  series: string[]
}

export type EscalationBasis = 'flat' | 'market'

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
  /** LP4: flat rate from the index date, or published indexes to date then the rate. */
  escalationBasis?: EscalationBasis
  marketEscalation?: MarketEscalationDto | null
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
  /** LP4 */
  escalationBasis?: EscalationBasis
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
// M11 · accounts, team, devices (spec 04 §6.5)

export type OrgRole = 'owner' | 'architect' | 'viewer'

export interface AuthConfig {
  mode: 'dev' | 'oidc'
  authority?: string | null
  clientId?: string | null
  scope?: string | null
  audience?: string | null
}

export interface DevUser {
  email: string
  displayName: string
  organizationName: string
  role: OrgRole
}

export interface DevSignInResult {
  accessToken: string
  expiresAt: IsoDateTime
  user: { id: Guid; email: string; displayName: string }
}

export interface OrgMembership {
  id: Guid
  name: string
  slug: string
  role: OrgRole
}

export interface Me {
  id: Guid
  email: string
  displayName: string
  organization?: OrgMembership | null
  organizations: OrgMembership[]
}

export interface MemberDto {
  /** User id for members, invite id for pending invites. */
  id: Guid
  userId?: Guid | null
  email: string
  name: string
  role: OrgRole
  isPending: boolean
  invitedAt?: IsoDateTime | null
  joinedAt?: IsoDateTime | null
}

export interface CreateInvite {
  email: string
  role: OrgRole
}

export interface InviteCreated {
  member: MemberDto
  url: string
}

export interface InvitePreview {
  organizationName: string
  email: string
  role: OrgRole
  expiresAt: IsoDateTime
  status: 'pending' | 'accepted' | 'revoked' | 'expired'
}

export interface DeviceTokenDto {
  id: Guid
  name: string
  projectId?: Guid | null
  projectName?: string | null
  prefix: string
  createdAt: IsoDateTime
  createdBy?: string | null
  lastUsedAt?: IsoDateTime | null
  revokedAt?: IsoDateTime | null
}

export interface CreateDeviceToken {
  name: string
  projectId?: Guid | null
}

export interface DeviceTokenCreated {
  device: DeviceTokenDto
  /** Shown once; the API stores only its hash. */
  token: string
}

// M11 · sharing with the contractor (spec 04 §10) ---------------------------------------------

export interface ShareLinkDto {
  id: Guid
  projectId: Guid
  label: string
  prefix: string
  canComment: boolean
  canProposeRates: boolean
  expiresAt?: IsoDateTime | null
  createdAt: IsoDateTime
  lastUsedAt?: IsoDateTime | null
  revokedAt?: IsoDateTime | null
}

export interface CreateShareLink {
  label: string
  /** 1–365; 0 = never expires; default 30. */
  expiresInDays?: number
  canComment: boolean
  canProposeRates: boolean
}

export interface ShareLinkCreated {
  link: ShareLinkDto
  url: string
  token: string
}

export interface ShareSession {
  projectId: Guid
  projectName: string
  organizationName: string
  label: string
  canComment: boolean
  canProposeRates: boolean
  expiresAt?: IsoDateTime | null
}

export interface CreateComment {
  targetKind: 'project' | 'division' | 'line'
  targetCode?: string | null
  body: string
  authorName?: string | null
}

export interface CreateRateProposal {
  costItemCode: string
  proposedRate: number
  note?: string | null
  authorName?: string | null
}

export interface DecideProposal {
  note?: string | null
}

export interface RateOverrideDto {
  costItemCode: string
  description: string
  unit: string
  libraryRate: number
  rate: number
  note?: string | null
  proposalId?: Guid | null
  createdAt: IsoDateTime
}
