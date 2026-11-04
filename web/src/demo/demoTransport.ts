import { ApiError, type Method, type Transport } from '../api/client'
import type { CreateMappingRule, MarkupDto, MilestoneComparison, MilestoneDto, UpdateProject } from '../types/api'
import { demoLocationFactors } from '../test/fixtures/demoEstimate'
import type { DemoServer } from './demoServer'

const latency = () => new Promise((r) => setTimeout(r, 120 + Math.random() * 160))

/** Answers every `/api` call from the DemoServer (same paths as spec 04 + web/src/api/pending.ts). */
export function createDemoTransport(server: DemoServer): Transport {
  return async (method: Method, rawPath: string, body: unknown) => {
    await latency()
    const [path, query = ''] = rawPath.split('?')
    const params = new URLSearchParams(query)
    const seg = path!.replace(/^\/api\//, '').split('/').map(decodeURIComponent)
    const isDemo = (id: string | undefined) => id?.toLowerCase() === server.projectId

    if (seg[0] === 'projects' && seg.length === 1 && method === 'GET') return server.summaries()
    if (seg[0] === 'location-factors') return demoLocationFactors
    if (seg[0] === 'benchmarks') return server.benchmark()
    if (seg[0] === 'cost-libraries') {
      if (seg[2] === 'items') return server.costItems(params.get('search') ?? '')
      if (seg[2] === 'versions') return server.libraryVersions()
      if (seg[2] === 'imports') throw new ApiError(501, 'Rate import arrives with M10.')
    }

    if (seg[0] === 'projects' && seg[1]) {
      const id = seg[1]
      if (!isDemo(id)) {
        const summary = server.summaries().find((p) => p.id === id)
        if (!summary) throw new ApiError(404, 'Project not found')
        if (seg.length === 2)
          return { ...server.project, id, name: summary.name, buildingType: summary.buildingType, connector: summary.connector, budget: null }
        if (seg[2] === 'timeline') return []
        throw new ApiError(404, 'Not found')
      }
      const sub = seg[2]
      if (!sub && method === 'GET') return server.project
      if (!sub && method === 'PATCH') return server.updateProject(body as UpdateProject)
      if (sub === 'estimate') return server.estimate
      if (sub === 'timeline') return server.timeline
      if (sub === 'markups') return method === 'PUT' ? server.saveMarkups(body as MarkupDto[]) : server.markups
      if (sub === 'mapping-rules' && method === 'POST') return server.createMappingRule(body as CreateMappingRule)
      if (sub === 'milestones') {
        if (seg[3] === 'compare') {
          const a = server.milestones.find((m) => m.id === params.get('a'))
          const b = server.milestones.find((m) => m.id === params.get('b'))
          if (!a || !b) throw new ApiError(404, 'Milestone not found')
          return compareDemo(server, a, b)
        }
        return method === 'POST' ? server.createMilestone(body as { name: string; stage: 'SchematicDesign' }) : server.milestones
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
      if (sub === 'export') throw new ApiError(501, 'Export arrives with M10.')
    }
    throw new ApiError(404, `Demo mode has no ${method} ${path}`)
  }
}

/** Milestone comparison by scaling the current divisions to each milestone's total. */
function compareDemo(server: DemoServer, a: MilestoneDto, b: MilestoneDto): MilestoneComparison {
  const cur = server.estimate
  const divisions = cur.divisions.map((d, i) => {
    const wobble = 1 + ((i % 4) - 1.5) * 0.012
    const av = Math.round((d.total / cur.directCost) * a.totalCost * wobble)
    const bv = Math.round((d.total / cur.directCost) * b.totalCost)
    return { code: d.code, name: d.name, a: av, b: bv, delta: bv - av }
  })
  return { a, b, divisions }
}
