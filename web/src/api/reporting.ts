// M10 · rates and reporting (spec 04 §7–9): library versions, rate import, milestones, exports,
// benchmarks. Same paths as src/CostLive.Api/Features/Reporting; demo mode answers them from
// web/src/demo.
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import type {
  CreateMilestone,
  ExportFormat,
  ImportMode,
  LibraryVersionDto,
  MilestoneComparison,
  MilestoneDto,
  ProjectBenchmarkDto,
  ProjectDetail,
  RateImportPreview,
} from '../types/api'
import { api, saveFile } from './client'
import { queryKeys } from './queries'

const enc = encodeURIComponent

export const reportingKeys = {
  libraryVersions: (projectId: string) => ['projects', projectId, 'library-versions'] as const,
  milestones: (projectId: string) => ['projects', projectId, 'milestones'] as const,
  benchmark: (projectId: string) => ['projects', projectId, 'benchmark'] as const,
}

// Versioned cost libraries ---------------------------------------------------------------------

/** GET /api/projects/{id}/library-versions: the project's library family, current library first. */
export function fetchLibraryVersions(projectId: string, signal?: AbortSignal) {
  return api.get<LibraryVersionDto[]>(`/api/projects/${enc(projectId)}/library-versions`, signal)
}

/** PUT /api/projects/{id}/library-version: pin (upgrade to) a version; the estimate re-prices. */
export function pinLibraryVersion(projectId: string, versionId: string) {
  return api.put<ProjectDetail>(`/api/projects/${enc(projectId)}/library-version`, { versionId })
}

export function useLibraryVersions(projectId: string) {
  return useQuery({
    queryKey: reportingKeys.libraryVersions(projectId),
    queryFn: ({ signal }) => fetchLibraryVersions(projectId, signal),
  })
}

export function usePinLibraryVersion(projectId: string) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (versionId: string) => pinLibraryVersion(projectId, versionId),
    onSuccess: (detail) => {
      qc.setQueryData(queryKeys.project(projectId), detail)
      void qc.invalidateQueries({ queryKey: reportingKeys.libraryVersions(projectId) })
      void qc.invalidateQueries({ queryKey: ['cost-libraries'] })
    },
  })
}

// Rate import (UC7) ----------------------------------------------------------------------------

export interface RateImportRequest {
  file: File
  mode: ImportMode
  /** yyyy-mm-dd */
  costIndexDate: string
}

/** POST /api/cost-libraries/{libraryId}/imports (multipart): parse and diff, nothing applied. */
export function previewRateImport(libraryId: string, req: RateImportRequest) {
  const form = new FormData()
  form.append('file', req.file, req.file.name)
  form.append('mode', req.mode)
  form.append('costIndexDate', req.costIndexDate)
  return api.upload<RateImportPreview>(`/api/cost-libraries/${enc(libraryId)}/imports`, form)
}

/** POST /api/cost-libraries/{libraryId}/imports/{importId}/commit → the new version. */
export function commitRateImport(libraryId: string, importId: string) {
  return api.post<LibraryVersionDto>(`/api/cost-libraries/${enc(libraryId)}/imports/${enc(importId)}/commit`, {})
}

/** GET /api/cost-libraries/{libraryId}/import-template: the library as an editable .xlsx. */
export async function downloadRateTemplate(libraryId: string) {
  saveFile(await api.download(`/api/cost-libraries/${enc(libraryId)}/import-template`))
}

export function usePreviewRateImport(libraryId: string | undefined) {
  return useMutation({ mutationFn: (req: RateImportRequest) => previewRateImport(libraryId ?? '', req) })
}

export function useCommitRateImport(projectId: string, libraryId: string | undefined) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (importId: string) => commitRateImport(libraryId ?? '', importId),
    onSuccess: () => void qc.invalidateQueries({ queryKey: reportingKeys.libraryVersions(projectId) }),
  })
}

// Milestones -----------------------------------------------------------------------------------

/** Compare key for the live estimate. */
export const CURRENT = 'current'

/** GET /api/projects/{id}/milestones, newest first. */
export function fetchMilestones(projectId: string, signal?: AbortSignal) {
  return api.get<MilestoneDto[]>(`/api/projects/${enc(projectId)}/milestones`, signal)
}

/** POST /api/projects/{id}/milestones: freeze the current estimate. */
export function createMilestone(projectId: string, body: CreateMilestone) {
  return api.post<MilestoneDto>(`/api/projects/${enc(projectId)}/milestones`, body)
}

/** GET /api/projects/{id}/milestones/compare?a=&b= (milestone ids or `current`), B − A. */
export function compareMilestones(projectId: string, a: string, b: string, signal?: AbortSignal) {
  return api.get<MilestoneComparison>(`/api/projects/${enc(projectId)}/milestones/compare?a=${enc(a)}&b=${enc(b)}`, signal)
}

export function useMilestones(projectId: string) {
  return useQuery({
    queryKey: reportingKeys.milestones(projectId),
    queryFn: ({ signal }) => fetchMilestones(projectId, signal),
  })
}

export function useCreateMilestone(projectId: string) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: CreateMilestone) => createMilestone(projectId, body),
    onSuccess: () => void qc.invalidateQueries({ queryKey: reportingKeys.milestones(projectId) }),
  })
}

/** Comparing against the live estimate refetches when the revision moves. */
export function useMilestoneComparison(projectId: string, a: string | null, b: string | null, revision: number) {
  const live = a === CURRENT || b === CURRENT
  return useQuery({
    queryKey: [...reportingKeys.milestones(projectId), 'compare', a, b, live ? revision : 0],
    queryFn: ({ signal }) => compareMilestones(projectId, a!, b!, signal),
    enabled: !!a && !!b && a !== b,
    placeholderData: (prev) => prev,
  })
}

// Export (UC9) ---------------------------------------------------------------------------------

/** GET /api/projects/{id}/export?format=pdf|xlsx[&milestone=]: a file download. */
export function exportEstimatePath(projectId: string, format: ExportFormat, milestoneId?: string | null) {
  return `/api/projects/${enc(projectId)}/export?format=${format}${milestoneId ? `&milestone=${enc(milestoneId)}` : ''}`
}

export async function downloadExport(projectId: string, format: ExportFormat, milestoneId?: string | null) {
  saveFile(await api.download(exportEstimatePath(projectId, format, milestoneId)))
}

export function useExport(projectId: string) {
  return useMutation({
    mutationFn: ({ format, milestoneId }: { format: ExportFormat; milestoneId?: string | null }) =>
      downloadExport(projectId, format, milestoneId),
  })
}

// Benchmarks -----------------------------------------------------------------------------------

/** GET /api/projects/{id}/benchmark: SAMPLE $/SF range for the building type × location. 404 = none. */
export function fetchBenchmark(projectId: string, signal?: AbortSignal) {
  return api.get<ProjectBenchmarkDto>(`/api/projects/${enc(projectId)}/benchmark`, signal)
}

export function useBenchmark(projectId: string, buildingType: string | null | undefined) {
  return useQuery({
    queryKey: [...reportingKeys.benchmark(projectId), buildingType ?? ''],
    queryFn: ({ signal }) => fetchBenchmark(projectId, signal),
    enabled: !!buildingType,
    retry: false,
    staleTime: 10 * 60_000,
  })
}
