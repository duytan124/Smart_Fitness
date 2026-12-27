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
  type WorkoutPlanDto,
  type WorkoutSetSyncItemPayload,
} from '@/services/workoutApi'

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
  subtitleVi: string
  primaryMuscle: string
  primaryMuscleLabel: string
  sets: number
  reps: string
  restSeconds: number
  difficulty: 'Beginner' | 'Intermediate' | 'Advanced' | string
  difficultyBadge: 'Dễ' | 'Vừa' | 'Khó'
  equipmentName: string | null
  setupGuide: string
  videoUrl: string | null
  thumbnailUrl: string | null
  contraindicationCodes: string[]
}

interface CachedWeeklyBundle {
  activePlan: WorkoutPlanDto | null
  aiRoadmap: AiRoadmapDto | null
  catalog: ExerciseDto[]
  progress: MemberProgressResponseDto | null
  injuries?: MemberInjuryDto[]
}

const SHORT_DAYS = ['T2', 'T3', 'T4', 'T5', 'T6', 'T7', 'CN'] as const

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

const sharedLoading = ref(false)
const sharedSyncing = ref(false)
const sharedActivePlan = ref<WorkoutPlanDto | null>(null)
const sharedAiRoadmap = ref<AiRoadmapDto | null>(null)
const sharedCatalog = ref<ExerciseDto[]>([])
const sharedProgress = ref<MemberProgressResponseDto | null>(null)
const sharedInjuries = ref<MemberInjuryDto[]>([])
const sharedSwaps = ref<Record<string, ExerciseDto>>({})
const sharedDayThemeOverrides = ref<Record<number, number>>({})
let syncListenersBound = false

const sharedActiveInjuryCodes = computed(() => {
  return new Set(
    sharedInjuries.value
      .filter((i) => i.isActive)
      .map((i) => i.injuryCode.trim().toUpperCase()),
  )
})

const UUID_REGEX = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i

function resolveServerExerciseUuid(exerciseIdOrCode: string): string | null {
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
  if (difficulty === 'Beginner') return 'Dễ'
  if (difficulty === 'Advanced') return 'Khó'
  return 'Vừa'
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
      if (isLocalSession) {
        const createdSession = await startWorkoutSessionApi({
          planId: sharedActivePlan.value?.id ?? null,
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
      if (s.vietnamDate) {
        set.add(s.vietnamDate)
      }
    }
    return set
  })

  const weekSchedule = computed<WeeklyDaySchedule[]>(() => {
    const weekDates = getVietnamWeekDates()
    const plan = sharedActivePlan.value
    const roadmap = sharedAiRoadmap.value

    return weekDates.map((wd) => {
      const overrideIdx = sharedDayThemeOverrides.value[wd.weekdayIndex]
      const splitIndex =
        typeof overrideIdx === 'number'
          ? overrideIdx % 6
          : wd.weekdayIndex
      const split = SPLIT_DEFAULTS[splitIndex] ?? SPLIT_DEFAULTS[0]!
      const dayNumber1Based = wd.weekdayIndex + 1

      // 1. Ưu tiên giáo án PT đã xuất bản (BR-05)
      const ptItems =
        plan?.items
          .filter((i) => i.dayIndex === dayNumber1Based)
          .sort((a, b) => a.orderIndex - b.orderIndex) ?? []

      if (ptItems.length > 0 && overrideIdx === undefined) {
        const mapped: WeeklyDayExerciseItem[] = ptItems.map((it) => {
          const swapped = sharedSwaps.value[`${wd.weekdayIndex}:${it.id}`]
          const cat = swapped ?? (it.exerciseId ? catalogById.value.get(it.exerciseId) : undefined)
          const diff = cat?.difficulty ?? 'Intermediate'
          return {
            key: `${wd.weekdayIndex}:${it.id}`,
            exerciseId: cat?.id ?? it.exerciseId,
            code: cat?.code ?? it.exerciseCode ?? 'PT',
            name: swapped?.name ?? it.displayName,
            subtitleVi: cat?.primaryMuscleLabel ?? plan?.title ?? 'Giáo án PT',
            primaryMuscle: cat?.primaryMuscle ?? split.primaryMuscle,
            primaryMuscleLabel: cat?.primaryMuscleLabel ?? split.muscleSubtitle,
            sets: it.sets,
            reps: it.reps,
            restSeconds: it.restSeconds || 90,
            difficulty: diff,
            difficultyBadge: mapDifficultyShortVi(diff),
            equipmentName: cat?.equipmentName ?? 'Tay không',
            setupGuide: cat?.setupGuide ?? it.note ?? 'Thực hiện đúng biên độ và nhịp thở.',
            videoUrl: resolveExerciseVideoUrl(cat?.code ?? it.exerciseCode, cat?.videoUrl),
            thumbnailUrl: resolveExerciseThumbnailUrl(cat?.code ?? it.exerciseCode, cat?.thumbnailUrl),
            contraindicationCodes: cat?.contraindications.map((c) => c.code) ?? [],
          }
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
          const diff = cat?.difficulty ?? 'Intermediate'
          return {
            key: itemKey,
            exerciseId: cat?.id ?? ex.exerciseId,
            code: cat?.code ?? 'AI',
            name: swapped?.name ?? ex.exerciseName,
            subtitleVi: cat?.primaryMuscleLabel ?? ex.primaryMuscleLabel,
            primaryMuscle: cat?.primaryMuscle ?? ex.primaryMuscle,
            primaryMuscleLabel: cat?.primaryMuscleLabel ?? ex.primaryMuscleLabel,
            sets: ex.sets,
            reps: ex.reps,
            restSeconds: ex.restSeconds || 90,
            difficulty: diff,
            difficultyBadge: mapDifficultyShortVi(diff),
            equipmentName: cat?.equipmentName ?? 'Tay không',
            setupGuide: cat?.setupGuide ?? ex.note ?? 'Giữ lưng thẳng và kiểm soát nhịp thở.',
            videoUrl: resolveExerciseVideoUrl(cat?.code, cat?.videoUrl),
            thumbnailUrl: resolveExerciseThumbnailUrl(cat?.code, cat?.thumbnailUrl),
            contraindicationCodes: cat?.contraindications.map((c) => c.code) ?? [],
          }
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
        return {
          key: itemKey,
          exerciseId: eff.id,
          code: eff.code,
          name: eff.name,
          subtitleVi: `${eff.primaryMuscleLabel}${eff.equipmentName ? ` · ${eff.equipmentName}` : ' · Tay không'}`,
          primaryMuscle: eff.primaryMuscle,
          primaryMuscleLabel: eff.primaryMuscleLabel,
          sets: idx < 2 ? 4 : 3,
          reps: eff.primaryMuscle === 'Core' ? '45s' : idx % 2 === 0 ? '10' : '12',
          restSeconds: idx < 2 ? 90 : 60,
          difficulty: eff.difficulty,
          difficultyBadge: mapDifficultyShortVi(eff.difficulty),
          equipmentName: eff.equipmentName ?? 'Tay không',
          setupGuide: eff.setupGuide,
          videoUrl: resolveExerciseVideoUrl(eff.code, eff.videoUrl),
          thumbnailUrl: resolveExerciseThumbnailUrl(eff.code, eff.thumbnailUrl),
          contraindicationCodes: eff.contraindications.map((c) => c.code),
        }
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
    })
  })

  const todaySchedule = computed<WeeklyDaySchedule>(() => {
    return (
      weekSchedule.value.find((d) => d.isToday) ??
      weekSchedule.value[0]!
    )
  })

  async function loadWeeklyBundle(memberId: string): Promise<void> {
    if (!memberId) return
    const cacheKey = `weekly-bundle:${memberId}`
    sharedLoading.value = true

    // Mở ngay từ IndexedDB nếu đã có bộ đệm tuần trước đó
    const cached = await loadWeeklyWorkoutCache<CachedWeeklyBundle>(cacheKey)
    if (cached && sharedCatalog.value.length === 0) {
      sharedActivePlan.value = cached.activePlan
      sharedAiRoadmap.value = cached.aiRoadmap
      sharedCatalog.value = cached.catalog ?? []
      sharedProgress.value = cached.progress
      sharedInjuries.value = cached.injuries ?? []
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
      })

      void syncPendingOfflineSetsNow()
    } finally {
      sharedLoading.value = false
    }
  }

  function swapSingleExercise(itemKey: string, replacement: ExerciseDto): void {
    sharedSwaps.value = {
      ...sharedSwaps.value,
      [itemKey]: replacement,
    }
  }

  function rotateWholeDayWorkout(weekdayIndex: number): void {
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
    rotateWholeDayWorkout,
    enqueueWorkoutSet,
    syncPendingOfflineSetsNow,
  }
}
