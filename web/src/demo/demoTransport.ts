import { ApiError, type Method, type Transport } from '../api/client'
import type { CreateMappingRule, CreateMilestone, MarkupDto, PinLibraryVersion, UpdateProject } from '../types/api'
import { demoLocationFactors } from '../test/fixtures/demoEstimate'
import { demoCompare, demoExport, demoTemplate } from './demoReporting'
import type { DemoServer } from './demoServer'

const latency = () => new Promise((r) => setTimeout(r, 120 + Math.random() * 160))

/** Answers every `/api` call from the DemoServer (same paths as spec 04, web/src/api/reporting.ts and pending.ts). */
export function createDemoTransport(server: DemoServer): Transport {
  return async (method: Method, rawPath: string, body: unknown) => {
    await latency()
    const [path, query = ''] = rawPath.split('?')
    const params = new URLSearchParams(query)
    const seg = path!.replace(/^\/api\//, '').split('/').map(decodeURIComponent)
    const isDemo = (id: string | undefined) => id?.toLowerCase() === server.projectId

    if (seg[0] === 'projects' && seg.length === 1 && method === 'GET') return server.summaries()
    if (seg[0] === 'location-factors') return demoLocationFactors
    if (seg[0] === 'cost-libraries') {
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
        throw new ApiError(404, 'Not found')
      }
      const sub = seg[2]
      if (!sub && method === 'GET') return server.project
      if (!sub && method === 'PATCH') return server.updateProject(body as UpdateProject)
      if (sub === 'estimate') return server.estimate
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
      if (sub === 'members') return server.members
      if (sub === 'share-links') {
        if (method === 'POST') {
          const b = body as { label: string; role: 'gc' }
          const link = {
            id: `sl-${Date.now()}`,
            label: b.label,
            role: b.role,
            url: `${window.location.origin}/share/demo-${Math.random().toString(36).slice(2, 8)}`,
            createdAt: new Date().toISOString(),
            expiresAt: new Date(Date.now() + 30 * 86_400_000).toISOString(),
          }
          server.shareLinks = [...server.shareLinks, link]
          return link
        }
        return server.shareLinks
      }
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
