// Endpoints the dashboard is ready for but the API does not serve yet (M10–M11).
// Every call lives here so wiring the backend is a matter of matching these paths.
// The screens treat 404 / 405 / 501 (and "can't reach") as "not available yet" and show a
// designed placeholder instead of an error. Demo mode answers them from fixtures.
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import type {
  BenchmarkDto,
  CreateMilestone,
  ExportFormat,
  LibraryVersionDto,
  MemberDto,
  MemberRole,
  MilestoneComparison,
  MilestoneDto,
  RateImportPreview,
  ShareLinkDto,
} from '../types/api'
import { api, ApiError } from './client'

const enc = encodeURIComponent

/** True when the error means the endpoint is not built yet (rather than a real failure). */
export function isNotAvailable(error: unknown): boolean {
  return error instanceof ApiError && [0, 404, 405, 501].includes(error.status)
}

const pendingKeys = {
  libraryVersions: (libraryId: string) => ['cost-libraries', libraryId, 'versions'] as const,
  milestones: (projectId: string) => ['projects', projectId, 'milestones'] as const,
  members: (projectId: string) => ['projects', projectId, 'members'] as const,
  shareLinks: (projectId: string) => ['projects', projectId, 'share-links'] as const,
  benchmark: (buildingType: string) => ['benchmarks', buildingType] as const,
}

const pendingQuery = { retry: false, staleTime: 60_000 } as const

// M10 · versioned cost libraries --------------------------------------------------------------

/** GET /api/cost-libraries/{libraryId}/versions */
export function fetchLibraryVersions(libraryId: string, signal?: AbortSignal) {
  return api.get<LibraryVersionDto[]>(`/api/cost-libraries/${enc(libraryId)}/versions`, signal)
}

/** POST /api/cost-libraries/{libraryId}/imports (multipart in the real API; the file name here). */
export function previewRateImport(libraryId: string, fileName: string) {
  return api.post<RateImportPreview>(`/api/cost-libraries/${enc(libraryId)}/imports`, { fileName })
}

/** POST /api/cost-libraries/{libraryId}/imports/{importId}/commit → the new version. */
export function commitRateImport(libraryId: string, importId: string) {
  return api.post<LibraryVersionDto>(`/api/cost-libraries/${enc(libraryId)}/imports/${enc(importId)}/commit`, {})
}

export function useLibraryVersions(libraryId: string | undefined) {
  return useQuery({
    queryKey: pendingKeys.libraryVersions(libraryId ?? ''),
    queryFn: ({ signal }) => fetchLibraryVersions(libraryId ?? '', signal),
    enabled: !!libraryId,
    ...pendingQuery,
  })
}

// M10 · milestones, export, benchmarks --------------------------------------------------------

/** GET /api/projects/{projectId}/milestones */
export function fetchMilestones(projectId: string, signal?: AbortSignal) {
  return api.get<MilestoneDto[]>(`/api/projects/${enc(projectId)}/milestones`, signal)
}

/** POST /api/projects/{projectId}/milestones: freeze the current revision. */
export function createMilestone(projectId: string, body: CreateMilestone) {
  return api.post<MilestoneDto>(`/api/projects/${enc(projectId)}/milestones`, body)
}

/** GET /api/projects/{projectId}/milestones/compare?a={id}&b={id} */
export function compareMilestones(projectId: string, a: string, b: string, signal?: AbortSignal) {
  return api.get<MilestoneComparison>(
    `/api/projects/${enc(projectId)}/milestones/compare?a=${enc(a)}&b=${enc(b)}`,
    signal,
  )
}

/** GET /api/projects/{projectId}/export?format=pdf|xlsx: a file download. */
export function exportEstimateUrl(projectId: string, format: ExportFormat) {
  return `/api/projects/${enc(projectId)}/export?format=${format}`
}

/** GET /api/benchmarks?buildingType=… (SAMPLE $/SF ranges). */
export function fetchBenchmark(buildingType: string, signal?: AbortSignal) {
  return api.get<BenchmarkDto>(`/api/benchmarks?buildingType=${enc(buildingType)}`, signal)
}

export function useMilestones(projectId: string) {
  return useQuery({
    queryKey: pendingKeys.milestones(projectId),
    queryFn: ({ signal }) => fetchMilestones(projectId, signal),
    ...pendingQuery,
  })
}

export function useCreateMilestone(projectId: string) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: CreateMilestone) => createMilestone(projectId, body),
    onSuccess: () => void qc.invalidateQueries({ queryKey: pendingKeys.milestones(projectId) }),
  })
}

export function useMilestoneComparison(projectId: string, a: string | null, b: string | null) {
  return useQuery({
    queryKey: [...pendingKeys.milestones(projectId), 'compare', a, b],
    queryFn: ({ signal }) => compareMilestones(projectId, a!, b!, signal),
    enabled: !!a && !!b && a !== b,
    ...pendingQuery,
  })
}

export function useBenchmark(buildingType: string | null | undefined) {
  return useQuery({
    queryKey: pendingKeys.benchmark(buildingType ?? ''),
    queryFn: ({ signal }) => fetchBenchmark(buildingType ?? '', signal),
    enabled: !!buildingType,
    ...pendingQuery,
    staleTime: 10 * 60_000,
  })
}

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
