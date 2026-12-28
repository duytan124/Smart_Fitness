import { apiDelete, apiGet, apiPatch, apiPost } from './api'

export const MEAL_TYPES = [
  'Breakfast',
  'MorningSnack',
  'Lunch',
  'Snack',
  'Dinner',
  'EveningSnack',
] as const

export type MealType = (typeof MEAL_TYPES)[number]

export const SNACK_MEAL_TYPES = ['MorningSnack', 'Snack', 'EveningSnack'] as const

export type SnackMealType = (typeof SNACK_MEAL_TYPES)[number]

export function isSnackMealType(value: string): boolean {
  return value === 'Snack' || value === 'MorningSnack' || value === 'EveningSnack'
}

export const MEAL_TYPE_LABELS = {
  Breakfast: 'Bữa sáng',
  MorningSnack: 'Phụ sáng',
  Lunch: 'Bữa trưa',
  Snack: 'Phụ chiều',
  Dinner: 'Bữa tối',
  EveningSnack: 'Phụ tối',
} as const satisfies Record<MealType, string>

export const MEAL_TYPE_OPTIONS = [
  { value: 'Breakfast', label: 'Bữa sáng' },
  { value: 'MorningSnack', label: 'Phụ sáng' },
  { value: 'Lunch', label: 'Bữa trưa' },
  { value: 'Snack', label: 'Phụ chiều' },
  { value: 'Dinner', label: 'Bữa tối' },
  { value: 'EveningSnack', label: 'Phụ tối' },
] as const

export interface NutritionSourceDto {
  order: number
  code: string
  title: string
  reference: string
}

export interface DailyNutritionTargetDto {
  id: string
  memberId: string
  targetDate: string
  isToday: boolean
  isTrainingDay: boolean
  isUnder18: boolean
  pal: number
  goalSnapshot: string
  goalSnapshotLabel: string
  targetKcal: number | null
  proteinG: number | null
  carbG: number | null
  fatG: number | null
  waterMl: number
  bmiAdjustedClampApplied: boolean
  formulaVersion: string
  sources: NutritionSourceDto[]
  weeklyActivityNoteVi: string
  guidanceVi: string
  createdAt: string
}

export interface DailyIntakeLogDto {
  id: string
  memberId: string
  logDate: string
  mealType: MealType | string
  mealTypeLabel: string
  foodItemId: string
  foodCode: string
  foodName: string
  servingUnit: string
  isSnackAllowed: boolean
  servings: number
  kcal: number
  proteinG: number
  carbG: number
  fatG: number
  loggedAt: string
  foodImageUrl?: string | null
}

export interface DailyIntakeTotalsDto {
  totalKcal: number
  totalProteinG: number
  totalCarbG: number
  totalFatG: number
}

export interface DailyIntakePercentagesDto {
  kcalPercent: number | null
  proteinPercent: number | null
  carbPercent: number | null
  fatPercent: number | null
}

export interface DailyNutritionSummaryDto {
  date: string
  isToday: boolean
  isProfileComplete: boolean
  promptMessageVi: string | null
  target: DailyNutritionTargetDto | null
  intakeLogs: DailyIntakeLogDto[]
  totals: DailyIntakeTotalsDto
  percentages: DailyIntakePercentagesDto
}

export interface LogIntakePayload {
  logDate?: string
  mealType: MealType
  foodItemId: string
  servings: number
}

export interface UpdateIntakePayload {
  foodItemId?: string
  servings?: number
}

const vietnamDateInputFormatter = new Intl.DateTimeFormat('en-CA', {
  timeZone: 'Asia/Ho_Chi_Minh',
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
})

/**
 * Trả về ngày hôm nay theo múi giờ Việt Nam (Asia/Ho_Chi_Minh) ở định dạng YYYY-MM-DD.
 */
export function getTodayVietnamDateIso(): string {
  return vietnamDateInputFormatter.format(new Date())
}

export function getMealTypeLabel(value: string): string {
  if (value in MEAL_TYPE_LABELS) {
    return MEAL_TYPE_LABELS[value as MealType]
  }
  return value
}

export function getDailyTargetApi(params?: {
  date?: string
  isTrainingDay?: boolean
}): Promise<DailyNutritionTargetDto> {
  const query = new URLSearchParams()
  if (params?.date) query.set('date', params.date)
  if (typeof params?.isTrainingDay === 'boolean') {
    query.set('isTrainingDay', String(params.isTrainingDay))
  }
  const suffix = query.toString()
  return apiGet<DailyNutritionTargetDto>(`/api/v1/nutrition/targets${suffix ? `?${suffix}` : ''}`)
}

export function updateTodayDayTypeApi(isTrainingDay: boolean): Promise<DailyNutritionTargetDto> {
  return apiPatch<DailyNutritionTargetDto>('/api/v1/nutrition/targets/today/day-type', {
    isTrainingDay,
  })
}

export function logIntakeApi(payload: LogIntakePayload): Promise<DailyIntakeLogDto> {
  return apiPost<DailyIntakeLogDto>('/api/v1/nutrition/intake', {
    ...(payload.logDate ? { logDate: payload.logDate } : {}),
    mealType: payload.mealType,
    foodItemId: payload.foodItemId,
    servings: payload.servings,
  })
}

export function updateIntakeApi(
  id: string,
  payload: UpdateIntakePayload,
): Promise<DailyIntakeLogDto> {
  return apiPatch<DailyIntakeLogDto>(`/api/v1/nutrition/intake/${encodeURIComponent(id)}`, {
    ...(payload.foodItemId ? { foodItemId: payload.foodItemId } : {}),
    ...(typeof payload.servings === 'number' ? { servings: payload.servings } : {}),
  })
}

export function deleteIntakeApi(id: string): Promise<void> {
  return apiDelete<void>(`/api/v1/nutrition/intake/${encodeURIComponent(id)}`)
}

export function getDailySummaryApi(date?: string): Promise<DailyNutritionSummaryDto> {
  const query = new URLSearchParams()
  if (date) query.set('date', date)
  const suffix = query.toString()
  return apiGet<DailyNutritionSummaryDto>(`/api/v1/nutrition/summary${suffix ? `?${suffix}` : ''}`)
}

export function getMemberDailySummaryApi(
  memberId: string,
  date?: string,
): Promise<DailyNutritionSummaryDto> {
  const query = new URLSearchParams()
  if (date) query.set('date', date)
  const suffix = query.toString()
  return apiGet<DailyNutritionSummaryDto>(
    `/api/v1/members/${encodeURIComponent(memberId)}/nutrition/summary${suffix ? `?${suffix}` : ''}`,
  )
}

export const AI_MEDICAL_DISCLAIMER_VI =
  'Nội dung chỉ mang tính tham khảo hỗ trợ tập luyện và dinh dưỡng, không thay thế chẩn đoán hay tư vấn y khoa chuyên nghiệp.' as const

export const AI_DISCLOSURE_VI =
  'Nội dung này được tạo tự động bởi hệ thống AI (Smart Fitness).' as const

export const AI_ESCALATION_HINT_VI =
  'Nếu bạn có bệnh lý nền, đau cấp tính hoặc cần giáo án cá nhân hóa sâu hơn, hãy trao đổi trực tiếp với Huấn luyện viên (PT) hoặc quầy Lễ tân.' as const

export type AiRoadmapSource = 'Gemini' | 'TemplateFallback'

export interface AiRoadmapExerciseDto {
  exerciseId: string
  exerciseName: string
  primaryMuscle: string
  primaryMuscleLabel: string
  sets: number
  reps: string
  restSeconds: number
  note: string | null
}

export interface AiRoadmapWorkoutDayDto {
  dayIndex: number
  focus: string
  exercises: AiRoadmapExerciseDto[]
}

export interface AiRoadmapMealSuggestionDto {
  mealType: MealType | string
  mealTypeLabel: string
  foodId: string
  foodName: string
  servingUnit: string
  servings: number
  note: string | null
}

export interface AiRoadmapPayloadDto {
  summary: string
  targetKcal: number | null
  proteinG: number | null
  carbG: number | null
  fatG: number | null
  workoutDays: AiRoadmapWorkoutDayDto[]
  mealSuggestions: AiRoadmapMealSuggestionDto[]
}

export interface AiRoadmapDto {
  id: string
  memberId: string
  generatedSource: AiRoadmapSource | string
  generatedSourceLabel: string
  isUnder18: boolean
  daysPerWeek: number
  payload: AiRoadmapPayloadDto
  disclaimerVi: string
  aiDisclosureVi: string
  escalationHintVi: string
  droppedUnsafeExerciseCount: number
  createdAt: string
}

export interface AiRoadmapQuotaDto {
  usageDate: string
  dailyLimit: number
  usedToday: number
  remainingToday: number
}

export function generateAiRoadmapApi(daysPerWeek: number): Promise<AiRoadmapDto> {
  return apiPost<AiRoadmapDto>('/api/v1/ai/roadmap', { daysPerWeek })
}

export async function getLatestAiRoadmapApi(): Promise<AiRoadmapDto | null> {
  const result = await apiGet<AiRoadmapDto | undefined>('/api/v1/ai/roadmap/latest')
  return result ?? null
}

export function getAiRoadmapQuotaApi(): Promise<AiRoadmapQuotaDto> {
  return apiGet<AiRoadmapQuotaDto>('/api/v1/ai/roadmap/quota')
}

export type AiChatSender = 'User' | 'Assistant'
export type AiChatTier = 'Public' | 'Full'

export interface AiChatMessageDto {
  id: number
  sender: AiChatSender | string
  content: string
  isFallback: boolean
  isMedicalRefusal: boolean
  visibilityTier: AiChatTier | string
  createdAt: string
}

export interface AiChatHistoryDto {
  items: AiChatMessageDto[]
  hasMore: boolean
  nextBeforeId: number | null
  tier: AiChatTier | string
  tierLabel: string
}

export interface AiChatReplyDto {
  userMessage: AiChatMessageDto
  assistantMessage: AiChatMessageDto
  tier: AiChatTier | string
  tierLabel: string
  disclaimerVi: string
  aiDisclosureVi: string
  escalationHintVi: string
  matchedDocTitles: string[]
  fromCache: boolean
}

export function listAiChatMessagesApi(params?: {
  beforeId?: number | null
  limit?: number
}): Promise<AiChatHistoryDto> {
  const query = new URLSearchParams()
  if (typeof params?.beforeId === 'number' && params.beforeId > 0) {
    query.set('beforeId', String(params.beforeId))
  }
  if (typeof params?.limit === 'number' && params.limit > 0) {
    query.set('limit', String(params.limit))
  }
  const suffix = query.toString()
  return apiGet<AiChatHistoryDto>(`/api/v1/ai/chat/messages${suffix ? `?${suffix}` : ''}`)
}

export function sendAiChatMessageApi(question: string): Promise<AiChatReplyDto> {
  return apiPost<AiChatReplyDto>('/api/v1/ai/chat', { question })
}
