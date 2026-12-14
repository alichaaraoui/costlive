import { ApiError, type Method, type Transport } from '../api/client'
import { demoSystems } from './demoSystems'
import type {
  CreateComment,
  CreateDeviceToken,
  CreateInvite,
  CreateMappingRule,
  CreateMilestone,
  CreateRateProposal,
  CreateShareLink,
  DecideProposal,
  MarkupDto,
  OrgRole,
  PinLibraryVersion,
  UpdateProject,
} from '../types/api'
import { isShareMode } from '../auth/session'
import { demoLocationFactors } from '../test/fixtures/demoEstimate'
import { demoCompare, demoExport, demoTemplate } from './demoReporting'
import type { DemoServer } from './demoServer'

const latency = () => new Promise((r) => setTimeout(r, 120 + Math.random() * 160))

/** Answers every `/api` call from the DemoServer (same paths as spec 04, web/src/api/reporting.ts, account.ts and sharing.ts). */
export function createDemoTransport(server: DemoServer): Transport {
  return async (method: Method, rawPath: string, body: unknown) => {
    await latency()
    const [path, query = ''] = rawPath.split('?')
    const params = new URLSearchParams(query)
    const seg = path!.replace(/^\/api\//, '').split('/').map(decodeURIComponent)
    const isDemo = (id: string | undefined) => id?.toLowerCase() === server.projectId

    // M11 · auth, account, team, devices (spec 04 §6.5). Demo mode needs no sign-in: /api/me is the demo owner.
    if (seg[0] === 'auth' && seg[1] === 'config') return { mode: 'dev' }
    if (seg[0] === 'dev' && seg[1] === 'users')
      return server.members.filter((m) => !m.isPending).map((m) => ({ email: m.email, displayName: m.name, organizationName: 'Demo Firm', role: m.role }))
    if (seg[0] === 'dev' && seg[1] === 'sign-in')
      return { accessToken: 'demo-token', expiresAt: new Date(Date.now() + 12 * 3_600_000).toISOString(), user: { id: server.me.id, email: server.me.email, displayName: server.me.displayName } }
    if (seg[0] === 'me') return server.me
    if (seg[0] === 'share' && seg[1] === 'session') return server.shareSession()
    if (seg[0] === 'invites' && seg[1]) {
      if (method === 'POST') return server.me
      return { organizationName: 'Demo Firm', email: 'pa@studio.example', role: 'architect', expiresAt: new Date(Date.now() + 12 * 86_400_000).toISOString(), status: 'pending' }
    }
    if (seg[0] === 'org') {
      if (seg[1] === 'members') {
        if (method === 'PATCH') return server.changeRole(seg[2]!, (body as { role: OrgRole }).role)
        if (method === 'DELETE') return server.removeMember(seg[2]!)
        return server.members
      }
      if (seg[1] === 'invites') return method === 'DELETE' ? server.revokeInvite(seg[2]!) : server.invite(body as CreateInvite)
      if (seg[1] === 'devices') {
        if (method === 'POST') return server.createDevice(body as CreateDeviceToken)
        if (method === 'DELETE') return server.revokeDevice(seg[2]!)
        return server.devices
      }
    }

    if (seg[0] === 'projects' && seg.length === 1 && method === 'GET') return server.summaries()
    if (seg[0] === 'location-factors') return demoLocationFactors
    if (seg[0] === 'cost-libraries') {
      if (seg.length === 1) return [server.project.costLibrary]
      if (seg[2] === 'items') return server.costItems(params.get('search') ?? '')
      if (seg[2] === 'versions') return server.libraryVersions(seg[1])
      if (seg[2] === 'import-template') return demoTemplate(server.costItems(''))
      if (seg[2] === 'imports' && method === 'POST') return seg[4] === 'commit' ? server.commitImport(seg[3]!) : server.previewImport(body)
    }

    if (seg[0] === 'projects' && seg[1]) {
      const id = seg[1]
      if (!isDemo(id)) {
        const summary = server.summaries().find((p) => p.id === id)
        if (!summary) throw new ApiError(404, 'Project not found')
        if (seg.length === 2)
          return { ...server.project, id, name: summary.name, buildingType: summary.buildingType, connector: summary.connector, budget: null }
        if (seg[2] === 'timeline') return []
        if (seg[2] === 'milestones') return []
        if (seg[2] === 'comments' || seg[2] === 'rate-proposals' || seg[2] === 'rate-overrides' || seg[2] === 'share-links') return []
        throw new ApiError(404, 'Not found')
      }
      const sub = seg[2]
      if (!sub && method === 'GET') return server.project
      if (!sub && method === 'PATCH') return server.updateProject(body as UpdateProject)
      if (!sub && method === 'DELETE') return server.deleteProject()
      if (sub === 'estimate') return server.estimate
      if (sub === 'systems') return demoSystems(server.estimate)
      if (sub === 'timeline') return server.timeline
      if (sub === 'markups') return method === 'PUT' ? server.saveMarkups(body as MarkupDto[]) : server.markups
      if (sub === 'mapping-rules' && method === 'POST') return server.createMappingRule(body as CreateMappingRule)
      if (sub === 'library-versions') return server.libraryVersions()
      if (sub === 'library-version' && method === 'PUT') return server.pinVersion((body as PinLibraryVersion).versionId)
      if (sub === 'benchmark') return server.benchmark()
      if (sub === 'milestones') {
        if (seg[3] === 'compare') {
          const side = (key: string | null) => (key === 'current' ? null : (server.milestones.find((m) => m.id === key) ?? undefined))
          const a = side(params.get('a'))
          const b = side(params.get('b'))
          if (a === undefined || b === undefined) throw new ApiError(404, 'Milestone not found')
          return demoCompare(server.estimate, a, b)
        }
        if (method === 'POST') {
          const req = body as CreateMilestone
          if (!req.name?.trim()) throw new ApiError(400, 'Name is required', { errors: { name: ['Name is required'] } })
          return server.createMilestone(req)
        }
        return server.milestones
      }
      // M11 · sharing (spec 04 §10)
      if (sub === 'share-links') {
        if (method === 'POST') return server.createShareLink(body as CreateShareLink)
        if (method === 'DELETE') return server.revokeShareLink(seg[3]!)
        return server.shareLinks
      }
      if (sub === 'comments') return method === 'POST' ? server.addComment(body as CreateComment, isShareMode()) : server.comments
      if (sub === 'rate-proposals') {
        if (method === 'POST' && (seg[4] === 'accept' || seg[4] === 'reject'))
          return server.decide(seg[3]!, seg[4], (body as DecideProposal | undefined)?.note)
        if (method === 'POST') return server.propose(body as CreateRateProposal, isShareMode())
        return server.proposals
      }
      if (sub === 'rate-overrides') return method === 'DELETE' ? server.removeOverride(seg[3]!) : server.overrides
      if (sub === 'export') {
        const m = server.milestones.find((x) => x.id === params.get('milestone'))
        if (params.get('milestone') && !m) throw new ApiError(404, 'Milestone not found')
        const format = params.get('format') === 'xlsx' ? 'xlsx' : 'pdf'
        // Demo has no frozen payloads: a milestone exports the current lines under its name.
        return demoExport(server.project.name, m ? m.name : `rev ${server.estimate.revision}`, m ? { ...server.estimate, revision: m.revision } : server.estimate, format)
      }
    }
    throw new ApiError(404, `Demo mode has no ${method} ${path}`)
  }
}
