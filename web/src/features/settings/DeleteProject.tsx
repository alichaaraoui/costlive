import { useId, useState } from 'react'
import { useNavigate } from 'react-router'
import { roleAtLeast, useMyRole } from '../../api/account'
import { useDeleteProject } from '../../api/queries'
import { Button } from '../../components/Button'
import { Group, errorText, hintCls, labelCls } from './parts'

/**
 * Owner only: delete the project after typing its name. Everything under it goes (model, changes,
 * milestones, comments, share links, connector tokens scoped to it); the audit entry stays.
 */
export function DeleteProject({ projectId, projectName }: { projectId: string; projectName: string }) {
  const isOwner = roleAtLeast(useMyRole(), 'owner')
  const navigate = useNavigate()
  const remove = useDeleteProject(projectId)
  const [open, setOpen] = useState(false)
  const [typed, setTyped] = useState('')
  const inputId = useId()

  if (!isOwner) return null
  const matches = typed.trim() === projectName.trim()

  return (
    <Group
      title="Delete project"
      description="Removes the estimate, its change history, milestones, comments and share links. Connected add-ins stop syncing. This can't be undone."
    >
      {!open ? (
        <Button onClick={() => setOpen(true)}>Delete project…</Button>
      ) : (
        <form
          onSubmit={(e) => {
            e.preventDefault()
            if (!matches || remove.isPending) return
            remove.mutate(undefined, { onSuccess: () => void navigate('/', { replace: true }) })
          }}
        >
          <label htmlFor={inputId} className={labelCls}>
            Type <span className="font-semibold text-ink">{projectName}</span> to confirm
          </label>
          <input id={inputId} value={typed} onChange={(e) => setTyped(e.target.value)} autoComplete="off" autoFocus className="field" />
          <p className={hintCls}>Only owners can delete a project.</p>
          {remove.isError && (
            <p role="alert" className="mt-2 text-[12.5px] text-over">
              {errorText(remove.error)}
            </p>
          )}
          <div className="mt-4 flex gap-2">
            <Button type="submit" variant="primary" disabled={!matches || remove.isPending}>
              {remove.isPending ? 'Deleting…' : 'Delete permanently'}
            </Button>
            <Button
              variant="ghost"
              onClick={() => {
                setOpen(false)
                setTyped('')
                remove.reset()
              }}
            >
              Cancel
            </Button>
          </div>
        </form>
      )}
    </Group>
  )
}
