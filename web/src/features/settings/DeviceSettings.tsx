import { useId, useState } from 'react'
import { MonitorSmartphone } from 'lucide-react'
import type { DeviceTokenCreated } from '../../types/api'
import { roleAtLeast, useCreateDevice, useDevices, useMyRole, useRevokeDevice } from '../../api/account'
import { formatDate, formatRelativeTime } from '../../lib/format'
import { Button } from '../../components/Button'
import { SpinnerIcon } from '../../components/Icons'
import { ErrorState } from '../../components/EmptyState'
import { Skeleton } from '../../components/Skeleton'
import { errorText, Group, hintCls, labelCls, OnceValue, StateTag } from './parts'

/** Settings → Devices: connector tokens for Revit (spec 04 §6.5, spec 06 §8). Architects and owners. */
export function DeviceSettings({ projectId, projectName }: { projectId: string; projectName: string }) {
  const role = useMyRole()
  const canManage = roleAtLeast(role, 'architect')
  const devices = useDevices(canManage)
  const create = useCreateDevice()
  const revoke = useRevokeDevice()
  const ids = { name: useId(), scope: useId() }
  const [name, setName] = useState('')
  const [scope, setScope] = useState<'firm' | 'project'>('project')
  const [created, setCreated] = useState<DeviceTokenCreated | null>(null)

  if (!canManage) {
    return (
      <Group title="Connector devices" description="Tokens that let a Revit connector stream a model to CostLive.">
        <p className="text-[13px] text-muted">Architects and owners manage connector tokens.</p>
      </Group>
    )
  }

  return (
    <>
      <Group
        title="New device token"
        description="Each computer running the Revit connector gets its own token. Paste it into the connector once; revoke it here if the machine is lost."
      >
        <form
          onSubmit={(e) => {
            e.preventDefault()
            if (!name.trim()) return
            setCreated(null)
            create.mutate(
              { name: name.trim(), projectId: scope === 'project' ? projectId : null },
              {
                onSuccess: (r) => {
                  setCreated(r)
                  setName('')
                },
              },
            )
          }}
        >
          <div className="flex flex-wrap items-end gap-2">
            <div className="min-w-[200px] flex-1">
              <label htmlFor={ids.name} className={labelCls}>
                Device name
              </label>
              <input id={ids.name} value={name} onChange={(e) => setName(e.target.value)} placeholder="e.g. Ali’s workstation" className="field" />
            </div>
            <div>
              <label htmlFor={ids.scope} className={labelCls}>
                Can connect to
              </label>
              <select id={ids.scope} value={scope} onChange={(e) => setScope(e.target.value as 'firm' | 'project')} className="field w-[200px]">
                <option value="project">Only {projectName}</option>
                <option value="firm">Any project in the firm</option>
              </select>
            </div>
            <Button type="submit" variant="secondary" disabled={create.isPending || !name.trim()}>
              {create.isPending ? <SpinnerIcon size={13} /> : <MonitorSmartphone size={13} aria-hidden="true" />}
              Create token
            </Button>
          </div>
          {create.error && (
            <p role="alert" className="mt-2 text-[12.5px] text-over">
              {errorText(create.error)}
            </p>
          )}
        </form>
        {created && (
          <div className="mt-4">
            <OnceValue
              label={`Token for ${created.device.name}`}
              value={created.token}
              note={
                <>
                  Shown once. In Revit open CostLive → Connect and paste it as the device token (it is saved to{' '}
                  <span className="mono">%AppData%\CostLive\connector.json</span>). CostLive keeps only a hash.
                </>
              }
            />
          </div>
        )}
      </Group>

      <Group title="Devices" description="Last used updates when the connector connects. Revoking disconnects it at its next connection.">
        {devices.isError ? (
          <ErrorState compact title="Couldn’t load devices" message={errorText(devices.error)} onRetry={() => void devices.refetch()} />
        ) : !devices.data ? (
          <Skeleton className="h-24 w-full" />
        ) : devices.data.length === 0 ? (
          <p className="text-[13px] text-muted">No device tokens yet.</p>
        ) : (
          <ul className="divide-y divide-rule rounded-[8px] border border-rule" aria-label="Device tokens">
            {devices.data.map((d) => (
              <li key={d.id} className="flex flex-wrap items-center gap-x-3 gap-y-1 px-4 py-2.5">
                <span className="min-w-0 flex-1">
                  <span className="flex items-center gap-2">
                    <span className="truncate text-[13px] text-ink">{d.name}</span>
                    {d.revokedAt ? <StateTag tone="off">Revoked</StateTag> : <StateTag tone="ok">Active</StateTag>}
                  </span>
                  <span className="block text-[11.5px] text-muted">
                    <span className="mono">{d.prefix}…</span> · {d.projectName ?? 'Any project'} · created {formatDate(d.createdAt)}
                    {d.lastUsedAt ? ` · last used ${formatRelativeTime(d.lastUsedAt)}` : ' · never used'}
                  </span>
                </span>
                {!d.revokedAt && (
                  <Button size="sm" variant="ghost" disabled={revoke.isPending} onClick={() => revoke.mutate(d.id)} aria-label={`Revoke ${d.name}`}>
                    Revoke
                  </Button>
                )}
              </li>
            ))}
          </ul>
        )}
        <p className={hintCls}>Signed-in architects can also connect with their own account; tokens are for unattended machines and shared workstations.</p>
      </Group>
    </>
  )
}
