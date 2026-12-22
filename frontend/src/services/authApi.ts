import { apiGet, apiPost } from './api'

export interface RegisterPayload {
  email?: string | null
  phone?: string | null
  password: string
  fullName: string
}

export interface LoginPayload {
  identifier: string
  password: string
}

export interface ResetPasswordPayload {
  identifier: string
  otp: string
  newPassword: string
}

export interface UserInfoDto {
  id: string
  fullName: string
  email: string | null
  phone: string | null
  role: string
  isLocked: boolean
  lockedReason: string | null
  lockedAt: string | null
  createdAt: string
}

export interface AuthResponseDto {
  accessToken: string
  refreshToken: string
  refreshTokenExpiresAt: string
  user: UserInfoDto
}

export interface MessageResponseDto {
  message: string
}

export interface MemberSummaryDto {
  id: string
  fullName: string
  email: string | null
  phone: string | null
  isLocked: boolean
  lockedReason: string | null
  lockedAt: string | null
  createdAt: string
}

export interface PagedResultDto<T> {
  items: T[]
  totalCount: number
  page: number
  pageSize: number
}

export interface ListMembersParams {
  search?: string
  isLocked?: boolean | null
  page?: number
  pageSize?: number
}

export function registerApi(payload: RegisterPayload): Promise<AuthResponseDto> {
  return apiPost<AuthResponseDto>(
    '/api/v1/auth/register',
    {
      email: payload.email ?? null,
      phone: payload.phone ?? null,
      password: payload.password,
      fullName: payload.fullName,
    },
    { skipAuth: true, skipRefresh: true },
  )
}

export function loginApi(payload: LoginPayload): Promise<AuthResponseDto> {
  return apiPost<AuthResponseDto>(
    '/api/v1/auth/login',
    {
      identifier: payload.identifier,
      password: payload.password,
    },
    { skipAuth: true, skipRefresh: true },
  )
}

export function refreshApi(refreshToken: string): Promise<AuthResponseDto> {
  return apiPost<AuthResponseDto>(
    '/api/v1/auth/refresh',
    { refreshToken },
    { skipAuth: true, skipRefresh: true },
  )
}

export function logoutApi(refreshToken: string | null): Promise<void> {
  return apiPost<void>(
    '/api/v1/auth/logout',
    { refreshToken },
    { skipRefresh: true },
  )
}

export function forgotPasswordApi(identifier: string): Promise<MessageResponseDto> {
  return apiPost<MessageResponseDto>(
    '/api/v1/auth/forgot-password',
    { identifier },
    { skipAuth: true, skipRefresh: true },
  )
}

export function resetPasswordApi(payload: ResetPasswordPayload): Promise<MessageResponseDto> {
  return apiPost<MessageResponseDto>(
    '/api/v1/auth/reset-password',
    {
      identifier: payload.identifier,
      otp: payload.otp,
      newPassword: payload.newPassword,
    },
    { skipAuth: true, skipRefresh: true },
  )
}

export function getMeApi(): Promise<UserInfoDto> {
  return apiGet<UserInfoDto>('/api/v1/auth/me')
}

export function listMembersApi(
  params: ListMembersParams = {},
): Promise<PagedResultDto<MemberSummaryDto>> {
  const query = new URLSearchParams()
  if (params.search && params.search.trim().length > 0) {
    query.set('search', params.search.trim())
  }
  if (typeof params.isLocked === 'boolean') {
    query.set('isLocked', String(params.isLocked))
  }
  if (params.page && params.page > 0) {
    query.set('page', String(params.page))
  }
  if (params.pageSize && params.pageSize > 0) {
    query.set('pageSize', String(params.pageSize))
  }
  const suffix = query.toString()
  return apiGet<PagedResultDto<MemberSummaryDto>>(
    suffix ? `/api/v1/admin/members?${suffix}` : '/api/v1/admin/members',
  )
}

export function lockMemberApi(id: string, reason: string): Promise<MemberSummaryDto> {
  return apiPost<MemberSummaryDto>(`/api/v1/admin/members/${encodeURIComponent(id)}/lock`, {
    reason,
  })
}

export function unlockMemberApi(id: string): Promise<MemberSummaryDto> {
  return apiPost<MemberSummaryDto>(`/api/v1/admin/members/${encodeURIComponent(id)}/unlock`, {})
}
