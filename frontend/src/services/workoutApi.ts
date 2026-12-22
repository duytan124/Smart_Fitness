import { apiGet, apiPost, apiPut } from './api'

export const WORKOUT_PLAN_SOURCES = ['PtManual', 'PtAiExtract'] as const
export type WorkoutPlanSource = (typeof WORKOUT_PLAN_SOURCES)[number]

export const WORKOUT_PLAN_SOURCE_LABELS = {
  PtManual: 'Thủ công',
  PtAiExtract: 'Bóc tách AI',
} as const satisfies Record<WorkoutPlanSource, string>

export const WORKOUT_PLAN_STATUSES = ['Draft', 'Published'] as const
export type WorkoutPlanStatus = (typeof WORKOUT_PLAN_STATUSES)[number]

export const WORKOUT_PLAN_STATUS_LABELS = {
  Draft: 'Bản nháp',
  Published: 'Đã xuất bản',
} as const satisfies Record<WorkoutPlanStatus, string>

export const MAX_EXTRACT_FILE_BYTES = 10 * 1024 * 1024

export interface AiExtractedWorkoutItemDto {
  dayIndex: number
  orderIndex: number
  rawName: string
  sets: number
  reps: string
  restSeconds: number
  note: string | null
  matchedExerciseId: string | null
  matchedExerciseName: string | null
  confidence: number
}

export interface AiExtractResponseDto {
  filename: string
  totalItems: number
  dailyLimit: number
  usedQuotaToday: number
  remainingQuotaToday: number
  items: AiExtractedWorkoutItemDto[]
}

export interface WorkoutQuotaDto {
  usageDate: string
  dailyLimit: number
  usedToday: number
  remainingToday: number
}

export interface WorkoutMemberOptionDto {
  id: string
  fullName: string
  hasActiveInjuryAlert: boolean
}

export interface WorkoutPlanItemInput {
  dayIndex: number
  orderIndex: number
  exerciseId: string | null
  displayName: string
  sets: number
  reps: string
  restSeconds: number
  note: string | null
}

export interface WorkoutPlanItemDto {
  id: string
  dayIndex: number
  orderIndex: number
  exerciseId: string | null
  exerciseCode: string | null
  exerciseName: string | null
  displayName: string
  sets: number
  reps: string
  restSeconds: number
  note: string | null
}

export interface WorkoutPlanDto {
  id: string
  memberId: string
  memberName: string
  ptId: string
  ptName: string
  title: string
  description: string | null
  source: WorkoutPlanSource | string
  sourceLabel: string
  status: WorkoutPlanStatus | string
  statusLabel: string
  reviewedByPt: boolean
  reviewedAt: string | null
  isActive: boolean
  hasActiveInjuryAlert: boolean
  activeInjuryLabels: string[]
  createdAt: string
  updatedAt: string
  items: WorkoutPlanItemDto[]
}

export interface CreateWorkoutPlanPayload {
  memberId: string
  title: string
  description?: string | null
  source: WorkoutPlanSource
  publish: boolean
  reviewedByPt: boolean
  items: WorkoutPlanItemInput[]
}

export interface UpdateWorkoutPlanPayload {
  title: string
  description?: string | null
  reviewedByPt?: boolean | null
  items: WorkoutPlanItemInput[]
}

export interface MemberActiveWorkoutPlanResponse {
  activePlan: WorkoutPlanDto | null
  hasActiveInjuryAlert: boolean
  activeInjuryLabels: string[]
  primarySourceNote: string
}

export function getWorkoutSourceLabel(source: string): string {
  if (source in WORKOUT_PLAN_SOURCE_LABELS) {
    return WORKOUT_PLAN_SOURCE_LABELS[source as WorkoutPlanSource]
  }
  return source
}

export function getWorkoutStatusLabel(status: string): string {
  if (status in WORKOUT_PLAN_STATUS_LABELS) {
    return WORKOUT_PLAN_STATUS_LABELS[status as WorkoutPlanStatus]
  }
  return status
}

export function getConfidenceBadgeVariant(
  confidence: number,
): 'success' | 'warning' | 'destructive' {
  if (confidence >= 0.85) return 'success'
  if (confidence >= 0.55) return 'warning'
  return 'destructive'
}

export function getExtractQuotaApi(): Promise<WorkoutQuotaDto> {
  return apiGet<WorkoutQuotaDto>('/api/v1/workout-plans/extract/quota')
}

export function listWorkoutMembersApi(): Promise<WorkoutMemberOptionDto[]> {
  return apiGet<WorkoutMemberOptionDto[]>('/api/v1/workout-plans/members')
}

export function extractWorkoutDraftApi(file: File): Promise<AiExtractResponseDto> {
  const formData = new FormData()
  formData.append('file', file)
  return apiPost<AiExtractResponseDto>('/api/v1/workout-plans/extract', formData)
}

export function listWorkoutPlansApi(memberId?: string): Promise<WorkoutPlanDto[]> {
  const query = memberId ? `?memberId=${encodeURIComponent(memberId)}` : ''
  return apiGet<WorkoutPlanDto[]>(`/api/v1/workout-plans${query}`)
}

export function getWorkoutPlanByIdApi(id: string): Promise<WorkoutPlanDto> {
  return apiGet<WorkoutPlanDto>(`/api/v1/workout-plans/${encodeURIComponent(id)}`)
}

export function createWorkoutPlanApi(
  payload: CreateWorkoutPlanPayload,
): Promise<WorkoutPlanDto> {
  return apiPost<WorkoutPlanDto>('/api/v1/workout-plans', {
    memberId: payload.memberId,
    title: payload.title.trim(),
    description: payload.description?.trim() || null,
    source: payload.source,
    publish: payload.publish,
    reviewedByPt: payload.reviewedByPt,
    items: payload.items,
  })
}

export function updateWorkoutPlanApi(
  id: string,
  payload: UpdateWorkoutPlanPayload,
): Promise<WorkoutPlanDto> {
  return apiPut<WorkoutPlanDto>(`/api/v1/workout-plans/${encodeURIComponent(id)}`, {
    title: payload.title.trim(),
    description: payload.description?.trim() || null,
    reviewedByPt: payload.reviewedByPt ?? null,
    items: payload.items,
  })
}

export function publishWorkoutPlanApi(
  id: string,
  reviewedByPt: boolean,
): Promise<WorkoutPlanDto> {
  return apiPost<WorkoutPlanDto>(
    `/api/v1/workout-plans/${encodeURIComponent(id)}/publish`,
    { reviewedByPt },
  )
}

export function getMemberActiveWorkoutPlanApi(): Promise<MemberActiveWorkoutPlanResponse> {
  return apiGet<MemberActiveWorkoutPlanResponse>('/api/v1/member/workout-plans')
}
