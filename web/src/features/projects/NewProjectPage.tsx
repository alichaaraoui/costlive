import { useEffect, useId, useState, type ReactNode } from 'react'
import { Link } from 'react-router'
import { ArrowLeft } from 'lucide-react'
import type { DeviceTokenCreated, ProjectDetail } from '../../types/api'
import type { DesignStage } from '../../types/contracts'
import { useCostLibraries, useCreateProject, useLocationFactors } from '../../api/queries'
import { LocationSelect, locationHint } from './LocationSelect'
import { roleAtLeast, useCreateDevice, useMyRole } from '../../api/account'
import { Button } from '../../components/Button'
import { SpinnerIcon } from '../../components/Icons'
import { formatMoney, formatStage } from '../../lib/format'
import { errorText, hintCls, labelCls, OnceValue } from '../settings/parts'
import { UserMenu } from '../auth/UserMenu'

type Tool = 'Rhino' | 'Revit'

export const BUILDING_TYPES = ['Office', 'Residential', 'Multifamily', 'Mixed use', 'Education', 'Healthcare', 'Retail', 'Industrial', 'Civic'] as const
const STAGES: DesignStage[] = ['Concept', 'SchematicDesign', 'DesignDevelopment', 'ConstructionDocuments']

/** The connector config for this project; both connectors read the same file (spec 06 §8, spec 11). */
export function connectorConfig(origin: string, projectId: string, token: string): string {
  return JSON.stringify({ serverUrl: origin, dashboardUrl: origin, projectId, deviceToken: token })
}

/** Parses "1,250,000" or "$1.25M"-free input: digits, commas, a dot. Empty → null. */
export function parseBudget(text: string): number | null | 'invalid' {
  const t = text.replace(/[$,\s]/g, '')
  if (!t) return null
  const n = Number(t)
  return Number.isFinite(n) && n >= 0 ? n : 'invalid'
}

function Shell({ children }: { children: ReactNode }) {
  return (
    <div className="min-h-screen bg-paper">
      <header>
        <div className="mx-auto flex h-14 max-w-[1040px] items-center gap-2.5 px-4 sm:px-6">
          <Link to="/" className="text-[15px] tracking-[-0.01em] text-ink">
            CostLive
          </Link>
          <span className="ml-auto flex items-center gap-2">
            <UserMenu />
          </span>
        </div>
      </header>
      <main className="mx-auto max-w-[720px] px-4 py-10 sm:px-6">{children}</main>
    </div>
  )
}

function Step({ n, title, children }: { n: number; title: string; children: ReactNode }) {
  return (
    <li className="grid grid-cols-[28px_1fr] gap-x-3">
      <span className="num mt-[1px] flex h-6 w-6 items-center justify-center rounded-full border border-rule-strong text-[12px] text-ink-2">
        {n}
      </span>
      <div className="min-w-0">
        <p className="text-[14px] text-ink">{title}</p>
        <div className="mt-1 text-[13px] leading-relaxed text-ink-2">{children}</div>
      </div>
    </li>
  )
}

function ConnectSteps({ project, created, tool }: { project: ProjectDetail; created: DeviceTokenCreated | null; tool: Tool }) {
  const origin = window.location.origin
  const config = created ? connectorConfig(origin, project.id, created.token) : null
  const path =
    tool === 'Rhino' ? (
      <>
        <span className="mono">~/Library/Application Support/CostLive/connector.json</span> on a Mac, or{' '}
        <span className="mono">%AppData%\CostLive\connector.json</span> on Windows
      </>
    ) : (
      <span className="mono">%AppData%\CostLive\connector.json</span>
    )

  return (
    <ol className="mt-8 flex flex-col gap-6">
      <Step n={1} title={`Install the ${tool} connector`}>
        {tool === 'Rhino'
          ? 'Rhino 8 on Mac or Windows: install the CostLive plug-in (.rhp) and restart Rhino. The commands start with CostLive.'
          : 'Revit 2025 or 2026: install the CostLive add-in; a CostLive tab appears on the ribbon.'}
      </Step>
      <Step n={2} title="Save the connector settings">
        {config ? (
          <>
            <p>Save this as {path}. It points the connector at this project with its own token.</p>
            <div className="mt-2">
              <OnceValue label="connector.json" value={config} note="Shown once: CostLive keeps only a hash of the token. Copy it now." />
            </div>
          </>
        ) : (
          <p>
            Ask an architect or owner for a device token (Settings → Devices), then put it in {path} with this project’s
            id: <span className="mono">{project.id}</span>.
          </p>
        )}
      </Step>
      <Step n={3} title={tool === 'Rhino' ? 'Put the model on layers CostLive reads' : 'Check the model’s types'}>
        {tool === 'Rhino' ? (
          <>
            Name layers by what they are: <span className="mono">Wall::Exterior Brick</span>,{' '}
            <span className="mono">Floor::Concrete Deck</span>, <span className="mono">Structure::Steel::Beam</span>,{' '}
            <span className="mono">Roof::TPO Membrane</span>, <span className="mono">Window</span>. A plain massing box works too:
            put it on <span className="mono">Mass</span> and CostLive derives floors, facade and roof from it.
          </>
        ) : (
          'Walls, floors, roofs, structure, doors and windows are read with their type and family names. Anything without a matching rule shows under Library → Mapping, with a suggested rate.'
        )}
      </Step>
      <Step n={4} title="Connect">
        {tool === 'Rhino' ? (
          <>
            Run <span className="mono">CostLiveConnect</span> in the open document. The first snapshot prices every
            element; after that each edit updates the estimate in under a second.
          </>
        ) : (
          'CostLive → Connect on the ribbon. The first snapshot prices the whole model; after that each change updates the estimate live.'
        )}
      </Step>
      <Step n={5} title="Design against the number">
        Watch the total and $/SF while you work. Use Structure to price the same building as steel, mass timber,
        concrete or wood frame, and Options to compare design options.
      </Step>
    </ol>
  )
}

export function NewProjectPage() {
  const ids = { name: useId(), type: useId(), location: useId(), library: useId(), budget: useId(), stage: useId(), tool: useId() }
  const locations = useLocationFactors()
  const libraries = useCostLibraries()
  const role = useMyRole()
  const createProject = useCreateProject()
  const createDevice = useCreateDevice()

  const [name, setName] = useState('')
  const [buildingType, setBuildingType] = useState<string>('Office')
  const [locationId, setLocationId] = useState('')
  const [libraryId, setLibraryId] = useState('')
  const [budget, setBudget] = useState('')
  const [stage, setStage] = useState<DesignStage>('Concept')
  const [tool, setTool] = useState<Tool>('Rhino')
  const [project, setProject] = useState<ProjectDetail | null>(null)
  const [device, setDevice] = useState<DeviceTokenCreated | null>(null)
  const [tokenError, setTokenError] = useState<string | null>(null)

  useEffect(() => {
    if (!locationId && locations.data?.length) setLocationId((locations.data.find((l) => l.regionCode === 'US-NAT') ?? locations.data[0]!).id)
  }, [locations.data, locationId])
  useEffect(() => {
    if (!libraryId && libraries.data?.length) setLibraryId(libraries.data[0]!.id)
  }, [libraries.data, libraryId])

  const parsedBudget = parseBudget(budget)
  const canSubmit = !!name.trim() && !!locationId && !!libraryId && parsedBudget !== 'invalid' && !createProject.isPending

  if (project) {
    return (
      <Shell>
        <p className="eyebrow">Project created</p>
        <h1 className="display mt-1 text-[24px] font-normal text-ink">{project.name}</h1>
        <p className="mt-1.5 text-[14px] text-muted">
          {[project.buildingType, project.locationFactor.name, formatStage(project.designStage ?? stage)].filter(Boolean).join(' · ')}
          {project.budget != null && ` · budget ${formatMoney(project.budget)}`}
        </p>
        {tokenError && (
          <p role="alert" className="mt-4 text-[13px] text-over">
            The project is ready, but no device token was made: {tokenError}
          </p>
        )}
        <ConnectSteps project={project} created={device} tool={tool} />
        <div className="mt-10 flex flex-wrap gap-2 border-t border-rule pt-6">
          <Link to={`/projects/${project.id}`} className="inline-flex h-9 items-center rounded-[8px] bg-ink px-4 text-[13.5px] text-paper">
            Open the project
          </Link>
          <Link to={`/projects/${project.id}/settings`} className="inline-flex h-9 items-center rounded-[8px] px-4 text-[13.5px] text-muted hover:text-ink">
            Project settings
          </Link>
        </div>
      </Shell>
    )
  }

  return (
    <Shell>
      <Link to="/" className="inline-flex items-center gap-1 text-[13px] text-muted hover:text-ink">
        <ArrowLeft size={14} aria-hidden="true" /> Projects
      </Link>
      <h1 className="display mt-4 text-[24px] font-normal text-ink">New project</h1>
      <p className="mt-1.5 text-[14px] text-muted">
        Set the basics, then connect a model. The estimate starts at the first snapshot and follows every change.
      </p>

      <form
        className="mt-8 grid gap-5 border-t border-rule pt-6 sm:grid-cols-2"
        onSubmit={(e) => {
          e.preventDefault()
          if (!canSubmit) return
          setTokenError(null)
          createProject.mutate(
            {
              project: {
                name: name.trim(),
                buildingType,
                locationFactorId: locationId,
                costLibraryId: libraryId,
                budget: typeof parsedBudget === 'number' ? parsedBudget : null,
              },
              stage,
            },
            {
              onSuccess: (p) => {
                if (!roleAtLeast(role, 'architect')) {
                  setProject(p)
                  setTokenError('device tokens are made by architects and owners.')
                  return
                }
                createDevice.mutate(
                  { name: `${tool} · ${p.name}`, projectId: p.id },
                  {
                    onSuccess: (d) => {
                      setDevice(d)
                      setProject(p)
                    },
                    onError: (err) => {
                      setTokenError(errorText(err))
                      setProject(p)
                    },
                  },
                )
              },
            },
          )
        }}
      >
        <div className="sm:col-span-2">
          <label htmlFor={ids.name} className={labelCls}>
            Project name
          </label>
          <input id={ids.name} className="field" value={name} onChange={(e) => setName(e.target.value)} placeholder="e.g. Lakeside Library" required />
        </div>
        <div>
          <label htmlFor={ids.type} className={labelCls}>
            Building type
          </label>
          <select id={ids.type} className="field" value={buildingType} onChange={(e) => setBuildingType(e.target.value)}>
            {BUILDING_TYPES.map((t) => (
              <option key={t}>{t}</option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor={ids.stage} className={labelCls}>
            Design stage
          </label>
          <select id={ids.stage} className="field" value={stage} onChange={(e) => setStage(e.target.value as DesignStage)}>
            {STAGES.map((s) => (
              <option key={s} value={s}>
                {formatStage(s)}
              </option>
            ))}
          </select>
          <p className={hintCls}>Sets the accuracy range shown with the total.</p>
        </div>
        <div>
          <label htmlFor={ids.location} className={labelCls}>
            Location
          </label>
          <LocationSelect id={ids.location} value={locationId} onChange={setLocationId} factors={locations.data} />
          <p className={hintCls}>
            {(() => {
              const picked = locations.data?.find((l) => l.id === locationId)
              return picked ? locationHint(picked) : 'The location factor scales every rate.'
            })()}
          </p>
        </div>
        <div>
          <label htmlFor={ids.library} className={labelCls}>
            Cost library
          </label>
          <select id={ids.library} className="field" value={libraryId} onChange={(e) => setLibraryId(e.target.value)} disabled={!libraries.data}>
            {libraries.data?.map((l) => (
              <option key={l.id} value={l.id}>
                {l.name}
                {l.isSample ? ' (sample)' : ''}
              </option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor={ids.budget} className={labelCls}>
            Budget <span className="font-normal text-muted">(optional)</span>
          </label>
          <input
            id={ids.budget}
            className="field num"
            inputMode="decimal"
            value={budget}
            onChange={(e) => setBudget(e.target.value)}
            placeholder="e.g. 8,500,000"
            aria-invalid={parsedBudget === 'invalid'}
          />
          {parsedBudget === 'invalid' && <p className="mt-1.5 text-[12px] text-over">Enter a dollar amount, like 8,500,000.</p>}
        </div>
        <div>
          <label htmlFor={ids.tool} className={labelCls}>
            Modelling in
          </label>
          <select id={ids.tool} className="field" value={tool} onChange={(e) => setTool(e.target.value as Tool)}>
            <option>Rhino</option>
            <option>Revit</option>
          </select>
          <p className={hintCls}>Makes a device token for this project and shows the connect steps.</p>
        </div>

        <div className="flex items-center gap-3 sm:col-span-2">
          <Button type="submit" variant="primary" disabled={!canSubmit || createDevice.isPending}>
            {(createProject.isPending || createDevice.isPending) && <SpinnerIcon size={13} />}
            Create project
          </Button>
          {createProject.error && (
            <p role="alert" className="text-[12.5px] text-over">
              {errorText(createProject.error)}
            </p>
          )}
        </div>
      </form>
    </Shell>
  )
}
