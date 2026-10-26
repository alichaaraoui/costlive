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
}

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
}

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
}

export interface DivisionDto {
  code: string
  name: string
  total: number
  lines: LineDto[]
}

export interface UnpricedTypeDto {
  category: string
  familyName: string
  typeName: string
  count: number
  elementIds: number[]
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
  EstimateUpdated: 'EstimateUpdated',
  ConnectorStatusChanged: 'ConnectorStatus',
  SelectElements: 'SelectElements',
  ResyncRequested: 'ResyncRequested',
} as const
