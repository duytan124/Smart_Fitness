import { apiDelete, apiGet, apiPost, apiPut } from './api'
import type { NotificationDto } from './notificationApi'

export interface WaterLogEntryDto {
  id: string
  amountMl: number
  createdAt: string
}

export interface WaterReminderSettingsDto {
  enabled: boolean
  intervalMinutes: number
  startHour: number
  endHour: number
  lastSentAt: string | null
  activePushSubscriptionCount: number
}

export interface DailyWaterSummaryDto {
  date: string
  consumedMl: number
  targetMl: number
  remainingMl: number
  entries: WaterLogEntryDto[]
  reminder: WaterReminderSettingsDto
  sourceNoteVi: string
}

export interface UpdateWaterReminderPayload {
  enabled: boolean
  intervalMinutes: number
  startHour: number
  endHour: number
}

export interface MealPhotoUploadResultDto {
  objectKey: string
  previewUrl: string
  sizeBytes: number
  contentType: string
  mealType: string | null
  logDate: string
  uploadedAt: string
}

export interface StravaStatusDto {
  connected: boolean
  oAuthClientConfigured: boolean
  athleteId: string | null
  athleteName: string | null
  mode: string | null
  connectedAt: string | null
}

export interface StravaAuthorizeUrlDto {
  authorizeUrl: string
  state: string
  isSandboxFallback: boolean
}

export function getWaterSummaryApi(date?: string): Promise<DailyWaterSummaryDto> {
  const query = date ? `?date=${encodeURIComponent(date)}` : ''
  return apiGet<DailyWaterSummaryDto>(`/api/v1/member/pwa/water${query}`)
}

export function addWaterIntakeApi(amountMl: number, date?: string): Promise<DailyWaterSummaryDto> {
  return apiPost<DailyWaterSummaryDto>('/api/v1/member/pwa/water/add', {
    amountMl,
    ...(date ? { date } : {}),
  })
}

export function undoWaterIntakeApi(date?: string): Promise<DailyWaterSummaryDto> {
  return apiPost<DailyWaterSummaryDto>('/api/v1/member/pwa/water/undo', {
    ...(date ? { date } : {}),
  })
}

export function getWaterReminderApi(): Promise<WaterReminderSettingsDto> {
  return apiGet<WaterReminderSettingsDto>('/api/v1/member/pwa/water-reminder')
}

export function updateWaterReminderApi(
  payload: UpdateWaterReminderPayload,
): Promise<WaterReminderSettingsDto> {
  return apiPut<WaterReminderSettingsDto>('/api/v1/member/pwa/water-reminder', {
    enabled: payload.enabled,
    intervalMinutes: payload.intervalMinutes,
    startHour: payload.startHour,
    endHour: payload.endHour,
  })
}

export function dispatchWaterReminderTestApi(): Promise<NotificationDto> {
  return apiPost<NotificationDto>('/api/v1/member/pwa/water-reminder/test')
}

export function uploadMealPhotoApi(
  file: File,
  mealType?: string,
  logDate?: string,
): Promise<MealPhotoUploadResultDto> {
  const formData = new FormData()
  formData.append('file', file)
  if (mealType) {
    formData.append('mealType', mealType)
  }
  if (logDate) {
    formData.append('logDate', logDate)
  }
  return apiPost<MealPhotoUploadResultDto>('/api/v1/member/pwa/meal-photo', formData)
}

export function getStravaStatusApi(): Promise<StravaStatusDto> {
  return apiGet<StravaStatusDto>('/api/v1/integrations/strava/status')
}

export function getStravaAuthorizeUrlApi(redirectUri: string): Promise<StravaAuthorizeUrlDto> {
  return apiGet<StravaAuthorizeUrlDto>(
    `/api/v1/integrations/strava/authorize-url?redirectUri=${encodeURIComponent(redirectUri)}`,
  )
}

export function exchangeStravaCodeApi(
  code: string,
  state?: string | null,
  redirectUri?: string | null,
): Promise<StravaStatusDto> {
  return apiPost<StravaStatusDto>('/api/v1/integrations/strava/exchange', {
    code,
    state: state ?? null,
    redirectUri: redirectUri ?? null,
  })
}

export function disconnectStravaApi(): Promise<StravaStatusDto> {
  return apiDelete<StravaStatusDto>('/api/v1/integrations/strava')
}
