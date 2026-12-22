import { apiGet, apiPatch, apiPost } from './api'
import type { PagedResultDto } from './authApi'

export const PT_TIERS = ['Junior', 'Senior', 'Master'] as const
export type PtTier = (typeof PT_TIERS)[number]

export const PT_TIER_LABELS: Record<PtTier, string> = {
  Junior: 'Junior (Cơ bản)',
  Senior: 'Senior (Chuyên sâu)',
  Master: 'Master (Cao cấp)',
}

export const DEFAULT_PT_COMMISSION: Record<PtTier, number> = {
  Junior: 5,
  Senior: 8,
  Master: 10,
}

export const MAX_PT_COMMISSION_PERCENT = 30 as const

export const GENDERS = ['Male', 'Female', 'Other'] as const
export type Gender = (typeof GENDERS)[number]

export const GENDER_LABELS: Record<Gender, string> = {
  Male: 'Nam',
  Female: 'Nữ',
  Other: 'Khác',
}

export const ACTIVITY_LEVELS = ['Sedentary', 'Moderate', 'Active'] as const
export type ActivityLevel = (typeof ACTIVITY_LEVELS)[number]

export const ACTIVITY_LEVEL_LABELS: Record<ActivityLevel, string> = {
  Sedentary: 'Ít vận động (PAL 1,55)',
  Moderate: 'Vận động vừa (PAL 1,80)',
  Active: 'Vận động cao (PAL 2,10)',
}

export const FITNESS_GOALS = ['LoseFat', 'Maintain', 'GainMuscle'] as const
export type FitnessGoal = (typeof FITNESS_GOALS)[number]

export const FITNESS_GOAL_LABELS: Record<FitnessGoal, string> = {
  LoseFat: 'Giảm mỡ',
  Maintain: 'Duy trì vóc dáng',
  GainMuscle: 'Tăng cơ',
}

export const INJURY_SEVERITIES = ['Mild', 'Moderate', 'Severe'] as const
export type InjurySeverity = (typeof INJURY_SEVERITIES)[number]

export const INJURY_SEVERITY_LABELS: Record<InjurySeverity, string> = {
  Mild: 'Nhẹ',
  Moderate: 'Trung bình',
  Severe: 'Nghiêm trọng',
}

export interface StaffSummaryDto {
  userId: string
  fullName: string
  email: string | null
  phone: string | null
  employeeCode: string
  hiredAt: string
  isActive: boolean
  isLocked: boolean
  createdAt: string
  updatedAt: string
}

export interface CreateStaffPayload {
  fullName: string
  email?: string | null
  phone?: string | null
  password: string
  employeeCode?: string | null
  hiredAt?: string | null
}

export interface UpdateStaffPayload {
  fullName?: string | null
  hiredAt?: string | null
  isActive?: boolean | null
}

export interface PtSummaryDto {
  userId: string
  fullName: string
  email: string | null
  phone: string | null
  tier: PtTier | string
  baseSalaryVnd: number
  sessionRateVnd: number
  commissionPercent: number
  bio: string | null
  isActive: boolean
  isLocked: boolean
  createdAt: string
  updatedAt: string
}

export interface CreatePtPayload {
  fullName: string
  email?: string | null
  phone?: string | null
  password: string
  tier: PtTier
  baseSalaryVnd: number
  sessionRateVnd: number
  commissionPercent?: number | null
  bio?: string | null
}

export interface UpdatePtPayload {
  fullName?: string | null
  tier?: PtTier | null
  baseSalaryVnd?: number | null
  sessionRateVnd?: number | null
  commissionPercent?: number | null
  bio?: string | null
  isActive?: boolean | null
}

export interface PublicPtDto {
  id: string
  fullName: string
  tier: PtTier | string
  bio: string | null
  isActive: boolean
}

export interface ListDirectoryParams {
  search?: string
  isActive?: boolean | null
  page?: number
  pageSize?: number
}

export interface InjuryCatalogItemDto {
  code: string
  labelVi: string
  descriptionVi: string
}

export interface BodyMeasurementDto {
  id: string
  memberId: string
  heightCm: number
  weightKg: number
  bmi: number
  reeKcal: number | null
  tdeeKcal: number | null
  isUnder18: boolean
  formulaVersion: string
  measuredAt: string
}

export interface AddBodyMeasurementPayload {
  heightCm: number
  weightKg: number
  measuredAt?: string | null
}

export interface MemberInjuryDto {
  id: string
  memberId: string
  injuryCode: string
  injuryLabelVi: string
  severity: InjurySeverity | string
  note: string | null
  isActive: boolean
  createdAt: string
  updatedAt: string
}

export interface AddInjuryPayload {
  injuryCode: string
  severity: InjurySeverity
  note?: string | null
}

export interface UpdateInjuryPayload {
  severity?: InjurySeverity | null
  note?: string | null
  isActive?: boolean | null
}

export interface UpdateMemberProfilePayload {
  dateOfBirth?: string | null
  gender?: Gender | null
  heightCm?: number | null
  weightKg?: number | null
  activityLevel?: ActivityLevel | null
  goal?: FitnessGoal | null
}

export interface MemberProfileDto {
  userId: string
  fullName: string
  email: string | null
  phone: string | null
  dateOfBirth: string | null
  gender: Gender | string | null
  heightCm: number | null
  weightKg: number | null
  activityLevel: ActivityLevel | string
  goal: FitnessGoal | string
  hasActiveInjuryAlert: boolean
  isUnder18: boolean
  ageYears: number | null
  latestMeasurement: BodyMeasurementDto | null
  activeInjuries: MemberInjuryDto[]
  updatedAt: string
}

function buildDirectoryQuery(params: ListDirectoryParams = {}): string {
  const query = new URLSearchParams()
  if (params.search && params.search.trim().length > 0) {
    query.set('search', params.search.trim())
  }
  if (typeof params.isActive === 'boolean') {
    query.set('isActive', String(params.isActive))
  }
  if (params.page && params.page > 0) {
    query.set('page', String(params.page))
  }
  if (params.pageSize && params.pageSize > 0) {
    query.set('pageSize', String(params.pageSize))
  }
  const suffix = query.toString()
  return suffix ? `?${suffix}` : ''
}

export function listStaffApi(
  params: ListDirectoryParams = {},
): Promise<PagedResultDto<StaffSummaryDto>> {
  return apiGet<PagedResultDto<StaffSummaryDto>>(`/api/v1/admin/staff${buildDirectoryQuery(params)}`)
}

export function createStaffApi(payload: CreateStaffPayload): Promise<StaffSummaryDto> {
  return apiPost<StaffSummaryDto>('/api/v1/admin/staff', {
    fullName: payload.fullName,
    email: payload.email ?? null,
    phone: payload.phone ?? null,
    password: payload.password,
    employeeCode: payload.employeeCode ?? null,
    hiredAt: payload.hiredAt ?? null,
  })
}

export function updateStaffApi(
  id: string,
  payload: UpdateStaffPayload,
): Promise<StaffSummaryDto> {
  return apiPatch<StaffSummaryDto>(`/api/v1/admin/staff/${encodeURIComponent(id)}`, {
    fullName: payload.fullName ?? null,
    hiredAt: payload.hiredAt ?? null,
    isActive: typeof payload.isActive === 'boolean' ? payload.isActive : null,
  })
}

export function listPtsApi(
  params: ListDirectoryParams = {},
): Promise<PagedResultDto<PtSummaryDto>> {
  return apiGet<PagedResultDto<PtSummaryDto>>(`/api/v1/admin/pts${buildDirectoryQuery(params)}`)
}

export function createPtApi(payload: CreatePtPayload): Promise<PtSummaryDto> {
  return apiPost<PtSummaryDto>('/api/v1/admin/pts', {
    fullName: payload.fullName,
    email: payload.email ?? null,
    phone: payload.phone ?? null,
    password: payload.password,
    tier: payload.tier,
    baseSalaryVnd: payload.baseSalaryVnd,
    sessionRateVnd: payload.sessionRateVnd,
    commissionPercent:
      typeof payload.commissionPercent === 'number' ? payload.commissionPercent : null,
    bio: payload.bio ?? null,
  })
}

export function updatePtApi(id: string, payload: UpdatePtPayload): Promise<PtSummaryDto> {
  return apiPatch<PtSummaryDto>(`/api/v1/admin/pts/${encodeURIComponent(id)}`, {
    fullName: payload.fullName ?? null,
    tier: payload.tier ?? null,
    baseSalaryVnd: typeof payload.baseSalaryVnd === 'number' ? payload.baseSalaryVnd : null,
    sessionRateVnd: typeof payload.sessionRateVnd === 'number' ? payload.sessionRateVnd : null,
    commissionPercent:
      typeof payload.commissionPercent === 'number' ? payload.commissionPercent : null,
    bio: payload.bio !== undefined ? payload.bio : null,
    isActive: typeof payload.isActive === 'boolean' ? payload.isActive : null,
  })
}

export function listPublicPtsApi(): Promise<PublicPtDto[]> {
  return apiGet<PublicPtDto[]>('/api/v1/pts')
}

export function getInjuryCatalogApi(): Promise<InjuryCatalogItemDto[]> {
  return apiGet<InjuryCatalogItemDto[]>('/api/v1/catalog/injuries', {
    skipAuth: true,
    skipRefresh: true,
  })
}

export function getMyMemberProfileApi(): Promise<MemberProfileDto> {
  return apiGet<MemberProfileDto>('/api/v1/member/profile')
}

export function updateMyMemberProfileApi(
  payload: UpdateMemberProfilePayload,
): Promise<MemberProfileDto> {
  return apiPatch<MemberProfileDto>('/api/v1/member/profile', {
    dateOfBirth: payload.dateOfBirth ?? null,
    gender: payload.gender ?? null,
    heightCm: typeof payload.heightCm === 'number' ? payload.heightCm : null,
    weightKg: typeof payload.weightKg === 'number' ? payload.weightKg : null,
    activityLevel: payload.activityLevel ?? null,
    goal: payload.goal ?? null,
  })
}

export function getMemberProfileByIdApi(memberId: string): Promise<MemberProfileDto> {
  return apiGet<MemberProfileDto>(`/api/v1/members/${encodeURIComponent(memberId)}/profile`)
}

export function listMyBodyMeasurementsApi(): Promise<BodyMeasurementDto[]> {
  return apiGet<BodyMeasurementDto[]>('/api/v1/member/body-measurements')
}

export function addMyBodyMeasurementApi(
  payload: AddBodyMeasurementPayload,
): Promise<BodyMeasurementDto> {
  return apiPost<BodyMeasurementDto>('/api/v1/member/body-measurements', {
    heightCm: payload.heightCm,
    weightKg: payload.weightKg,
    measuredAt: payload.measuredAt ?? null,
  })
}

export function listMyInjuriesApi(): Promise<MemberInjuryDto[]> {
  return apiGet<MemberInjuryDto[]>('/api/v1/member/injuries')
}

export function addMyInjuryApi(payload: AddInjuryPayload): Promise<MemberInjuryDto> {
  return apiPost<MemberInjuryDto>('/api/v1/member/injuries', {
    injuryCode: payload.injuryCode,
    severity: payload.severity,
    note: payload.note ?? null,
  })
}

export function updateMyInjuryApi(
  injuryId: string,
  payload: UpdateInjuryPayload,
): Promise<MemberInjuryDto> {
  return apiPatch<MemberInjuryDto>(`/api/v1/member/injuries/${encodeURIComponent(injuryId)}`, {
    severity: payload.severity ?? null,
    note: payload.note !== undefined ? payload.note : null,
    isActive: typeof payload.isActive === 'boolean' ? payload.isActive : null,
  })
}
