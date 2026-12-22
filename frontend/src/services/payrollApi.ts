import { apiGet, apiPost } from './api'

export const PAYROLL_PERIOD_STATUSES = ['Draft', 'Locked'] as const
export type PayrollPeriodStatus = (typeof PAYROLL_PERIOD_STATUSES)[number]

export const PAYROLL_LINE_KINDS = ['Session', 'Commission', 'Adjustment'] as const
export type PayrollLineKind = (typeof PAYROLL_LINE_KINDS)[number]

export const PT_VIOLATION_TYPES = ['CancelGe3h', 'CancelLt3h', 'PtNoShow'] as const
export type PtViolationType = (typeof PT_VIOLATION_TYPES)[number]

export const PT_RISK_LEVELS = ['Normal', 'Warning', 'HighRisk'] as const
export type PtRiskLevel = (typeof PT_RISK_LEVELS)[number]

export interface PayrollLineDto {
  id: string
  kind: PayrollLineKind | string
  kindLabel: string
  bookingId: string | null
  invoiceId: string | null
  amountVnd: number
  description: string
  createdAt: string
}

export interface PayrollPeriodDto {
  id: string
  ptId: string
  ptName: string
  ptEmail: string | null
  yearMonth: string
  baseSalaryVnd: number
  payableSessionsCount: number
  sessionPayVnd: number
  commissionVnd: number
  adjustmentVnd: number
  totalVnd: number
  status: PayrollPeriodStatus | string
  statusLabel: string
  lockedAt: string | null
  lockedByUserId: string | null
  createdAt: string
  updatedAt: string
  lines: PayrollLineDto[]
}

export interface AddAdjustmentPayload {
  ptId: string
  targetYearMonth: string
  amountVnd: number
  description: string
}

export interface PtViolationDto {
  id: string
  ptId: string
  ptName: string
  bookingId: string | null
  violationType: PtViolationType | string
  violationTypeLabel: string
  points: number
  reason: string
  explanation: string | null
  explanationSubmittedAt: string | null
  explanationDeadlineAt: string
  isExplanationWindowOpen: boolean
  isWaived: boolean
  waivedByUserId: string | null
  waivedByUserName: string | null
  waiveReason: string | null
  waivedAt: string | null
  createdAt: string
}

export interface PtViolationSummaryDto {
  ptId: string
  ptName: string
  activePoints: number
  activeCount: number
  waivedCount: number
  riskLevel: PtRiskLevel | string
  riskLevelLabel: string
}

export interface PtViolationListResponse {
  items: PtViolationDto[]
  summaries: PtViolationSummaryDto[]
  totalActivePoints: number
  highestRiskLevel: PtRiskLevel | string
  highestRiskLevelLabel: string
}

export function getCurrentVietnamYearMonth(): string {
  const formatter = new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Asia/Ho_Chi_Minh',
    year: 'numeric',
    month: '2-digit',
  })
  return formatter.format(new Date()).slice(0, 7)
}

export function getNextYearMonth(yearMonth: string): string {
  const match = /^(\d{4})-(\d{2})$/.exec(yearMonth.trim())
  if (!match) {
    return getCurrentVietnamYearMonth()
  }
  const year = Number(match[1])
  const month = Number(match[2])
  const nextDate = new Date(Date.UTC(year, month, 1))
  const nextYear = nextDate.getUTCFullYear()
  const nextMonth = String(nextDate.getUTCMonth() + 1).padStart(2, '0')
  return `${nextYear}-${nextMonth}`
}

export function formatPointsVi(points: number): string {
  if (!Number.isFinite(points)) {
    return '0'
  }
  return new Intl.NumberFormat('vi-VN', {
    minimumFractionDigits: 0,
    maximumFractionDigits: 1,
  }).format(points)
}

export function getRiskLevelBadgeLabel(riskLevel: string): string {
  if (riskLevel === 'HighRisk') return 'Rủi ro cao ≥3đ'
  if (riskLevel === 'Warning') return 'Cảnh báo ≥2đ'
  return 'Bình thường'
}

export function getRiskLevelVariant(
  riskLevel: string,
): 'success' | 'warning' | 'destructive' {
  if (riskLevel === 'HighRisk') return 'destructive'
  if (riskLevel === 'Warning') return 'warning'
  return 'success'
}

export function getPayrollStatusVariant(status: string): 'success' | 'warning' {
  return status === 'Locked' ? 'success' : 'warning'
}

export function getLineKindVariant(
  kind: string,
): 'default' | 'secondary' | 'warning' {
  if (kind === 'Commission') return 'default'
  if (kind === 'Adjustment') return 'warning'
  return 'secondary'
}

export function generatePayrollApi(yearMonth: string): Promise<PayrollPeriodDto[]> {
  return apiPost<PayrollPeriodDto[]>('/api/v1/admin/payroll/generate', { yearMonth })
}

export function listAdminPayrollApi(
  yearMonth?: string,
  ptId?: string,
): Promise<PayrollPeriodDto[]> {
  const search = new URLSearchParams()
  if (yearMonth) search.set('yearMonth', yearMonth)
  if (ptId) search.set('ptId', ptId)
  const query = search.toString()
  return apiGet<PayrollPeriodDto[]>(`/api/v1/admin/payroll${query ? `?${query}` : ''}`)
}

export function lockPayrollPeriodApi(periodId: string): Promise<PayrollPeriodDto> {
  return apiPost<PayrollPeriodDto>(
    `/api/v1/admin/payroll/${encodeURIComponent(periodId)}/lock`,
  )
}

export function addPayrollAdjustmentApi(
  payload: AddAdjustmentPayload,
): Promise<PayrollPeriodDto> {
  return apiPost<PayrollPeriodDto>('/api/v1/admin/payroll/adjustments', {
    ptId: payload.ptId,
    targetYearMonth: payload.targetYearMonth,
    amountVnd: payload.amountVnd,
    description: payload.description,
  })
}

export function listAdminViolationsApi(params?: {
  ptId?: string
  yearMonth?: string
}): Promise<PtViolationListResponse> {
  const search = new URLSearchParams()
  if (params?.ptId) search.set('ptId', params.ptId)
  if (params?.yearMonth) search.set('yearMonth', params.yearMonth)
  const query = search.toString()
  return apiGet<PtViolationListResponse>(`/api/v1/admin/violations${query ? `?${query}` : ''}`)
}

export function waiveViolationApi(
  violationId: string,
  waiveReason: string,
): Promise<PtViolationDto> {
  return apiPost<PtViolationDto>(
    `/api/v1/admin/violations/${encodeURIComponent(violationId)}/waive`,
    { waiveReason },
  )
}

export function getPtEarningsApi(yearMonth?: string): Promise<PayrollPeriodDto[]> {
  const search = new URLSearchParams()
  if (yearMonth) search.set('yearMonth', yearMonth)
  const query = search.toString()
  return apiGet<PayrollPeriodDto[]>(`/api/v1/pt/earnings${query ? `?${query}` : ''}`)
}

export function listPtViolationsApi(yearMonth?: string): Promise<PtViolationListResponse> {
  const search = new URLSearchParams()
  if (yearMonth) search.set('yearMonth', yearMonth)
  const query = search.toString()
  return apiGet<PtViolationListResponse>(`/api/v1/pt/violations${query ? `?${query}` : ''}`)
}

export function explainViolationApi(
  violationId: string,
  explanation: string,
): Promise<PtViolationDto> {
  return apiPost<PtViolationDto>(
    `/api/v1/pt/violations/${encodeURIComponent(violationId)}/explain`,
    { explanation },
  )
}
