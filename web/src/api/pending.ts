// Endpoints the dashboard is ready for but the API does not serve yet (M11).
// Every call lives here so wiring the backend is a matter of matching these paths.
// The screens treat 404 / 405 / 501 (and "can't reach") as "not available yet" and show a
// designed placeholder instead of an error. Demo mode answers them from fixtures.
// M10 (rates and reporting) moved to ./reporting.ts when the API shipped it.
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import type { MemberDto, MemberRole, ShareLinkDto } from '../types/api'
import { api, ApiError } from './client'

const enc = encodeURIComponent

/** True when the error means the endpoint is not built yet (rather than a real failure). */
export function isNotAvailable(error: unknown): boolean {
  return error instanceof ApiError && [0, 404, 405, 501].includes(error.status)
}

const pendingKeys = {
  members: (projectId: string) => ['projects', projectId, 'members'] as const,
  shareLinks: (projectId: string) => ['projects', projectId, 'share-links'] as const,
}

const pendingQuery = { retry: false, staleTime: 60_000 } as const

// M11 · members and share links ---------------------------------------------------------------

/** GET /api/projects/{projectId}/members */
export function fetchMembers(projectId: string, signal?: AbortSignal) {
  return api.get<MemberDto[]>(`/api/projects/${enc(projectId)}/members`, signal)
}

/** POST /api/projects/{projectId}/members: invite by email. */
export function inviteMember(projectId: string, body: { email: string; role: MemberRole }) {
  return api.post<MemberDto>(`/api/projects/${enc(projectId)}/members`, body)
}

/** GET /api/projects/{projectId}/share-links */
export function fetchShareLinks(projectId: string, signal?: AbortSignal) {
  return api.get<ShareLinkDto[]>(`/api/projects/${enc(projectId)}/share-links`, signal)
}

/** POST /api/projects/{projectId}/share-links: GC review link (UC8). */
export function createShareLink(projectId: string, body: { label: string; role: MemberRole }) {
  return api.post<ShareLinkDto>(`/api/projects/${enc(projectId)}/share-links`, body)
}

export function useMembers(projectId: string) {
  return useQuery({
    queryKey: pendingKeys.members(projectId),
    queryFn: ({ signal }) => fetchMembers(projectId, signal),
    ...pendingQuery,
  })
}

export function useShareLinks(projectId: string) {
  return useQuery({
    queryKey: pendingKeys.shareLinks(projectId),
    queryFn: ({ signal }) => fetchShareLinks(projectId, signal),
    ...pendingQuery,
  })
}

export function useCreateShareLink(projectId: string) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: { label: string; role: MemberRole }) => createShareLink(projectId, body),
    onSuccess: () => void qc.invalidateQueries({ queryKey: pendingKeys.shareLinks(projectId) }),
  })
}
