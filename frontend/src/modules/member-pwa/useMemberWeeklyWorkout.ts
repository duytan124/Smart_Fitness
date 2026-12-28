import { computed, ref } from 'vue'
import {
  deleteWorkoutSet,
  enqueueWorkoutSet,
  ensurePersistentStorage,
  getPendingWorkoutSets,
  loadWeeklyWorkoutCache,
  markWorkoutSetSynced,
  pendingSetsCount,
  refreshPendingSetsCount,
  saveWeeklyWorkoutCache,
  type OfflineWorkoutSetRecord,
} from '@/platform/offlineDb'
import {
  listExercisesApi,
  resolveExerciseThumbnailUrl,
  resolveExerciseVideoUrl,
  type ExerciseDto,
} from '@/services/exerciseApi'
import { getLatestAiRoadmapApi, type AiRoadmapDto } from '@/services/nutritionApi'
import { listMyInjuriesApi, type MemberInjuryDto } from '@/services/profileApi'
import {
  finishWorkoutSessionApi,
  getMemberActiveWorkoutPlanApi,
  getMemberProgressApi,
  startWorkoutSessionApi,
  syncWorkoutSetsApi,
  type MemberProgressResponseDto,
  type PlannedExerciseTargetPayload,
  type WorkoutPlanDto,
  type WorkoutSetSyncItemPayload,
} from '@/services/workoutApi'

export const SUB_MUSCLE_LABELS = [
  'Ngực',
  'Lưng',
  'Đùi trước',
  'Mông',
  'Đùi sau',
  'Vai',
  'Tay trước',
  'Tay sau',
  'Bụng',
  'Bắp chân',
  'Toàn thân',
] as const

export type SubMuscleLabel = (typeof SUB_MUSCLE_LABELS)[number]

export type ExerciseCategoryLabel = 'Sức mạnh' | 'Giãn cơ' | 'Cardio'

export type ExerciseTargetMode = 'reps' | 'time'

export interface WeeklyDaySchedule {
  weekdayIndex: number // 0 = T2 .. 6 = CN
  shortDay: string // T2..CN
  dateNumber: number
  isoDate: string
  isToday: boolean
  focusTitle: string // Push / Pull / Legs / Nghỉ / Giáo án PT
  muscleSubtitle: string
  estimatedMinutes: number
  primaryMuscle: string
  isRestDay: boolean
  completed: boolean
  exercises: WeeklyDayExerciseItem[]
}

export interface WeeklyDayExerciseItem {
  key: string
  exerciseId: string | null
  code: string
  name: string
  rawName: string
  subtitleVi: string
  primaryMuscle: string
  primaryMuscleLabel: string
  subMuscleLabels: SubMuscleLabel[]
  exerciseCategory: ExerciseCategoryLabel
  mode: ExerciseTargetMode
  sets: number
  repCount: number
  durationSeconds: number
  reps: string
  weightKg: number
  restSeconds: number
  tempoEccentric: number // 0 = Tắt
  tempoPause: number
  tempoConcentric: number
  difficulty: 'Beginner' | 'Intermediate' | 'Advanced' | string
  difficultyBadge: 'Dễ' | 'Vừa' | 'Khó'
  equipmentName: string | null
  setupGuide: string
  videoUrl: string | null
  thumbnailUrl: string | null
  contraindicationCodes: string[]
}

export interface CustomDayWorkoutOverride {
  focusTitle: string
  muscleSubtitle: string
  isRestDay: boolean
  items: WeeklyDayExerciseItem[]
}

interface CachedWeeklyBundle {
  activePlan: WorkoutPlanDto | null
  aiRoadmap: AiRoadmapDto | null
  catalog: ExerciseDto[]
  progress: MemberProgressResponseDto | null
  injuries?: MemberInjuryDto[]
  customDays?: Record<number, CustomDayWorkoutOverride>
}

const SHORT_DAYS = ['T2', 'T3', 'T4', 'T5', 'T6', 'T7', 'CN'] as const

export const WEEKDAY_FULL_LABELS: Record<string, string> = {
  T2: 'Thứ Hai',
  T3: 'Thứ Ba',
  T4: 'Thứ Tư',
  T5: 'Thứ Năm',
  T6: 'Thứ Sáu',
  T7: 'Thứ Bảy',
  CN: 'Chủ Nhật',
}

const SPLIT_DEFAULTS: Array<{
  focusTitle: string
  muscleSubtitle: string
  primaryMuscle: string
  filterMuscles: string[]
  isRestDay: boolean
}> = [
  {
    focusTitle: 'Push',
    muscleSubtitle: 'Ngực / Vai / Tay sau',
    primaryMuscle: 'Chest',
    filterMuscles: ['Chest', 'Shoulders', 'Arms'],
    isRestDay: false,
  },
  {
    focusTitle: 'Pull',
    muscleSubtitle: 'Lưng / Xô / Tay trước',
    primaryMuscle: 'Back',
    filterMuscles: ['Back', 'Arms'],
    isRestDay: false,
  },
  {
    focusTitle: 'Legs',
    muscleSubtitle: 'Đùi trước / Mông / Bắp chân',
    primaryMuscle: 'Legs',
    filterMuscles: ['Legs', 'Core'],
    isRestDay: false,
  },
  {
    focusTitle: 'Push',
    muscleSubtitle: 'Ngực trên / Vai giữa / Core',
    primaryMuscle: 'Shoulders',
    filterMuscles: ['Shoulders', 'Chest', 'Core'],
    isRestDay: false,
  },
  {
    focusTitle: 'Pull',
    muscleSubtitle: 'Lưng giữa / Cầu vai / Tay',
    primaryMuscle: 'Back',
    filterMuscles: ['Back', 'Arms', 'Core'],
    isRestDay: false,
  },
  {
    focusTitle: 'Legs',
    muscleSubtitle: 'Đùi sau / Mông / Bụng',
    primaryMuscle: 'Legs',
    filterMuscles: ['Legs', 'Core', 'FullBody'],
    isRestDay: false,
  },
  {
    focusTitle: 'Nghỉ',
    muscleSubtitle: 'Phục hồi chủ động & giãn cơ nhẹ',
    primaryMuscle: 'Core',
    filterMuscles: [],
    isRestDay: true,
  },
]

const CUSTOM_DAYS_STORAGE_PREFIX = 'sf_member_custom_schedule_v1:'
const LOCAL_SESSION_META_PREFIX = 'sf_local_workout_meta_v1:'

export interface LocalWorkoutSessionMeta {
  dayIndex: number
  plannedExercises: PlannedExerciseTargetPayload[]
}

export function saveLocalSessionMeta(sessionId: string, meta: LocalWorkoutSessionMeta): void {
  if (typeof localStorage === 'undefined' || !sessionId.startsWith('local-')) return
  try {
    localStorage.setItem(`${LOCAL_SESSION_META_PREFIX}${sessionId}`, JSON.stringify(meta))
  } catch {
    // Bỏ qua nếu bộ nhớ cục bộ đầy.
  }
}

function takeLocalSessionMeta(sessionId: string): LocalWorkoutSessionMeta | null {
  if (typeof localStorage === 'undefined') return null
  try {
    const key = `${LOCAL_SESSION_META_PREFIX}${sessionId}`
    const raw = localStorage.getItem(key)
    if (!raw) return null
    localStorage.removeItem(key)
    return JSON.parse(raw) as LocalWorkoutSessionMeta
  } catch {
    return null
  }
}

const sharedMemberId = ref<string>('')
const sharedLoading = ref(false)
const sharedSyncing = ref(false)
const sharedActivePlan = ref<WorkoutPlanDto | null>(null)
const sharedAiRoadmap = ref<AiRoadmapDto | null>(null)
const sharedCatalog = ref<ExerciseDto[]>([])
const sharedProgress = ref<MemberProgressResponseDto | null>(null)
const sharedInjuries = ref<MemberInjuryDto[]>([])
const sharedSwaps = ref<Record<string, ExerciseDto>>({})
const sharedDayThemeOverrides = ref<Record<number, number>>({})
const sharedCustomDays = ref<Record<number, CustomDayWorkoutOverride>>({})
let syncListenersBound = false

const sharedActiveInjuryCodes = computed(() => {
  return new Set(
    sharedInjuries.value
      .filter((i) => i.isActive)
      .map((i) => i.injuryCode.trim().toUpperCase()),
  )
})

const UUID_REGEX = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i

export function resolveServerExerciseUuid(exerciseIdOrCode: string): string | null {
  const trimmed = exerciseIdOrCode.trim()
  if (UUID_REGEX.test(trimmed)) {
    return trimmed
  }
  const byCode = sharedCatalog.value.find(
    (e) => e.code.toUpperCase() === trimmed.toUpperCase() || e.id === trimmed,
  )
  return byCode && UUID_REGEX.test(byCode.id) ? byCode.id : null
}

export function mapDifficultyShortVi(difficulty: string): 'Dễ' | 'Vừa' | 'Khó' {
  if (difficulty === 'Beginner' || difficulty === 'Dễ') return 'Dễ'
  if (difficulty === 'Advanced' || difficulty === 'Khó') return 'Khó'
  return 'Vừa'
}

export function difficultyRank(difficulty: string): number {
  const badge = mapDifficultyShortVi(difficulty)
  if (badge === 'Dễ') return 1
  if (badge === 'Khó') return 3
  return 2
}

/**
 * Tách tên bài tập định dạng "Tên tiếng Việt (English Name)" thành tiêu đề chính và phụ đề tiếng Việt.
 */
export function splitExerciseDisplayNames(
  rawName: string,
  fallbackSubtitle: string,
): { title: string; subtitleVi: string } {
  const trimmed = (rawName || '').trim()
  const match = trimmed.match(/^(.+?)\s*\(([A-Za-z0-9][A-Za-z0-9\s\-/'&.,]+)\)\s*$/)
  if (match && match[1] && match[2]) {
    return {
      title: match[2].trim(),
      subtitleVi: match[1].trim(),
    }
  }
  return {
    title: trimmed || 'Bài tập',
    subtitleVi: fallbackSubtitle,
  }
}

export function deriveExerciseSubMuscles(ex: {
  code?: string | null
  name: string
  primaryMuscle: string
  secondaryMuscles?: string[]
  setupGuide?: string | null
}): SubMuscleLabel[] {
  const text = `${ex.code ?? ''} ${ex.name} ${ex.setupGuide ?? ''}`.toLowerCase()
  const tags: SubMuscleLabel[] = []
  const add = (label: SubMuscleLabel) => {
    if (!tags.includes(label)) tags.push(label)
  }

  switch (ex.primaryMuscle) {
    case 'Chest':
      add('Ngực')
      break
    case 'Back':
      add('Lưng')
      break
    case 'Shoulders':
      add('Vai')
      break
    case 'Core':
      add('Bụng')
      break
    case 'FullBody':
      add('Toàn thân')
      break
    case 'Cardio':
      if (text.includes('chạy') || text.includes('đạp') || text.includes('đi bộ') || text.includes('leg')) {
        add('Đùi trước')
        add('Bắp chân')
      }
      add('Toàn thân')
      break
    case 'Arms':
      if (
        text.includes('tay sau') ||
        text.includes('tricep') ||
        text.includes('pushdown') ||
        text.includes('close-grip') ||
        text.includes('dip')
      ) {
        add('Tay sau')
      } else {
        add('Tay trước')
      }
      break
    case 'Legs':
      if (
        text.includes('đùi sau') ||
        text.includes('leg curl') ||
        text.includes('romanian') ||
        text.includes('rdl') ||
        text.includes('hamstring') ||
        text.includes('good morning')
      ) {
        add('Đùi sau')
      } else if (text.includes('bắp chân') || text.includes('calf')) {
        add('Bắp chân')
      } else if (
        text.includes('cầu mông') ||
        text.includes('glute') ||
        text.includes('hip thrust') ||
        text.includes('bridge')
      ) {
        add('Mông')
      } else {
        add('Đùi trước')
      }
      if (
        text.includes('squat') ||
        text.includes('lunge') ||
        text.includes('leg press') ||
        text.includes('mông') ||
        text.includes('deadlift') ||
        text.includes('rdl')
      ) {
        add('Mông')
      }
      break
    default:
      break
  }

  for (const sec of ex.secondaryMuscles ?? []) {
    if (sec === 'Chest') add('Ngực')
    else if (sec === 'Back') add('Lưng')
    else if (sec === 'Shoulders') add('Vai')
    else if (sec === 'Core') add('Bụng')
    else if (sec === 'FullBody') add('Toàn thân')
    else if (sec === 'Legs') add('Đùi trước')
    else if (sec === 'Arms') {
      if (ex.primaryMuscle === 'Chest' || ex.primaryMuscle === 'Shoulders') {
        add('Tay sau')
      } else {
        add('Tay trước')
      }
    }
  }

  if (text.includes('bắp chân') || text.includes('calf')) add('Bắp chân')
  if (text.includes('mông') || text.includes('glute')) add('Mông')

  if (tags.length === 0) {
    add('Toàn thân')
  }
  return tags
}

export function deriveExerciseCategory(ex: {
  code?: string | null
  name: string
  primaryMuscle: string
  setupGuide?: string | null
}): ExerciseCategoryLabel {
  const text = `${ex.code ?? ''} ${ex.name} ${ex.setupGuide ?? ''}`.toLowerCase()
  if (
    ex.primaryMuscle === 'Cardio' ||
    text.includes('hiit') ||
    text.includes('treadmill') ||
    text.includes('spinning') ||
    text.includes('burpee') ||
    text.includes('chạy bộ') ||
    text.includes('đi bộ dốc') ||
    text.includes('đạp xe')
  ) {
    return 'Cardio'
  }
  if (
    text.includes('giãn') ||
    text.includes('stretch') ||
    text.includes('mobility') ||
    text.includes('pose') ||
    text.includes('yoga') ||
    text.includes('superman')
  ) {
    return 'Giãn cơ'
  }
  return 'Sức mạnh'
}

/**
 * Tách hướng dẫn kỹ thuật thành từng bước rõ ràng (01, 02, 03...) cho màn Chi tiết bài tập.
 */
export function parseExerciseInstructionSteps(setupGuide: string): string[] {
  const cleaned = (setupGuide || '').trim()
  if (!cleaned) {
    return [
      'Chuẩn bị tư thế vững chắc, giữ cột sống trung tính.',
      'Thực hiện động tác đúng biên độ, kiểm soát nhịp thở đều đặn.',
      'Trở về vị trí ban đầu chậm rãi, tránh thả rơi quán tính.',
    ]
  }

  const lines = cleaned
    .split(/\r?\n+/)
    .map((l) => l.replace(/^\s*(?:bước\s*)?\d+[.):\-]\s*/i, '').trim())
    .filter(Boolean)

  const rawSentences: string[] = []
  for (const line of lines) {
    const parts = line
      .split(/(?<!\d)[.!?]+(?!\d)\s+/)
      .map((s) => s.trim())
      .filter(Boolean)
    rawSentences.push(...parts)
  }

  const refined: string[] = []
  for (const sentence of rawSentences) {
    const trimmed = sentence.replace(/[.]+$/, '').trim()
    if (!trimmed) continue

    const connectorMatch = trimmed.match(/^(.{16,}?)(?:,\s*rồi|\s+rồi|,\s*sau đó)\s+(.{14,})$/i)
    if (connectorMatch && connectorMatch[1] && connectorMatch[2]) {
      refined.push(connectorMatch[1].trim())
      refined.push(connectorMatch[2].trim())
    } else {
      refined.push(trimmed)
    }
  }

  const formatted = refined
    .map((step) => {
      const s = step.trim()
      if (!s) return ''
      const cap = s.charAt(0).toUpperCase() + s.slice(1)
      return /[.!?]$/.test(cap) ? cap : `${cap}.`
    })
    .filter(Boolean)

  return formatted.length > 0 ? formatted : [cleaned]
}

export function parseTargetRepsOrTime(repsRaw: string | number): {
  mode: ExerciseTargetMode
  repCount: number
  durationSeconds: number
  repsLabel: string
} {
  const str = String(repsRaw ?? '10').trim()
  const isTime = /\d+\s*(?:s|sec|giây)\b/i.test(str)
  const parsed = Number.parseInt(str.replace(/[^\d]/g, ''), 10)
  if (isTime) {
    const sec = Number.isFinite(parsed) && parsed > 0 ? parsed : 45
    return {
      mode: 'time',
      repCount: 10,
      durationSeconds: sec,
      repsLabel: `${sec}s`,
    }
  }
  const rep = Number.isFinite(parsed) && parsed > 0 ? parsed : 10
  return {
    mode: 'reps',
    repCount: rep,
    durationSeconds: 45,
    repsLabel: String(rep),
  }
}

export function normalizeDayExerciseItem(item: WeeklyDayExerciseItem): WeeklyDayExerciseItem {
  const sets = Math.max(1, Math.round(item.sets || 3))
  const repCount = Math.max(1, Math.round(item.repCount || 10))
  const durationSeconds = Math.max(5, Math.round(item.durationSeconds || 45))
  const reps = item.mode === 'time' ? `${durationSeconds}s` : String(repCount)
  return {
    ...item,
    sets,
    repCount,
    durationSeconds,
    reps,
    weightKg: Math.max(0, Number.isFinite(item.weightKg) ? item.weightKg : 0),
    restSeconds: Math.max(0, Math.round(Number.isFinite(item.restSeconds) ? item.restSeconds : 90)),
    tempoEccentric: Math.max(0, Math.round(item.tempoEccentric ?? 0)),
    tempoPause: Math.max(0, Math.round(item.tempoPause ?? 1)),
    tempoConcentric: Math.max(1, Math.round(item.tempoConcentric ?? 2)),
  }
}

export function createDayExerciseItemFromCatalog(
  cat: ExerciseDto,
  key: string,
  overrides?: Partial<WeeklyDayExerciseItem>,
): WeeklyDayExerciseItem {
  const fallbackSub = `${cat.primaryMuscleLabel}${cat.equipmentName ? ` · ${cat.equipmentName}` : ' · Tay không'}`
  const { title, subtitleVi } = splitExerciseDisplayNames(cat.name, fallbackSub)
  const isDefaultTimed =
    cat.primaryMuscle === 'Core' &&
    /plank|hold|giữ|superman/i.test(`${cat.code} ${cat.name}`)
  const defaultTarget = parseTargetRepsOrTime(
    overrides?.reps ?? (isDefaultTimed ? '45s' : '10'),
  )
  const mode = overrides?.mode ?? defaultTarget.mode
  const repCount = overrides?.repCount ?? defaultTarget.repCount
  const durationSeconds = overrides?.durationSeconds ?? defaultTarget.durationSeconds

  return normalizeDayExerciseItem({
    key,
    exerciseId: cat.id,
    code: cat.code,
    name: overrides?.name ?? title,
    rawName: cat.name,
    subtitleVi: overrides?.subtitleVi ?? subtitleVi,
    primaryMuscle: cat.primaryMuscle,
    primaryMuscleLabel: cat.primaryMuscleLabel,
    subMuscleLabels: deriveExerciseSubMuscles(cat),
    exerciseCategory: deriveExerciseCategory(cat),
    mode,
    sets: overrides?.sets ?? 3,
    repCount,
    durationSeconds,
    reps: mode === 'time' ? `${durationSeconds}s` : String(repCount),
    weightKg: overrides?.weightKg ?? 0,
    restSeconds: overrides?.restSeconds ?? (mode === 'time' ? 45 : 90),
    tempoEccentric: overrides?.tempoEccentric ?? 0,
    tempoPause: overrides?.tempoPause ?? 1,
    tempoConcentric: overrides?.tempoConcentric ?? 2,
    difficulty: cat.difficulty,
    difficultyBadge: mapDifficultyShortVi(cat.difficulty),
    equipmentName: cat.equipmentName ?? 'Tay không',
    setupGuide: cat.setupGuide,
    videoUrl: resolveExerciseVideoUrl(cat.code, cat.videoUrl),
    thumbnailUrl: resolveExerciseThumbnailUrl(cat.code, cat.thumbnailUrl),
    contraindicationCodes: cat.contraindications.map((c) => c.code),
  })
}

function loadCustomDaysFromLocalStorage(memberId: string): Record<number, CustomDayWorkoutOverride> {
  if (typeof localStorage === 'undefined' || !memberId) return {}
  try {
    const raw = localStorage.getItem(`${CUSTOM_DAYS_STORAGE_PREFIX}${memberId}`)
    if (!raw) return {}
    const parsed = JSON.parse(raw) as Record<string, CustomDayWorkoutOverride>
    const result: Record<number, CustomDayWorkoutOverride> = {}
    for (const [k, v] of Object.entries(parsed)) {
      const idx = Number(k)
      if (Number.isInteger(idx) && idx >= 0 && idx <= 6 && v && Array.isArray(v.items)) {
        result[idx] = {
          focusTitle: v.focusTitle || 'Buổi tập',
          muscleSubtitle: v.muscleSubtitle || 'Lịch tập tùy chỉnh',
          isRestDay: Boolean(v.isRestDay && v.items.length === 0),
          items: v.items.map((it) => normalizeDayExerciseItem(it)),
        }
      }
    }
    return result
  } catch {
    return {}
  }
}

function persistCustomDaysState(): void {
  const memberId = sharedMemberId.value
  if (typeof localStorage !== 'undefined' && memberId) {
    try {
      localStorage.setItem(
        `${CUSTOM_DAYS_STORAGE_PREFIX}${memberId}`,
        JSON.stringify(sharedCustomDays.value),
      )
    } catch {
      // Bỏ qua nếu bộ nhớ cục bộ đầy.
    }
  }
  if (memberId) {
    void saveWeeklyWorkoutCache<CachedWeeklyBundle>(`weekly-bundle:${memberId}`, {
      activePlan: sharedActivePlan.value,
      aiRoadmap: sharedAiRoadmap.value,
      catalog: sharedCatalog.value,
      progress: sharedProgress.value,
      injuries: sharedInjuries.value,
      customDays: sharedCustomDays.value,
    })
  }
}

export function getVietnamWeekDates(): Array<{
  weekdayIndex: number
  shortDay: string
  dateNumber: number
  isoDate: string
  isToday: boolean
}> {
  const formatter = new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Asia/Ho_Chi_Minh',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  })
  const todayIso = formatter.format(new Date())
  const parts = todayIso.split('-').map(Number)
  const y = parts[0] ?? 2026
  const m = parts[1] ?? 1
  const d = parts[2] ?? 1
  const todayUtc = new Date(Date.UTC(y, m - 1, d))
  const jsDay = todayUtc.getUTCDay() // 0 = Sun .. 6 = Sat
  const mondayOffset = jsDay === 0 ? -6 : 1 - jsDay

  return SHORT_DAYS.map((shortDay, idx) => {
    const dt = new Date(Date.UTC(y, m - 1, d + mondayOffset + idx))
    const isoDate = dt.toISOString().slice(0, 10)
    return {
      weekdayIndex: idx,
      shortDay,
      dateNumber: dt.getUTCDate(),
      isoDate,
      isToday: isoDate === todayIso,
    }
  })
}

export function formatVietnameseTodayHeader(): string {
  const now = new Date()
  const weekday = new Intl.DateTimeFormat('vi-VN', {
    timeZone: 'Asia/Ho_Chi_Minh',
    weekday: 'long',
  }).format(now)
  const dayMonth = new Intl.DateTimeFormat('vi-VN', {
    timeZone: 'Asia/Ho_Chi_Minh',
    day: 'numeric',
    month: 'numeric',
  }).format(now)
  const [dayStr, monthStr] = dayMonth.split('/')
  return `${weekday}, ${dayStr} THÁNG ${monthStr}`.toUpperCase()
}

export async function syncPendingOfflineSetsNow(): Promise<{
  synced: number
  conflicts: number
}> {
  if (sharedSyncing.value || (typeof navigator !== 'undefined' && !navigator.onLine)) {
    return { synced: 0, conflicts: 0 }
  }

  sharedSyncing.value = true
  let synced = 0
  let conflicts = 0

  try {
    const pending = await getPendingWorkoutSets()
    if (pending.length === 0) {
      return { synced: 0, conflicts: 0 }
    }

    const bySession = new Map<string, OfflineWorkoutSetRecord[]>()
    for (const item of pending) {
      const group = bySession.get(item.workoutSessionId) ?? []
      group.push(item)
      bySession.set(item.workoutSessionId, group)
    }

    for (const [sessionId, records] of bySession.entries()) {
      const validRecords = records
        .map((r) => ({
          record: r,
          resolvedExerciseId: resolveServerExerciseUuid(r.exerciseId),
        }))
        .filter((item): item is { record: OfflineWorkoutSetRecord; resolvedExerciseId: string } =>
          Boolean(item.resolvedExerciseId),
        )

      if (validRecords.length === 0) {
        continue
      }

      let targetSessionId = sessionId
      const isLocalSession = sessionId.startsWith('local-')
      const localMeta = isLocalSession ? takeLocalSessionMeta(sessionId) : null
      if (isLocalSession) {
        const createdSession = await startWorkoutSessionApi({
          planId: sharedActivePlan.value?.id ?? null,
          dayIndex: localMeta?.dayIndex ?? null,
          plannedExercises:
            localMeta?.plannedExercises && localMeta.plannedExercises.length > 0
              ? localMeta.plannedExercises
              : null,
          note: 'Đồng bộ buổi tập ngoại tuyến',
        })
        targetSessionId = createdSession.id
      }

      const payload: WorkoutSetSyncItemPayload[] = validRecords.map(({ record: r, resolvedExerciseId }) => ({
        clientUuid: r.clientUuid,
        exerciseId: resolvedExerciseId,
        substitutedFromExerciseId: r.substitutedFromExerciseId ?? null,
        setNo: r.setNumber,
        reps: r.reps,
        weightKg: r.weightKg,
        rpe: r.rpe ?? null,
        note: r.note ?? null,
        completedAt: r.recordedAtIso,
        forceOverwrite: false,
      }))

      const res = await syncWorkoutSetsApi(targetSessionId, payload)
      for (const item of res.results) {
        if (
          item.status === 'Created' ||
          item.status === 'DuplicateSkipped' ||
          item.status === 'Updated'
        ) {
          await markWorkoutSetSynced(item.clientUuid)
          await deleteWorkoutSet(item.clientUuid)
          synced += 1
        } else if (item.status === 'Conflict') {
          conflicts += 1
        }
      }

      if (isLocalSession && (res.createdCount > 0 || res.updatedCount > 0 || res.duplicateSkippedCount > 0)) {
        await finishWorkoutSessionApi(targetSessionId, 'Đồng bộ hoàn tất từ ngoại tuyến').catch(() => null)
      }
    }
  } catch {
    // Giữ nguyên hàng đợi IndexedDB nếu mạng phòng gym chập chờn.
  } finally {
    await refreshPendingSetsCount()
    sharedSyncing.value = false
  }

  return { synced, conflicts }
}

export function initAutoOfflineSyncListeners(): void {
  if (typeof window === 'undefined' || syncListenersBound) {
    return
  }
  syncListenersBound = true
  void ensurePersistentStorage()
  void refreshPendingSetsCount()

  window.addEventListener('online', () => {
    void syncPendingOfflineSetsNow()
  })

  document.addEventListener('visibilitychange', () => {
    if (document.visibilityState === 'visible' && navigator.onLine) {
      void syncPendingOfflineSetsNow()
    }
  })
}

export function useMemberWeeklyWorkout() {
  initAutoOfflineSyncListeners()

  const catalogById = computed(() => {
    const map = new Map<string, ExerciseDto>()
    for (const ex of sharedCatalog.value) {
      map.set(ex.id, ex)
    }
    return map
  })

  const completedIsoDates = computed(() => {
    const set = new Set<string>()
    for (const s of sharedProgress.value?.recentSessions ?? []) {
      if (s.vietnamDate && s.finishedAt && s.isDailyPlanCompleted) {
        set.add(s.vietnamDate)
      }
    }
    return set
  })

  function computeDefaultDaySchedule(wd: {
    weekdayIndex: number
    shortDay: string
    dateNumber: number
    isoDate: string
    isToday: boolean
  }): WeeklyDaySchedule {
    const plan = sharedActivePlan.value
    const roadmap = sharedAiRoadmap.value
    const overrideIdx = sharedDayThemeOverrides.value[wd.weekdayIndex]
    const splitIndex = typeof overrideIdx === 'number' ? overrideIdx % 6 : wd.weekdayIndex
    const split = SPLIT_DEFAULTS[splitIndex] ?? SPLIT_DEFAULTS[0]!
    const dayNumber1Based = wd.weekdayIndex + 1

    // 1. Ưu tiên giáo án PT đã xuất bản (BR-05)
    const ptItems =
      plan?.items
        .filter((i) => i.dayIndex === dayNumber1Based)
        .sort((a, b) => a.orderIndex - b.orderIndex) ?? []

    if (ptItems.length > 0 && overrideIdx === undefined) {
      const mapped: WeeklyDayExerciseItem[] = ptItems.map((it) => {
        const key = `${wd.weekdayIndex}:${it.id}`
        const swapped = sharedSwaps.value[key]
        const cat = swapped ?? (it.exerciseId ? catalogById.value.get(it.exerciseId) : undefined)
        if (cat) {
          const parsedTarget = parseTargetRepsOrTime(it.reps)
          return createDayExerciseItemFromCatalog(cat, key, {
            sets: it.sets,
            mode: parsedTarget.mode,
            repCount: parsedTarget.repCount,
            durationSeconds: parsedTarget.durationSeconds,
            reps: parsedTarget.repsLabel,
            restSeconds: it.restSeconds || 90,
          })
        }
        const parsedTarget = parseTargetRepsOrTime(it.reps)
        const { title, subtitleVi } = splitExerciseDisplayNames(
          it.displayName,
          plan?.title ?? 'Giáo án PT',
        )
        return normalizeDayExerciseItem({
          key,
          exerciseId: it.exerciseId,
          code: it.exerciseCode ?? 'PT',
          name: title,
          rawName: it.displayName,
          subtitleVi,
          primaryMuscle: split.primaryMuscle,
          primaryMuscleLabel: split.muscleSubtitle,
          subMuscleLabels: deriveExerciseSubMuscles({
            code: it.exerciseCode,
            name: it.displayName,
            primaryMuscle: split.primaryMuscle,
            setupGuide: it.note,
          }),
          exerciseCategory: deriveExerciseCategory({
            code: it.exerciseCode,
            name: it.displayName,
            primaryMuscle: split.primaryMuscle,
            setupGuide: it.note,
          }),
          mode: parsedTarget.mode,
          sets: it.sets,
          repCount: parsedTarget.repCount,
          durationSeconds: parsedTarget.durationSeconds,
          reps: parsedTarget.repsLabel,
          weightKg: 0,
          restSeconds: it.restSeconds || 90,
          tempoEccentric: 0,
          tempoPause: 1,
          tempoConcentric: 2,
          difficulty: 'Intermediate',
          difficultyBadge: 'Vừa',
          equipmentName: 'Tay không',
          setupGuide: it.note ?? 'Thực hiện đúng biên độ và nhịp thở.',
          videoUrl: resolveExerciseVideoUrl(it.exerciseCode, null),
          thumbnailUrl: resolveExerciseThumbnailUrl(it.exerciseCode, null),
          contraindicationCodes: [],
        })
      })
      const firstMuscle = mapped[0]?.primaryMuscle ?? split.primaryMuscle
      return {
        ...wd,
        focusTitle: split.focusTitle === 'Nghỉ' ? 'PT' : split.focusTitle,
        muscleSubtitle: plan?.title ?? split.muscleSubtitle,
        estimatedMinutes: Math.max(25, mapped.length * 9),
        primaryMuscle: firstMuscle,
        isRestDay: false,
        completed: completedIsoDates.value.has(wd.isoDate),
        exercises: mapped,
      }
    }

    // 2. Lộ trình AI (nếu có ngày tương ứng)
    const aiDay =
      overrideIdx === undefined
        ? roadmap?.payload.workoutDays.find((d) => d.dayIndex === dayNumber1Based)
        : undefined
    if (aiDay && aiDay.exercises.length > 0) {
      const mapped: WeeklyDayExerciseItem[] = aiDay.exercises.map((ex, idx) => {
        const itemKey = `${wd.weekdayIndex}:ai:${idx}:${ex.exerciseId}`
        const swapped = sharedSwaps.value[itemKey]
        const cat = swapped ?? catalogById.value.get(ex.exerciseId)
        const parsedTarget = parseTargetRepsOrTime(ex.reps)
        if (cat) {
          return createDayExerciseItemFromCatalog(cat, itemKey, {
            sets: ex.sets,
            mode: parsedTarget.mode,
            repCount: parsedTarget.repCount,
            durationSeconds: parsedTarget.durationSeconds,
            reps: parsedTarget.repsLabel,
            restSeconds: ex.restSeconds || 90,
          })
        }
        const { title, subtitleVi } = splitExerciseDisplayNames(
          ex.exerciseName,
          ex.primaryMuscleLabel,
        )
        return normalizeDayExerciseItem({
          key: itemKey,
          exerciseId: ex.exerciseId,
          code: 'AI',
          name: title,
          rawName: ex.exerciseName,
          subtitleVi,
          primaryMuscle: ex.primaryMuscle,
          primaryMuscleLabel: ex.primaryMuscleLabel,
          subMuscleLabels: deriveExerciseSubMuscles({
            name: ex.exerciseName,
            primaryMuscle: ex.primaryMuscle,
            setupGuide: ex.note,
          }),
          exerciseCategory: deriveExerciseCategory({
            name: ex.exerciseName,
            primaryMuscle: ex.primaryMuscle,
            setupGuide: ex.note,
          }),
          mode: parsedTarget.mode,
          sets: ex.sets,
          repCount: parsedTarget.repCount,
          durationSeconds: parsedTarget.durationSeconds,
          reps: parsedTarget.repsLabel,
          weightKg: 0,
          restSeconds: ex.restSeconds || 90,
          tempoEccentric: 0,
          tempoPause: 1,
          tempoConcentric: 2,
          difficulty: 'Intermediate',
          difficultyBadge: 'Vừa',
          equipmentName: 'Tay không',
          setupGuide: ex.note ?? 'Giữ lưng thẳng và kiểm soát nhịp thở.',
          videoUrl: null,
          thumbnailUrl: null,
          contraindicationCodes: [],
        })
      })
      return {
        ...wd,
        focusTitle: aiDay.focus.split(' ')[0] || split.focusTitle,
        muscleSubtitle: aiDay.focus,
        estimatedMinutes: Math.max(30, mapped.length * 9),
        primaryMuscle: mapped[0]?.primaryMuscle ?? split.primaryMuscle,
        isRestDay: false,
        completed: completedIsoDates.value.has(wd.isoDate),
        exercises: mapped,
      }
    }

    // 3. Lịch tuần Push / Pull / Legs chuẩn từ thư viện bài tập Smart Fitness
    if (split.isRestDay) {
      return {
        ...wd,
        focusTitle: 'Nghỉ',
        muscleSubtitle: split.muscleSubtitle,
        estimatedMinutes: 15,
        primaryMuscle: 'Core',
        isRestDay: true,
        completed: completedIsoDates.value.has(wd.isoDate),
        exercises: [],
      }
    }

    const injurySet = sharedActiveInjuryCodes.value
    const safePool = sharedCatalog.value.filter(
      (ex) =>
        ex.isActive &&
        ex.equipmentStatus !== 'Broken' &&
        ex.equipmentStatus !== 'Maintenance' &&
        ex.equipmentStatus !== 'Decommissioned' &&
        !ex.contraindications.some((c) => injurySet.has(c.code.trim().toUpperCase())),
    )
    const candidates = safePool.filter((ex) => split.filterMuscles.includes(ex.primaryMuscle))
    const picked = (candidates.length >= 4 ? candidates : safePool).slice(0, 6)
    const mapped: WeeklyDayExerciseItem[] = picked.map((cat, idx) => {
      const itemKey = `${wd.weekdayIndex}:cat:${cat.id}:${idx}`
      const eff = sharedSwaps.value[itemKey] ?? cat
      const isTimed =
        eff.primaryMuscle === 'Core' && /plank|hold|giữ|superman/i.test(`${eff.code} ${eff.name}`)
      const defaultReps = isTimed ? '45s' : idx < 2 ? '8' : '10'
      const parsedTarget = parseTargetRepsOrTime(defaultReps)
      return createDayExerciseItemFromCatalog(eff, itemKey, {
        sets: idx < 2 ? 4 : 3,
        mode: parsedTarget.mode,
        repCount: parsedTarget.repCount,
        durationSeconds: parsedTarget.durationSeconds,
        reps: parsedTarget.repsLabel,
        restSeconds: isTimed ? 45 : idx < 2 ? 120 : 90,
      })
    })

    return {
      ...wd,
      focusTitle: split.focusTitle,
      muscleSubtitle: split.muscleSubtitle,
      estimatedMinutes: Math.max(35, mapped.length * 9 + 2),
      primaryMuscle: split.primaryMuscle,
      isRestDay: false,
      completed: completedIsoDates.value.has(wd.isoDate),
      exercises: mapped,
    }
  }

  const weekSchedule = computed<WeeklyDaySchedule[]>(() => {
    const weekDates = getVietnamWeekDates()

    return weekDates.map((wd) => {
      const base = computeDefaultDaySchedule(wd)
      const custom = sharedCustomDays.value[wd.weekdayIndex]
      if (!custom) {
        return base
      }

      const normalizedItems = custom.items.map((it) => normalizeDayExerciseItem(it))
      const firstMuscle = normalizedItems[0]?.primaryMuscle ?? base.primaryMuscle
      const isRest = custom.isRestDay && normalizedItems.length === 0

      return {
        ...wd,
        focusTitle: custom.focusTitle.trim() || base.focusTitle,
        muscleSubtitle: custom.muscleSubtitle || base.muscleSubtitle,
        estimatedMinutes: isRest ? 15 : Math.max(20, normalizedItems.length * 8 + 6),
        primaryMuscle: firstMuscle,
        isRestDay: isRest,
        completed: completedIsoDates.value.has(wd.isoDate),
        exercises: normalizedItems,
      }
    })
  })

  const todaySchedule = computed<WeeklyDaySchedule>(() => {
    return weekSchedule.value.find((d) => d.isToday) ?? weekSchedule.value[0]!
  })

  async function loadWeeklyBundle(memberId: string): Promise<void> {
    if (!memberId) return
    if (sharedMemberId.value !== memberId) {
      sharedMemberId.value = memberId
      sharedCustomDays.value = loadCustomDaysFromLocalStorage(memberId)
    }

    const cacheKey = `weekly-bundle:${memberId}`
    sharedLoading.value = true

    const cached = await loadWeeklyWorkoutCache<CachedWeeklyBundle>(cacheKey)
    if (cached && sharedCatalog.value.length === 0) {
      sharedActivePlan.value = cached.activePlan
      sharedAiRoadmap.value = cached.aiRoadmap
      sharedCatalog.value = cached.catalog ?? []
      sharedProgress.value = cached.progress
      sharedInjuries.value = cached.injuries ?? []
      if (
        cached.customDays &&
        Object.keys(sharedCustomDays.value).length === 0
      ) {
        sharedCustomDays.value = cached.customDays
      }
    }

    try {
      const [planRes, roadmapRes, catalogRes, progressRes, injuriesRes] = await Promise.all([
        getMemberActiveWorkoutPlanApi().catch(() => null),
        getLatestAiRoadmapApi().catch(() => null),
        listExercisesApi().catch(() => []),
        getMemberProgressApi(memberId).catch(() => null),
        listMyInjuriesApi().catch(() => null),
      ])

      if (planRes) sharedActivePlan.value = planRes.activePlan
      if (roadmapRes !== null) sharedAiRoadmap.value = roadmapRes
      if (catalogRes.length > 0) sharedCatalog.value = catalogRes
      if (progressRes) sharedProgress.value = progressRes
      if (injuriesRes) sharedInjuries.value = injuriesRes

      await saveWeeklyWorkoutCache<CachedWeeklyBundle>(cacheKey, {
        activePlan: sharedActivePlan.value,
        aiRoadmap: sharedAiRoadmap.value,
        catalog: sharedCatalog.value,
        progress: sharedProgress.value,
        injuries: sharedInjuries.value,
        customDays: sharedCustomDays.value,
      })

      void syncPendingOfflineSetsNow()
    } finally {
      sharedLoading.value = false
    }
  }

  function ensureDayOverride(weekdayIndex: number): CustomDayWorkoutOverride {
    const existing = sharedCustomDays.value[weekdayIndex]
    if (existing) {
      return {
        focusTitle: existing.focusTitle,
        muscleSubtitle: existing.muscleSubtitle,
        isRestDay: existing.isRestDay,
        items: existing.items.map((it) => normalizeDayExerciseItem({ ...it })),
      }
    }
    const day = weekSchedule.value[weekdayIndex]
    return {
      focusTitle: day?.focusTitle ?? 'Buổi tập',
      muscleSubtitle: day?.muscleSubtitle ?? 'Lịch tập tùy chỉnh',
      isRestDay: day?.isRestDay ?? false,
      items: (day?.exercises ?? []).map((it) => normalizeDayExerciseItem({ ...it })),
    }
  }

  function commitDayOverride(weekdayIndex: number, next: CustomDayWorkoutOverride): void {
    sharedCustomDays.value = {
      ...sharedCustomDays.value,
      [weekdayIndex]: {
        focusTitle: next.focusTitle,
        muscleSubtitle: next.muscleSubtitle,
        isRestDay: next.isRestDay && next.items.length === 0,
        items: next.items.map((it) => normalizeDayExerciseItem(it)),
      },
    }
    persistCustomDaysState()
  }

  function replaceSingleDayExercise(
    weekdayIndex: number,
    itemKey: string,
    replacement: ExerciseDto,
  ): void {
    const current = ensureDayOverride(weekdayIndex)
    const idx = current.items.findIndex((it) => it.key === itemKey)
    if (idx >= 0) {
      const prev = current.items[idx]!
      current.items[idx] = createDayExerciseItemFromCatalog(replacement, prev.key, {
        sets: prev.sets,
        mode: prev.mode,
        repCount: prev.repCount,
        durationSeconds: prev.durationSeconds,
        weightKg: prev.weightKg,
        restSeconds: prev.restSeconds,
        tempoEccentric: prev.tempoEccentric,
        tempoPause: prev.tempoPause,
        tempoConcentric: prev.tempoConcentric,
      })
      commitDayOverride(weekdayIndex, current)
      return
    }
    sharedSwaps.value = {
      ...sharedSwaps.value,
      [itemKey]: replacement,
    }
  }

  function swapSingleExercise(itemKey: string, replacement: ExerciseDto): void {
    const prefix = Number.parseInt(itemKey.split(':')[0] ?? '', 10)
    if (Number.isInteger(prefix) && prefix >= 0 && prefix <= 6) {
      replaceSingleDayExercise(prefix, itemKey, replacement)
      return
    }
    for (const day of weekSchedule.value) {
      if (day.exercises.some((e) => e.key === itemKey)) {
        replaceSingleDayExercise(day.weekdayIndex, itemKey, replacement)
        return
      }
    }
    sharedSwaps.value = {
      ...sharedSwaps.value,
      [itemKey]: replacement,
    }
  }

  function replaceDayExercises(
    weekdayIndex: number,
    nextExercises: WeeklyDayExerciseItem[],
    meta?: { focusTitle?: string; muscleSubtitle?: string },
  ): void {
    const current = ensureDayOverride(weekdayIndex)
    const nextTitle =
      meta?.focusTitle?.trim() ||
      (current.focusTitle === 'Nghỉ' && nextExercises.length > 0 ? 'Buổi tự chọn' : current.focusTitle)
    commitDayOverride(weekdayIndex, {
      focusTitle: nextTitle,
      muscleSubtitle: meta?.muscleSubtitle ?? current.muscleSubtitle,
      isRestDay: nextExercises.length === 0 && current.isRestDay,
      items: nextExercises,
    })
  }

  function appendExerciseToDay(
    weekdayIndex: number,
    exercise: ExerciseDto,
  ): WeeklyDayExerciseItem {
    const current = ensureDayOverride(weekdayIndex)
    const uniqueKey = `${weekdayIndex}:custom:${exercise.id}:${Date.now()}-${Math.random().toString(36).slice(2, 6)}`
    const created = createDayExerciseItemFromCatalog(exercise, uniqueKey)
    const nextTitle =
      current.focusTitle === 'Nghỉ' ? 'Buổi tự chọn' : current.focusTitle
    commitDayOverride(weekdayIndex, {
      focusTitle: nextTitle,
      muscleSubtitle: current.muscleSubtitle,
      isRestDay: false,
      items: [...current.items, created],
    })
    return created
  }

  function rotateWholeDayWorkout(weekdayIndex: number): void {
    const existing = sharedCustomDays.value[weekdayIndex]
    if (existing) {
      const rest = { ...sharedCustomDays.value }
      delete rest[weekdayIndex]
      sharedCustomDays.value = rest
      persistCustomDaysState()
    }
    const current = sharedDayThemeOverrides.value[weekdayIndex] ?? weekdayIndex
    sharedDayThemeOverrides.value = {
      ...sharedDayThemeOverrides.value,
      [weekdayIndex]: (current + 1) % 6,
    }
  }

  return {
    loading: sharedLoading,
    syncing: sharedSyncing,
    pendingSetsCount,
    activePlan: sharedActivePlan,
    aiRoadmap: sharedAiRoadmap,
    catalog: sharedCatalog,
    progress: sharedProgress,
    activeInjuryCodes: sharedActiveInjuryCodes,
    weekSchedule,
    todaySchedule,
    loadWeeklyBundle,
    swapSingleExercise,
    replaceSingleDayExercise,
    replaceDayExercises,
    appendExerciseToDay,
    rotateWholeDayWorkout,
    enqueueWorkoutSet,
    resolveServerExerciseUuid,
    saveLocalSessionMeta,
    syncPendingOfflineSetsNow,
  }
}
