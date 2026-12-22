import { apiGet, apiPost } from './api'
import type { PagedResult } from './billingApi'

export const CHECKIN_METHODS = ['Qr', 'Face'] as const
export type CheckinMethod = (typeof CHECKIN_METHODS)[number]

export const CHECKIN_METHOD_LABELS: Record<string, string> = {
  Qr: 'Mã QR',
  Face: 'Khuôn mặt',
}

export const CHECKIN_STATUSES = ['Success', 'Rejected'] as const
export type CheckinStatus = (typeof CHECKIN_STATUSES)[number]

export const CHECKIN_STATUS_LABELS: Record<string, string> = {
  Success: 'Thành công',
  Rejected: 'Từ chối',
}

export const CHECKIN_REJECT_REASON_LABELS: Record<string, string> = {
  TOKEN_INVALID: 'Mã không hợp lệ',
  TOKEN_EXPIRED: 'Mã đã hết hạn',
  TOKEN_USED_OR_EXPIRED: 'Mã đã dùng hoặc hết hạn',
  MEMBERSHIP_INACTIVE: 'Gói hội viên chưa hoạt động',
  ACCOUNT_LOCKED: 'Tài khoản bị khóa',
  MEMBER_NOT_FOUND: 'Không tìm thấy hội viên',
}

export interface QrTokenResponse {
  token: string
  shortCode: string
  expiresAt: string
  ttlSeconds: number
}

export interface CheckinVerifyResult {
  allowed: boolean
  status: CheckinStatus | string
  code: string
  message: string
  memberId: string | null
  memberName: string | null
  membershipEndAt: string | null
  isFirstCheckinToday: boolean
  checkedInAt: string
}

export interface CheckinLogDto {
  id: string
  memberId: string
  memberName: string
  method: CheckinMethod | string
  staffId: string | null
  staffName: string | null
  status: CheckinStatus | string
  rejectReason: string | null
  isFirstCheckinToday: boolean
  vietnamDate: string
  checkedInAt: string
}

export interface ListCheckinLogsParams {
  date?: string
  memberId?: string
  page?: number
  pageSize?: number
}

export function formatRejectReasonVi(code: string | null | undefined): string {
  if (!code) {
    return '—'
  }
  return CHECKIN_REJECT_REASON_LABELS[code] ?? code
}

export function generateQrTokenApi(): Promise<QrTokenResponse> {
  return apiPost<QrTokenResponse>('/api/v1/checkin/qr-token')
}

export function verifyQrCheckinApi(tokenOrCode: string): Promise<CheckinVerifyResult> {
  return apiPost<CheckinVerifyResult>('/api/v1/checkin/qr/verify', {
    tokenOrCode: tokenOrCode.trim(),
  })
}

export function listCheckinLogsApi(
  params: ListCheckinLogsParams = {},
): Promise<PagedResult<CheckinLogDto>> {
  const search = new URLSearchParams()
  if (params.date && params.date.trim().length > 0) {
    search.set('date', params.date.trim())
  }
  if (params.memberId && params.memberId.trim().length > 0) {
    search.set('memberId', params.memberId.trim())
  }
  if (typeof params.page === 'number') {
    search.set('page', String(params.page))
  }
  if (typeof params.pageSize === 'number') {
    search.set('pageSize', String(params.pageSize))
  }
  const query = search.toString()
  return apiGet<PagedResult<CheckinLogDto>>(`/api/v1/checkin/logs${query ? `?${query}` : ''}`)
}

export function listMyCheckinsApi(
  page = 1,
  pageSize = 15,
): Promise<PagedResult<CheckinLogDto>> {
  const search = new URLSearchParams({
    page: String(page),
    pageSize: String(pageSize),
  })
  return apiGet<PagedResult<CheckinLogDto>>(`/api/v1/member/checkins?${search.toString()}`)
}
