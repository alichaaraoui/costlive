// Demo mode's in-browser "server": holds the Demo Building model, answers REST calls
// (demoTransport) and hub calls (DemoHub), and simulates an architect modeling in Revit:
// every few seconds a scripted change re-prices the model and pushes EstimateUpdated, with a
// BudgetAlert whenever the budget status crosses Near / Over / Under.
import type {
  BenchmarkDto,
  CreateMappingRule,
  LibraryVersionDto,
  MarkupDto,
  MemberDto,
  MilestoneDto,
  ProjectDetail,
  ProjectSummary,
  ShareLinkDto,
  TimelinePoint,
  UpdateProject,
} from '../types/api'
import type { BudgetAlertDto, ConnectorStatus, EstimateDto } from '../types/contracts'
import {
  DEMO_PROJECT_ID,
  demoCostItems,
  demoLocationFactors,
  demoProject,
  demoTimeline,
} from '../test/fixtures/demoEstimate'
import { demoBuildingModel, priceModel, type DemoModel, type LineSpec } from '../test/fixtures/demoModel'

type Listener = (event: string, payload: unknown) => void

interface ScriptStep {
  description: string
  apply: (lines: LineSpec[]) => void
}

const adjust = (code: string, dq: number, de = 0) => (lines: LineSpec[]) => {
  const l = lines.find((x) => x.code === code)
  if (!l) return
  l.quantity = Math.max(0, Math.round((l.quantity + dq) * 100) / 100)
  l.elementCount = Math.max(0, l.elementCount + de)
}

/** A loop of plausible modeling moves. Net drift pushes the total over budget and back. */
const SCRIPT: ScriptStep[] = [
  { description: 'Added 14 partitions on Level 2', apply: adjust('C1010.10', 1680, 14) },
  { description: 'Placed 8 windows on the north elevation', apply: adjust('B2020.10', 8, 8) },
  { description: 'Extended Level 4 slab for a roof terrace', apply: adjust('B1010.10', 1800) },
  {
    description: 'Swapped 6 windows for curtain wall at the lobby',
    apply: (l) => {
      adjust('B2020.10', -6, -6)(l)
      adjust('B2020.21', 840, 8)(l)
      adjust('B2020.22', 360, 12)(l)
    },
  },
  {
    description: 'Upgraded lobby floor to porcelain tile',
    apply: (l) => {
      adjust('C3020.10', -1400)(l)
      adjust('C3020.20', 1400)(l)
    },
  },
  { description: 'Added casework in the staff lounge', apply: adjust('C1030.10', 4, 4) },
  {
    description: 'Changed east facade from brick to metal panel',
    apply: (l) => {
      adjust('B2010.30', -2400, -2)(l)
      adjust('B2010.40', 2400, 2)(l)
    },
  },
  { description: 'Removed the roof terrace extension', apply: adjust('B1010.10', -1800) },
  { description: 'Deleted 9 partitions on Level 2', apply: adjust('C1010.10', -1080, -9) },
  { description: 'Removed 4 interior doors on Level 3', apply: adjust('C1020.10', -4, -4) },
  {
    description: 'Changed east facade back to brick veneer',
    apply: (l) => {
      adjust('B2010.30', 2400, 2)(l)
      adjust('B2010.40', -2400, -2)(l)
    },
  },
  { description: 'Deleted 5 partitions on Level 2', apply: adjust('C1010.10', -600, -5) },
]

export const DEMO_TICK_MS = 4500

export class DemoServer {
  readonly projectId = DEMO_PROJECT_ID
  model: DemoModel
  estimate: EstimateDto
  timeline: TimelinePoint[]
  project: ProjectDetail
  markups: MarkupDto[]
  connector: ConnectorStatus
  milestones: MilestoneDto[]
  members: MemberDto[]
  shareLinks: ShareLinkDto[]
  heatmap: string | null = null
  selections: number[][] = []
  private listeners = new Set<Listener>()
  private step = 0
  private timer: ReturnType<typeof setInterval> | null = null

  constructor(now = Date.now()) {
    const at = new Date(now - 40_000).toISOString()
    this.model = demoBuildingModel({ computedAt: at, lastChange: { description: 'Added interior partitions on Level 2', deltaCost: 46344, at } })
    this.estimate = priceModel(this.model)
    this.timeline = demoTimeline(this.estimate, Date.parse(at))
    this.project = { ...demoProject, connector: { ...demoProject.connector, lastSeenAt: at } }
    this.connector = this.project.connector
    this.markups = this.model.markups.map((m, i) => ({ name: m.name, percent: m.percent, sortOrder: i + 1 }))
    const hour = 3_600_000
    this.milestones = [
      { id: 'ms-concept', name: 'Concept estimate', stage: 'Concept', revision: 22, totalCost: 9_214_000, costPerSf: 209.4, frozenAt: new Date(now - 41 * 24 * hour).toISOString(), frozenBy: 'Ali Chaaraoui' },
      { id: 'ms-sd50', name: 'SD 50% set', stage: 'SchematicDesign', revision: 96, totalCost: 9_688_250, costPerSf: 220.19, frozenAt: new Date(now - 9 * 24 * hour).toISOString(), frozenBy: 'Ali Chaaraoui' },
    ]
    this.members = [
      { id: 'm1', name: 'Ali Chaaraoui', email: 'ali@studio.example', role: 'owner', isPending: false },
      { id: 'm2', name: 'Project architect', email: 'pa@studio.example', role: 'architect', isPending: false },
      { id: 'm3', name: 'Preconstruction (GC)', email: 'precon@builder.example', role: 'gc', isPending: true, invitedAt: new Date(now - 2 * 24 * hour).toISOString() },
    ]
    this.shareLinks = []
  }

  subscribe(l: Listener): () => void {
    this.listeners.add(l)
    return () => this.listeners.delete(l)
  }

  private emit(event: string, payload: unknown) {
    for (const l of [...this.listeners]) l(event, payload)
  }

  start(intervalMs = DEMO_TICK_MS) {
    if (this.timer) return
    this.timer = setInterval(() => this.tick(), intervalMs)
  }

  stop() {
    if (this.timer) clearInterval(this.timer)
    this.timer = null
  }

  /** One scripted modeling move. */
  tick(now = Date.now()) {
    const step = SCRIPT[this.step % SCRIPT.length]!
    this.step++
    this.reprice(step.description, now, (lines) => step.apply(lines))
  }

  /** Re-price with a mutation, push EstimateUpdated, append the timeline, alert on status change. */
  reprice(description: string, now: number, mutate?: (lines: LineSpec[]) => void, kind: TimelinePoint['kind'] = 'delta') {
    const before = this.estimate
    const lines = this.model.lines.map((l) => ({ ...l }))
    mutate?.(lines)
    const at = new Date(now).toISOString()
    const draft: DemoModel = { ...this.model, lines, revision: before.revision + 1, computedAt: at }
    const priced = priceModel(draft)
    const deltaCost = Math.round((priced.totalCost - before.totalCost) * 100) / 100
    draft.lastChange = { description, deltaCost, at }
    this.model = draft
    this.estimate = priceModel(draft)
    this.connector = { ...this.connector, connected: true, lastSeenAt: at }
    this.timeline = [
      ...this.timeline,
      { at, revision: this.estimate.revision, totalCost: this.estimate.totalCost, deltaCost, description, kind },
    ].slice(-200)
    this.emit('EstimateUpdated', this.estimate)
    if (before.budgetStatus !== this.estimate.budgetStatus && this.estimate.budget != null) {
      const alert: BudgetAlertDto = {
        projectId: this.projectId,
        revision: this.estimate.revision,
        status: this.estimate.budgetStatus ?? 'None',
        totalCost: this.estimate.totalCost,
        budget: this.estimate.budget,
        variance: this.estimate.variance ?? 0,
        at,
      }
      if (alert.status !== 'None') this.emit('BudgetAlert', alert)
    }
  }

  // REST handlers ------------------------------------------------------------------------------

  summaries(): ProjectSummary[] {
    return [
      {
        id: this.projectId,
        name: this.project.name,
        buildingType: this.project.buildingType,
        totalCost: this.estimate.totalCost,
        costPerSf: this.estimate.costPerSf,
        updatedAt: this.estimate.computedAt,
        connector: this.connector,
      },
      {
        id: '00000000-0000-0000-0000-00000000b002',
        name: 'Harbor Street Library',
        buildingType: 'Civic',
        totalCost: 14_382_900,
        costPerSf: 318.4,
        updatedAt: new Date(Date.now() - 3 * 86_400_000).toISOString(),
        connector: { projectId: '00000000-0000-0000-0000-00000000b002', connected: false, modelTitle: 'HSL_Central.rvt', lastSeenAt: new Date(Date.now() - 3 * 86_400_000).toISOString() },
      },
      {
        id: '00000000-0000-0000-0000-00000000b003',
        name: 'Elm Court Housing',
        buildingType: 'Multifamily',
        totalCost: 21_640_500,
        costPerSf: 196.7,
        updatedAt: new Date(Date.now() - 9 * 86_400_000).toISOString(),
        connector: { projectId: '00000000-0000-0000-0000-00000000b003', connected: false, modelTitle: null, lastSeenAt: null },
      },
    ]
  }

  updateProject(body: UpdateProject): ProjectDetail {
    const p = { ...this.project }
    if (body.name) p.name = body.name
    if (body.clearBudget) p.budget = null
    else if (body.budget != null) p.budget = body.budget
    if (body.clearGfaOverride) p.gfaOverrideSf = null
    else if (body.gfaOverrideSf != null) p.gfaOverrideSf = body.gfaOverrideSf
    if (body.locationFactorId) p.locationFactor = demoLocationFactors.find((f) => f.id === body.locationFactorId) ?? p.locationFactor
    if (body.designStage) p.designStage = body.designStage
    const factorChanged = p.locationFactor.factor !== this.project.locationFactor.factor
    const ratio = p.locationFactor.factor / this.project.locationFactor.factor
    this.project = p
    this.model = {
      ...this.model,
      budget: p.budget ?? null,
      stage: p.designStage ?? this.model.stage,
      grossFloorAreaSf: p.gfaOverrideSf ?? 44000,
      lines: factorChanged ? this.model.lines.map((l) => ({ ...l, unitRate: Math.round(l.unitRate * ratio * 100) / 100 })) : this.model.lines,
    }
    const what = factorChanged ? `Location factor set to ${p.locationFactor.name}` : 'Project settings changed'
    this.reprice(what, Date.now(), undefined, 'pricing')
    return p
  }

  saveMarkups(body: MarkupDto[]): MarkupDto[] {
    this.markups = [...body].sort((a, b) => a.sortOrder - b.sortOrder)
    this.model = { ...this.model, markups: this.markups.map((m) => ({ name: m.name, percent: m.percent })) }
    this.reprice('Markups changed', Date.now(), undefined, 'pricing')
    return this.markups
  }

  createMappingRule(body: CreateMappingRule) {
    const type = this.model.unpriced.find((u) => u.category === body.category && u.typeName === body.typeNameEquals)
    const item = demoCostItems.find((i) => i.code === body.costItemCode)
    if (type && item) {
      // Price the new type: a plausible quantity per element by unit.
      const perElement = item.unit === 'SF' ? 420 : item.unit === 'LF' ? 60 : item.unit === 'CY' ? 4 : 1
      const nextId = Math.max(...this.model.lines.map((l) => l.firstId + l.elementCount)) + 1
      const division = item.uniformat.slice(0, 3)
      const spec: LineSpec = {
        division: division in { A10: 1, B10: 1, B20: 1, B30: 1, C10: 1, C20: 1, C30: 1, D20: 1, G10: 1 } ? division : 'C10',
        code: `${item.code}.${type.typeName.length}`,
        description: `${item.description} (${type.typeName})`,
        unit: item.unit,
        quantity: perElement * type.count,
        unitRate: Math.round(item.rate * this.project.locationFactor.factor * 100) / 100,
        elementCount: type.count,
        source: 'Type',
        carbonPerUnit: null,
        firstId: nextId,
      }
      this.model = { ...this.model, unpriced: this.model.unpriced.filter((u) => u !== type) }
      setTimeout(() => this.reprice(`Assigned "${type.typeName}" to ${item.code}`, Date.now(), (l) => l.push(spec), 'pricing'), 700)
    }
    return { id: Math.floor(Math.random() * 1e6), scope: 'project', priority: 1000, ...body }
  }

  createMilestone(body: { name: string; stage: MilestoneDto['stage'] }): MilestoneDto {
    const m: MilestoneDto = {
      id: `ms-${Date.now()}`,
      name: body.name,
      stage: body.stage,
      revision: this.estimate.revision,
      totalCost: this.estimate.totalCost,
      costPerSf: this.estimate.costPerSf,
      frozenAt: new Date().toISOString(),
      frozenBy: 'You',
    }
    this.milestones = [...this.milestones, m]
    return m
  }

  libraryVersions(): LibraryVersionDto[] {
    const mk = (version: number, label: string, date: string, items: number, pinned: boolean): LibraryVersionDto => ({
      id: `libv-${version}`,
      libraryId: this.project.costLibrary.id,
      version,
      label,
      costIndexDate: date,
      itemCount: items,
      createdAt: `${date}T09:00:00Z`,
      createdBy: 'CostLive',
      isPinned: pinned,
      isSample: true,
    })
    return [mk(3, 'Q4 2026 update', '2026-10-01', 214, true), mk(2, 'Q2 2026 update', '2026-04-01', 208, false), mk(1, 'Initial sample library', '2026-01-05', 196, false)]
  }

  benchmark(): BenchmarkDto {
    return { buildingType: 'Mixed-use', lowPerSf: 195, medianPerSf: 232, highPerSf: 285, isSample: true }
  }

  costItems(search: string) {
    const q = search.trim().toLowerCase()
    return q ? demoCostItems.filter((i) => `${i.code} ${i.description}`.toLowerCase().includes(q)) : demoCostItems
  }
}
