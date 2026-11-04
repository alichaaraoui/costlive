// M11 accounts, team and device tokens (spec 04 §6.5).
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import type {
  AuthConfig,
  CreateDeviceToken,
  CreateInvite,
  DevSignInResult,
  DeviceTokenCreated,
  DeviceTokenDto,
  DevUser,
  InviteCreated,
  InvitePreview,
  Me,
  MemberDto,
  OrgRole,
} from '../types/api'
import { api } from './client'

const enc = encodeURIComponent

export const accountKeys = {
  authConfig: ['auth-config'] as const,
  devUsers: ['dev-users'] as const,
  me: ['me'] as const,
  members: ['org', 'members'] as const,
  devices: ['org', 'devices'] as const,
  invite: (token: string) => ['invites', token] as const,
}

const ROLE_RANK: Record<OrgRole, number> = { viewer: 1, architect: 2, owner: 3 }

/** True when `role` is at least `min` (owner > architect > viewer). */
export function roleAtLeast(role: OrgRole | null | undefined, min: OrgRole): boolean {
  return role != null && ROLE_RANK[role] >= ROLE_RANK[min]
}

export const roleLabel: Record<OrgRole | 'gc', string> = { owner: 'Owner', architect: 'Architect', viewer: 'Viewer', gc: 'Contractor' }

export const fetchAuthConfig = (signal?: AbortSignal) => api.get<AuthConfig>('/api/auth/config', signal)
export const fetchMe = (signal?: AbortSignal) => api.get<Me>('/api/me', signal)
export const devSignIn = (email: string) => api.post<DevSignInResult>('/api/dev/sign-in', { email })

export function useAuthConfig() {
  return useQuery({ queryKey: accountKeys.authConfig, queryFn: ({ signal }) => fetchAuthConfig(signal), staleTime: Infinity, retry: false })
}

export function useDevUsers(enabled: boolean) {
  return useQuery({
    queryKey: accountKeys.devUsers,
    queryFn: ({ signal }) => api.get<DevUser[]>('/api/dev/users', signal),
    enabled,
    retry: false,
  })
}

export function useMe(enabled = true) {
  return useQuery({ queryKey: accountKeys.me, queryFn: ({ signal }) => fetchMe(signal), enabled, staleTime: 60_000, retry: false })
}

/** The caller's role in their current organization (null while loading or without one). */
export function useMyRole(): OrgRole | null {
  return useMe().data?.organization?.role ?? null
}

export function useCreateOrganization() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (name: string) => api.post<Me>('/api/organizations', { name }),
    onSuccess: (me) => qc.setQueryData(accountKeys.me, me),
  })
}

// Team ----------------------------------------------------------------------------------------

export function useMembers(enabled = true) {
  return useQuery({ queryKey: accountKeys.members, queryFn: ({ signal }) => api.get<MemberDto[]>('/api/org/members', signal), enabled })
}

export function useInviteMember() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: CreateInvite) => api.post<InviteCreated>('/api/org/invites', body),
    onSuccess: () => void qc.invalidateQueries({ queryKey: accountKeys.members }),
  })
}

export function useRevokeInvite() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (inviteId: string) => api.delete(`/api/org/invites/${enc(inviteId)}`),
    onSuccess: () => void qc.invalidateQueries({ queryKey: accountKeys.members }),
  })
}

export function useChangeMemberRole() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({ userId, role }: { userId: string; role: OrgRole }) => api.patch<MemberDto>(`/api/org/members/${enc(userId)}`, { role }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: accountKeys.members })
      void qc.invalidateQueries({ queryKey: accountKeys.me })
    },
  })
}

export function useRemoveMember() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (userId: string) => api.delete(`/api/org/members/${enc(userId)}`),
    onSuccess: () => void qc.invalidateQueries({ queryKey: accountKeys.members }),
  })
}

export function useInvitePreview(token: string) {
  return useQuery({
    queryKey: accountKeys.invite(token),
    queryFn: ({ signal }) => api.get<InvitePreview>(`/api/invites/${enc(token)}`, signal),
    retry: false,
  })
}

export const acceptInvite = (token: string) => api.post<Me>(`/api/invites/${enc(token)}/accept`, {})

// Devices -------------------------------------------------------------------------------------

export function useDevices(enabled = true) {
  return useQuery({ queryKey: accountKeys.devices, queryFn: ({ signal }) => api.get<DeviceTokenDto[]>('/api/org/devices', signal), enabled })
}

export function useCreateDevice() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: CreateDeviceToken) => api.post<DeviceTokenCreated>('/api/org/devices', body),
    onSuccess: () => void qc.invalidateQueries({ queryKey: accountKeys.devices }),
  })
}

export function useRevokeDevice() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (deviceId: string) => api.delete(`/api/org/devices/${enc(deviceId)}`),
    onSuccess: () => void qc.invalidateQueries({ queryKey: accountKeys.devices }),
  })
}
