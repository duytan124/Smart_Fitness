import { apiDelete, apiGet, apiPost, apiPut } from './api'

export const PT_BOOKING_STATUSES = [
  'Pending',
  'Approved',
  'Rejected',
  'ExpiredApproval',
  'Cancelled',
  'LateCancelled',
  'MemberNoShow',
  'PtCompletedPendingMember',
  'Completed',
  'PtNoShowPendingResolution',
  'DisputedPendingResolution',
] as const
export type PtBookingStatus = (typeof PT_BOOKING_STATUSES)[number]

export const PT_BOOKING_STATUS_LABELS: Record<string, string> = {
  Pending: 'Chờ PT duyệt',
  Approved: 'Đã duyệt',
  Rejected: 'PT từ chối',
  ExpiredApproval: 'Hết hạn duyệt',
  Cancelled: 'Đã hủy',
  LateCancelled: 'Hủy muộn',
  MemberNoShow: 'Hội viên vắng mặt',
  PtCompletedPendingMember: 'Chờ hội viên xác nhận',
  Completed: 'Hoàn tất',
  PtNoShowPendingResolution: 'PT vắng mặt (chờ xử lý)',
  DisputedPendingResolution: 'Đang khiếu nại (chờ xử lý)',
}

export const FIXED_PT_SESSION_MINUTES = 120 as const
export const MAX_FREE_SLOT_RANGE_DAYS = 14 as const

export const WEEKDAY_ORDER = [
  { dayOfWeek: 1, label: 'Thứ hai' },
  { dayOfWeek: 2, label: 'Thứ ba' },
  { dayOfWeek: 3, label: 'Thứ tư' },
  { dayOfWeek: 4, label: 'Thứ năm' },
  { dayOfWeek: 5, label: 'Thứ sáu' },
  { dayOfWeek: 6, label: 'Thứ bảy' },
  { dayOfWeek: 0, label: 'Chủ nhật' },
] as const

export interface PtWeeklyAvailabilityItem {
  dayOfWeek: number
  startTime: string
  endTime: string
  isActive: boolean
}

export interface PtWeeklyAvailabilityDto {
  id: string
  ptId: string
  dayOfWeek: number
  startTime: string
  endTime: string
  isActive: boolean
  createdAt: string
  updatedAt: string
}

export interface PtBlockedSlotDto {
  id: string
  ptId: string
  startAt: string
  endAt: string
  reason: string | null
  createdAt: string
}

export interface CreateBlockedSlotPayload {
  startAt: string
  endAt: string
  reason?: string | null
}

export interface FreeSlotDto {
  startAt: string
  endAt: string
  durationMinutes: number
  vietnamDate: string
  localStartTime: string
  localEndTime: string
}

export interface PtFreeSlotsResponse {
  ptId: string
  ptName: string
  sessionRateVnd: number
  fromDate: string
  toDate: string
  fixedSessionMinutes: number
  slots: FreeSlotDto[]
}

export interface PtBookingDto {
  id: string
  memberId: string
  memberName: string
  ptId: string
  ptName: string
  subscriptionId: string
  startAt: string
  endAt: string
  durationMinutes: number
  status: PtBookingStatus | string
  statusLabel: string
  sessionRateSnapshotVnd: number
  holdSessionActive: boolean
  cancelReason: string | null
  cancelledByUserId: string | null
  ptCompletedAt: string | null
  memberConfirmDeadlineAt: string | null
  disputeReason: string | null
  disputeDeadlineAt: string | null
  adminResolutionNote: string | null
  createdAt: string
  updatedAt: string
}

export interface CreateBookingPayload {
  ptId: string
  startAt: string
}

export interface ListBookingsParams {
  status?: string
  ptId?: string
  memberId?: string
}

export function getBookingStatusLabelVi(status: string): string {
  return PT_BOOKING_STATUS_LABELS[status] ?? status
}

export function getBookingStatusVariant(
  status: string,
): 'success' | 'warning' | 'destructive' | 'secondary' | 'default' {
  if (status === 'Approved' || status === 'Completed') return 'success'
  if (
    status === 'Pending' ||
    status === 'PtCompletedPendingMember' ||
    status === 'PtNoShowPendingResolution' ||
    status === 'DisputedPendingResolution'
  ) {
    return 'warning'
  }
  if (
    status === 'Rejected' ||
    status === 'ExpiredApproval' ||
    status === 'Cancelled' ||
    status === 'LateCancelled' ||
    status === 'MemberNoShow'
  ) {
    return 'destructive'
  }
  return 'secondary'
}

export function getPtAvailabilityApi(ptId?: string): Promise<PtWeeklyAvailabilityDto[]> {
  const query = ptId ? `?ptId=${encodeURIComponent(ptId)}` : ''
  return apiGet<PtWeeklyAvailabilityDto[]>(`/api/v1/pt/availability${query}`)
}

export function replacePtAvailabilityApi(
  items: PtWeeklyAvailabilityItem[],
  ptId?: string,
): Promise<PtWeeklyAvailabilityDto[]> {
  const query = ptId ? `?ptId=${encodeURIComponent(ptId)}` : ''
  return apiPut<PtWeeklyAvailabilityDto[]>(`/api/v1/pt/availability${query}`, { items })
}

export function listPtBlockedSlotsApi(params?: {
  ptId?: string
  from?: string
  to?: string
}): Promise<PtBlockedSlotDto[]> {
  const search = new URLSearchParams()
  if (params?.ptId) search.set('ptId', params.ptId)
  if (params?.from) search.set('from', params.from)
  if (params?.to) search.set('to', params.to)
  const query = search.toString()
  return apiGet<PtBlockedSlotDto[]>(`/api/v1/pt/blocked-slots${query ? `?${query}` : ''}`)
}

export function addPtBlockedSlotApi(
  payload: CreateBlockedSlotPayload,
  ptId?: string,
): Promise<PtBlockedSlotDto> {
  const query = ptId ? `?ptId=${encodeURIComponent(ptId)}` : ''
  return apiPost<PtBlockedSlotDto>(`/api/v1/pt/blocked-slots${query}`, {
    startAt: payload.startAt,
    endAt: payload.endAt,
    reason: payload.reason ?? null,
  })
}

export function deletePtBlockedSlotApi(slotId: string, ptId?: string): Promise<void> {
  const query = ptId ? `?ptId=${encodeURIComponent(ptId)}` : ''
  return apiDelete<void>(`/api/v1/pt/blocked-slots/${encodeURIComponent(slotId)}${query}`)
}

export function getPtFreeSlotsApi(
  ptId: string,
  fromDate: string,
  toDate: string,
): Promise<PtFreeSlotsResponse> {
  const search = new URLSearchParams({ from: fromDate, to: toDate })
  return apiGet<PtFreeSlotsResponse>(
    `/api/v1/pts/${encodeURIComponent(ptId)}/free-slots?${search.toString()}`,
  )
}

export function createBookingApi(payload: CreateBookingPayload): Promise<PtBookingDto> {
  return apiPost<PtBookingDto>('/api/v1/bookings', {
    ptId: payload.ptId,
    startAt: payload.startAt,
  })
}

export function listBookingsApi(params: ListBookingsParams = {}): Promise<PtBookingDto[]> {
  const search = new URLSearchParams()
  if (params.status) search.set('status', params.status)
  if (params.ptId) search.set('ptId', params.ptId)
  if (params.memberId) search.set('memberId', params.memberId)
  const query = search.toString()
  return apiGet<PtBookingDto[]>(`/api/v1/bookings${query ? `?${query}` : ''}`)
}

export function approveBookingApi(bookingId: string): Promise<PtBookingDto> {
  return apiPost<PtBookingDto>(`/api/v1/bookings/${encodeURIComponent(bookingId)}/approve`)
}

export function rejectBookingApi(bookingId: string, reason?: string | null): Promise<PtBookingDto> {
  return apiPost<PtBookingDto>(`/api/v1/bookings/${encodeURIComponent(bookingId)}/reject`, {
    reason: reason ?? null,
  })
}

/**
 * Chuyển giá trị từ input type="datetime-local" ("YYYY-MM-DDTHH:mm") sang ISO UTC kèm múi giờ Việt Nam (+07:00).
 */
export function vietnamLocalDateTimeToIso(localValue: string): string {
  const trimmed = localValue.trim()
  if (!trimmed) {
    return ''
  }
  const normalized = trimmed.length === 16 ? `${trimmed}:00+07:00` : `${trimmed}+07:00`
  const date = new Date(normalized)
  return Number.isNaN(date.getTime()) ? '' : date.toISOString()
}

/**
 * Lấy ngày YYYY-MM-DD hiện tại theo múi giờ Asia/Ho_Chi_Minh, cộng thêm số ngày offset.
 */
export function getVietnamDateInputValue(offsetDays = 0): string {
  const now = new Date()
  const formatter = new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Asia/Ho_Chi_Minh',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  })
  const baseDateStr = formatter.format(now)
  const [year, month, day] = baseDateStr.split('-').map(Number)
  const utc = new Date(Date.UTC(year, month - 1, day + offsetDays))
  return utc.toISOString().slice(0, 10)
}
