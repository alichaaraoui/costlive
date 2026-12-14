import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import type {
  CostItemDto,
  CostLibraryDto,
  CreateProject,
  CreateMappingRule,
  LocationFactorDto,
  MappingRuleDto,
  MarkupDto,
  ProjectDetail,
  ProjectSummary,
  TimelinePoint,
  UpdateProject,
} from '../types/api'
import type { EstimateDto, SystemComparisonDto } from '../types/contracts'
import { api } from './client'

export const queryKeys = {
  projects: ['projects'] as const,
  project: (id: string) => ['projects', id] as const,
  estimate: (id: string) => ['projects', id, 'estimate'] as const,
  timeline: (id: string) => ['projects', id, 'timeline'] as const,
  markups: (id: string) => ['projects', id, 'markups'] as const,
  systems: (id: string, revision: number) => ['projects', id, 'systems', revision] as const,
  locationFactors: ['location-factors'] as const,
  costLibraries: ['cost-libraries'] as const,
  costItems: (libraryId: string, search: string) => ['cost-libraries', libraryId, 'items', search] as const,
}

const enc = encodeURIComponent

export function useProjects() {
  return useQuery({
    queryKey: queryKeys.projects,
    queryFn: ({ signal }) => api.get<ProjectSummary[]>('/api/projects', signal),
  })
}

export function useProject(id: string) {
  return useQuery({
    queryKey: queryKeys.project(id),
    queryFn: ({ signal }) => api.get<ProjectDetail>(`/api/projects/${enc(id)}`, signal),
  })
}

export const TIMELINE_LIMIT = 200

export function useTimeline(id: string, enabled = true) {
  return useQuery({
    queryKey: queryKeys.timeline(id),
    queryFn: ({ signal }) => api.get<TimelinePoint[]>(`/api/projects/${enc(id)}/timeline?limit=${TIMELINE_LIMIT}`, signal),
    enabled,
    staleTime: Infinity, // live-appended by useLiveEstimate
  })
}

/** Spec 02 §18. Keyed by estimate revision, so it refetches when the model changes. */
export function useSystems(id: string, revision: number) {
  return useQuery({
    queryKey: queryKeys.systems(id, revision),
    queryFn: ({ signal }) => api.get<SystemComparisonDto>(`/api/projects/${enc(id)}/systems`, signal),
    placeholderData: (previous) => previous,
  })
}

export function useMarkups(id: string, enabled = true) {
  return useQuery({
    queryKey: queryKeys.markups(id),
    queryFn: ({ signal }) => api.get<MarkupDto[]>(`/api/projects/${enc(id)}/markups`, signal),
    enabled,
  })
}

export function useCostLibraries(enabled = true) {
  return useQuery({
    queryKey: queryKeys.costLibraries,
    queryFn: ({ signal }) => api.get<CostLibraryDto[]>('/api/cost-libraries', signal),
    enabled,
    staleTime: 10 * 60_000,
  })
}

/** POST /api/projects, then PATCH the stage when it is not the server default (spec 04 §3). */
export function useCreateProject() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: async ({ project, stage }: { project: CreateProject; stage?: UpdateProject['designStage'] }) => {
      const created = await api.post<ProjectDetail>('/api/projects', project)
      if (!stage || stage === created.designStage) return created
      return api.patch<ProjectDetail>(`/api/projects/${enc(created.id)}`, { designStage: stage } satisfies UpdateProject)
    },
    onSuccess: () => void qc.invalidateQueries({ queryKey: queryKeys.projects }),
  })
}

export function useLocationFactors(enabled = true) {
  return useQuery({
    queryKey: queryKeys.locationFactors,
    queryFn: ({ signal }) => api.get<LocationFactorDto[]>('/api/location-factors', signal),
    enabled,
    staleTime: 10 * 60_000,
  })
}

/** Items of one library version (M10); the library's latest when `versionId` is missing. */
export function useCostItems(libraryId: string | undefined, search: string, versionId?: string | null) {
  return useQuery({
    queryKey: [...queryKeys.costItems(libraryId ?? '', search), versionId ?? 'latest'],
    queryFn: ({ signal }) =>
      api.get<CostItemDto[]>(
        `/api/cost-libraries/${enc(libraryId ?? '')}/items?search=${enc(search)}${versionId ? `&versionId=${enc(versionId)}` : ''}`,
        signal,
      ),
    enabled: !!libraryId,
    staleTime: 60_000,
    placeholderData: (prev) => prev,
  })
}

/** REST fallback for the estimate when the hub can't connect. */
export function fetchEstimate(id: string, signal?: AbortSignal) {
  return api.get<EstimateDto>(`/api/projects/${enc(id)}/estimate`, signal)
}

export function useUpdateProject(id: string) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: UpdateProject) => api.patch<ProjectDetail>(`/api/projects/${enc(id)}`, body),
    onSuccess: (detail) => {
      qc.setQueryData(queryKeys.project(id), detail)
      void qc.invalidateQueries({ queryKey: queryKeys.projects, exact: true })
    },
  })
}

/** Owner only. Removes the project and everything under it; the caller navigates away on success. */
export function useDeleteProject(id: string) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: () => api.delete(`/api/projects/${enc(id)}`),
    onSuccess: () => {
      qc.removeQueries({ queryKey: queryKeys.project(id) })
      void qc.invalidateQueries({ queryKey: queryKeys.projects, exact: true })
    },
  })
}

export function useSaveMarkups(id: string) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: MarkupDto[]) => api.put<MarkupDto[]>(`/api/projects/${enc(id)}/markups`, body),
    onSuccess: (markups) => qc.setQueryData(queryKeys.markups(id), markups),
  })
}

export function useCreateMappingRule(id: string) {
  return useMutation({
    mutationFn: (body: CreateMappingRule) => api.post<MappingRuleDto>(`/api/projects/${enc(id)}/mapping-rules`, body),
  })
}
