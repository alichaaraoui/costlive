// M11 sharing with the contractor (spec 04 §10, contracts §8): share links, the shared session,
// comments, rate proposals and the project rate overrides an accepted proposal creates.
import { useEffect } from 'react'
import { useMutation, useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query'
import type {
  CreateComment,
  CreateRateProposal,
  CreateShareLink,
  DecideProposal,
  RateOverrideDto,
  ShareLinkCreated,
  ShareLinkDto,
  ShareSession,
} from '../types/api'
import { HubNames, type ProjectCommentDto, type RateProposalDto } from '../types/contracts'
import { getLiveConnection } from '../live/connection'
import { api } from './client'

const enc = encodeURIComponent

export const sharingKeys = {
  shareLinks: (projectId: string) => ['projects', projectId, 'share-links'] as const,
  comments: (projectId: string) => ['projects', projectId, 'comments'] as const,
  proposals: (projectId: string) => ['projects', projectId, 'rate-proposals'] as const,
  overrides: (projectId: string) => ['projects', projectId, 'rate-overrides'] as const,
  shareSession: (token: string) => ['share-session', token] as const,
}

const base = (projectId: string) => `/api/projects/${enc(projectId)}`

// Share links (architect+) ----------------------------------------------------------------------

export function useShareLinks(projectId: string, enabled = true) {
  return useQuery({
    queryKey: sharingKeys.shareLinks(projectId),
    queryFn: ({ signal }) => api.get<ShareLinkDto[]>(`${base(projectId)}/share-links`, signal),
    enabled,
  })
}

export function useCreateShareLink(projectId: string) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: CreateShareLink) => api.post<ShareLinkCreated>(`${base(projectId)}/share-links`, body),
    onSuccess: () => void qc.invalidateQueries({ queryKey: sharingKeys.shareLinks(projectId) }),
  })
}

export function useRevokeShareLink(projectId: string) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (linkId: string) => api.delete(`${base(projectId)}/share-links/${enc(linkId)}`),
    onSuccess: () => void qc.invalidateQueries({ queryKey: sharingKeys.shareLinks(projectId) }),
  })
}

/** GET /api/share/session with the share token as bearer. */
export function useShareSession(token: string) {
  return useQuery({
    queryKey: sharingKeys.shareSession(token),
    queryFn: ({ signal }) => api.get<ShareSession>('/api/share/session', signal),
    retry: false,
    staleTime: 5 * 60_000,
  })
}

// Comments and proposals ------------------------------------------------------------------------

export function useComments(projectId: string, enabled = true) {
  return useQuery({
    queryKey: sharingKeys.comments(projectId),
    queryFn: ({ signal }) => api.get<ProjectCommentDto[]>(`${base(projectId)}/comments`, signal),
    enabled: enabled && !!projectId,
  })
}

export function useAddComment(projectId: string) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: CreateComment) => api.post<ProjectCommentDto>(`${base(projectId)}/comments`, body),
    onSuccess: (c) => mergeComment(qc, c),
  })
}

export function useRateProposals(projectId: string, enabled = true) {
  return useQuery({
    queryKey: sharingKeys.proposals(projectId),
    queryFn: ({ signal }) => api.get<RateProposalDto[]>(`${base(projectId)}/rate-proposals`, signal),
    enabled: enabled && !!projectId,
  })
}

export function useProposeRate(projectId: string) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: CreateRateProposal) => api.post<RateProposalDto>(`${base(projectId)}/rate-proposals`, body),
    onSuccess: (p) => mergeProposal(qc, p),
  })
}

export function useDecideProposal(projectId: string) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({ id, decision, note }: { id: string; decision: 'accept' | 'reject' } & DecideProposal) =>
      api.post<RateProposalDto>(`${base(projectId)}/rate-proposals/${enc(id)}/${decision}`, { note: note || null }),
    onSuccess: (p) => mergeProposal(qc, p),
  })
}

export function useRateOverrides(projectId: string, enabled = true) {
  return useQuery({
    queryKey: sharingKeys.overrides(projectId),
    queryFn: ({ signal }) => api.get<RateOverrideDto[]>(`${base(projectId)}/rate-overrides`, signal),
    enabled,
  })
}

export function useRemoveOverride(projectId: string) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (code: string) => api.delete(`${base(projectId)}/rate-overrides/${enc(code)}`),
    onSuccess: () => void qc.invalidateQueries({ queryKey: sharingKeys.overrides(projectId) }),
  })
}

// Cache merging (REST responses and hub events share it) -----------------------------------------

export function mergeComment(qc: QueryClient, c: ProjectCommentDto) {
  qc.setQueryData<ProjectCommentDto[]>(sharingKeys.comments(c.projectId), (list) =>
    list ? (list.some((x) => x.id === c.id) ? list : [...list, c]) : list,
  )
}

export function mergeProposal(qc: QueryClient, p: RateProposalDto) {
  qc.setQueryData<RateProposalDto[]>(sharingKeys.proposals(p.projectId), (list) =>
    list ? (list.some((x) => x.id === p.id) ? list.map((x) => (x.id === p.id ? p : x)) : [p, ...list]) : list,
  )
  if (p.status === 'accepted') void qc.invalidateQueries({ queryKey: sharingKeys.overrides(p.projectId) })
}

/** CommentAdded / RateProposalUpdated (contracts §8) patch the caches for the watched project. */
export function useSharingEvents(projectId: string | null | undefined) {
  const qc = useQueryClient()
  useEffect(() => {
    if (!projectId) return
    const hub = getLiveConnection().hub
    const id = projectId.toLowerCase()
    const onComment = (c: ProjectCommentDto) => {
      if (c.projectId.toLowerCase() === id) mergeComment(qc, { ...c, projectId })
    }
    const onProposal = (p: RateProposalDto) => {
      if (p.projectId.toLowerCase() === id) mergeProposal(qc, { ...p, projectId })
    }
    hub.on(HubNames.CommentAdded, onComment as (...args: never[]) => void)
    hub.on(HubNames.RateProposalUpdated, onProposal as (...args: never[]) => void)
    return () => {
      hub.off(HubNames.CommentAdded, onComment as (...args: never[]) => void)
      hub.off(HubNames.RateProposalUpdated, onProposal as (...args: never[]) => void)
    }
  }, [projectId, qc])
}

/** Remembered contractor name for comments and proposals on share links. */
const GUEST_NAME_KEY = 'costlive.guestName'
export function storedGuestName(): string {
  try {
    return localStorage.getItem(GUEST_NAME_KEY) ?? ''
  } catch {
    return ''
  }
}
export function rememberGuestName(name: string) {
  try {
    if (name.trim()) localStorage.setItem(GUEST_NAME_KEY, name.trim())
  } catch {
    // ignore
  }
}
