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
  activeInjuryLabels?: string[]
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

export const WORKOUT_SET_SYNC_STATUSES = [
  'Created',
  'DuplicateSkipped',
  'Updated',
  'Conflict',
] as const

export type WorkoutSetSyncStatus = (typeof WORKOUT_SET_SYNC_STATUSES)[number]

export interface PlannedExerciseTargetPayload {
  exerciseId: string
  targetSets: number
}

export interface StartWorkoutSessionPayload {
  planId?: string | null
  bookingId?: string | null
  note?: string | null
  dayIndex?: number | null
  plannedExercises?: PlannedExerciseTargetPayload[] | null
}

export interface RestTimerResponseDto {
  serverNowUtc: string
  endTimeUtc: string
  restSeconds: number
}

export interface WorkoutSetSyncItemPayload {
  clientUuid: string
  exerciseId: string
  substitutedFromExerciseId?: string | null
  setNo: number
  reps: number
  weightKg: number
  rpe?: number | null
  note?: string | null
  completedAt: string
  forceOverwrite: boolean
}

export interface WorkoutSetDto {
  id: string
  sessionId: string
  clientUuid: string
  exerciseId: string
  exerciseName: string
  substitutedFromExerciseId: string | null
  substitutedFromExerciseName: string | null
  setNo: number
  reps: number
  weightKg: number
  rpe: number | null
  note: string | null
  completedAt: string
  syncedAt: string
}

export interface WorkoutSetSyncResultItemDto {
  clientUuid: string
  status: WorkoutSetSyncStatus | string
  message: string | null
  serverSet: WorkoutSetDto | null
}

export interface SyncWorkoutSetsResponseDto {
  sessionId: string
  serverNowUtc: string
  createdCount: number
  duplicateSkippedCount: number
  updatedCount: number
  conflictCount: number
  results: WorkoutSetSyncResultItemDto[]
}

export interface WorkoutSessionDto {
  id: string
  memberId: string
  planId: string | null
  planTitle: string | null
  bookingId: string | null
  startedAt: string
  finishedAt: string | null
  vietnamDate: string
  note: string | null
  isUnlimitedDuration: boolean
  sets: WorkoutSetDto[]
  plannedExerciseCount: number
  completedExerciseCount: number
  isDailyPlanCompleted: boolean
}

export interface SafeAlternativeExerciseDto {
  id: string
  code: string
  name: string
  primaryMuscle: string
  primaryMuscleLabel: string
  difficulty: string
  difficultyLabel: string
  setupGuide: string
  videoUrl: string | null
  thumbnailUrl: string | null
  equipmentId: string | null
  equipmentCode: string | null
  equipmentName: string | null
  equipmentStatus: string | null
  equipmentStatusLabel: string | null
}

export interface SafeAlternativesResponseDto {
  sourceExerciseId: string
  sourceExerciseName: string
  primaryMuscle: string
  primaryMuscleLabel: string
  excludedInjuryLabels: string[]
  originalPlanUnchanged: boolean
  alternatives: SafeAlternativeExerciseDto[]
}

export interface StreakResultDto {
  currentStreak: number
  longestStreak: number
  lastActiveDate: string | null
  totalActiveDays: number
}

export interface ExerciseProgressPointDto {
  vietnamDate: string
  maxWeightKg: number
  totalVolumeKg: number
  totalSets: number
  totalReps: number
}

export interface ExerciseProgressSummaryDto {
  exerciseId: string
  exerciseCode: string
  exerciseName: string
  primaryMuscleLabel: string
  bestWeightKg: number
  bestVolumeKg: number
  totalSetsLogged: number
  points: ExerciseProgressPointDto[]
}

export interface RecentWorkoutSessionSummaryDto {
  id: string
  vietnamDate: string
  startedAt: string
  finishedAt: string | null
  planId: string | null
  planTitle: string | null
  setCount: number
  totalVolumeKg: number
  note: string | null
  plannedExerciseCount: number
  completedExerciseCount: number
  isDailyPlanCompleted: boolean
}

export interface MemberProgressResponseDto {
  memberId: string
  memberName: string
  todayVietnam: string
  streak: StreakResultDto
  recentSessions: RecentWorkoutSessionSummaryDto[]
  exerciseProgress: ExerciseProgressSummaryDto[]
}

export function startWorkoutSessionApi(
  payload: StartWorkoutSessionPayload = {},
): Promise<WorkoutSessionDto> {
  return apiPost<WorkoutSessionDto>('/api/v1/workout-sessions', {
    planId: payload.planId ?? null,
    bookingId: payload.bookingId ?? null,
    note: payload.note?.trim() || null,
    dayIndex: payload.dayIndex ?? null,
    plannedExercises: payload.plannedExercises ?? null,
  })
}

export function finishWorkoutSessionApi(
  sessionId: string,
  note?: string | null,
): Promise<WorkoutSessionDto> {
  return apiPost<WorkoutSessionDto>(
    `/api/v1/workout-sessions/${encodeURIComponent(sessionId)}/finish`,
    { note: note?.trim() || null },
  )
}

export function startRestTimerApi(
  sessionId: string,
  restSeconds: number,
): Promise<RestTimerResponseDto> {
  return apiPost<RestTimerResponseDto>(
    `/api/v1/workout-sessions/${encodeURIComponent(sessionId)}/rest-timer`,
    { restSeconds },
  )
}

export function syncWorkoutSetsApi(
  sessionId: string,
  sets: WorkoutSetSyncItemPayload[],
): Promise<SyncWorkoutSetsResponseDto> {
  return apiPost<SyncWorkoutSetsResponseDto>(
    `/api/v1/workout-sessions/${encodeURIComponent(sessionId)}/sets/sync`,
    { sets },
  )
}

export function getWorkoutSessionByIdApi(sessionId: string): Promise<WorkoutSessionDto> {
  return apiGet<WorkoutSessionDto>(
    `/api/v1/workout-sessions/${encodeURIComponent(sessionId)}`,
  )
}

export function getSafeExerciseAlternativesApi(
  exerciseId: string,
): Promise<SafeAlternativesResponseDto> {
  return apiGet<SafeAlternativesResponseDto>(
    `/api/v1/exercises/${encodeURIComponent(exerciseId)}/alternatives`,
  )
}

export function getMemberProgressApi(
  memberId: string,
): Promise<MemberProgressResponseDto> {
  return apiGet<MemberProgressResponseDto>(
    `/api/v1/members/${encodeURIComponent(memberId)}/progress`,
  )
}
