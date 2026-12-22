import { APP_TIMEZONE } from '@/platform/format'
import { apiDownloadBlob, apiGet, apiPost } from './api'

export const REPORT_EXPORT_FORMATS = {
  Xlsx: 'xlsx',
  Csv: 'csv',
} as const

export type ReportExportFormat =
  (typeof REPORT_EXPORT_FORMATS)[keyof typeof REPORT_EXPORT_FORMATS]

export const CHURN_RISK_LEVELS = {
  Low: 'Low',
  Medium: 'Medium',
  High: 'High',
} as const

export type ChurnRiskLevel = (typeof CHURN_RISK_LEVELS)[keyof typeof CHURN_RISK_LEVELS]

export interface DailyRevenuePointDto {
  date: string
  dateLabel: string
  totalRevenueVnd: number
  vnPayRevenueVnd: number
  cashRevenueVnd: number
  paidInvoicesCount: number
}

export interface PeakHourDensityDto {
  hour: number
  hourLabel: string
  checkinCount: number
}

export interface ChurnRiskDistributionDto {
  lowCount: number
  mediumCount: number
  highCount: number
  assessmentDate: string | null
}

export interface AdminDashboardKpiDto {
  fromDate: string
  toDate: string
  totalRevenueVnd: number
  vnPayRevenueVnd: number
  cashRevenueVnd: number
  paidInvoicesCount: number
  totalDistinctPayingMembers: number
  renewedMembersCount: number
  renewalRatePercent: number
  totalCheckinsInRange: number
  dailyRevenues: DailyRevenuePointDto[]
  peakHours: PeakHourDensityDto[]
  churnDistribution: ChurnRiskDistributionDto
}

export interface ChurnReasonDto {
  code: string
  labelVi: string
  weight: number
}

export interface ChurnRiskItemDto {
  id: string
  maskedCode: string
  assessmentDate: string
  mode: string
  modeLabel: string
  riskScore: number
  riskLevel: ChurnRiskLevel | string
  riskLevelLabel: string
  daysSinceLastActivity: number
  topReasons: ChurnReasonDto[]
  adminApprovedAt: string | null
  adminApprovedByUserId: string | null
  createdAt: string
}

export interface ChurnRiskListResponseDto {
  assessmentDate: string | null
  totalCount: number
  highCount: number
  mediumCount: number
  lowCount: number
  items: ChurnRiskItemDto[]
}

export interface ChurnRiskDetailDto {
  id: string
  memberId: string
  maskedCode: string
  fullName: string
  email: string | null
  phone: string | null
  assessmentDate: string
  mode: string
  modeLabel: string
  riskScore: number
  riskLevel: ChurnRiskLevel | string
  riskLevelLabel: string
  daysSinceLastActivity: number
  topReasons: ChurnReasonDto[]
  adminApprovedAt: string | null
  adminApprovedByUserId: string | null
  createdAt: string
}

export interface ChurnRunResultDto {
  assessmentDate: string
  evaluatedMembersCount: number
  highCount: number
  mediumCount: number
  lowCount: number
}

export interface ApproveRetentionResponseDto {
  assessmentId: string
  adminApprovedAt: string
  adminApprovedByUserId: string
  notificationId: number
  messageVi: string
}

export interface ChurnMlGateCriterionDto {
  key: string
  label: string
  threshold: string
  actualDisplay: string
  passed: boolean
  note: string
}

export interface ChurnMlGateStatusDto {
  isEligible: boolean
  currentMode: string
  currentModeLabel: string
  messageVi: string
  monthsOfData: number
  distinctMembers: number
  churnSampleCount: number
  latestAuc: number | null
  latestRecall: number | null
  latestPrecision: number | null
  latestFprGap: number | null
  evaluatedAt: string
  criteria: ChurnMlGateCriterionDto[]
}

const vnDateInputFormatter = new Intl.DateTimeFormat('en-CA', {
  timeZone: APP_TIMEZONE,
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
})

export function getDefaultDateRangeLast30DaysVn(): { from: string; to: string } {
  const now = new Date()
  const to = vnDateInputFormatter.format(now)
  const [year, month, day] = to.split('-').map((n) => Number(n))
  const startUtc = new Date(Date.UTC(year ?? 2026, (month ?? 1) - 1, day ?? 1))
  startUtc.setUTCDate(startUtc.getUTCDate() - 29)
  const y = startUtc.getUTCFullYear()
  const m = String(startUtc.getUTCMonth() + 1).padStart(2, '0')
  const d = String(startUtc.getUTCDate()).padStart(2, '0')
  return { from: `${y}-${m}-${d}`, to }
}

export function getChurnRiskBadgeVariant(
  level: string,
): 'destructive' | 'warning' | 'success' | 'secondary' {
  if (level === CHURN_RISK_LEVELS.High) return 'destructive'
  if (level === CHURN_RISK_LEVELS.Medium) return 'warning'
  if (level === CHURN_RISK_LEVELS.Low) return 'success'
  return 'secondary'
}

export function getAdminDashboardKpiApi(
  from: string,
  to: string,
): Promise<AdminDashboardKpiDto> {
  const params = new URLSearchParams({ from, to })
  return apiGet<AdminDashboardKpiDto>(`/api/v1/admin/dashboard/kpi?${params.toString()}`)
}

export async function exportAdminReportApi(
  from: string,
  to: string,
  format: ReportExportFormat,
): Promise<string> {
  const params = new URLSearchParams({ from, to, format })
  const fallbackName = `bao-cao-quan-tri-${from.replaceAll('-', '')}-${to.replaceAll('-', '')}.${format}`
  const { blob, fileName } = await apiDownloadBlob(
    `/api/v1/admin/reports/export?${params.toString()}`,
    fallbackName,
  )

  const objectUrl = URL.createObjectURL(blob)
  try {
    const link = document.createElement('a')
    link.href = objectUrl
    link.download = fileName
    document.body.appendChild(link)
    link.click()
    document.body.removeChild(link)
  } finally {
    window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000)
  }

  return fileName
}

export function runChurnAssessmentApi(date?: string): Promise<ChurnRunResultDto> {
  return apiPost<ChurnRunResultDto>('/api/v1/admin/churn/run', date ? { date } : {})
}

export function listChurnRisksApi(date?: string): Promise<ChurnRiskListResponseDto> {
  const query = date ? `?date=${encodeURIComponent(date)}` : ''
  return apiGet<ChurnRiskListResponseDto>(`/api/v1/admin/churn/risks${query}`)
}

export function getChurnRiskDetailApi(assessmentId: string): Promise<ChurnRiskDetailDto> {
  return apiGet<ChurnRiskDetailDto>(`/api/v1/admin/churn/risks/${encodeURIComponent(assessmentId)}`)
}

export function approveAndNotifyRetentionApi(
  assessmentId: string,
  customMessage?: string,
): Promise<ApproveRetentionResponseDto> {
  const trimmed = customMessage?.trim()
  return apiPost<ApproveRetentionResponseDto>(
    `/api/v1/admin/churn/${encodeURIComponent(assessmentId)}/approve-notify`,
    trimmed ? { customMessage: trimmed } : {},
  )
}

export function getChurnMlGateStatusApi(): Promise<ChurnMlGateStatusDto> {
  return apiGet<ChurnMlGateStatusDto>('/api/v1/admin/churn/ml-gate')
}
