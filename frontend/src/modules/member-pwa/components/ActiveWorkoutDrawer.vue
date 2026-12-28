<script setup lang="ts">
import {
  ArrowLeftRight,
  Check,
  CloudOff,
  Flame,
  Play,
  Plus,
  RefreshCw,
  SunMedium,
  Volume2,
} from 'lucide-vue-next'
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { playRestTimerBeep, unlockAudioContext } from '@/platform/audio'
import {
  enqueueWorkoutSet,
  ensurePersistentStorage,
  pendingSetsCount,
} from '@/platform/offlineDb'
import { requestContextualInstallPrompt } from '@/platform/pwa'
import { acquireWakeLock, releaseWakeLock } from '@/platform/wakeLock'
import { type ExerciseDto } from '@/services/exerciseApi'
import {
  finishWorkoutSessionApi,
  getSafeExerciseAlternativesApi,
  startRestTimerApi,
  startWorkoutSessionApi,
  type SafeAlternativeExerciseDto,
} from '@/services/workoutApi'
import { TOAST_KINDS, useAppStore } from '@/stores/app'
import {
  mapDifficultyShortVi,
  resolveServerExerciseUuid,
  saveLocalSessionMeta,
  syncPendingOfflineSetsNow,
  useMemberWeeklyWorkout,
  type WeeklyDayExerciseItem,
  type WeeklyDaySchedule,
} from '../useMemberWeeklyWorkout'
import DifficultySignalBadge from './DifficultySignalBadge.vue'
import ExerciseVideoPlayer from './ExerciseVideoPlayer.vue'
import MemberBottomSheet from './MemberBottomSheet.vue'

const props = defineProps<{
  open: boolean
  day: WeeklyDaySchedule
  planId: string | null
  catalog: ExerciseDto[]
}>()

const emit = defineEmits<{
  (e: 'close'): void
  (e: 'finished'): void
  (e: 'swap', itemKey: string, replacement: ExerciseDto): void
}>()

const appStore = useAppStore()
const { activeInjuryCodes } = useMemberWeeklyWorkout()

const sessionId = ref<string>('')
const startingSession = ref(false)
const finishingSession = ref(false)
const activeExIndex = ref(0)
const sessionInitialExercisesByKey = ref<Record<string, { id: string; name: string }>>({})

// Wake Lock
const wakeLockActive = ref(false)
const wakeLockNotice = ref('')
let wakeLockSentinel: WakeLockSentinel | null = null

// Audio unlocked state
const audioReady = ref(false)

// Set inputs (>= 16px)
const weightInput = ref('20')
const repsInput = ref('10')
const loggedSetsByItem = ref<
  Record<string, Array<{ setNo: number; weightKg: number; reps: number; synced: boolean }>>
>({})

// Real-clock anchored Rest Timer (no vibration reliance — audio + color flash!)
const timerRunning = ref(false)
const timerAlertFlashing = ref(false)
const timerRemainingSec = ref(0)
const timerTotalSec = ref(90)
let timerEndTimestampMs = 0
let lastTickBeepSecond = -1
let timerInterval: ReturnType<typeof setInterval> | null = null

// Safe swap modal
const swapOpen = ref(false)
const swapLoading = ref(false)
const swapAlternatives = ref<SafeAlternativeExerciseDto[]>([])

const currentExercise = computed<WeeklyDayExerciseItem | null>(
  () => props.day.exercises[activeExIndex.value] ?? props.day.exercises[0] ?? null,
)

const currentLoggedSets = computed(() => {
  const key = currentExercise.value?.key
  if (!key) return []
  return loggedSetsByItem.value[key] ?? []
})

watch(currentExercise, (ex) => {
  if (!ex) return
  const parsedReps = Number.parseInt(ex.reps, 10)
  repsInput.value = Number.isFinite(parsedReps) && parsedReps > 0 ? String(parsedReps) : '10'
  if (typeof ex.weightKg === 'number' && ex.weightKg > 0) {
    weightInput.value = String(ex.weightKg)
  }
})

const totalCompletedSets = computed(() =>
  Object.values(loggedSetsByItem.value).reduce((sum, arr) => sum + arr.length, 0),
)

const totalPlannedExercises = computed(() => props.day.exercises.length)

const completedExercisesCount = computed(() =>
  props.day.exercises.reduce((count, ex) => {
    const done = loggedSetsByItem.value[ex.key]?.length ?? 0
    return count + (done >= Math.max(1, ex.sets) ? 1 : 0)
  }, 0),
)

const totalTargetSetsCount = computed(() =>
  props.day.exercises.reduce((sum, ex) => sum + Math.max(1, ex.sets), 0),
)

const completedTargetSetsCount = computed(() =>
  props.day.exercises.reduce((sum, ex) => {
    const target = Math.max(1, ex.sets)
    const done = loggedSetsByItem.value[ex.key]?.length ?? 0
    return sum + Math.min(target, done)
  }, 0),
)

const isAllDailyPlanCompleted = computed(
  () =>
    totalPlannedExercises.value > 0 &&
    completedExercisesCount.value === totalPlannedExercises.value,
)

const formattedTimer = computed(() => {
  const s = Math.max(0, timerRemainingSec.value)
  const mins = Math.floor(s / 60)
  const secs = s % 60
  return `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`
})

async function requestScreenKeepAwake(): Promise<void> {
  const res = await acquireWakeLock()
  wakeLockSentinel = res.sentinel
  wakeLockActive.value = res.active
  wakeLockNotice.value = res.message ?? ''
}

function handleVisibilityChange(): void {
  if (!props.open) return
  if (document.visibilityState === 'visible') {
    void requestScreenKeepAwake()
    recomputeTimerFromClock()
  }
}

function recomputeTimerFromClock(): void {
  if (!timerRunning.value) return
  const diffMs = timerEndTimestampMs - Date.now()
  const nextSec = Math.max(0, Math.ceil(diffMs / 1000))
  timerRemainingSec.value = nextSec

  if (nextSec > 0 && nextSec <= 3 && nextSec !== lastTickBeepSecond) {
    lastTickBeepSecond = nextSec
    void playRestTimerBeep({ frequencyHz: 660, durationMs: 90, count: 1, volume: 0.22 })
  }

  if (diffMs <= 0) {
    stopTimerInterval()
    timerRunning.value = false
    timerRemainingSec.value = 0
    timerAlertFlashing.value = true
    void playRestTimerBeep({
      frequencyHz: 988,
      durationMs: 220,
      count: 3,
      intervalMs: 130,
      volume: 0.35,
    })
  }
}

function stopTimerInterval(): void {
  if (timerInterval) {
    clearInterval(timerInterval)
    timerInterval = null
  }
}

async function startRestTimer(seconds: number): Promise<void> {
  timerAlertFlashing.value = false
  lastTickBeepSecond = -1
  timerTotalSec.value = seconds
  timerEndTimestampMs = Date.now() + seconds * 1000
  timerRemainingSec.value = seconds
  timerRunning.value = true

  stopTimerInterval()
  timerInterval = setInterval(recomputeTimerFromClock, 250)

  if (sessionId.value && !sessionId.value.startsWith('local-') && navigator.onLine) {
    try {
      const serverTimer = await startRestTimerApi(sessionId.value, seconds)
      const serverNow = new Date(serverTimer.serverNowUtc).getTime()
      const serverEnd = new Date(serverTimer.endTimeUtc).getTime()
      const offset = serverNow - Date.now()
      timerEndTimestampMs = serverEnd - offset
    } catch {
      // Giữ mốc thời gian thực cục bộ khi phòng gym mất sóng.
    }
  }
}

function cancelRestTimer(): void {
  stopTimerInterval()
  timerRunning.value = false
  timerAlertFlashing.value = false
  timerRemainingSec.value = 0
}

async function bootstrapSession(): Promise<void> {
  startingSession.value = true
  timerAlertFlashing.value = false
  audioReady.value = await unlockAudioContext()
  void ensurePersistentStorage()
  await requestScreenKeepAwake()

  const firstEx = props.day.exercises[0]
  if (firstEx) {
    const parsedReps = Number.parseInt(firstEx.reps, 10)
    repsInput.value = Number.isFinite(parsedReps) && parsedReps > 0 ? String(parsedReps) : '10'
    if (typeof firstEx.weightKg === 'number' && firstEx.weightKg > 0) {
      weightInput.value = String(firstEx.weightKg)
    }
  }

  const initialMap: Record<string, { id: string; name: string }> = {}
  const plannedExercises = props.day.exercises
    .map((ex) => {
      const serverId = resolveServerExerciseUuid(ex.exerciseId ?? ex.code)
      if (!serverId) return null
      initialMap[ex.key] = { id: serverId, name: ex.name }
      return {
        exerciseId: serverId,
        targetSets: Math.max(1, ex.sets),
      }
    })
    .filter((item): item is { exerciseId: string; targetSets: number } => item !== null)
  sessionInitialExercisesByKey.value = initialMap

  try {
    if (navigator.onLine) {
      const created = await startWorkoutSessionApi({
        planId: props.planId,
        dayIndex: props.day.weekdayIndex + 1,
        plannedExercises: plannedExercises.length > 0 ? plannedExercises : null,
        note: `Buổi tập ${props.day.focusTitle}`,
      })
      sessionId.value = created.id
    } else {
      sessionId.value = `local-${Date.now()}`
      saveLocalSessionMeta(sessionId.value, {
        dayIndex: props.day.weekdayIndex + 1,
        plannedExercises,
      })
    }
  } catch {
    // Vẫn cho phép hội viên tập & lưu từng set vào IndexedDB khi sóng yếu hoặc gói tạm khóa
    sessionId.value = `local-${Date.now()}`
    saveLocalSessionMeta(sessionId.value, {
      dayIndex: props.day.weekdayIndex + 1,
      plannedExercises,
    })
  } finally {
    startingSession.value = false
  }
}

async function handleCompleteSet(): Promise<void> {
  const ex = currentExercise.value
  if (!ex) return

  const reps = Math.max(1, Number.parseInt(repsInput.value, 10) || 10)
  const weightKg = Math.max(0, Number.parseFloat(weightInput.value) || 0)
  const existing = loggedSetsByItem.value[ex.key] ?? []
  const nextSetNo = existing.length + 1
  const clientUuid =
    typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
      ? crypto.randomUUID()
      : `set-${Date.now()}-${Math.random().toString(36).slice(2, 9)}`

  const effectiveId = resolveServerExerciseUuid(ex.exerciseId ?? ex.code) ?? ex.exerciseId ?? ex.code
  const initialRef = sessionInitialExercisesByKey.value[ex.key]
  const substitutedFrom =
    initialRef && initialRef.id !== effectiveId ? initialRef : undefined

  // 1. Lưu NGAY LẬP TỨC vào IndexedDB trước khi gọi mạng
  await enqueueWorkoutSet({
    clientUuid,
    workoutSessionId: sessionId.value || `local-${Date.now()}`,
    exerciseId: effectiveId,
    exerciseName: ex.name,
    substitutedFromExerciseId: substitutedFrom?.id,
    substitutedFromExerciseName: substitutedFrom?.name,
    setNumber: nextSetNo,
    reps,
    weightKg,
    recordedAtIso: new Date().toISOString(),
  })

  let syncedNow = false
  if (
    navigator.onLine &&
    sessionId.value &&
    !sessionId.value.startsWith('local-') &&
    ex.exerciseId
  ) {
    const res = await syncPendingOfflineSetsNow()
    syncedNow = res.synced > 0
  }

  loggedSetsByItem.value = {
    ...loggedSetsByItem.value,
    [ex.key]: [
      ...existing,
      {
        setNo: nextSetNo,
        weightKg,
        reps,
        synced: syncedNow,
      },
    ],
  }

  void playRestTimerBeep({ frequencyHz: 784, durationMs: 100, count: 1, volume: 0.2 })
  await startRestTimer(ex.restSeconds || 90)
}

async function openSafeSwap(): Promise<void> {
  const ex = currentExercise.value
  if (!ex) return
  swapOpen.value = true
  swapAlternatives.value = []

  if (!ex.exerciseId || !navigator.onLine) {
    const localSafe = props.catalog
      .filter(
        (c) =>
          c.isActive &&
          c.primaryMuscle === ex.primaryMuscle &&
          c.id !== ex.exerciseId &&
          c.equipmentStatus !== 'Broken' &&
          c.equipmentStatus !== 'Maintenance' &&
          c.equipmentStatus !== 'Decommissioned' &&
          !c.contraindications.some((x) => activeInjuryCodes.value.has(x.code.trim().toUpperCase())),
      )
      .slice(0, 6)
    swapAlternatives.value = localSafe.map((c) => ({
      id: c.id,
      code: c.code,
      name: c.name,
      primaryMuscle: c.primaryMuscle,
      primaryMuscleLabel: c.primaryMuscleLabel,
      difficulty: c.difficulty,
      difficultyLabel: mapDifficultyShortVi(c.difficulty),
      setupGuide: c.setupGuide,
      videoUrl: c.videoUrl,
      thumbnailUrl: c.thumbnailUrl,
      equipmentId: c.equipmentId,
      equipmentCode: c.equipmentCode,
      equipmentName: c.equipmentName,
      equipmentStatus: c.equipmentStatus,
      equipmentStatusLabel: c.equipmentStatusLabel,
    }))
    return
  }

  swapLoading.value = true
  try {
    const res = await getSafeExerciseAlternativesApi(ex.exerciseId)
    swapAlternatives.value = res.alternatives
  } catch {
    swapAlternatives.value = []
  } finally {
    swapLoading.value = false
  }
}

function applySwap(alt: SafeAlternativeExerciseDto): void {
  const ex = currentExercise.value
  if (!ex) return
  const found = props.catalog.find((c) => c.id === alt.id)
  if (found) {
    emit('swap', ex.key, found)
  }
  swapOpen.value = false
  appStore.pushToast({
    kind: TOAST_KINDS.Success,
    message: `Đã đổi tạm sang "${alt.name}" cho buổi hôm nay (không ghi đè giáo án gốc).`,
  })
}

async function handleFinishWorkout(): Promise<void> {
  finishingSession.value = true
  try {
    let completedStreakOnServer = false
    if (navigator.onLine && sessionId.value && !sessionId.value.startsWith('local-')) {
      await syncPendingOfflineSetsNow()
      const finished = await finishWorkoutSessionApi(
        sessionId.value,
        `Hoàn thành ${completedExercisesCount.value}/${totalPlannedExercises.value} bài (${totalCompletedSets.value} hiệp)`,
      )
      completedStreakOnServer = finished.isDailyPlanCompleted
    }

    if (totalPlannedExercises.value === 0) {
      appStore.pushToast({
        kind: TOAST_KINDS.Success,
        title: 'Đã lưu buổi phục hồi',
        message: 'Ngày nghỉ không có bài tập đề ra nên không cộng thêm vào chuỗi Streak.',
      })
    } else if (completedStreakOnServer || isAllDailyPlanCompleted.value) {
      appStore.pushToast({
        kind: TOAST_KINDS.Success,
        title: 'Hoàn thành buổi tập — +1 Streak!',
        message: `Bạn đã hoàn thành đủ ${totalPlannedExercises.value}/${totalPlannedExercises.value} bài tập & đủ số hiệp đề ra hôm nay.`,
      })
    } else {
      appStore.pushToast({
        kind: TOAST_KINDS.Warning,
        title: 'Đã lưu lịch sử tập luyện',
        message: `Mới hoàn thành ${completedExercisesCount.value}/${totalPlannedExercises.value} bài (${completedTargetSetsCount.value}/${totalTargetSetsCount.value} hiệp). Cần hoàn thành đủ toàn bộ bài & số hiệp đề ra mới được tính Streak.`,
      })
    }

    emit('finished')
    emit('close')
    // CHỈ mời cài đặt PWA sau khi hoàn thành buổi tập đầu tiên
    setTimeout(() => {
      requestContextualInstallPrompt('first-workout')
    }, 350)
  } catch {
    emit('close')
  } finally {
    finishingSession.value = false
  }
}

watch(
  () => props.open,
  (isOpen) => {
    if (isOpen) {
      activeExIndex.value = 0
      loggedSetsByItem.value = {}
      document.addEventListener('visibilitychange', handleVisibilityChange)
      void bootstrapSession()
    } else {
      document.removeEventListener('visibilitychange', handleVisibilityChange)
      stopTimerInterval()
      timerRunning.value = false
      timerAlertFlashing.value = false
      void releaseWakeLock(wakeLockSentinel)
      wakeLockSentinel = null
      wakeLockActive.value = false
    }
  },
)

onBeforeUnmount(() => {
  if (typeof document !== 'undefined') {
    document.removeEventListener('visibilitychange', handleVisibilityChange)
  }
  stopTimerInterval()
  void releaseWakeLock(wakeLockSentinel)
})
</script>

<template>
  <MemberBottomSheet
    :open="open"
    :title="`Đang tập · ${day.focusTitle}`"
    :subtitle="`${day.muscleSubtitle} · Đã lưu ${totalCompletedSets} hiệp`"
    max-width-class="max-w-xl"
    @close="emit('close')"
  >
    <div class="space-y-4 pb-3">
      <!-- Dải trạng thái Wake Lock / Âm báo / Chưa đồng bộ -->
      <div class="flex flex-wrap items-center gap-2 text-xs">
        <span
          class="inline-flex items-center gap-1.5 rounded-full border px-3 py-1 font-medium"
          :class="
            wakeLockActive
              ? 'border-[#c8f135]/35 bg-[#c8f135]/12 text-[#c8f135]'
              : 'border-white/12 bg-white/6 text-white/70'
          "
        >
          <SunMedium class="h-3.5 w-3.5" />
          <span>{{ wakeLockActive ? 'Giữ sáng màn hình: Bật' : 'Màn hình chuẩn' }}</span>
        </span>

        <span
          class="inline-flex items-center gap-1.5 rounded-full border border-white/12 bg-white/6 px-3 py-1 font-medium text-white/80"
        >
          <Volume2 class="h-3.5 w-3.5 text-[#c8f135]" />
          <span>{{ audioReady ? 'Âm báo: Sẵn sàng' : 'Âm báo & Đổi màu' }}</span>
        </span>

        <button
          v-if="pendingSetsCount > 0"
          type="button"
          class="inline-flex cursor-pointer items-center gap-1.5 rounded-full border border-amber-400/40 bg-amber-400/15 px-3 py-1 font-semibold text-amber-300"
          @click="syncPendingOfflineSetsNow()"
        >
          <CloudOff class="h-3.5 w-3.5" />
          <span>Chưa đồng bộ: {{ pendingSetsCount }} hiệp</span>
          <RefreshCw class="h-3 w-3" />
        </button>
      </div>

      <p v-if="wakeLockNotice" class="rounded-xl bg-white/5 px-3 py-2 text-xs text-white/65">
        {{ wakeLockNotice }}
      </p>

      <!-- Tiến độ hoàn thành bài tập trong ngày để tính Chuỗi (Streak) -->
      <div
        v-if="totalPlannedExercises > 0"
        class="rounded-2xl border px-3.5 py-2.5 text-xs"
        :class="
          isAllDailyPlanCompleted
            ? 'border-[#c8f135]/40 bg-[#c8f135]/12 text-[#c8f135]'
            : 'border-white/10 bg-white/[0.04] text-white/75'
        "
      >
        <div class="flex items-center justify-between gap-2 font-bold">
          <span class="inline-flex items-center gap-1.5">
            <Flame class="h-3.5 w-3.5 shrink-0" />
            <span>
              {{
                isAllDailyPlanCompleted
                  ? 'Đủ điều kiện +1 Streak!'
                  : `Tiến độ Streak hôm nay: ${completedExercisesCount}/${totalPlannedExercises} bài`
              }}
            </span>
          </span>
          <span class="tabular-nums">{{ completedTargetSetsCount }}/{{ totalTargetSetsCount }} hiệp</span>
        </div>
        <p class="mt-1 text-[11px] opacity-80">
          {{
            isAllDailyPlanCompleted
              ? 'Bạn đã hoàn thành toàn bộ bài tập & số hiệp đề ra. Bấm "Hoàn tất buổi" để ghi nhận chuỗi.'
              : 'Phải hoàn thành tất cả các bài và đủ số hiệp đề ra trong ngày rồi kết thúc buổi mới được tính chuỗi.'
          }}
        </p>
      </div>

      <!-- Thanh chọn bài trong buổi -->
      <div class="flex gap-2 overflow-x-auto pb-1">
        <button
          v-for="(ex, idx) in day.exercises"
          :key="ex.key"
          type="button"
          class="min-h-12 shrink-0 cursor-pointer rounded-2xl border px-3.5 py-2 text-left text-xs font-semibold transition"
          :class="
            idx === activeExIndex
              ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
              : (loggedSetsByItem[ex.key]?.length ?? 0) >= Math.max(1, ex.sets)
                ? 'border-[#c8f135]/40 bg-[#c8f135]/12 text-[#c8f135]'
                : 'border-white/10 bg-white/[0.04] text-white/80 hover:bg-white/[0.08]'
          "
          @click="activeExIndex = idx"
        >
          <span>{{ idx + 1 }}. {{ ex.name }}</span>
          <span
            class="ml-1.5 inline-flex items-center gap-0.5 rounded-full bg-black/20 px-1.5 py-0.5 text-[11px] tabular-nums"
          >
            <Check
              v-if="(loggedSetsByItem[ex.key]?.length ?? 0) >= Math.max(1, ex.sets)"
              class="h-3 w-3"
            />
            <span>{{ loggedSetsByItem[ex.key]?.length ?? 0 }}/{{ ex.sets }}</span>
          </span>
        </button>
      </div>

      <!-- Bài tập hiện tại -->
      <div
        v-if="currentExercise"
        class="rounded-3xl border border-white/10 bg-[#11151b] p-4"
      >
        <div class="mb-3.5">
          <ExerciseVideoPlayer
            :code="currentExercise.code"
            :video-url="currentExercise.videoUrl"
            :thumbnail-url="currentExercise.thumbnailUrl"
            :primary-muscle="currentExercise.primaryMuscle"
            :title="currentExercise.name"
          />
        </div>

        <div class="flex items-start justify-between gap-3">
          <div class="min-w-0 flex-1">
            <h3 class="text-base font-bold text-white">{{ currentExercise.name }}</h3>
            <p class="text-xs text-white/60">{{ currentExercise.subtitleVi }}</p>
            <div class="mt-2 flex flex-wrap items-center gap-2 text-xs text-white/80">
              <span class="font-semibold">{{ currentExercise.sets }} × {{ currentExercise.reps }}</span>
              <span>· Nghỉ {{ currentExercise.restSeconds }}s</span>
              <DifficultySignalBadge :level="currentExercise.difficultyBadge" />
            </div>
          </div>
          <button
            type="button"
            class="flex h-11 w-11 shrink-0 cursor-pointer items-center justify-center rounded-full border border-white/12 bg-white/6 text-white/80 transition hover:bg-white/12"
            title="Đổi bài tương đương an toàn"
            aria-label="Đổi bài tương đương an toàn"
            @click="openSafeSwap"
          >
            <ArrowLeftRight class="h-4 w-4" />
          </button>
        </div>

        <p class="mt-3 rounded-2xl bg-white/[0.04] px-3.5 py-2.5 text-xs leading-relaxed text-white/70">
          {{ currentExercise.setupGuide }}
        </p>

        <!-- Form ghi nhận Set (ô nhập >= 16px chống zoom iOS) -->
        <div class="mt-4 grid grid-cols-2 gap-3">
          <label class="block">
            <span class="mb-1 block text-xs font-semibold text-white/60">Mức tạ (kg)</span>
            <input
              v-model="weightInput"
              type="number"
              inputmode="decimal"
              step="0.5"
              min="0"
              class="min-h-12 w-full rounded-2xl border border-white/12 bg-[#181e27] px-3.5 text-base font-bold text-white focus:border-[#c8f135] focus:outline-none"
            />
          </label>
          <label class="block">
            <span class="mb-1 block text-xs font-semibold text-white/60">Số lần (Reps)</span>
            <input
              v-model="repsInput"
              type="number"
              inputmode="numeric"
              min="1"
              class="min-h-12 w-full rounded-2xl border border-white/12 bg-[#181e27] px-3.5 text-base font-bold text-white focus:border-[#c8f135] focus:outline-none"
            />
          </label>
        </div>

        <button
          type="button"
          class="mt-3.5 flex min-h-13 w-full cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] px-5 py-3 text-base font-extrabold text-[#0b0e11] shadow-[0_0_24px_rgba(200,241,53,0.28)] transition hover:bg-[#d5f84f]"
          :disabled="startingSession"
          @click="handleCompleteSet"
        >
          <Plus class="h-5 w-5" />
          <span>Hoàn thành Hiệp {{ currentLoggedSets.length + 1 }} (Lưu ngay Offline)</span>
        </button>

        <!-- Danh sách hiệp đã ghi -->
        <div v-if="currentLoggedSets.length > 0" class="mt-3.5 space-y-1.5">
          <div
            v-for="s in currentLoggedSets"
            :key="s.setNo"
            class="flex items-center justify-between rounded-xl border border-white/8 bg-white/[0.03] px-3 py-2 text-xs"
          >
            <span class="font-semibold text-white">Hiệp {{ s.setNo }}</span>
            <span class="text-white/80">{{ s.weightKg }} kg × {{ s.reps }} lần</span>
            <span
              class="inline-flex items-center gap-1 font-semibold"
              :class="s.synced ? 'text-[#c8f135]' : 'text-amber-300'"
            >
              <Check v-if="s.synced" class="h-3.5 w-3.5" />
              <span>{{ s.synced ? 'Đã đồng bộ' : 'Đã lưu máy' }}</span>
            </span>
          </div>
        </div>
      </div>

      <!-- Đồng hồ nghỉ mốc thời gian thực: Đổi màu + Âm báo (không phụ thuộc rung!) -->
      <div
        class="rounded-3xl border p-4 transition-colors duration-300"
        :class="
          timerAlertFlashing
            ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11] ring-4 ring-[#c8f135]/40'
            : timerRunning
              ? 'border-[#2bc4ff]/45 bg-[#10202b] text-white'
              : 'border-white/10 bg-white/[0.03] text-white'
        "
      >
        <div class="flex items-center justify-between gap-3">
          <div>
            <p
              class="text-xs font-bold tracking-wider uppercase"
              :class="timerAlertFlashing ? 'text-[#0b0e11]/80' : 'text-white/60'"
            >
              {{
                timerAlertFlashing
                  ? 'HẾT GIỜ NGHỈ — VÀO HIỆP TIẾP THEO!'
                  : timerRunning
                    ? 'ĐỒNG HỒ NGHỈ (MỐC THỜI GIAN THỰC)'
                    : 'BẤM GIỜ NGHỈ NHANH'
              }}
            </p>
            <p class="mt-0.5 text-3xl font-black tabular-nums">
              {{ timerRunning ? formattedTimer : '00:00' }}
            </p>
          </div>

          <div class="flex flex-wrap items-center gap-1.5">
            <button
              v-for="sec in [60, 90, 120]"
              :key="sec"
              type="button"
              class="min-h-11 min-w-12 cursor-pointer rounded-full border px-3 text-xs font-bold transition"
              :class="
                timerAlertFlashing
                  ? 'border-[#0b0e11]/25 bg-[#0b0e11]/10 text-[#0b0e11]'
                  : 'border-white/15 bg-white/8 text-white hover:bg-white/15'
              "
              @click="startRestTimer(sec)"
            >
              {{ sec }}s
            </button>
            <button
              v-if="timerRunning || timerAlertFlashing"
              type="button"
              class="min-h-11 cursor-pointer rounded-full px-3.5 text-xs font-bold"
              :class="
                timerAlertFlashing
                  ? 'bg-[#0b0e11] text-[#c8f135]'
                  : 'bg-white/15 text-white hover:bg-white/25'
              "
              @click="cancelRestTimer"
            >
              Dừng
            </button>
          </div>
        </div>
      </div>

      <!-- Đổi bài tương đương an toàn (X-05) -->
      <div v-if="swapOpen" class="rounded-3xl border border-[#c8f135]/30 bg-[#131920] p-4">
        <div class="flex items-center justify-between">
          <p class="text-sm font-bold text-white">Chọn bài thay thế an toàn (cùng nhóm cơ)</p>
          <button
            type="button"
            class="min-h-11 px-2 text-xs text-white/60 hover:text-white"
            @click="swapOpen = false"
          >
            Đóng
          </button>
        </div>
        <p v-if="swapLoading" class="py-3 text-xs text-white/60">
          Đang lọc bài tập an toàn (tránh chấn thương & thiết bị bảo trì)...
        </p>
        <p v-else-if="swapAlternatives.length === 0" class="py-3 text-xs text-white/60">
          Không tìm thấy bài tập thay thế phù hợp.
        </p>
        <div v-else class="mt-2.5 space-y-2">
          <button
            v-for="alt in swapAlternatives"
            :key="alt.id"
            type="button"
            class="flex min-h-13 w-full cursor-pointer items-center justify-between rounded-2xl border border-white/10 bg-white/[0.04] px-3.5 py-2.5 text-left transition hover:border-[#c8f135]/50"
            @click="applySwap(alt)"
          >
            <div>
              <p class="text-sm font-semibold text-white">{{ alt.name }}</p>
              <p class="text-xs text-white/55">
                {{ alt.primaryMuscleLabel }} · {{ alt.equipmentName ?? 'Tay không' }}
              </p>
            </div>
            <Play class="h-4 w-4 text-[#c8f135]" />
          </button>
        </div>
      </div>

      <!-- Nút kết thúc buổi tập -->
      <div class="flex items-center justify-between gap-3 pt-1">
        <p class="text-xs text-white/50">
          Bài tập không phải tư vấn y khoa. Dừng ngay nếu đau hoặc chóng mặt.
        </p>
        <button
          type="button"
          class="inline-flex min-h-12 shrink-0 cursor-pointer items-center gap-2 rounded-full border border-[#c8f135]/40 bg-[#c8f135]/15 px-5 py-2.5 text-sm font-bold text-[#c8f135] transition hover:bg-[#c8f135] hover:text-[#0b0e11]"
          :disabled="finishingSession"
          @click="handleFinishWorkout"
        >
          <Flame class="h-4 w-4" />
          <span>{{ finishingSession ? 'Đang lưu...' : 'Hoàn tất buổi' }}</span>
        </button>
      </div>
    </div>
  </MemberBottomSheet>
</template>
