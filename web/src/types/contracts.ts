// Mirror of src/CostLive.Contracts (spec 01). Change only through skill `change-contracts`.
// JSON is camelCase, enums are strings, nulls are omitted: every nullable C# field is
// optional here (`?: T | null`) so a missing key and an explicit null read the same.

export const SCHEMA_VERSION = 1

/** Guid as a string. */
export type Guid = string
/** DateTimeOffset as an ISO 8601 UTC string. */
export type IsoDateTime = string

// §3 Element data

export type DesignOptionKind = 'Main' | 'Primary' | 'Secondary'

export interface Quantities {
  areaSf: number
  volumeCf: number
  lengthLf: number
  count: number
}

export interface ElementDto {
  key: string
  elementId: number
  category: string
  familyName: string
  typeName: string
  level?: string | null
  phase?: string | null
  isDemolished: boolean
  designOption?: string | null
  optionKind: DesignOptionKind
  q: Quantities
  params?: Record<string, string> | null
  /** §7.1 Compound type layers for this instance. */
  layers?: LayerDto[] | null
  /** §7.3 Design option set name when the element is in a design option. */
  designOptionSet?: string | null
}

export interface LayerDto {
  function: LayerFunction | (string & {})
  material?: string | null
  thicknessFt: number
  areaSf: number
  volumeCf: number
}

export type LayerFunction =
  | 'Structure' | 'Substrate' | 'Insulation' | 'Finish1' | 'Finish2' | 'Membrane' | 'StructuralDeck'

export const Categories = {
  Walls: 'OST_Walls',
  Floors: 'OST_Floors',
  Roofs: 'OST_Roofs',
  Ceilings: 'OST_Ceilings',
  Doors: 'OST_Doors',
  Windows: 'OST_Windows',
  StructuralColumns: 'OST_StructuralColumns',
  StructuralFraming: 'OST_StructuralFraming',
  StructuralFoundation: 'OST_StructuralFoundation',
  Stairs: 'OST_Stairs',
  Railings: 'OST_StairsRailing',
  CurtainWallPanels: 'OST_CurtainWallPanels',
  CurtainWallMullions: 'OST_CurtainWallMullions',
  Casework: 'OST_Casework',
  PlumbingFixtures: 'OST_PlumbingFixtures',
  SpecialtyEquipment: 'OST_SpecialityEquipment',
  GenericModel: 'OST_GenericModel',
  Toposolid: 'OST_Toposolid',
  Rooms: 'OST_Rooms',
  Areas: 'OST_Areas',
  Mass: 'OST_Mass',
} as const

export type Category = (typeof Categories)[keyof typeof Categories]

// §4 Connector → server

export interface ConnectorHello {
  projectId: Guid
  modelKey: string
  modelTitle: string
  schemaVersion: number
  connectorVersion: string
  revitVersion: string
  /** spec 01 §9; absent from older connectors, meaning 'Revit' */
  host?: ConnectorHost
}

export const ConnectorHosts = { Revit: 'Revit', Rhino: 'Rhino' } as const
export type ConnectorHost = (typeof ConnectorHosts)[keyof typeof ConnectorHosts]

export interface HelloResult {
  accepted: boolean
  serverSchemaVersion: number
  message?: string | null
}

export interface ModelSnapshot {
  projectId: Guid
  modelKey: string
  sequence: number
  elements: ElementDto[]
}

export interface ModelDelta {
  projectId: Guid
  modelKey: string
  sequence: number
  upserts: ElementDto[]
  removed: string[]
  description?: string | null
  at: IsoDateTime
}

export interface PushAck {
  revision: number
  resyncRequired: boolean
}

// §5 Server → clients

export interface ConnectorStatus {
  projectId: Guid
  connected: boolean
  modelTitle?: string | null
  revitVersion?: string | null
  lastSeenAt?: IsoDateTime | null
  host?: ConnectorHost | null
}

// §6 Estimate

export interface MarkupLine {
  name: string
  /** Fraction: 0.08 = 8%. */
  percent: number
  amount: number
}

export type LineUnit = 'SF' | 'CY' | 'LF' | 'EA' | 'GSF'

export interface LineDto {
  costItemCode: string
  description: string
  unit: LineUnit | (string & {})
  quantity: number
  unitRate: number
  total: number
  elementCount: number
  elementIds: number[]
  isAllowance: boolean
  carbonKgCo2e?: number | null
  /** How the line was priced; missing means 'Type'. */
  source?: LineSource | null
}

export type LineSource = 'Type' | 'Assembly' | 'Room' | 'Allowance'

export interface DivisionDto {
  code: string
  name: string
  total: number
  lines: LineDto[]
  carbonKgCo2e?: number | null
}

export interface UnpricedTypeDto {
  category: string
  familyName: string
  typeName: string
  count: number
  elementIds: number[]
  suggestions?: MappingSuggestionDto[] | null
}

export interface MappingSuggestionDto {
  costItemCode: string
  description: string
  /** 0..1 */
  confidence: number
  reason: string
}

export type DesignStage = 'Concept' | 'SchematicDesign' | 'DesignDevelopment' | 'ConstructionDocuments'

export interface CostRangeDto {
  stage: DesignStage
  low: number
  high: number
  /** Fraction, negative: −0.15 */
  lowPercent: number
  /** Fraction: 0.20 */
  highPercent: number
}

export type BudgetStatus = 'None' | 'Under' | 'Near' | 'Over'

export interface CarbonDto {
  totalKgCo2e: number
  kgCo2ePerSf?: number | null
  isSampleData: boolean
}

export interface OptionSetDto {
  name: string
  options: OptionDto[]
}

export interface OptionDto {
  name: string
  isPrimary: boolean
  total: number
  deltaVsPrimary: number
  elementCount: number
  divisions: DivisionDeltaDto[]
}

export interface DivisionDeltaDto {
  code: string
  name: string
  delta: number
}

export interface BudgetAlertDto {
  projectId: Guid
  revision: number
  status: BudgetStatus
  totalCost: number
  budget: number
  variance: number
  at: IsoDateTime
}

export interface ChangeSummary {
  description: string
  deltaCost: number
  at: IsoDateTime
}

export interface EstimateDto {
  projectId: Guid
  revision: number
  computedAt: IsoDateTime
  isSampleData: boolean
  directCost: number
  markups: MarkupLine[]
  totalCost: number
  grossFloorAreaSf: number
  costPerSf?: number | null
  budget?: number | null
  /** totalCost − budget; positive = over budget. */
  variance?: number | null
  /** 0..1, by element count. */
  pricedCoverage: number
  elementCount: number
  divisions: DivisionDto[]
  topDrivers: LineDto[]
  unpriced: UnpricedTypeDto[]
  warnings: string[]
  lastChange?: ChangeSummary | null
  range?: CostRangeDto | null
  budgetStatus?: BudgetStatus | null
  carbon?: CarbonDto | null
  optionSets?: OptionSetDto[] | null
  libraryName?: string | null
  /** yyyy-mm-dd */
  costIndexDate?: string | null
}

export interface HeatmapBucketDto {
  color: string
  from: number
  to: number
  elementIds: number[]
}

export interface HeatmapDto {
  projectId: Guid
  metric: string
  buckets: HeatmapBucketDto[]
}

/** Hub path, method and event names (Messages.cs `HubNames`). */
export const HubNames = {
  Path: '/hubs/live',
  Hello: 'Hello',
  PushSnapshot: 'PushSnapshot',
  PushDelta: 'PushDelta',
  WatchProject: 'WatchProject',
  UnwatchProject: 'UnwatchProject',
  RequestSelect: 'RequestSelect',
  RequestHeatmap: 'RequestHeatmap',
  ClearHeatmap: 'ClearHeatmap',
  EstimateUpdated: 'EstimateUpdated',
  ConnectorStatusChanged: 'ConnectorStatus',
  SelectElements: 'SelectElements',
  ResyncRequested: 'ResyncRequested',
  BudgetAlert: 'BudgetAlert',
  ApplyHeatmap: 'ApplyHeatmap',
  HeatmapCleared: 'HeatmapCleared',
  // M11 sharing (spec 01 §8)
  CommentAdded: 'CommentAdded',
  RateProposalUpdated: 'RateProposalUpdated',
} as const

// M11 · sharing (spec 01 §8) --------------------------------------------------------------------

export type CommentTargetKind = 'project' | 'division' | 'line'
export type AuthorKind = 'member' | 'guest'
export type ProposalStatus = 'pending' | 'accepted' | 'rejected'

export interface ProjectCommentDto {
  id: string
  projectId: string
  targetKind: CommentTargetKind
  targetCode?: string | null
  body: string
  authorName: string
  authorKind: AuthorKind
  createdAt: string
}

export interface RateProposalDto {
  id: string
  projectId: string
  costItemCode: string
  description: string
  unit: string
  currentRate: number
  proposedRate: number
  note?: string | null
  status: ProposalStatus
  authorName: string
  authorKind: AuthorKind
  createdAt: string
  decidedAt?: string | null
  decidedBy?: string | null
  decisionNote?: string | null
}

/** Spec 02 §18: the live model priced as other structural systems (`GET /api/projects/{id}/systems`). */
export interface SystemComparisonDto {
  supportedAreaSf: number
  levels: number
  modelledSystem: string | null
  modelledTotal: number
  modelledCostPerSf: number | null
  modelledStructureCost: number
  modelledCarbonKgCo2e: number | null
  /** Cheapest first. */
  systems: SystemOptionDto[]
  isSampleData: boolean
  message?: string | null
  /** Model structure cost ÷ the matching system's sample cost; every system rate is scaled by it (1 = no match). */
  calibrationFactor?: number
}

export interface SystemOptionDto {
  /** SteelComposite | MassTimber | ConcreteFlatPlate | LightWoodFrame */
  code: string
  name: string
  isModelled: boolean
  /** Structure cost per SF of supported area: sample rate × location factor × calibration. */
  ratePerSf: number
  structureCost: number
  foundationDelta: number
  totalCost: number
  costPerSf: number | null
  deltaVsModel: number
  carbonKgCo2e: number | null
  carbonDeltaKgCo2e: number | null
  notes: string[]
  caution?: string | null
}
