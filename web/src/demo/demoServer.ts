// Demo mode's in-browser "server": holds the Demo Building model, answers REST calls
// (demoTransport) and hub calls (DemoHub), and simulates an architect modeling in Revit:
// every few seconds a scripted change re-prices the model and pushes EstimateUpdated, with a
// BudgetAlert whenever the budget status crosses Near / Over / Under.
import type {
  CreateComment,
  CreateDeviceToken,
  CreateInvite,
  CreateMappingRule,
  CreateRateProposal,
  CreateShareLink,
  DeviceTokenCreated,
  DeviceTokenDto,
  InviteCreated,
  Me,
  OrgRole,
  RateOverrideDto,
  ShareLinkCreated,
  ShareSession,
  CreateMilestone,
  LibraryVersionDto,
  MarkupDto,
  MemberDto,
  MilestoneDto,
  ProjectBenchmarkDto,
  ProjectDetail,
  ProjectSummary,
  RateImportPreview,
  ShareLinkDto,
  TimelinePoint,
  UpdateProject,
} from '../types/api'
import type { BudgetAlertDto, ConnectorStatus, EstimateDto, HeatmapDto, ProjectCommentDto, RateProposalDto } from '../types/contracts'
import { escalationPercent } from '../lib/format'
import { ApiError } from '../api/client'
import { demoHeatmap, demoImportPreview, demoSampleVersions, FIRM_LIB, versionDtos, type DemoVersion } from './demoReporting'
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
  // M11 · accounts and sharing (spec 04 §6, §10)
  me: Me
  members: MemberDto[]
  devices: DeviceTokenDto[]
  shareLinks: ShareLinkDto[]
  comments: ProjectCommentDto[]
  proposals: RateProposalDto[]
  overrides: RateOverrideDto[]
  /** Rates before an accepted proposal overrode them, by cost item code. */
  private libraryRates = new Map<string, number>()
  heatmap: string | null = null
  /** M10: every library version the demo knows (SAMPLE v1–v3, then the firm's imports). */
  versions: DemoVersion[]
  imports = new Map<string, RateImportPreview>()
  selections: number[][] = []
  private listeners = new Set<Listener>()
  private step = 0
  private timer: ReturnType<typeof setInterval> | null = null

  constructor(now = Date.now()) {
    const at = new Date(now - 40_000).toISOString()
    this.model = demoBuildingModel({ computedAt: at, lastChange: { description: 'Added interior partitions on Level 2', deltaCost: 46344, at } })
    this.estimate = priceModel(this.model)
    this.timeline = demoTimeline(this.estimate, Date.parse(at))
    this.versions = demoSampleVersions()
    this.project = {
      ...demoProject,
      connector: { ...demoProject.connector, lastSeenAt: at },
      budgetNearPercent: 0.03,
      libraryVersion: versionDtos(this.versions, 'libv-3').find((v) => v.id === 'libv-3')!,
      escalationMidpoint: null,
      escalationRate: null,
    }
    this.connector = this.project.connector
    this.markups = this.model.markups.map((m, i) => ({ name: m.name, percent: m.percent, sortOrder: i + 1 }))
    const hour = 3_600_000
    this.milestones = [
      { id: 'ms-sd50', name: 'SD 50% set', stage: 'SchematicDesign', revision: 96, totalCost: 9_688_250, costPerSf: 220.19, frozenAt: new Date(now - 9 * 24 * hour).toISOString(), frozenBy: 'Ali Chaaraoui', libraryName: 'Sample Library 2026 · v3', isSampleData: true },
      { id: 'ms-concept', name: 'Concept estimate', stage: 'Concept', revision: 22, totalCost: 9_214_000, costPerSf: 209.4, frozenAt: new Date(now - 41 * 24 * hour).toISOString(), frozenBy: 'Ali Chaaraoui', libraryName: 'Sample Library 2026 · v2', isSampleData: true },
    ]
    const day = 24 * hour
    const iso = (ms: number) => new Date(now - ms).toISOString()
    const org = { id: '00000000-0000-0000-0000-00000000d001', name: 'Demo Firm', slug: 'demo', role: 'owner' as OrgRole }
    this.me = { id: 'u-demo', email: 'demo@costlive.local', displayName: 'Demo User', organization: org, organizations: [org] }
    this.members = [
      { id: 'u-demo', userId: 'u-demo', name: 'Demo User', email: 'demo@costlive.local', role: 'owner', isPending: false, joinedAt: iso(60 * day) },
      { id: 'u-arch', userId: 'u-arch', name: 'Alex Architect', email: 'architect@costlive.local', role: 'architect', isPending: false, joinedAt: iso(30 * day) },
      { id: 'u-view', userId: 'u-view', name: 'Morgan Client', email: 'morgan@client.example', role: 'viewer', isPending: false, joinedAt: iso(12 * day) },
      { id: 'inv-1', userId: null, name: '', email: 'pa@studio.example', role: 'architect', isPending: true, invitedAt: iso(2 * day) },
    ]
    this.devices = [
      { id: 'dev-1', name: 'Studio workstation', projectId: DEMO_PROJECT_ID, projectName: 'Demo Building', prefix: 'cld_Qm4t', createdAt: iso(20 * day), createdBy: 'Demo User', lastUsedAt: iso(40_000), revokedAt: null },
      { id: 'dev-2', name: 'Old laptop', projectId: null, projectName: null, prefix: 'cld_9xKp', createdAt: iso(90 * day), createdBy: 'Demo User', lastUsedAt: iso(45 * day), revokedAt: iso(30 * day) },
    ]
    this.shareLinks = [
      { id: 'sl-1', projectId: DEMO_PROJECT_ID, label: 'Smith Builders precon', prefix: 'cls_7hRw', canComment: true, canProposeRates: true, expiresAt: new Date(now + 26 * day).toISOString(), createdAt: iso(4 * day), lastUsedAt: iso(3 * hour), revokedAt: null },
    ]
    this.comments = [
      { id: 'c-1', projectId: DEMO_PROJECT_ID, targetKind: 'division', targetCode: 'B20', body: 'Brick veneer quantities look right. Lead times on the curtain wall are 16 weeks right now, worth knowing for the schedule.', authorName: 'Dana Ruiz, Smith Builders', authorKind: 'guest', createdAt: iso(3 * hour) },
      { id: 'c-2', projectId: DEMO_PROJECT_ID, targetKind: 'project', targetCode: null, body: 'Thanks Dana. We’ll keep the lobby curtain wall and revisit at DD.', authorName: 'Demo User', authorKind: 'member', createdAt: iso(2 * hour) },
    ]
    this.proposals = [
      { id: 'rp-1', projectId: DEMO_PROJECT_ID, costItemCode: 'B2010.30', description: 'Exterior wall assembly, brick veneer on CMU', unit: 'SF', currentRate: 41.86, proposedRate: 38.5, note: 'Sub quote from Carolina Masonry, Oct 2026. Includes ties and flashing.', status: 'pending', authorName: 'Dana Ruiz, Smith Builders', authorKind: 'guest', createdAt: iso(3 * hour) },
      { id: 'rp-0', projectId: DEMO_PROJECT_ID, costItemCode: 'C3030.10', description: 'Ceiling, acoustic tile', unit: 'SF', currentRate: 6.9, proposedRate: 5.1, note: 'Owner-furnished tile.', status: 'rejected', authorName: 'Dana Ruiz, Smith Builders', authorKind: 'guest', createdAt: iso(3 * day), decidedAt: iso(2 * day), decidedBy: 'Demo User', decisionNote: 'Not owner-furnished on this job.' },
    ]
    this.overrides = []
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
  /**
   * `?demo=1&host=rhino`: the same estimate, told as the fake driver's Rhino massing file
   * (spec 07 §7): host Rhino, `Massing.3dm`, and two objects on unclassified layers.
   */
  useRhinoHost() {
    this.connector = { ...this.connector, host: 'Rhino', modelTitle: 'Massing.3dm', revitVersion: 'rhino-8.22' }
    this.project = { ...this.project, connector: this.connector }
    const layers: DemoModel['unpriced'] = [
      { category: 'OST_GenericModel', familyName: 'Site', typeName: 'Paving', count: 1, elementIds: [109030], suggestions: [] },
      { category: 'OST_GenericModel', familyName: 'Site::Planting', typeName: 'Lawn', count: 1, elementIds: [109031], suggestions: [] },
    ]
    this.model = { ...this.model, unpriced: [...layers, ...this.model.unpriced.filter((u) => u.category !== 'OST_GenericModel')] }
    this.estimate = priceModel(this.model)
  }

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

  /** Set by DELETE /api/projects/{id}: the project disappears from the list. */
  deleted = false

  deleteProject() {
    this.deleted = true
  }

  summaries(): ProjectSummary[] {
    if (this.deleted) return []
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
    if (body.budgetNearPercent != null) p.budgetNearPercent = body.budgetNearPercent
    if (body.clearEscalation) (p.escalationMidpoint = null), (p.escalationRate = null)
    else if (body.escalationMidpoint && body.escalationRate != null) (p.escalationMidpoint = body.escalationMidpoint), (p.escalationRate = body.escalationRate)
    const factorChanged = p.locationFactor.factor !== this.project.locationFactor.factor
    const ratio = p.locationFactor.factor / this.project.locationFactor.factor
    this.project = p
    this.model = {
      ...this.model,
      budget: p.budget ?? null,
      nearBand: p.budgetNearPercent ?? this.model.nearBand,
      markups: this.effectiveMarkups(p),
      stage: p.designStage ?? this.model.stage,
      grossFloorAreaSf: p.gfaOverrideSf ?? 44000,
      lines: factorChanged ? this.model.lines.map((l) => ({ ...l, unitRate: Math.round(l.unitRate * ratio * 100) / 100 })) : this.model.lines,
    }
    const what = factorChanged ? `Location factor set to ${p.locationFactor.name}` : 'Project settings changed'
    this.reprice(what, Date.now(), undefined, 'pricing')
    return p
  }

  /** Spec 02 §17: the Escalation markup takes the computed percent while the project has a midpoint and rate. */
  private effectiveMarkups(p: ProjectDetail = this.project) {
    const base = this.markups.map((m) => ({ name: m.name, percent: m.percent }))
    const index = p.libraryVersion?.costIndexDate
    if (!p.escalationMidpoint || p.escalationRate == null || !index) return base
    const pct = escalationPercent(index, p.escalationMidpoint, p.escalationRate)
    const has = base.some((m) => m.name.trim().toLowerCase() === 'escalation')
    return has ? base.map((m) => (m.name.trim().toLowerCase() === 'escalation' ? { ...m, percent: pct } : m)) : [...base, { name: 'Escalation', percent: pct }]
  }

  saveMarkups(body: MarkupDto[]): MarkupDto[] {
    this.markups = [...body].sort((a, b) => a.sortOrder - b.sortOrder)
    this.model = { ...this.model, markups: this.effectiveMarkups() }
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

  createMilestone(body: CreateMilestone): MilestoneDto {
    const m: MilestoneDto = {
      id: `ms-${Date.now()}`,
      name: body.name,
      stage: body.stage,
      revision: this.estimate.revision,
      totalCost: this.estimate.totalCost,
      costPerSf: this.estimate.costPerSf,
      frozenAt: new Date().toISOString(),
      frozenBy: 'You',
      libraryName: this.estimate.libraryName,
      isSampleData: this.estimate.isSampleData,
    }
    this.milestones = [m, ...this.milestones]
    return m
  }

  // M10 · library versions and rate import ---------------------------------------------------

  libraryVersions(libraryId?: string): LibraryVersionDto[] {
    const all = versionDtos(this.versions, this.project.libraryVersion?.id ?? 'libv-3')
    return libraryId ? all.filter((v) => v.libraryId === libraryId) : all
  }

  /** PUT library-version: pin, scale rates by the version's demo factor, re-price as a pricing change. */
  pinVersion(versionId: string): ProjectDetail {
    const next = this.versions.find((v) => v.id === versionId)
    const current = this.versions.find((v) => v.id === this.project.libraryVersion?.id)
    if (!next || !current) throw new ApiError(400, 'Unknown library version')
    const ratio = next.rateFactor / current.rateFactor
    const firm = next.libraryId === FIRM_LIB.id
    this.project = {
      ...this.project,
      costLibrary: firm ? { id: FIRM_LIB.id, name: FIRM_LIB.name, source: 'firm', isSample: true } : { id: 'lib-sample', name: 'Sample Library 2026', source: 'sample', isSample: true },
      libraryVersion: versionDtos(this.versions, next.id).find((v) => v.id === next.id)!,
    }
    this.model = {
      ...this.model,
      libraryName: next.label,
      costIndexDate: next.costIndexDate,
      markups: this.effectiveMarkups(),
      lines: this.model.lines.map((l) => ({ ...l, unitRate: Math.round(l.unitRate * ratio * 100) / 100 })),
    }
    this.reprice(`Rates → ${next.label}`, Date.now(), undefined, 'pricing')
    return this.project
  }

  previewImport(body: unknown): RateImportPreview {
    const form = body instanceof FormData ? body : null
    const file = form?.get('file')
    const fileName = file instanceof File ? file.name : 'rates.xlsx'
    if (!/\.xlsx$/i.test(fileName)) throw new ApiError(400, 'Only .xlsx files can be imported')
    const firmVersions = this.versions.filter((v) => v.libraryId === FIRM_LIB.id)
    const preview = demoImportPreview(
      `imp-${Date.now()}`,
      fileName,
      form?.get('mode') === 'merge' ? 'merge' : 'replace',
      String(form?.get('costIndexDate') ?? new Date().toISOString().slice(0, 10)),
      this.costItems(''),
      { exists: firmVersions.length > 0, nextVersion: firmVersions.length + 1 },
    )
    this.imports.set(preview.importId, preview)
    return preview
  }

  commitImport(importId: string): LibraryVersionDto {
    const p = this.imports.get(importId)
    if (!p) throw new ApiError(404, 'Import not found')
    if (!p.canCommit) throw new ApiError(409, `Fix the ${p.errorCount} error(s) in the sheet and upload it again`)
    this.imports.delete(importId)
    const version = this.versions.filter((v) => v.libraryId === FIRM_LIB.id).length + 1
    const pinned = this.versions.find((v) => v.id === this.project.libraryVersion?.id)
    const v: DemoVersion = {
      id: `libv-firm-${version}`,
      libraryId: FIRM_LIB.id,
      libraryName: FIRM_LIB.name,
      version,
      label: `${FIRM_LIB.name} · v${version}`,
      costIndexDate: p.costIndexDate,
      sourceNote: p.sourceNote,
      itemCount: p.rows,
      createdAt: new Date().toISOString(),
      createdBy: null,
      isPinned: false,
      isLatest: true,
      isSample: true,
      rateFactor: (pinned?.rateFactor ?? 1) * 1.018,
    }
    this.versions = [v, ...this.versions]
    return this.libraryVersions().find((x) => x.id === v.id)!
  }

  benchmark(): ProjectBenchmarkDto {
    const factor = this.project.locationFactor.factor
    const adj = (n: number) => Math.round(n * factor * 100) / 100
    const perSf = this.estimate.costPerSf ?? null
    const [low, median, high] = [adj(200), adj(255), adj(340)]
    return {
      buildingType: 'mixed-use',
      name: 'Mixed-use',
      lowPerSf: low,
      medianPerSf: median,
      highPerSf: high,
      locationFactor: factor,
      isSample: true,
      sourceNote: 'SAMPLE: illustrative national $/SF ranges for the prototype, not from any licensed source',
      projectCostPerSf: perSf,
      position: perSf == null ? null : perSf < low ? 'below' : perSf > high ? 'above' : 'within',
    }
  }

  heatmapFor(metric: string): HeatmapDto {
    this.heatmap = metric
    return demoHeatmap(this.projectId, metric, this.estimate)
  }

  // M11 · accounts, team, devices --------------------------------------------------------------

  private demoToken(prefix: string) {
    const abc = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789'
    let t = prefix
    for (let i = 0; i < 43; i++) t += abc[Math.floor(Math.random() * abc.length)]
    return t
  }

  invite(body: CreateInvite): InviteCreated {
    if (!/^\S+@\S+\.\S+$/.test(body.email ?? '')) throw new ApiError(400, 'Enter a valid email', { errors: { email: ['Enter a valid email'] } })
    const member: MemberDto = { id: `inv-${Date.now()}`, userId: null, name: '', email: body.email, role: body.role, isPending: true, invitedAt: new Date().toISOString() }
    this.members = [...this.members, member]
    return { member, url: `${window.location.origin}/invite/${this.demoToken('cli_')}` }
  }

  revokeInvite(id: string) {
    this.members = this.members.filter((m) => !(m.isPending && m.id === id))
  }

  changeRole(userId: string, role: OrgRole): MemberDto {
    const m = this.members.find((x) => x.userId === userId)
    if (!m) throw new ApiError(404, 'Member not found')
    if (m.role === 'owner' && role !== 'owner' && this.members.filter((x) => x.role === 'owner' && !x.isPending).length === 1)
      throw new ApiError(409, 'A firm needs at least one owner')
    const updated = { ...m, role }
    this.members = this.members.map((x) => (x === m ? updated : x))
    return updated
  }

  removeMember(userId: string) {
    const m = this.members.find((x) => x.userId === userId)
    if (!m) throw new ApiError(404, 'Member not found')
    if (m.role === 'owner' && this.members.filter((x) => x.role === 'owner' && !x.isPending).length === 1)
      throw new ApiError(409, 'A firm needs at least one owner')
    this.members = this.members.filter((x) => x !== m)
  }

  createDevice(body: CreateDeviceToken): DeviceTokenCreated {
    if (!body.name?.trim()) throw new ApiError(400, 'Name is required', { errors: { name: ['Name is required'] } })
    const token = this.demoToken('cld_')
    const device: DeviceTokenDto = {
      id: `dev-${Date.now()}`,
      name: body.name.trim(),
      projectId: body.projectId ?? null,
      projectName: body.projectId ? this.project.name : null,
      prefix: token.slice(0, 8),
      createdAt: new Date().toISOString(),
      createdBy: this.me.displayName,
      lastUsedAt: null,
      revokedAt: null,
    }
    this.devices = [device, ...this.devices]
    return { device, token }
  }

  revokeDevice(id: string) {
    this.devices = this.devices.map((d) => (d.id === id ? { ...d, revokedAt: new Date().toISOString() } : d))
  }

  // M11 · sharing ------------------------------------------------------------------------------

  createShareLink(body: CreateShareLink): ShareLinkCreated {
    if (!body.label?.trim()) throw new ApiError(400, 'Label is required', { errors: { label: ['Label is required'] } })
    const token = this.demoToken('cls_')
    const days = body.expiresInDays ?? 30
    const link: ShareLinkDto = {
      id: `sl-${Date.now()}`,
      projectId: this.projectId,
      label: body.label.trim(),
      prefix: token.slice(0, 8),
      canComment: body.canComment,
      canProposeRates: body.canProposeRates,
      expiresAt: days > 0 ? new Date(Date.now() + days * 86_400_000).toISOString() : null,
      createdAt: new Date().toISOString(),
      lastUsedAt: null,
      revokedAt: null,
    }
    this.shareLinks = [link, ...this.shareLinks]
    // Demo: every share link opens the demo's shared view.
    return { link, token, url: `${window.location.origin}/share/demo?demo=1` }
  }

  revokeShareLink(id: string) {
    this.shareLinks = this.shareLinks.map((l) => (l.id === id ? { ...l, revokedAt: new Date().toISOString() } : l))
  }

  shareSession(): ShareSession {
    const l = this.shareLinks.find((x) => !x.revokedAt)
    return {
      projectId: this.projectId,
      projectName: this.project.name,
      organizationName: 'Demo Firm',
      label: l?.label ?? 'Contractor review',
      canComment: true,
      canProposeRates: true,
      expiresAt: l?.expiresAt ?? null,
    }
  }

  addComment(body: CreateComment, asGuest: boolean): ProjectCommentDto {
    if (!body.body?.trim()) throw new ApiError(400, 'Write a comment', { errors: { body: ['Write a comment'] } })
    const c: ProjectCommentDto = {
      id: `c-${Date.now()}-${Math.random().toString(36).slice(2, 5)}`,
      projectId: this.projectId,
      targetKind: body.targetKind,
      targetCode: body.targetCode ?? null,
      body: body.body.trim(),
      authorName: asGuest ? body.authorName?.trim() || 'Contractor' : this.me.displayName,
      authorKind: asGuest ? 'guest' : 'member',
      createdAt: new Date().toISOString(),
    }
    this.comments = [...this.comments, c]
    this.emit('CommentAdded', c)
    return c
  }

  propose(body: CreateRateProposal, asGuest: boolean): RateProposalDto {
    const line = this.model.lines.find((l) => l.code === body.costItemCode)
    if (!line) throw new ApiError(400, `Cost item ${body.costItemCode} is not in this project’s library`)
    if (!(body.proposedRate > 0)) throw new ApiError(400, 'The rate must be greater than 0')
    const p: RateProposalDto = {
      id: `rp-${Date.now()}`,
      projectId: this.projectId,
      costItemCode: line.code,
      description: line.description,
      unit: line.unit,
      currentRate: line.unitRate,
      proposedRate: body.proposedRate,
      note: body.note ?? null,
      status: 'pending',
      authorName: asGuest ? body.authorName?.trim() || 'Contractor' : this.me.displayName,
      authorKind: asGuest ? 'guest' : 'member',
      createdAt: new Date().toISOString(),
    }
    this.proposals = [p, ...this.proposals]
    this.emit('RateProposalUpdated', p)
    return p
  }

  /** Accept → project rate override + re-price (spec 04 §10); reject only records the decision. */
  decide(id: string, decision: 'accept' | 'reject', note?: string | null): RateProposalDto {
    const p = this.proposals.find((x) => x.id === id)
    if (!p) throw new ApiError(404, 'Proposal not found')
    if (p.status !== 'pending') throw new ApiError(409, `This proposal was already ${p.status}`)
    const decided: RateProposalDto = {
      ...p,
      status: decision === 'accept' ? 'accepted' : 'rejected',
      decidedAt: new Date().toISOString(),
      decidedBy: this.me.displayName,
      decisionNote: note || null,
    }
    this.proposals = this.proposals.map((x) => (x.id === id ? decided : x))
    if (decision === 'accept') {
      const line = this.model.lines.find((l) => l.code === p.costItemCode)
      if (line && !this.libraryRates.has(p.costItemCode)) this.libraryRates.set(p.costItemCode, line.unitRate)
      this.overrides = [
        ...this.overrides.filter((o) => o.costItemCode !== p.costItemCode),
        {
          costItemCode: p.costItemCode,
          description: p.description,
          unit: p.unit,
          libraryRate: this.libraryRates.get(p.costItemCode) ?? p.currentRate,
          rate: p.proposedRate,
          note: p.note ?? null,
          proposalId: p.id,
          createdAt: decided.decidedAt!,
        },
      ]
      this.reprice(
        `Rate ${p.costItemCode} $${p.currentRate.toFixed(2)} → $${p.proposedRate.toFixed(2)} (accepted from ${p.authorName})`,
        Date.now(),
        (lines) => {
          const l = lines.find((x) => x.code === p.costItemCode)
          if (l) l.unitRate = p.proposedRate
        },
        'pricing',
      )
    }
    this.emit('RateProposalUpdated', decided)
    return decided
  }

  removeOverride(code: string) {
    const o = this.overrides.find((x) => x.costItemCode === code)
    if (!o) throw new ApiError(404, 'No override for that code')
    this.overrides = this.overrides.filter((x) => x !== o)
    this.libraryRates.delete(code)
    this.reprice(
      `Rate ${code} back to the library rate`,
      Date.now(),
      (lines) => {
        const l = lines.find((x) => x.code === code)
        if (l) l.unitRate = o.libraryRate
      },
      'pricing',
    )
  }

  costItems(search: string) {
    const q = search.trim().toLowerCase()
    return q ? demoCostItems.filter((i) => `${i.code} ${i.description}`.toLowerCase().includes(q)) : demoCostItems
  }
}
