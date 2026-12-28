import { apiGet, apiPatch, apiPost } from './api'

export const MUSCLE_GROUPS = [
  'Chest',
  'Back',
  'Legs',
  'Shoulders',
  'Arms',
  'Core',
  'Cardio',
  'FullBody',
] as const

export type MuscleGroup = (typeof MUSCLE_GROUPS)[number]

export const MUSCLE_GROUP_LABELS = {
  Chest: 'Ngực',
  Back: 'Lưng',
  Legs: 'Chân',
  Shoulders: 'Vai',
  Arms: 'Tay',
  Core: 'Cơ bụng / Core',
  Cardio: 'Cardio / Tim mạch',
  FullBody: 'Toàn thân',
} as const satisfies Record<MuscleGroup, string>

export const MUSCLE_GROUP_OPTIONS = [
  { value: 'Chest', label: 'Ngực' },
  { value: 'Back', label: 'Lưng' },
  { value: 'Legs', label: 'Chân' },
  { value: 'Shoulders', label: 'Vai' },
  { value: 'Arms', label: 'Tay' },
  { value: 'Core', label: 'Cơ bụng / Core' },
  { value: 'Cardio', label: 'Cardio / Tim mạch' },
  { value: 'FullBody', label: 'Toàn thân' },
] as const

export const EXERCISE_DIFFICULTIES = ['Beginner', 'Intermediate', 'Advanced'] as const

export type ExerciseDifficulty = (typeof EXERCISE_DIFFICULTIES)[number]

export const EXERCISE_DIFFICULTY_LABELS = {
  Beginner: 'Cơ bản',
  Intermediate: 'Trung cấp',
  Advanced: 'Nâng cao',
} as const satisfies Record<ExerciseDifficulty, string>

export const EXERCISE_DIFFICULTY_OPTIONS = [
  { value: 'Beginner', label: 'Cơ bản' },
  { value: 'Intermediate', label: 'Trung cấp' },
  { value: 'Advanced', label: 'Nâng cao' },
] as const

export const MAX_EXERCISE_VIDEO_BYTES = 15 * 1024 * 1024

export const SEEDED_EXERCISE_CODES: ReadonlySet<string> = new Set([
  // Chân (6)
  'EX-BB-SQUAT',
  'EX-FRONT-SQUAT',
  'EX-LEG-PRESS',
  'EX-SMITH-LUNGE',
  'EX-LEG-CURL',
  'EX-RDL-DB',
  // Ngực (5)
  'EX-BB-BENCH',
  'EX-DB-INCLINE',
  'EX-PEC-FLY',
  'EX-CABLE-FLY',
  'EX-PUSHUP',
  // Lưng (5)
  'EX-LAT-PULLDOWN',
  'EX-SEATED-ROW',
  'EX-CONV-DEADLIFT',
  'EX-DB-ROW',
  'EX-SUPERMAN',
  // Vai (4)
  'EX-MACHINE-OHP',
  'EX-BB-OHP',
  'EX-DB-LATERAL',
  'EX-CABLE-FACEPULL',
  // Tay (4)
  'EX-DB-CURL',
  'EX-CABLE-PUSHDOWN',
  'EX-HAMMER-CURL',
  'EX-SMITH-CLOSE-GRIP',
  // Core (4)
  'EX-PLANK',
  'EX-CABLE-CRUNCH',
  'EX-DEAD-BUG',
  'EX-SIDE-PLANK',
  // Cardio (4)
  'EX-TREAD-WALK',
  'EX-TREAD-HIIT',
  'EX-BIKE-ENDURANCE',
  'EX-OLDMILL-JOG',
  // Toàn thân (3)
  'EX-BURPEE',
  'EX-BW-SQUAT-HOLD',
  'EX-GOOD-MORNING',
])

export function resolveExerciseVideoUrl(
  code: string | null | undefined,
  videoUrl: string | null | undefined,
): string | null {
  if (videoUrl && videoUrl.trim().length > 0) {
    return videoUrl.trim()
  }
  const normalized = code?.trim().toUpperCase()
  if (normalized && SEEDED_EXERCISE_CODES.has(normalized)) {
    return `/videos/exercises/${normalized.toLowerCase()}.mp4`
  }
  return null
}

export function resolveExerciseThumbnailUrl(
  code: string | null | undefined,
  thumbnailUrl: string | null | undefined,
): string | null {
  if (thumbnailUrl && thumbnailUrl.trim().length > 0) {
    return thumbnailUrl.trim()
  }
  const normalized = code?.trim().toUpperCase()
  if (normalized && SEEDED_EXERCISE_CODES.has(normalized)) {
    return `/videos/exercises/${normalized.toLowerCase()}.jpg`
  }
  return null
}

export const SEEDED_FOOD_CODES: ReadonlySet<string> = new Set([
  'FOOD-PHO-BO-TAI',
  'FOOD-BANH-MI-TRUNG',
  'FOOD-BUN-GA-NUONG',
  'FOOD-CHAO-YEN-MACH-GA',
  'FOOD-YEN-MACH',
  'FOOD-TRUNG-GA-LUOC',
  'FOOD-COM-TRANG',
  'FOOD-COM-GAO-LUT',
  'FOOD-UC-GA-LUOC',
  'FOOD-BO-XAO-BONG-CAI',
  'FOOD-CA-BASA-NUONG',
  'FOOD-CA-HOI-AP-CHAO',
  'FOOD-TOM-HAP',
  'FOOD-DAU-HU-NON',
  'FOOD-RAU-CU-LUOC',
  'FOOD-WHEY-PROTEIN',
  'FOOD-KHOAI-LANG-LUOC',
  'FOOD-CHUOI-CHIN',
  'FOOD-SUA-DAU-NANH',
  'FOOD-SUA-CHUA-HY-LAP',
  'FOOD-BO-MIENG-TUOI',
  'FOOD-TAO-XANH',
  'FOOD-HAT-DIEU',
  'FOOD-HANH-NHAN',
  'FOOD-EC-BANH-MI-BO-TRUNG',
  'FOOD-EC-OP-LA-TRONG-TRANG',
  'FOOD-EC-BANH-KEP-YEN-MACH',
  'FOOD-EC-CA-HOI-MANG-TAY',
  'FOOD-EC-UC-GA-SOT-TIEU',
  'FOOD-EC-BO-AP-CHAO-KHOAI',
  'FOOD-EC-SALAD-UC-GA-BO',
  'FOOD-EC-SALAD-CA-NGU',
  'FOOD-EC-CA-RO-PHI-NUONG',
  'FOOD-EC-POKE-CA-HOI-BO',
  'FOOD-EC-SUA-CHUA-GRANOLA',
  'FOOD-EC-BANH-GAO-BO-DAU',
  'FOOD-EC-DAU-NANH-EDAMAME',
  'FOOD-EC-YEN-MACH-CHIA',
  'FOOD-EC-MI-NGUYEN-CAM-TOM',
  'FOOD-EC-SMOOTHIE-WHEY',
  'FOOD-EC-WRAP-UC-GA',
  'FOOD-EC-CA-THU-NUONG-QUINOA',
  'FOOD-EC-SUP-BI-DO-UC-GA',
  'FOOD-VN-GOI-CUON-TOM-THIT',
  'FOOD-VN-HU-TIEU-NAM-VANG',
  'FOOD-VN-PHO-GA-TA',
  'FOOD-VN-BUN-CHA-HA-NOI',
  'FOOD-VN-CANH-CHUA-CA-LOC',
  'FOOD-VN-MI-QUANG-GA',
  'FOOD-VN-MUC-HAP-GUNG',
  'FOOD-VG-DAU-HU-AP-CHAO-NAM',
  'FOOD-VG-COM-GAO-LUT-TEMPEH',
  'FOOD-VG-SALAD-DAU-GA-QUINOA',
  'FOOD-VG-CHAO-YEN-MACH-NAM',
  'FOOD-VG-MIEN-TRON-NAM-RAU',
  'FOOD-SN-THANH-PROTEIN-YMC',
  'FOOD-SN-TAO-BO-HANH-NHAN',
  'FOOD-SN-TRUNG-CUT-LUOC',
  'FOOD-SN-PHOMAI-COTTAGE-DAU',
  'FOOD-SN-SUA-TUOI-KHONG-DUONG',
])

export function resolveFoodImageUrl(
  code: string | null | undefined,
  imageUrl?: string | null,
): string | null {
  if (imageUrl && imageUrl.trim().length > 0) {
    return imageUrl.trim()
  }
  const normalized = code?.trim().toUpperCase()
  if (normalized && SEEDED_FOOD_CODES.has(normalized)) {
    return `/images/foods/${normalized.toLowerCase()}.jpg`
  }
  return null
}

export interface ExerciseContraindicationDto {
  code: string
  labelVi: string
}

export interface ExerciseDto {
  id: string
  code: string
  name: string
  equipmentId: string | null
  equipmentCode: string | null
  equipmentName: string | null
  equipmentStatus: string | null
  equipmentStatusLabel: string | null
  primaryMuscle: MuscleGroup | string
  primaryMuscleLabel: string
  secondaryMuscles: string[]
  difficulty: ExerciseDifficulty | string
  difficultyLabel: string
  setupGuide: string
  videoUrl: string | null
  thumbnailUrl: string | null
  isActive: boolean
  contraindications: ExerciseContraindicationDto[]
  createdAt: string
  updatedAt: string
}

export interface EquipmentExerciseItemDto {
  id: string
  code: string
  name: string
  primaryMuscle: MuscleGroup | string
  primaryMuscleLabel: string
  secondaryMuscles: string[]
  difficulty: ExerciseDifficulty | string
  difficultyLabel: string
  setupGuide: string
  videoUrl: string | null
  thumbnailUrl: string | null
  contraindications: ExerciseContraindicationDto[]
  hasInjuryWarning: boolean
  matchedInjuries: ExerciseContraindicationDto[]
  equipmentUnavailable: boolean
}

export interface EquipmentLookupSummaryDto {
  id: string
  code: string
  name: string
  zone: string
  description: string | null
  status: string
  statusLabel: string
  isDecommissioned: boolean
  message: string | null
}

export interface EquipmentExercisesResponseDto {
  equipment: EquipmentLookupSummaryDto
  isDecommissioned: boolean
  equipmentUnavailable: boolean
  warningMessage: string | null
  exercises: EquipmentExerciseItemDto[]
}

export interface FoodItemDto {
  id: string
  code: string
  name: string
  servingUnit: string
  calories: number
  proteinG: number
  carbG: number
  fatG: number
  mealTags: string[]
  isSnackAllowed: boolean
  isActive: boolean
  createdAt: string
  imageUrl?: string | null
}

export interface ListExercisesParams {
  muscleGroup?: MuscleGroup | ''
  equipmentId?: string
  search?: string
  includeInactive?: boolean
}

export interface CreateExercisePayload {
  code: string
  name: string
  equipmentId?: string | null
  primaryMuscle: MuscleGroup
  secondaryMuscles?: string[]
  difficulty: ExerciseDifficulty
  setupGuide: string
  contraindicationCodes?: string[]
  isActive?: boolean
}

export interface UpdateExercisePayload {
  name?: string
  equipmentId?: string | null
  clearEquipment?: boolean
  primaryMuscle?: MuscleGroup
  secondaryMuscles?: string[]
  difficulty?: ExerciseDifficulty
  setupGuide?: string
  isActive?: boolean
  contraindicationCodes?: string[]
}

export function getMuscleGroupLabel(value: string): string {
  if (value in MUSCLE_GROUP_LABELS) {
    return MUSCLE_GROUP_LABELS[value as MuscleGroup]
  }
  return value
}

export function getDifficultyLabel(value: string): string {
  if (value in EXERCISE_DIFFICULTY_LABELS) {
    return EXERCISE_DIFFICULTY_LABELS[value as ExerciseDifficulty]
  }
  return value
}

export function getDifficultyVariant(
  value: string,
): 'success' | 'warning' | 'destructive' | 'secondary' {
  if (value === 'Beginner') return 'success'
  if (value === 'Intermediate') return 'warning'
  if (value === 'Advanced') return 'destructive'
  return 'secondary'
}

export function listExercisesApi(params?: ListExercisesParams): Promise<ExerciseDto[]> {
  const query = new URLSearchParams()
  if (params?.muscleGroup) query.set('muscleGroup', params.muscleGroup)
  if (params?.equipmentId) query.set('equipmentId', params.equipmentId)
  if (params?.search?.trim()) query.set('search', params.search.trim())
  if (params?.includeInactive) query.set('includeInactive', 'true')
  const suffix = query.toString()
  return apiGet<ExerciseDto[]>(`/api/v1/exercises${suffix ? `?${suffix}` : ''}`)
}

export function getExercisesByEquipmentCodeApi(
  code: string,
): Promise<EquipmentExercisesResponseDto> {
  return apiGet<EquipmentExercisesResponseDto>(
    `/api/v1/equipment/by-code/${encodeURIComponent(code.trim().toUpperCase())}/exercises`,
  )
}

export function listFoodItemsApi(params?: {
  snackOnly?: boolean
  search?: string
}): Promise<FoodItemDto[]> {
  const query = new URLSearchParams()
  if (params?.snackOnly) query.set('snackOnly', 'true')
  if (params?.search?.trim()) query.set('search', params.search.trim())
  const suffix = query.toString()
  return apiGet<FoodItemDto[]>(`/api/v1/foods${suffix ? `?${suffix}` : ''}`)
}

export function createExerciseApi(payload: CreateExercisePayload): Promise<ExerciseDto> {
  return apiPost<ExerciseDto>('/api/v1/admin/exercises', {
    code: payload.code.trim().toUpperCase(),
    name: payload.name.trim(),
    equipmentId: payload.equipmentId || null,
    primaryMuscle: payload.primaryMuscle,
    secondaryMuscles: payload.secondaryMuscles ?? [],
    difficulty: payload.difficulty,
    setupGuide: payload.setupGuide.trim(),
    contraindicationCodes: payload.contraindicationCodes ?? [],
    isActive: payload.isActive ?? true,
  })
}

export function updateExerciseApi(
  id: string,
  payload: UpdateExercisePayload,
): Promise<ExerciseDto> {
  return apiPatch<ExerciseDto>(`/api/v1/admin/exercises/${encodeURIComponent(id)}`, {
    ...(payload.name !== undefined ? { name: payload.name.trim() } : {}),
    ...(payload.clearEquipment
      ? { clearEquipment: true }
      : payload.equipmentId
        ? { equipmentId: payload.equipmentId }
        : {}),
    ...(payload.primaryMuscle !== undefined ? { primaryMuscle: payload.primaryMuscle } : {}),
    ...(payload.secondaryMuscles !== undefined
      ? { secondaryMuscles: payload.secondaryMuscles }
      : {}),
    ...(payload.difficulty !== undefined ? { difficulty: payload.difficulty } : {}),
    ...(payload.setupGuide !== undefined ? { setupGuide: payload.setupGuide.trim() } : {}),
    ...(payload.isActive !== undefined ? { isActive: payload.isActive } : {}),
    ...(payload.contraindicationCodes !== undefined
      ? { contraindicationCodes: payload.contraindicationCodes }
      : {}),
  })
}

export function uploadExerciseVideoApi(id: string, file: File): Promise<ExerciseDto> {
  const formData = new FormData()
  formData.append('file', file)
  return apiPost<ExerciseDto>(
    `/api/v1/admin/exercises/${encodeURIComponent(id)}/video`,
    formData,
  )
}
