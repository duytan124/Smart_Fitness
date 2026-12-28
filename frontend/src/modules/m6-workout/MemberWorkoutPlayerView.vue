<script setup lang="ts">
import {
  AlertTriangle,
  ArrowLeftRight,
  CalendarClock,
  CheckCircle2,
  CloudOff,
  Dumbbell,
  Flame,
  Loader2,
  Play,
  QrCode,
  RefreshCw,
  RotateCcw,
  ShieldAlert,
  Sparkles,
  Square,
  Sun,
  Timer,
  TrendingUp,
  Trophy,
  UploadCloud,
  Volume2,
} from 'lucide-vue-next'
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { RouterLink } from 'vue-router'
import MemberBottomSheet from '@/modules/member-pwa/components/MemberBottomSheet.vue'
import { playRestTimerBeep, unlockAudioContext } from '@/platform/audio'
import { formatDateTimeVi, formatDateVi, formatKg } from '@/platform/format'
import {
  deleteWorkoutSet,
  enqueueWorkoutSet,
  getPendingWorkoutSets,
  isOfflineDbSupported,
  markWorkoutSetSynced,
  type OfflineWorkoutSetRecord,
} from '@/platform/offlineDb'
import { isVibrationSupported, vibrate } from '@/platform/vibration'
import {
  acquireWakeLock,
  isWakeLockSupported,
  releaseWakeLock,
  WAKE_LOCK_IOS_FALLBACK_MESSAGE,
} from '@/platform/wakeLock'
import { ApiError } from '@/services/api'
import { listExercisesApi, type ExerciseDto } from '@/services/exerciseApi'
import {
  AI_DISCLOSURE_VI,
  AI_MEDICAL_DISCLAIMER_VI,
  getLatestAiRoadmapApi,
  type AiRoadmapDto,
} from '@/services/nutritionApi'
import {
  finishWorkoutSessionApi,
  getMemberActiveWorkoutPlanApi,
  getMemberProgressApi,
  getSafeExerciseAlternativesApi,
  getWorkoutSessionByIdApi,
  startRestTimerApi,
  startWorkoutSessionApi,
  syncWorkoutSetsApi,
  type MemberProgressResponseDto,
  type SafeAlternativeExerciseDto,
  type SafeAlternativesResponseDto,
  type WorkoutPlanDto,
  type WorkoutPlanItemDto,
  type WorkoutSessionDto,
  type WorkoutSetDto,
  type WorkoutSetSyncItemPayload,
} from '@/services/workoutApi'
import { useAppStore } from '@/stores/app'
import { useAuthStore } from '@/stores/auth'

type ViewTab = 'pt-plan' | 'ai-reference' | 'progress'

interface SessionSubstitution {
  originalExerciseId: string
  originalExerciseName: string
  replacementExerciseId: string
  replacementExerciseName: string
  replacementCode: string
  replacementSetupGuide: string
  replacementVideoUrl: string | null
  replacementDifficultyLabel: string
  replacementEquipmentName: string | null
}

interface ConflictEntry {
  localRecord: OfflineWorkoutSetRecord
  serverSet: WorkoutSetDto | null
  message: string
}

interface CachedMemberPlanState {
  activePlan: WorkoutPlanDto | null
  hasActiveInjuryAlert: boolean
  activeInjuryLabels: string[]
  primarySourceNote: string
}

interface ActiveWorkoutDisplayItem {
  key: string
  sourcePlanItemId: string | null
  dayIndex: number
  orderIndex: number
  originalExerciseId: string | null
  originalDisplayName: string
  effectiveExerciseId: string | null
  effectiveName: string
  setsTarget: number
  repsTarget: string
  restSeconds: number
  note: string | null
  setupGuide: string
  videoUrl: string | null
  difficultyLabel: string | null
  equipmentName: string | null
  isSubstituted: boolean
  originalExerciseName: string | null
}

const DEFAULT_PRIMARY_SOURCE_NOTE =
  'Giáo án do Huấn luyện viên (PT) xây dựng luôn là lộ trình mặc định chính. Lộ trình gợi ý AI (nếu có) chỉ mang tính tham khảo và không ghi đè giáo án PT.'

const REST_PRESETS = [60, 90, 120, 180] as const

const appStore = useAppStore()
const authStore = useAuthStore()

const userId = computed(() => authStore.user?.id ?? '')
const activeSessionStorageKey = computed(() =>
  userId.value ? `sf_m6_active_session_${userId.value}` : 'sf_m6_active_session',
)
const cachedPlanStorageKey = computed(() =>
  userId.value ? `sf_m6_cached_plan_${userId.value}` : 'sf_m6_cached_plan',
)

const activeTab = ref<ViewTab>('pt-plan')

// Plan & catalog state
const loadingPlan = ref(false)
const planError = ref('')
const activePlan = ref<WorkoutPlanDto | null>(null)
const hasActiveInjuryAlert = ref(false)
const activeInjuryLabels = ref<string[]>([])
const primarySourceNote = ref(DEFAULT_PRIMARY_SOURCE_NOTE)
const selectedDay = ref<number>(1)
const exercisesCatalog = ref<ExerciseDto[]>([])
const selectedFreeExerciseId = ref<string>('')

// Session state
const sessionLoading = ref(false)
const activeSession = ref<WorkoutSessionDto | null>(null)
const sessionNote = ref('')
const finishNote = ref('')
const selectedItemKey = ref<string>('')
const substitutions = ref<Record<string, SessionSubstitution>>({})
const videoLoadError = ref(false)

// Feedback banners
const feedbackError = ref('')
const feedbackSuccess = ref('')

// Set logging form
const setNumberInput = ref<string>('1')
const repsInput = ref<string>('10')
const weightKgInput = ref<string>('20')
const rpeInput = ref<string>('')
const setNoteInput = ref<string>('')
const loggingSet = ref(false)

// Offline sync & conflicts
const offlineDbAvailable = isOfflineDbSupported()
const pendingQueue = ref<OfflineWorkoutSetRecord[]>([])
const syncedSetCache = ref<WorkoutSetDto[]>([])
const syncingQueue = ref(false)
const conflictEntries = ref<ConflictEntry[]>([])
const conflictModalDismissed = ref(false)
const resolvingConflictUuid = ref<string | null>(null)

// Wake Lock state
const wakeLockSupported = isWakeLockSupported()
const wakeLockActive = ref(false)
const wakeLockMessage = ref('')
let wakeLockSentinel: WakeLockSentinel | null = null

// Rest Timer state (server-anchored)
const restSecondsInput = ref<string>('90')
const timerRunning = ref(false)
const timerRemainingSeconds = ref(0)
const timerTotalSeconds = ref(0)
const timerUsingLocalClock = ref(false)
const timerLoading = ref(false)
let serverClockOffsetMs = 0
let timerEndTimeMs = 0
let timerIntervalId: ReturnType<typeof setInterval> | null = null
const vibrationSupported = isVibrationSupported()

// Safe alternative modal state
const alternativesModalOpen = ref(false)
const alternativesLoading = ref(false)
const alternativesError = ref('')
const alternativesData = ref<SafeAlternativesResponseDto | null>(null)
const alternativesTargetItem = ref<ActiveWorkoutDisplayItem | null>(null)

// Progress tab state
const progressLoading = ref(false)
const progressError = ref('')
const progressData = ref<MemberProgressResponseDto | null>(null)

// AI Roadmap reference state (read-only per BR-05)
const aiRoadmapLoading = ref(false)
const aiRoadmapLoaded = ref(false)
const aiRoadmapError = ref('')
const aiRoadmap = ref<AiRoadmapDto | null>(null)

const exercisesById = computed(() => {
  const map = new Map<string, ExerciseDto>()
  for (const ex of exercisesCatalog.value) {
    map.set(ex.id, ex)
  }
  return map
})

const availableDays = computed<number[]>(() => {
  if (!activePlan.value || activePlan.value.items.length === 0) return [1]
  const unique = new Set<number>()
  for (const item of activePlan.value.items) {
    unique.add(item.dayIndex)
  }
  return Array.from(unique).sort((a, b) => a - b)
})

const displayItems = computed<ActiveWorkoutDisplayItem[]>(() => {
  if (activePlan.value && activePlan.value.items.length > 0) {
    return activePlan.value.items
      .filter((item: WorkoutPlanItemDto) => item.dayIndex === selectedDay.value)
      .sort((a, b) => a.orderIndex - b.orderIndex)
      .map((item) => {
        const sub = item.exerciseId ? substitutions.value[item.id] : undefined
        const effectiveExId = sub?.replacementExerciseId ?? item.exerciseId
        const catalogEx = effectiveExId ? exercisesById.value.get(effectiveExId) : undefined

        return {
          key: item.id,
          sourcePlanItemId: item.id,
          dayIndex: item.dayIndex,
          orderIndex: item.orderIndex,
          originalExerciseId: item.exerciseId,
          originalDisplayName: item.displayName,
          effectiveExerciseId: effectiveExId,
          effectiveName: sub?.replacementExerciseName ?? item.displayName,
          setsTarget: item.sets,
          repsTarget: item.reps,
          restSeconds: item.restSeconds > 0 ? item.restSeconds : 60,
          note: item.note,
          setupGuide:
            sub?.replacementSetupGuide ??
            catalogEx?.setupGuide ??
            'Giữ kiểm soát chuyển động, hít thở đều và thực hiện đúng biên độ kỹ thuật.',
          videoUrl: sub?.replacementVideoUrl ?? catalogEx?.videoUrl ?? null,
          difficultyLabel: sub?.replacementDifficultyLabel ?? catalogEx?.difficultyLabel ?? null,
          equipmentName: sub?.replacementEquipmentName ?? catalogEx?.equipmentName ?? null,
          isSubstituted: Boolean(sub),
          originalExerciseName: sub?.originalExerciseName ?? null,
        }
      })
  }

  // Fallback tự tập khi hội viên chưa có giáo án PT
  const chosenId = selectedFreeExerciseId.value || exercisesCatalog.value[0]?.id || ''
  const chosen = chosenId ? exercisesById.value.get(chosenId) : undefined
  if (!chosen) return []

  const key = `free-${chosen.id}`
  const sub = substitutions.value[key]
  const effectiveId = sub?.replacementExerciseId ?? chosen.id
  const catalogEx = exercisesById.value.get(effectiveId)

  return [
    {
      key,
      sourcePlanItemId: null,
      dayIndex: 1,
      orderIndex: 1,
      originalExerciseId: chosen.id,
      originalDisplayName: chosen.name,
      effectiveExerciseId: effectiveId,
      effectiveName: sub?.replacementExerciseName ?? chosen.name,
      setsTarget: 3,
      repsTarget: '10',
      restSeconds: 60,
      note: null,
      setupGuide: sub?.replacementSetupGuide ?? catalogEx?.setupGuide ?? chosen.setupGuide,
      videoUrl: sub?.replacementVideoUrl ?? catalogEx?.videoUrl ?? chosen.videoUrl,
      difficultyLabel:
        sub?.replacementDifficultyLabel ?? catalogEx?.difficultyLabel ?? chosen.difficultyLabel,
      equipmentName:
        sub?.replacementEquipmentName ?? catalogEx?.equipmentName ?? chosen.equipmentName,
      isSubstituted: Boolean(sub),
      originalExerciseName: sub?.originalExerciseName ?? null,
    },
  ]
})

const currentItem = computed<ActiveWorkoutDisplayItem | null>(() => {
  if (displayItems.value.length === 0) return null
  return (
    displayItems.value.find((item) => item.key === selectedItemKey.value) ??
    displayItems.value[0] ??
    null
  )
})

const pendingCount = computed(() => pendingQueue.value.length)

const conflictModalOpen = computed(
  () => !conflictModalDismissed.value && conflictEntries.value.length > 0,
)

const mergedSessionLogs = computed(() => {
  const sessionId = activeSession.value?.id
  const syncedByUuid = new Map<string, WorkoutSetDto>()
  for (const s of syncedSetCache.value) {
    if (!sessionId || s.sessionId === sessionId) {
      syncedByUuid.set(s.clientUuid, s)
    }
  }

  const rows: Array<{
    clientUuid: string
    exerciseName: string
    substitutedFromName: string | null
    setNo: number
    reps: number
    weightKg: number
    rpe: number | null
    note: string | null
    completedAt: string
    status: 'synced' | 'pending' | 'conflict'
  }> = []

  const conflictSet = new Set(conflictEntries.value.map((c) => c.localRecord.clientUuid))
  const seen = new Set<string>()

  for (const pending of pendingQueue.value) {
    if (sessionId && pending.workoutSessionId !== sessionId) continue
    seen.add(pending.clientUuid)
    const catalogName =
      pending.exerciseName ?? exercisesById.value.get(pending.exerciseId)?.name ?? 'Bài tập'
    rows.push({
      clientUuid: pending.clientUuid,
      exerciseName: catalogName,
      substitutedFromName: pending.substitutedFromExerciseName ?? null,
      setNo: pending.setNumber,
      reps: pending.reps,
      weightKg: pending.weightKg,
      rpe: pending.rpe ?? null,
      note: pending.note ?? null,
      completedAt: pending.recordedAtIso,
      status: conflictSet.has(pending.clientUuid) ? 'conflict' : 'pending',
    })
  }

  for (const s of syncedByUuid.values()) {
    if (seen.has(s.clientUuid)) continue
    rows.push({
      clientUuid: s.clientUuid,
      exerciseName: s.exerciseName || exercisesById.value.get(s.exerciseId)?.name || 'Bài tập',
      substitutedFromName: s.substitutedFromExerciseName,
      setNo: s.setNo,
      reps: s.reps,
      weightKg: s.weightKg,
      rpe: s.rpe,
      note: s.note,
      completedAt: s.completedAt,
      status: 'synced',
    })
  }

  return rows.sort((a, b) => Date.parse(b.completedAt) - Date.parse(a.completedAt))
})

const timerFormatted = computed(() => {
  const total = Math.max(0, timerRemainingSeconds.value)
  const mins = Math.floor(total / 60)
  const secs = total % 60
  return `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`
})

const timerProgressPercent = computed(() => {
  if (timerTotalSeconds.value <= 0) return 0
  return Math.min(100, Math.max(0, (timerRemainingSeconds.value / timerTotalSeconds.value) * 100))
})

watch(
  () => currentItem.value?.key,
  () => {
    videoLoadError.value = false
    if (currentItem.value) {
      restSecondsInput.value = String(Math.min(600, Math.max(5, currentItem.value.restSeconds)))
      suggestNextSetNumber()
    }
  },
)

watch(
  () => currentItem.value?.videoUrl,
  () => {
    videoLoadError.value = false
  },
)

async function loadAiRoadmapReference(): Promise<void> {
  aiRoadmapLoading.value = true
  aiRoadmapError.value = ''
  try {
    aiRoadmap.value = await getLatestAiRoadmapApi()
    aiRoadmapLoaded.value = true
  } catch (error) {
    aiRoadmapError.value = extractErrorMessage(
      error,
      'Không thể tải lộ trình AI tham khảo lúc này. Vui lòng thử lại.',
    )
  } finally {
    aiRoadmapLoading.value = false
  }
}

watch(activeTab, (tab) => {
  if (tab === 'progress' && !progressData.value && !progressLoading.value) {
    void loadProgress()
  }
  if (tab === 'ai-reference' && !aiRoadmapLoaded.value && !aiRoadmapLoading.value) {
    void loadAiRoadmapReference()
  }
})

function extractErrorMessage(error: unknown, fallback: string): string {
  if (error instanceof ApiError) return error.message
  if (error instanceof Error && error.message) return error.message
  return fallback
}

function formatVietnamDateOnly(value: string | null | undefined): string {
  if (!value) return '--/--/----'
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value.trim())
  if (match) {
    return `${match[3]}/${match[2]}/${match[1]}`
  }
  return formatDateVi(value)
}

function generateClientUuid(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID()
  }
  const bytes = new Uint8Array(16)
  crypto.getRandomValues(bytes)
  bytes[6] = ((bytes[6] ?? 0) & 0x0f) | 0x40
  bytes[8] = ((bytes[8] ?? 0) & 0x3f) | 0x80
  const hex = Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('')
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`
}

function clearFeedback(): void {
  feedbackError.value = ''
  feedbackSuccess.value = ''
}

function saveActiveSessionToStorage(session: WorkoutSessionDto | null): void {
  if (typeof localStorage === 'undefined') return
  if (!session || session.finishedAt) {
    localStorage.removeItem(activeSessionStorageKey.value)
    return
  }
  localStorage.setItem(activeSessionStorageKey.value, JSON.stringify(session))
}

function restoreActiveSessionFromStorage(): WorkoutSessionDto | null {
  if (typeof localStorage === 'undefined') return null
  try {
    const raw = localStorage.getItem(activeSessionStorageKey.value)
    if (!raw) return null
    const parsed = JSON.parse(raw) as WorkoutSessionDto
    if (!parsed?.id || parsed.finishedAt) return null
    return parsed
  } catch {
    return null
  }
}

function saveCachedPlan(state: CachedMemberPlanState): void {
  if (typeof localStorage === 'undefined') return
  try {
    localStorage.setItem(cachedPlanStorageKey.value, JSON.stringify(state))
  } catch {
    // Bỏ qua nếu bộ nhớ cục bộ đầy.
  }
}

function loadCachedPlan(): CachedMemberPlanState | null {
  if (typeof localStorage === 'undefined') return null
  try {
    const raw = localStorage.getItem(cachedPlanStorageKey.value)
    if (!raw) return null
    return JSON.parse(raw) as CachedMemberPlanState
  } catch {
    return null
  }
}

function suggestNextSetNumber(): void {
  const item = currentItem.value
  if (!item?.effectiveExerciseId) {
    setNumberInput.value = '1'
    return
  }
  const count = mergedSessionLogs.value.filter(
    (row) => row.exerciseName === item.effectiveName,
  ).length
  setNumberInput.value = String(count + 1)
}

async function refreshPendingQueue(): Promise<void> {
  if (!offlineDbAvailable) {
    pendingQueue.value = []
    return
  }
  try {
    pendingQueue.value = await getPendingWorkoutSets()
  } catch {
    pendingQueue.value = []
  }
}

async function loadInitialData(): Promise<void> {
  loadingPlan.value = true
  planError.value = ''

  const restored = restoreActiveSessionFromStorage()
  if (restored) {
    activeSession.value = restored
    syncedSetCache.value = restored.sets ?? []
  }

  await refreshPendingQueue()

  try {
    const [planResult, catalogResult] = await Promise.allSettled([
      getMemberActiveWorkoutPlanApi(),
      listExercisesApi(),
    ])

    if (planResult.status === 'fulfilled') {
      activePlan.value = planResult.value.activePlan
      hasActiveInjuryAlert.value = planResult.value.hasActiveInjuryAlert
      activeInjuryLabels.value = planResult.value.activeInjuryLabels
      primarySourceNote.value = planResult.value.primarySourceNote || DEFAULT_PRIMARY_SOURCE_NOTE
      saveCachedPlan({
        activePlan: activePlan.value,
        hasActiveInjuryAlert: hasActiveInjuryAlert.value,
        activeInjuryLabels: activeInjuryLabels.value,
        primarySourceNote: primarySourceNote.value,
      })
    } else {
      const cached = loadCachedPlan()
      if (cached) {
        activePlan.value = cached.activePlan
        hasActiveInjuryAlert.value = cached.hasActiveInjuryAlert
        activeInjuryLabels.value = cached.activeInjuryLabels
        primarySourceNote.value = cached.primarySourceNote
        planError.value = 'Đang hiển thị giáo án đã lưu tạm trên thiết bị do mất kết nối mạng.'
      } else {
        planError.value = extractErrorMessage(
          planResult.reason,
          'Không thể tải giáo án PT lúc này. Vui lòng thử lại.',
        )
      }
    }

    if (catalogResult.status === 'fulfilled') {
      exercisesCatalog.value = catalogResult.value
      if (!selectedFreeExerciseId.value && catalogResult.value.length > 0) {
        selectedFreeExerciseId.value = catalogResult.value[0]?.id ?? ''
      }
    }

    if (availableDays.value.length > 0 && !availableDays.value.includes(selectedDay.value)) {
      selectedDay.value = availableDays.value[0] ?? 1
    }

    if (displayItems.value.length > 0 && !selectedItemKey.value) {
      selectedItemKey.value = displayItems.value[0]?.key ?? ''
    }

    if (restored && appStore.isOnline) {
      try {
        const fresh = await getWorkoutSessionByIdApi(restored.id)
        if (fresh.finishedAt) {
          activeSession.value = null
          syncedSetCache.value = []
          saveActiveSessionToStorage(null)
        } else {
          activeSession.value = fresh
          syncedSetCache.value = fresh.sets
          saveActiveSessionToStorage(fresh)
        }
      } catch {
        // Giữ phiên lưu tạm khi ngoại tuyến tạm thời.
      }
    }
  } finally {
    loadingPlan.value = false
    suggestNextSetNumber()
  }

  if (appStore.isOnline && pendingQueue.value.length > 0) {
    await syncPendingSets(false)
  }
}

async function handleStartSession(): Promise<void> {
  clearFeedback()
  sessionLoading.value = true
  try {
    const plannedExercises = displayItems.value
      .filter((item) => Boolean(item.effectiveExerciseId))
      .map((item) => ({
        exerciseId: item.effectiveExerciseId!,
        targetSets: Math.max(1, item.setsTarget),
      }))

    const created = await startWorkoutSessionApi({
      planId: activePlan.value?.id ?? null,
      dayIndex: selectedDay.value,
      plannedExercises: plannedExercises.length > 0 ? plannedExercises : null,
      note: sessionNote.value.trim() || null,
    })
    activeSession.value = created
    syncedSetCache.value = created.sets
    substitutions.value = {}
    finishNote.value = ''
    saveActiveSessionToStorage(created)
    feedbackSuccess.value =
      'Đã bắt đầu buổi tập. Chúc bạn tập luyện hiệu quả (tự tập không giới hạn 120 phút).'
    suggestNextSetNumber()
  } catch (error) {
    feedbackError.value = extractErrorMessage(
      error,
      'Không thể bắt đầu buổi tập lúc này. Cần kết nối mạng để khởi tạo phiên tập.',
    )
  } finally {
    sessionLoading.value = false
  }
}

async function handleFinishSession(): Promise<void> {
  if (!activeSession.value) return
  clearFeedback()
  sessionLoading.value = true

  try {
    if (pendingQueue.value.length > 0 && appStore.isOnline) {
      await syncPendingSets(false)
    }

    const finished = await finishWorkoutSessionApi(
      activeSession.value.id,
      finishNote.value.trim() || sessionNote.value.trim() || null,
    )
    stopRestTimer()
    activeSession.value = null
    syncedSetCache.value = []
    substitutions.value = {}
    saveActiveSessionToStorage(null)
    feedbackSuccess.value = finished.isDailyPlanCompleted
      ? `Đã hoàn thành toàn bộ ${finished.completedExerciseCount}/${finished.plannedExerciseCount} bài đề ra — +1 Streak (${finished.sets.length} hiệp đã lưu)!`
      : `Đã kết thúc buổi tập (${finished.sets.length} hiệp đã lưu). Cần hoàn thành đủ toàn bộ bài & số hiệp đề ra trong ngày để được tính Streak.`
    progressData.value = null
    if (activeTab.value === 'progress') {
      await loadProgress()
    }
  } catch (error) {
    feedbackError.value = extractErrorMessage(
      error,
      'Không thể kết thúc buổi tập khi ngoại tuyến. Hiệp tập vẫn đang được lưu an toàn trong IndexedDB.',
    )
  } finally {
    sessionLoading.value = false
  }
}

async function handleToggleWakeLock(): Promise<void> {
  if (wakeLockActive.value) {
    await releaseWakeLock(wakeLockSentinel)
    wakeLockSentinel = null
    wakeLockActive.value = false
    wakeLockMessage.value = ''
    return
  }

  if (!wakeLockSupported) {
    wakeLockActive.value = false
    wakeLockMessage.value = WAKE_LOCK_IOS_FALLBACK_MESSAGE
    return
  }

  const result = await acquireWakeLock()
  wakeLockSentinel = result.sentinel
  wakeLockActive.value = result.active
  wakeLockMessage.value = result.message ?? ''

  if (result.sentinel) {
    result.sentinel.addEventListener('release', () => {
      if (document.visibilityState === 'hidden') {
        return
      }
      wakeLockActive.value = false
    })
  }
}

async function handleVisibilityChange(): Promise<void> {
  if (document.visibilityState === 'visible' && wakeLockActive.value && wakeLockSupported) {
    const result = await acquireWakeLock()
    wakeLockSentinel = result.sentinel
    if (!result.active) {
      wakeLockActive.value = false
      if (result.message) {
        wakeLockMessage.value = result.message
      }
    }
  }
}

function stopRestTimer(): void {
  if (timerIntervalId !== null) {
    clearInterval(timerIntervalId)
    timerIntervalId = null
  }
  timerRunning.value = false
  timerRemainingSeconds.value = 0
  timerTotalSeconds.value = 0
  timerEndTimeMs = 0
}

function tickRestTimer(): void {
  if (!timerRunning.value || timerEndTimeMs <= 0) return
  const estimatedServerNowMs = Date.now() + serverClockOffsetMs
  const remaining = Math.max(0, Math.ceil((timerEndTimeMs - estimatedServerNowMs) / 1000))
  timerRemainingSeconds.value = remaining

  if (remaining <= 0) {
    stopRestTimer()
    void playRestTimerBeep({ count: 3, frequencyHz: 880, durationMs: 180, intervalMs: 120 })
    if (vibrationSupported) {
      vibrate([220, 100, 220])
    }
    appStore.pushToast({
      kind: 'success',
      title: 'Hết giờ nghỉ giữa hiệp',
      message: 'Đã sẵn sàng cho hiệp tập tiếp theo!',
      durationMs: 4000,
    })
  }
}

async function handleStartRestTimer(presetSeconds?: number): Promise<void> {
  clearFeedback()
  await unlockAudioContext()

  const raw = presetSeconds ?? Number(restSecondsInput.value)
  const clamped = Number.isFinite(raw) ? Math.min(600, Math.max(5, Math.round(raw))) : 90
  restSecondsInput.value = String(clamped)

  timerLoading.value = true
  try {
    if (activeSession.value && appStore.isOnline) {
      const response = await startRestTimerApi(activeSession.value.id, clamped)
      const serverNowMs = Date.parse(response.serverNowUtc)
      const endMs = Date.parse(response.endTimeUtc)
      serverClockOffsetMs = serverNowMs - Date.now()
      timerEndTimeMs = endMs
      timerTotalSeconds.value = response.restSeconds
      timerUsingLocalClock.value = false
    } else {
      serverClockOffsetMs = 0
      timerEndTimeMs = Date.now() + clamped * 1000
      timerTotalSeconds.value = clamped
      timerUsingLocalClock.value = true
    }

    timerRunning.value = true
    if (timerIntervalId !== null) {
      clearInterval(timerIntervalId)
    }
    tickRestTimer()
    timerIntervalId = setInterval(tickRestTimer, 250)
  } catch (error) {
    if (error instanceof ApiError && error.isNetworkError) {
      serverClockOffsetMs = 0
      timerEndTimeMs = Date.now() + clamped * 1000
      timerTotalSeconds.value = clamped
      timerUsingLocalClock.value = true
      timerRunning.value = true
      if (timerIntervalId !== null) {
        clearInterval(timerIntervalId)
      }
      tickRestTimer()
      timerIntervalId = setInterval(tickRestTimer, 250)
    } else {
      feedbackError.value = extractErrorMessage(error, 'Không thể khởi động đồng hồ nghỉ.')
    }
  } finally {
    timerLoading.value = false
  }
}

async function openAlternativesModal(item: ActiveWorkoutDisplayItem): Promise<void> {
  if (!item.originalExerciseId) {
    feedbackError.value = 'Bài tập này chưa gắn với thư viện bài tập chuẩn nên chưa có gợi ý thay thế.'
    return
  }

  alternativesTargetItem.value = item
  alternativesModalOpen.value = true
  alternativesLoading.value = true
  alternativesError.value = ''
  alternativesData.value = null

  try {
    alternativesData.value = await getSafeExerciseAlternativesApi(item.originalExerciseId)
  } catch (error) {
    alternativesError.value = extractErrorMessage(
      error,
      'Không thể tải danh sách bài tập thay thế an toàn. Vui lòng kiểm tra kết nối mạng.',
    )
  } finally {
    alternativesLoading.value = false
  }
}

function applyTemporarySubstitution(alt: SafeAlternativeExerciseDto): void {
  const target = alternativesTargetItem.value
  if (!target || !target.originalExerciseId) return

  substitutions.value = {
    ...substitutions.value,
    [target.key]: {
      originalExerciseId: target.originalExerciseId,
      originalExerciseName: target.originalDisplayName,
      replacementExerciseId: alt.id,
      replacementExerciseName: alt.name,
      replacementCode: alt.code,
      replacementSetupGuide: alt.setupGuide,
      replacementVideoUrl: alt.videoUrl,
      replacementDifficultyLabel: alt.difficultyLabel,
      replacementEquipmentName: alt.equipmentName,
    },
  }

  alternativesModalOpen.value = false
  selectedItemKey.value = target.key
  feedbackSuccess.value = `Đã đổi tạm sang "${alt.name}" chỉ cho buổi tập này. Giáo án PT gốc không thay đổi.`
}

function revertSubstitution(itemKey: string): void {
  const updated = { ...substitutions.value }
  delete updated[itemKey]
  substitutions.value = updated
  feedbackSuccess.value = 'Đã quay lại bài tập gốc trong giáo án PT.'
}

async function handleLogSet(): Promise<void> {
  clearFeedback()
  if (!activeSession.value) {
    feedbackError.value = 'Vui lòng bấm "Bắt đầu buổi tập" trước khi ghi nhận hiệp tập.'
    return
  }

  const item = currentItem.value
  if (!item?.effectiveExerciseId) {
    feedbackError.value = 'Vui lòng chọn bài tập hợp lệ từ thư viện bài tập trước khi ghi nhận hiệp.'
    return
  }

  const setNo = Math.round(Number(setNumberInput.value))
  const reps = Math.round(Number(repsInput.value))
  const weightKg = Number(weightKgInput.value)
  const rpeTrimmed = rpeInput.value.trim()
  const rpeVal = rpeTrimmed.length > 0 ? Number(rpeTrimmed) : undefined

  if (!Number.isFinite(setNo) || setNo <= 0) {
    feedbackError.value = 'Số thứ tự hiệp phải lớn hơn 0.'
    return
  }
  if (!Number.isFinite(reps) || reps <= 0) {
    feedbackError.value = 'Số lần lặp (reps) phải lớn hơn 0.'
    return
  }
  if (!Number.isFinite(weightKg) || weightKg < 0) {
    feedbackError.value = 'Mức tạ (kg) không được âm.'
    return
  }
  if (rpeVal !== undefined && (!Number.isFinite(rpeVal) || rpeVal < 1 || rpeVal > 10)) {
    feedbackError.value = 'Chỉ số RPE phải nằm trong khoảng từ 1 đến 10.'
    return
  }

  const record: Omit<OfflineWorkoutSetRecord, 'synced'> = {
    clientUuid: generateClientUuid(),
    workoutSessionId: activeSession.value.id,
    exerciseId: item.effectiveExerciseId,
    exerciseName: item.effectiveName,
    substitutedFromExerciseId: item.isSubstituted ? (item.originalExerciseId ?? undefined) : undefined,
    substitutedFromExerciseName: item.isSubstituted
      ? (item.originalExerciseName ?? undefined)
      : undefined,
    setNumber: setNo,
    reps,
    weightKg,
    rpe: rpeVal,
    note: setNoteInput.value.trim() || undefined,
    recordedAtIso: new Date().toISOString(),
  }

  loggingSet.value = true
  try {
    if (offlineDbAvailable) {
      await enqueueWorkoutSet(record)
      await refreshPendingQueue()
    } else {
      pendingQueue.value = [...pendingQueue.value, { ...record, synced: 0 }]
    }

    setNoteInput.value = ''
    setNumberInput.value = String(setNo + 1)

    if (appStore.isOnline) {
      await syncPendingSets(false)
    } else {
      feedbackSuccess.value =
        'Đang ngoại tuyến: đã lưu tạm hiệp tập vào IndexedDB và sẽ tự động đồng bộ khi có mạng.'
    }
  } catch (error) {
    feedbackError.value = extractErrorMessage(
      error,
      'Không thể lưu hiệp tập vào thiết bị. Vui lòng thử lại.',
    )
  } finally {
    loggingSet.value = false
  }
}

function toSyncPayload(
  record: OfflineWorkoutSetRecord,
  forceOverwrite: boolean,
): WorkoutSetSyncItemPayload {
  return {
    clientUuid: record.clientUuid,
    exerciseId: record.exerciseId,
    substitutedFromExerciseId: record.substitutedFromExerciseId ?? null,
    setNo: record.setNumber,
    reps: record.reps,
    weightKg: record.weightKg,
    rpe: record.rpe ?? null,
    note: record.note ?? null,
    completedAt: record.recordedAtIso,
    forceOverwrite,
  }
}

function upsertSyncedSet(serverSet: WorkoutSetDto): void {
  const index = syncedSetCache.value.findIndex((s) => s.clientUuid === serverSet.clientUuid)
  if (index >= 0) {
    const copy = [...syncedSetCache.value]
    copy[index] = serverSet
    syncedSetCache.value = copy
  } else {
    syncedSetCache.value = [...syncedSetCache.value, serverSet]
  }
}

async function syncPendingSets(showFeedback = true): Promise<void> {
  if (syncingQueue.value) return
  if (!appStore.isOnline) {
    if (showFeedback) {
      feedbackError.value =
        'Hiện chưa có kết nối mạng. Các hiệp tập vẫn an toàn trong IndexedDB và sẽ tự đồng bộ khi trực tuyến.'
    }
    return
  }

  await refreshPendingQueue()
  if (pendingQueue.value.length === 0) {
    if (showFeedback) {
      feedbackSuccess.value = 'Tất cả hiệp tập đã được đồng bộ đầy đủ với máy chủ.'
    }
    return
  }

  syncingQueue.value = true
  let totalCreated = 0
  let totalSkipped = 0
  let totalUpdated = 0
  const newConflicts: ConflictEntry[] = []

  try {
    const bySession = new Map<string, OfflineWorkoutSetRecord[]>()
    for (const item of pendingQueue.value) {
      const list = bySession.get(item.workoutSessionId) ?? []
      list.push(item)
      bySession.set(item.workoutSessionId, list)
    }

    const uuidRegex = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i
    const resolveExerciseUuid = (idOrCode: string): string | null => {
      const trimmed = idOrCode.trim()
      if (uuidRegex.test(trimmed)) return trimmed
      const found = exercisesCatalog.value.find(
        (e) => e.code.toUpperCase() === trimmed.toUpperCase() || e.id === trimmed,
      )
      return found && uuidRegex.test(found.id) ? found.id : null
    }

    for (const [sessionId, records] of bySession.entries()) {
      const validPairs = records
        .map((r) => ({ record: r, resolvedId: resolveExerciseUuid(r.exerciseId) }))
        .filter((x): x is { record: OfflineWorkoutSetRecord; resolvedId: string } =>
          Boolean(x.resolvedId),
        )
      if (validPairs.length === 0) continue

      let targetSessionId = sessionId
      const isLocalSession = sessionId.startsWith('local-')
      if (isLocalSession) {
        const createdSession = await startWorkoutSessionApi({
          planId: activePlan.value?.id ?? null,
          note: 'Đồng bộ buổi tập ngoại tuyến',
        })
        targetSessionId = createdSession.id
      }

      const payloads = validPairs.map(({ record: r, resolvedId }) => ({
        ...toSyncPayload(r, false),
        exerciseId: resolvedId,
      }))
      const response = await syncWorkoutSetsApi(targetSessionId, payloads)

      totalCreated += response.createdCount
      totalSkipped += response.duplicateSkippedCount
      totalUpdated += response.updatedCount

      const localByUuid = new Map(validPairs.map(({ record: r }) => [r.clientUuid, r]))
      for (const result of response.results) {
        if (result.status === 'Conflict') {
          const local = localByUuid.get(result.clientUuid)
          if (local) {
            newConflicts.push({
              localRecord: local,
              serverSet: result.serverSet,
              message:
                result.message ??
                'Dữ liệu hiệp tập khác với máy chủ. Vui lòng chọn giữ bản máy chủ hoặc ghi đè.',
            })
          }
          continue
        }

        if (result.serverSet) {
          upsertSyncedSet(result.serverSet)
        }
        if (offlineDbAvailable) {
          await markWorkoutSetSynced(result.clientUuid)
        }
      }

      if (
        isLocalSession &&
        (response.createdCount > 0 || response.updatedCount > 0 || response.duplicateSkippedCount > 0)
      ) {
        await finishWorkoutSessionApi(targetSessionId, 'Đồng bộ hoàn tất từ ngoại tuyến').catch(
          () => null,
        )
      }
    }

    await refreshPendingQueue()
    conflictEntries.value = newConflicts
    if (newConflicts.length > 0) {
      conflictModalDismissed.value = false
    }

    if (newConflicts.length > 0) {
      feedbackError.value = `Phát hiện ${newConflicts.length} hiệp tập xung đột với máy chủ. Vui lòng chọn cách xử lý.`
    } else if (showFeedback || totalCreated > 0 || totalUpdated > 0) {
      feedbackSuccess.value = `Đồng bộ hoàn tất: ${totalCreated} mới, ${totalSkipped} bỏ qua trùng, ${totalUpdated} cập nhật.`
    }
  } catch (error) {
    if (error instanceof ApiError && error.isNetworkError) {
      if (showFeedback) {
        feedbackError.value =
          'Mất kết nối khi đồng bộ. Dữ liệu vẫn nằm nguyên trong hàng đợi IndexedDB.'
      }
    } else {
      feedbackError.value = extractErrorMessage(
        error,
        'Không thể đồng bộ hàng đợi hiệp tập lúc này.',
      )
    }
  } finally {
    syncingQueue.value = false
  }
}

async function resolveKeepServer(entry: ConflictEntry): Promise<void> {
  resolvingConflictUuid.value = entry.localRecord.clientUuid
  try {
    if (offlineDbAvailable) {
      await deleteWorkoutSet(entry.localRecord.clientUuid)
    }
    if (entry.serverSet) {
      upsertSyncedSet(entry.serverSet)
    }
    conflictEntries.value = conflictEntries.value.filter(
      (c) => c.localRecord.clientUuid !== entry.localRecord.clientUuid,
    )
    await refreshPendingQueue()
    feedbackSuccess.value = 'Đã giữ nguyên bản ghi trên máy chủ và bỏ bản xung đột trên thiết bị.'
  } finally {
    resolvingConflictUuid.value = null
  }
}

async function resolveForceOverwrite(entry: ConflictEntry): Promise<void> {
  resolvingConflictUuid.value = entry.localRecord.clientUuid
  try {
    const response = await syncWorkoutSetsApi(entry.localRecord.workoutSessionId, [
      toSyncPayload(entry.localRecord, true),
    ])
    const item = response.results[0]
    if (item?.status === 'Updated' || item?.status === 'Created' || item?.status === 'DuplicateSkipped') {
      if (item.serverSet) {
        upsertSyncedSet(item.serverSet)
      }
      if (offlineDbAvailable) {
        await markWorkoutSetSynced(entry.localRecord.clientUuid)
      }
      conflictEntries.value = conflictEntries.value.filter(
        (c) => c.localRecord.clientUuid !== entry.localRecord.clientUuid,
      )
      await refreshPendingQueue()
      feedbackSuccess.value = 'Đã ghi đè hiệp tập lên máy chủ theo bản trên thiết bị.'
    } else {
      feedbackError.value =
        item?.message ?? 'Không thể ghi đè hiệp tập này do xung đột tài khoản khác.'
    }
  } catch (error) {
    feedbackError.value = extractErrorMessage(error, 'Không thể ghi đè hiệp tập lên máy chủ.')
  } finally {
    resolvingConflictUuid.value = null
  }
}

async function loadProgress(): Promise<void> {
  if (!userId.value) return
  progressLoading.value = true
  progressError.value = ''
  try {
    progressData.value = await getMemberProgressApi(userId.value)
  } catch (error) {
    progressError.value = extractErrorMessage(
      error,
      'Không thể tải dữ liệu tiến độ và chuỗi ngày tập (Streak).',
    )
  } finally {
    progressLoading.value = false
  }
}

function handleWindowOnline(): void {
  if (pendingQueue.value.length > 0) {
    void syncPendingSets(true)
  }
}

onMounted(() => {
  void loadInitialData()
  if (typeof window !== 'undefined') {
    window.addEventListener('online', handleWindowOnline)
  }
  if (typeof document !== 'undefined') {
    document.addEventListener('visibilitychange', handleVisibilityChange)
  }
})

onBeforeUnmount(() => {
  stopRestTimer()
  void releaseWakeLock(wakeLockSentinel)
  wakeLockSentinel = null
  if (typeof window !== 'undefined') {
    window.removeEventListener('online', handleWindowOnline)
  }
  if (typeof document !== 'undefined') {
    document.removeEventListener('visibilitychange', handleVisibilityChange)
  }
})
</script>

<template>
  <div class="space-y-4 pt-3">
    <!-- Shortcuts Row -->
    <div class="grid grid-cols-2 gap-2.5">
      <RouterLink
        to="/member/bookings"
        class="flex min-h-12 items-center justify-center gap-2 rounded-full border border-[#c8f135]/35 bg-[#c8f135]/12 px-3 text-xs font-extrabold text-[#c8f135] transition hover:bg-[#c8f135]/20"
      >
        <CalendarClock class="h-4 w-4 shrink-0" aria-hidden="true" />
        <span>Đặt lịch PT</span>
      </RouterLink>
      <RouterLink
        to="/equipment/scan"
        class="flex min-h-12 items-center justify-center gap-2 rounded-full border border-white/12 bg-[#14181e] px-3 text-xs font-extrabold text-white transition hover:border-[#2bc4ff]/45"
      >
        <QrCode class="h-4 w-4 shrink-0 text-[#2bc4ff]" aria-hidden="true" />
        <span>Quét QR máy</span>
      </RouterLink>
    </div>

    <!-- Navigation Tabs (BR-05) -->
    <div
      class="flex items-center gap-1 rounded-full border border-white/10 bg-[#14181e] p-1"
      role="tablist"
      aria-label="Chế độ xem lịch tập"
    >
      <button
        type="button"
        role="tab"
        :aria-selected="activeTab === 'pt-plan'"
        class="min-h-11 flex-1 cursor-pointer rounded-full px-2 text-xs font-extrabold whitespace-nowrap transition"
        :class="
          activeTab === 'pt-plan'
            ? 'bg-[#c8f135] text-[#0b0e11] shadow-[0_0_16px_rgba(200,241,53,0.28)]'
            : 'text-white/65 hover:text-white'
        "
        @click="activeTab = 'pt-plan'"
      >
        Giáo án PT
      </button>
      <button
        type="button"
        role="tab"
        :aria-selected="activeTab === 'ai-reference'"
        class="min-h-11 flex-[1.15] cursor-pointer rounded-full px-2 text-xs font-extrabold whitespace-nowrap transition"
        :class="
          activeTab === 'ai-reference'
            ? 'bg-[#c8f135] text-[#0b0e11] shadow-[0_0_16px_rgba(200,241,53,0.28)]'
            : 'text-white/65 hover:text-white'
        "
        @click="activeTab = 'ai-reference'"
      >
        AI tham khảo
      </button>
      <button
        type="button"
        role="tab"
        :aria-selected="activeTab === 'progress'"
        class="min-h-11 flex-1 cursor-pointer rounded-full px-2 text-xs font-extrabold whitespace-nowrap transition"
        :class="
          activeTab === 'progress'
            ? 'bg-[#c8f135] text-[#0b0e11] shadow-[0_0_16px_rgba(200,241,53,0.28)]'
            : 'text-white/65 hover:text-white'
        "
        @click="activeTab = 'progress'"
      >
        Tiến độ
      </button>
    </div>

    <!-- Offline / Sync Status Strip -->
    <div
      class="flex flex-wrap items-center justify-between gap-2 rounded-[1.5rem] border border-white/8 bg-[#14181e] px-4 py-3 text-xs"
    >
      <div class="flex min-w-0 items-center gap-2">
        <CloudOff v-if="appStore.isOffline" class="h-4 w-4 shrink-0 text-amber-300" aria-hidden="true" />
        <UploadCloud v-else class="h-4 w-4 shrink-0 text-[#c8f135]" aria-hidden="true" />
        <span class="font-bold text-white/80">
          {{ appStore.isOnline ? 'Trực tuyến' : 'Ngoại tuyến' }}
        </span>
        <span
          class="rounded-full border px-2.5 py-0.5 text-[10px] font-bold"
          :class="
            pendingCount > 0
              ? 'border-amber-400/35 bg-amber-400/15 text-amber-200'
              : 'border-[#c8f135]/35 bg-[#c8f135]/14 text-[#c8f135]'
          "
        >
          {{ pendingCount > 0 ? `${pendingCount} chờ đồng bộ` : 'Đã đồng bộ' }}
        </span>
      </div>
      <button
        type="button"
        class="inline-flex min-h-10 cursor-pointer items-center gap-1.5 rounded-full border border-white/14 bg-white/[0.06] px-3.5 text-xs font-bold text-white transition hover:border-[#c8f135]/45 disabled:opacity-45"
        :disabled="syncingQueue || appStore.isOffline"
        @click="syncPendingSets(true)"
      >
        <Loader2 v-if="syncingQueue" class="h-3.5 w-3.5 animate-spin" aria-hidden="true" />
        <RefreshCw v-else class="h-3.5 w-3.5" aria-hidden="true" />
        <span>Đồng bộ</span>
      </button>
    </div>

    <div
      v-if="conflictEntries.length > 0 && conflictModalDismissed"
      role="alert"
      class="flex flex-wrap items-center justify-between gap-2 rounded-2xl border border-amber-400/40 bg-amber-400/15 px-4 py-3 text-xs text-amber-100"
    >
      <span>Có {{ conflictEntries.length }} hiệp tập xung đột cần chọn giữ bản máy chủ hoặc ghi đè.</span>
      <button
        type="button"
        class="min-h-9 cursor-pointer rounded-full bg-amber-300 px-3.5 text-xs font-extrabold text-[#0b0e11]"
        @click="conflictModalDismissed = false"
      >
        Xử lý ngay
      </button>
    </div>

    <div
      v-if="feedbackError"
      role="alert"
      class="flex items-start gap-2 rounded-2xl border border-rose-400/35 bg-rose-500/14 px-4 py-3 text-xs font-semibold text-rose-200"
    >
      <AlertTriangle class="mt-0.5 h-4 w-4 shrink-0 text-rose-300" aria-hidden="true" />
      <span>{{ feedbackError }}</span>
    </div>
    <div
      v-if="feedbackSuccess"
      role="status"
      class="flex items-start gap-2 rounded-2xl border border-[#c8f135]/35 bg-[#c8f135]/12 px-4 py-3 text-xs font-semibold text-[#d7fa5a]"
    >
      <CheckCircle2 class="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
      <span>{{ feedbackSuccess }}</span>
    </div>

    <!-- TAB 1: GIÁO ÁN PT (MẶC ĐỊNH) & WORKOUT PLAYER -->
    <div v-if="activeTab === 'pt-plan'" class="space-y-4">
      <div
        v-if="hasActiveInjuryAlert"
        role="alert"
        class="flex items-start gap-2.5 rounded-[1.5rem] border border-rose-400/40 bg-rose-500/14 px-4 py-3 text-xs leading-relaxed text-rose-100"
      >
        <ShieldAlert class="mt-0.5 h-4 w-4 shrink-0 text-rose-300" aria-hidden="true" />
        <div>
          <p class="font-bold text-rose-200">Cảnh báo chấn thương đang hoạt động (BR-25)</p>
          <p class="mt-0.5">
            Hồ sơ ghi nhận: <strong>{{ activeInjuryLabels.join(', ') }}</strong>. Hệ thống tự
            động loại trừ bài chống chỉ định khi chọn <em>Đổi bài buổi này</em>.
          </p>
        </div>
      </div>

      <div
        v-if="planError"
        role="note"
        class="rounded-2xl border border-amber-400/35 bg-amber-400/12 px-4 py-3 text-xs font-semibold text-amber-100"
      >
        {{ planError }}
      </div>

      <!-- Session Status & Start/Finish -->
      <section class="space-y-3.5 rounded-[1.8rem] border border-white/10 bg-[#14181e] p-4">
        <div class="space-y-1.5">
          <div class="flex items-start justify-between gap-2">
            <h2 class="text-base font-extrabold leading-snug text-white">
              {{ activePlan ? activePlan.title : 'Tự tập theo thư viện bài tập' }}
            </h2>
            <span
              class="shrink-0 rounded-full border border-white/12 bg-white/[0.06] px-2.5 py-0.5 text-[10px] font-bold text-white/70 whitespace-nowrap"
            >
              Không giới hạn 120p
            </span>
          </div>
          <p class="text-[11px] leading-relaxed text-white/55">
            {{ primarySourceNote }}
          </p>
        </div>

        <div
          v-if="activeSession"
          class="rounded-2xl border border-[#c8f135]/35 bg-[#182217] p-3.5 text-xs"
        >
          <div class="flex flex-wrap items-center justify-between gap-2">
            <div class="flex items-center gap-2 font-extrabold text-[#c8f135]">
              <CheckCircle2 class="h-4 w-4" aria-hidden="true" />
              <span>Đang trong buổi tập</span>
            </div>
            <span class="font-semibold text-white/70 tabular-nums">
              {{ formatDateTimeVi(activeSession.startedAt) }}
            </span>
          </div>
          <p v-if="activeSession.planTitle" class="mt-1 text-white/70">
            Giáo án: {{ activeSession.planTitle }}
          </p>
        </div>

        <div v-if="!activeSession" class="space-y-2.5">
          <input
            v-model="sessionNote"
            type="text"
            placeholder="Ghi chú buổi tập (VD: buổi chân nhẹ)"
            class="flex min-h-12 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-4 text-base text-white placeholder:text-white/35 focus:border-[#c8f135] focus:outline-none"
          />
          <button
            type="button"
            class="flex min-h-13 w-full cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e] disabled:opacity-55"
            :disabled="sessionLoading || loadingPlan"
            @click="handleStartSession"
          >
            <Loader2 v-if="sessionLoading" class="h-5 w-5 animate-spin" aria-hidden="true" />
            <Play v-else class="h-5 w-5" aria-hidden="true" />
            <span>Bắt đầu buổi tập</span>
          </button>
        </div>

        <div v-else class="space-y-2.5">
          <input
            v-model="finishNote"
            type="text"
            placeholder="Ghi chú tổng kết buổi tập (tùy chọn)"
            class="flex min-h-12 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-4 text-base text-white placeholder:text-white/35 focus:border-[#c8f135] focus:outline-none"
          />
          <button
            type="button"
            class="flex min-h-13 w-full cursor-pointer items-center justify-center gap-2 rounded-full border border-white/20 bg-white text-sm font-extrabold text-[#0b0e11] transition hover:bg-white/90 disabled:opacity-55"
            :disabled="sessionLoading"
            @click="handleFinishSession"
          >
            <Loader2 v-if="sessionLoading" class="h-5 w-5 animate-spin" aria-hidden="true" />
            <Square v-else class="h-4.5 w-4.5" aria-hidden="true" />
            <span>Kết thúc buổi tập</span>
          </button>
        </div>

        <!-- Wake Lock Toggle -->
        <div
          class="flex items-center justify-between gap-2 rounded-2xl border border-white/8 bg-white/[0.04] px-3.5 py-2.5"
        >
          <div class="flex min-w-0 items-center gap-2 text-xs font-semibold text-white/80">
            <Sun
              class="h-4 w-4 shrink-0"
              :class="wakeLockActive ? 'text-[#c8f135]' : 'text-white/45'"
              aria-hidden="true"
            />
            <span class="truncate">Giữ sáng màn hình khi tập</span>
          </div>
          <button
            type="button"
            class="min-h-10 shrink-0 cursor-pointer rounded-full border px-3.5 text-xs font-extrabold transition"
            :class="
              wakeLockActive
                ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                : 'border-white/14 bg-white/[0.06] text-white'
            "
            @click="handleToggleWakeLock"
          >
            {{ wakeLockActive ? 'Đang bật' : wakeLockSupported ? 'Bật giữ sáng' : 'Hướng dẫn' }}
          </button>
        </div>
        <p
          v-if="wakeLockMessage"
          class="rounded-2xl border border-[#2bc4ff]/30 bg-[#2bc4ff]/10 px-3.5 py-2.5 text-xs leading-relaxed text-[#cceeff]"
        >
          {{ wakeLockMessage }}
        </p>
      </section>

      <!-- Loading state -->
      <div
        v-if="loadingPlan"
        class="flex items-center justify-center gap-2 py-8 text-xs text-white/55"
      >
        <Loader2 class="h-5 w-5 animate-spin text-[#c8f135]" aria-hidden="true" />
        <span>Đang tải giáo án tập luyện...</span>
      </div>

      <!-- Day Selector or Free Exercise Picker -->
      <template v-else>
        <div v-if="activePlan && availableDays.length > 0" class="flex flex-wrap gap-2">
          <button
            v-for="day in availableDays"
            :key="day"
            type="button"
            class="min-h-11 cursor-pointer rounded-full border px-4 text-xs font-extrabold transition"
            :class="
              selectedDay === day
                ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                : 'border-white/12 bg-[#14181e] text-white/75 hover:text-white'
            "
            @click="selectedDay = day"
          >
            Ngày {{ day }}
          </button>
        </div>

        <section
          v-else
          class="space-y-2.5 rounded-[1.75rem] border border-white/8 bg-[#14181e] p-4"
        >
          <label for="free-exercise-select" class="block text-sm font-extrabold text-white">
            Chọn bài tập để tự tập
          </label>
          <p class="text-xs text-white/55">
            Bạn chưa có giáo án PT xuất bản. Bạn vẫn chọn được bài từ thư viện và ghi nhận hiệp.
          </p>
          <select
            id="free-exercise-select"
            v-model="selectedFreeExerciseId"
            class="flex min-h-12 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-4 text-base font-semibold text-white focus:border-[#c8f135] focus:outline-none"
          >
            <option v-for="ex in exercisesCatalog" :key="ex.id" :value="ex.id">
              {{ ex.name }} ({{ ex.primaryMuscleLabel }})
            </option>
          </select>
        </section>

        <!-- Exercise Selector Pills -->
        <div v-if="displayItems.length > 1" class="flex gap-2 overflow-x-auto pb-1">
          <button
            v-for="item in displayItems"
            :key="item.key"
            type="button"
            class="min-h-11 shrink-0 cursor-pointer rounded-full border px-3.5 text-left text-xs font-bold transition"
            :class="
              currentItem?.key === item.key
                ? 'border-[#c8f135] bg-[#c8f135]/16 text-[#c8f135]'
                : 'border-white/12 bg-[#14181e] text-white/75 hover:text-white'
            "
            @click="selectedItemKey = item.key"
          >
            <span>{{ item.orderIndex }}. {{ item.effectiveName }}</span>
            <span v-if="item.isSubstituted" class="ml-1 text-[10px] text-amber-300">(Đổi)</span>
          </button>
        </div>

        <!-- Active Exercise Player Card -->
        <section
          v-if="currentItem"
          class="space-y-4 rounded-[1.8rem] border border-white/10 bg-[#14181e] p-4"
        >
          <div class="space-y-2">
            <div class="flex flex-wrap items-center gap-1.5">
              <h3 class="text-base font-extrabold text-white">
                {{ currentItem.effectiveName }}
              </h3>
              <span
                v-if="currentItem.isSubstituted"
                class="rounded-full border border-amber-400/35 bg-amber-400/15 px-2 py-0.5 text-[10px] font-bold text-amber-200"
              >
                Tạm đổi buổi này
              </span>
              <span
                v-if="currentItem.difficultyLabel"
                class="rounded-full border border-white/14 bg-white/[0.06] px-2 py-0.5 text-[10px] font-bold text-white/75"
              >
                {{ currentItem.difficultyLabel }}
              </span>
            </div>
            <p class="text-xs text-white/60 tabular-nums">
              Mục tiêu: <strong class="text-white">{{ currentItem.setsTarget }} hiệp</strong> ×
              <strong class="text-white">{{ currentItem.repsTarget }} reps</strong> · Nghỉ
              <strong class="text-[#c8f135]">{{ currentItem.restSeconds }}s</strong>
              <span v-if="currentItem.equipmentName"> · {{ currentItem.equipmentName }}</span>
            </p>
            <p v-if="currentItem.isSubstituted" class="text-xs font-semibold text-amber-200">
              Thay tạm cho "{{ currentItem.originalExerciseName }}" — giáo án PT gốc không đổi.
            </p>

            <div class="flex flex-wrap gap-2 pt-0.5">
              <button
                v-if="currentItem.isSubstituted"
                type="button"
                class="inline-flex min-h-10 cursor-pointer items-center gap-1.5 rounded-full border border-white/14 bg-white/[0.06] px-3.5 text-xs font-bold text-white"
                @click="revertSubstitution(currentItem.key)"
              >
                <RotateCcw class="h-3.5 w-3.5" aria-hidden="true" />
                <span>Bài gốc</span>
              </button>
              <button
                type="button"
                class="inline-flex min-h-10 cursor-pointer items-center gap-1.5 rounded-full border border-[#2bc4ff]/35 bg-[#2bc4ff]/12 px-3.5 text-xs font-bold text-[#7bd9ff] disabled:opacity-45"
                :disabled="!currentItem.originalExerciseId"
                @click="openAlternativesModal(currentItem)"
              >
                <ArrowLeftRight class="h-3.5 w-3.5" aria-hidden="true" />
                <span>Đổi bài buổi này</span>
              </button>
            </div>
          </div>

          <!-- Video / Setup Guide Fallback -->
          <div class="overflow-hidden rounded-2xl border border-white/10 bg-black">
            <video
              v-if="currentItem.videoUrl && !videoLoadError"
              :key="currentItem.videoUrl"
              :src="currentItem.videoUrl"
              playsinline
              muted
              autoplay
              loop
              controls
              class="aspect-video w-full object-cover"
              @error="videoLoadError = true"
            />
            <div
              v-else
              class="flex flex-col items-start gap-2 bg-[#0f1318] p-4 text-xs text-white/75"
            >
              <div class="flex items-center gap-2 font-bold text-white">
                <Dumbbell class="h-4 w-4 text-[#c8f135]" aria-hidden="true" />
                <span>Hướng dẫn kỹ thuật (chưa có video minh họa)</span>
              </div>
              <p class="leading-relaxed">{{ currentItem.setupGuide }}</p>
            </div>
          </div>

          <p
            v-if="currentItem.videoUrl && !videoLoadError"
            class="text-xs leading-relaxed text-white/65"
          >
            <strong class="text-white">Hướng dẫn:</strong> {{ currentItem.setupGuide }}
          </p>
          <p
            v-if="currentItem.note"
            class="rounded-2xl border border-amber-400/28 bg-amber-400/12 px-3.5 py-2.5 text-xs text-amber-100"
          >
            <strong>Lưu ý PT:</strong> {{ currentItem.note }}
          </p>

          <!-- Server-Anchored Rest Timer -->
          <div class="space-y-3 rounded-2xl border border-white/10 bg-[#0f1318] p-4">
            <div class="flex items-center justify-between gap-2">
              <div class="flex items-center gap-2 text-xs font-extrabold text-white">
                <Timer class="h-4 w-4 text-[#c8f135]" aria-hidden="true" />
                <span>Đồng hồ nghỉ giữa hiệp</span>
              </div>
              <div class="flex items-center gap-1 text-[10px] font-semibold text-white/50">
                <Volume2 class="h-3.5 w-3.5" aria-hidden="true" />
                <span>{{ timerUsingLocalClock ? 'Cục bộ' : 'Neo giờ máy chủ' }}</span>
              </div>
            </div>

            <div class="flex items-center justify-between gap-3">
              <div class="text-4xl font-black tracking-tight text-white tabular-nums">
                {{ timerRunning ? timerFormatted : `${restSecondsInput}s` }}
              </div>
              <button
                v-if="!timerRunning"
                type="button"
                class="inline-flex min-h-12 cursor-pointer items-center gap-2 rounded-full bg-[#c8f135] px-5 text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e] disabled:opacity-55"
                :disabled="timerLoading"
                @click="handleStartRestTimer()"
              >
                <Play class="h-4 w-4" aria-hidden="true" />
                <span>Nghỉ</span>
              </button>
              <button
                v-else
                type="button"
                class="inline-flex min-h-12 cursor-pointer items-center gap-2 rounded-full bg-rose-500 px-5 text-sm font-extrabold text-white transition hover:bg-rose-400"
                @click="stopRestTimer"
              >
                <Square class="h-4 w-4" aria-hidden="true" />
                <span>Dừng</span>
              </button>
            </div>

            <div v-if="timerRunning" class="h-2 w-full overflow-hidden rounded-full bg-white/[0.1]">
              <div
                class="h-full bg-[#c8f135] transition-all duration-200"
                :style="{ width: `${timerProgressPercent}%` }"
              />
            </div>

            <div class="grid grid-cols-4 gap-2">
              <button
                v-for="preset in REST_PRESETS"
                :key="preset"
                type="button"
                class="min-h-11 cursor-pointer rounded-full border border-white/12 bg-white/[0.05] text-xs font-extrabold text-white tabular-nums transition hover:border-[#c8f135]/50 hover:text-[#c8f135]"
                @click="handleStartRestTimer(preset)"
              >
                {{ preset }}s
              </button>
            </div>
            <p class="text-[11px] text-white/45">
              Phát âm báo Web Audio khi hết giờ
              <span v-if="vibrationSupported">và rung thiết bị.</span>
              <span v-else>(thiết bị không hỗ trợ rung nên chỉ phát âm thanh).</span>
            </p>
          </div>

          <!-- Offline-first Set Logging Form -->
          <div class="space-y-3 rounded-2xl border border-[#c8f135]/28 bg-[#161e16] p-4">
            <div class="flex flex-wrap items-center justify-between gap-2">
              <h4 class="text-sm font-extrabold text-white">Ghi nhận hiệp tập</h4>
              <span class="text-[10px] font-semibold text-[#c8f135]/80">Lưu ngoại tuyến IndexedDB</span>
            </div>

            <div class="grid grid-cols-2 gap-2.5">
              <label class="space-y-1 text-[11px] font-bold text-white/70">
                <span>Hiệp số</span>
                <input
                  v-model="setNumberInput"
                  type="number"
                  inputmode="numeric"
                  class="flex min-h-12 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-3 text-center text-base font-black text-white tabular-nums focus:border-[#c8f135] focus:outline-none"
                />
              </label>
              <label class="space-y-1 text-[11px] font-bold text-white/70">
                <span>Số reps</span>
                <input
                  v-model="repsInput"
                  type="number"
                  inputmode="numeric"
                  class="flex min-h-12 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-3 text-center text-base font-black text-white tabular-nums focus:border-[#c8f135] focus:outline-none"
                />
              </label>
              <label class="space-y-1 text-[11px] font-bold text-white/70">
                <span>Mức tạ (kg)</span>
                <input
                  v-model="weightKgInput"
                  type="number"
                  inputmode="decimal"
                  class="flex min-h-12 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-3 text-center text-base font-black text-white tabular-nums focus:border-[#c8f135] focus:outline-none"
                />
              </label>
              <label class="space-y-1 text-[11px] font-bold text-white/70">
                <span>RPE (1–10)</span>
                <input
                  v-model="rpeInput"
                  type="number"
                  inputmode="decimal"
                  placeholder="Tùy chọn"
                  class="flex min-h-12 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-3 text-center text-base font-black text-white tabular-nums placeholder:font-normal placeholder:text-white/35 focus:border-[#c8f135] focus:outline-none"
                />
              </label>
            </div>

            <input
              v-model="setNoteInput"
              type="text"
              placeholder="Ghi chú hiệp (VD: form tốt, mỏi tay sau)"
              class="flex min-h-12 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-4 text-base text-white placeholder:text-white/35 focus:border-[#c8f135] focus:outline-none"
            />

            <button
              type="button"
              class="flex min-h-13 w-full cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e] disabled:cursor-not-allowed disabled:opacity-50"
              :disabled="loggingSet || !activeSession"
              @click="handleLogSet"
            >
              <Loader2 v-if="loggingSet" class="h-5 w-5 animate-spin" aria-hidden="true" />
              <CheckCircle2 v-else class="h-5 w-5" aria-hidden="true" />
              <span>Ghi nhận hiệp tập</span>
            </button>

            <p class="rounded-xl border border-white/8 bg-black/25 px-3 py-2 text-[11px] leading-relaxed text-white/55">
              <strong class="text-white/80">Bảo mật (X-08):</strong> IndexedDB <em>chỉ lưu hiệp tập, reps và tạ</em> — không bao giờ lưu thanh toán, đặt lịch PT hay check-in.
            </p>
          </div>
        </section>

        <!-- Session Logged Sets -->
        <section
          v-if="mergedSessionLogs.length > 0"
          class="space-y-3 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-4"
        >
          <h3 class="text-sm font-extrabold text-white">
            Các hiệp đã ghi trong buổi ({{ mergedSessionLogs.length }})
          </h3>
          <ul class="space-y-2">
            <li
              v-for="row in mergedSessionLogs"
              :key="row.clientUuid"
              class="flex items-start justify-between gap-2 rounded-2xl border border-white/8 bg-white/[0.03] px-3.5 py-2.5 text-xs"
            >
              <div class="min-w-0 space-y-0.5">
                <p class="font-bold text-white">
                  {{ row.exerciseName }} · Hiệp {{ row.setNo }}
                </p>
                <p class="text-white/65 tabular-nums">
                  {{ row.reps }} reps × {{ formatKg(row.weightKg) }}
                  <span v-if="row.rpe !== null"> · RPE {{ row.rpe }}</span>
                  <span v-if="row.substitutedFromName"> · Thay {{ row.substitutedFromName }}</span>
                </p>
                <p v-if="row.note" class="text-white/50">{{ row.note }}</p>
              </div>
              <span
                class="shrink-0 rounded-full border px-2 py-0.5 text-[10px] font-bold"
                :class="
                  row.status === 'synced'
                    ? 'border-[#c8f135]/35 bg-[#c8f135]/14 text-[#c8f135]'
                    : row.status === 'conflict'
                      ? 'border-rose-400/35 bg-rose-500/16 text-rose-200'
                      : 'border-amber-400/35 bg-amber-400/15 text-amber-200'
                "
              >
                {{
                  row.status === 'synced'
                    ? 'Đã đồng bộ'
                    : row.status === 'conflict'
                      ? 'Xung đột'
                      : 'Chờ đồng bộ'
                }}
              </span>
            </li>
          </ul>
        </section>
      </template>
    </div>

    <!-- TAB 2: LỘ TRÌNH AI (THAM KHẢO - BR-05) -->
    <div v-else-if="activeTab === 'ai-reference'" class="space-y-4">
      <section class="space-y-3.5 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-4">
        <div class="flex flex-wrap items-center justify-between gap-2">
          <div class="flex items-center gap-2">
            <Sparkles class="h-5 w-5 text-[#c8f135]" aria-hidden="true" />
            <h2 class="text-base font-extrabold text-white">Lộ trình AI (Tham khảo)</h2>
          </div>
          <span
            v-if="aiRoadmap"
            class="rounded-full border px-2.5 py-0.5 text-[10px] font-bold"
            :class="
              aiRoadmap.generatedSource === 'Gemini'
                ? 'border-[#c8f135]/35 bg-[#c8f135]/14 text-[#c8f135]'
                : 'border-white/14 bg-white/[0.06] text-white/75'
            "
          >
            {{
              aiRoadmap.generatedSource === 'Gemini'
                ? 'Gemini AI'
                : aiRoadmap.isUnder18
                  ? 'Mẫu an toàn (<18t)'
                  : 'Mẫu theo TDEE'
            }}
          </span>
        </div>

        <div class="rounded-2xl border border-[#2bc4ff]/30 bg-[#2bc4ff]/10 p-3 text-xs leading-relaxed text-[#d4f1ff]">
          <strong>Nguyên tắc ưu tiên giáo án (BR-05):</strong> Giáo án PT luôn là lộ trình chính.
          Lộ trình AI <strong>chỉ mang tính tham khảo (chỉ đọc)</strong> và không ghi đè giáo án PT.
        </div>

        <div class="rounded-2xl border border-amber-400/35 bg-amber-400/12 p-3 text-xs leading-relaxed text-amber-100">
          <span class="font-bold text-amber-200">Nội dung tạo bởi AI · Miễn trừ y khoa:</span>
          {{ aiRoadmap?.aiDisclosureVi ?? AI_DISCLOSURE_VI }}
          {{ aiRoadmap?.disclaimerVi ?? AI_MEDICAL_DISCLAIMER_VI }}
        </div>

        <div
          v-if="aiRoadmapLoading"
          class="flex items-center justify-center gap-2 py-6 text-xs text-white/55"
        >
          <Loader2 class="h-5 w-5 animate-spin text-[#c8f135]" aria-hidden="true" />
          <span>Đang tải lộ trình AI tham khảo...</span>
        </div>

        <div
          v-else-if="aiRoadmapError"
          role="alert"
          class="rounded-2xl border border-rose-400/35 bg-rose-500/14 p-3.5 text-xs text-rose-200"
        >
          {{ aiRoadmapError }}
        </div>

        <p
          v-else-if="!aiRoadmap"
          class="rounded-2xl border border-dashed border-white/14 bg-black/20 px-4 py-6 text-center text-xs text-white/60"
        >
          Bạn chưa tạo lộ trình AI nào. Mở mục <strong>AI / Dinh dưỡng</strong> để tạo gợi ý tham khảo an toàn.
        </p>

        <template v-else>
          <p class="text-xs leading-relaxed text-white/80">{{ aiRoadmap.payload.summary }}</p>
          <p class="text-[11px] text-white/45 tabular-nums">
            Cập nhật {{ formatDateTimeVi(aiRoadmap.createdAt) }} · {{ aiRoadmap.daysPerWeek }} ngày/tuần
          </p>

          <div class="space-y-2.5">
            <div
              v-for="day in aiRoadmap.payload.workoutDays"
              :key="day.dayIndex"
              class="rounded-2xl border border-white/8 bg-[#0f1318] p-3.5"
            >
              <div class="flex items-center justify-between gap-2 pb-2">
                <h3 class="text-xs font-extrabold text-white">
                  Ngày {{ day.dayIndex }} — {{ day.focus }}
                </h3>
                <span class="rounded-full bg-white/[0.08] px-2 py-0.5 text-[10px] font-bold text-white/75 tabular-nums">
                  {{ day.exercises.length }} bài
                </span>
              </div>
              <ul class="divide-y divide-white/8">
                <li
                  v-for="ex in day.exercises"
                  :key="`${day.dayIndex}-${ex.exerciseId}`"
                  class="py-2 first:pt-0 last:pb-0 text-xs"
                >
                  <p class="font-bold text-white">
                    {{ ex.exerciseName }}
                    <span class="font-normal text-white/50">· {{ ex.primaryMuscleLabel }}</span>
                  </p>
                  <p class="text-white/60 tabular-nums">
                    {{ ex.sets }} hiệp × {{ ex.reps }} reps · Nghỉ {{ ex.restSeconds }}s
                  </p>
                </li>
              </ul>
            </div>
          </div>
        </template>

        <div class="flex flex-col gap-2 pt-1">
          <RouterLink
            to="/member/ai-nutrition"
            class="flex min-h-12 w-full items-center justify-center gap-2 rounded-full bg-[#c8f135] px-5 text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e]"
          >
            <Sparkles class="h-4 w-4" aria-hidden="true" />
            <span>Mở Trợ lý AI &amp; Dinh dưỡng</span>
          </RouterLink>
          <div class="grid grid-cols-2 gap-2">
            <button
              type="button"
              class="flex min-h-11 cursor-pointer items-center justify-center gap-1.5 rounded-full border border-white/14 bg-white/[0.05] text-xs font-bold text-white"
              @click="loadAiRoadmapReference"
            >
              <RefreshCw :class="['h-3.5 w-3.5', aiRoadmapLoading && 'animate-spin']" aria-hidden="true" />
              <span>Làm mới</span>
            </button>
            <button
              type="button"
              class="flex min-h-11 cursor-pointer items-center justify-center rounded-full border border-white/14 bg-white/[0.05] text-xs font-bold text-white"
              @click="activeTab = 'pt-plan'"
            >
              Về Giáo án PT
            </button>
          </div>
        </div>
      </section>
    </div>

    <!-- TAB 3: TIẾN ĐỘ & STREAK (BR-14) -->
    <div v-else class="space-y-4">
      <div
        v-if="progressLoading"
        class="flex items-center justify-center gap-2 py-8 text-xs text-white/55"
      >
        <Loader2 class="h-5 w-5 animate-spin text-[#c8f135]" aria-hidden="true" />
        <span>Đang tải tiến độ và chuỗi ngày tập...</span>
      </div>

      <div
        v-else-if="progressError"
        role="alert"
        class="rounded-2xl border border-rose-400/35 bg-rose-500/14 p-4 text-xs font-semibold text-rose-200"
      >
        {{ progressError }}
      </div>

      <template v-else-if="progressData">
        <div class="grid grid-cols-3 gap-2.5">
          <div class="rounded-[1.5rem] border border-white/8 bg-[#14181e] p-3.5 text-center">
            <Flame class="mx-auto h-5 w-5 text-amber-300" aria-hidden="true" />
            <p class="mt-1 text-2xl font-black text-white tabular-nums">
              {{ progressData.streak.currentStreak }}
            </p>
            <p class="text-[10px] font-semibold text-white/55">Streak</p>
          </div>
          <div class="rounded-[1.5rem] border border-white/8 bg-[#14181e] p-3.5 text-center">
            <Trophy class="mx-auto h-5 w-5 text-[#c8f135]" aria-hidden="true" />
            <p class="mt-1 text-2xl font-black text-[#c8f135] tabular-nums">
              {{ progressData.streak.longestStreak }}
            </p>
            <p class="text-[10px] font-semibold text-white/55">Kỷ lục</p>
          </div>
          <div class="rounded-[1.5rem] border border-white/8 bg-[#14181e] p-3.5 text-center">
            <TrendingUp class="mx-auto h-5 w-5 text-[#2bc4ff]" aria-hidden="true" />
            <p class="mt-1 text-2xl font-black text-white tabular-nums">
              {{ progressData.streak.totalActiveDays }}
            </p>
            <p class="text-[10px] font-semibold text-white/55">Tổng ngày</p>
          </div>
        </div>

        <div class="rounded-[1.5rem] border border-[#2bc4ff]/28 bg-[#2bc4ff]/10 p-3.5 text-xs leading-relaxed text-[#d4f1ff]">
          <p class="font-bold text-white">Quy tắc chuỗi ngày tập (BR-14)</p>
          <p class="mt-0.5">
            Chỉ tính <strong>+1 Streak</strong> khi <strong>hoàn thành toàn bộ bài tập &amp; đủ số hiệp đề ra</strong> trong ngày rồi kết thúc buổi (hoặc check-in QR tại phòng tập).
            <strong>Nghỉ 1 ngày vẫn giữ Streak</strong>; <strong>nghỉ ≥ 2 ngày liên tiếp</strong> sẽ đặt lại chuỗi.
            Gần nhất: <strong>{{ formatVietnamDateOnly(progressData.streak.lastActiveDate) }}</strong>.
          </p>
        </div>

        <!-- Exercise Max Weight / Volume Cards (mobile-first) -->
        <section class="space-y-3 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-4">
          <div class="flex items-center justify-between gap-2">
            <h3 class="text-sm font-extrabold text-white">Kỷ lục theo bài tập</h3>
            <button
              type="button"
              class="flex h-9 w-9 cursor-pointer items-center justify-center rounded-full border border-white/12 bg-white/[0.05] text-white/80 hover:text-white"
              aria-label="Tải lại tiến độ"
              @click="loadProgress"
            >
              <RefreshCw class="h-3.5 w-3.5" aria-hidden="true" />
            </button>
          </div>

          <p
            v-if="progressData.exerciseProgress.length === 0"
            class="py-4 text-center text-xs text-white/55"
          >
            Chưa có hiệp tập nào được đồng bộ để thống kê.
          </p>
          <div v-else class="space-y-2">
            <article
              v-for="ex in progressData.exerciseProgress"
              :key="ex.exerciseId"
              class="rounded-2xl border border-white/8 bg-white/[0.03] px-3.5 py-3"
            >
              <div class="flex items-start justify-between gap-2">
                <div class="min-w-0">
                  <p class="truncate text-sm font-bold text-white">{{ ex.exerciseName }}</p>
                  <p class="text-[11px] text-white/50">{{ ex.primaryMuscleLabel }}</p>
                </div>
                <span class="shrink-0 text-sm font-black text-[#c8f135] tabular-nums">
                  {{ formatKg(ex.bestWeightKg) }}
                </span>
              </div>
              <div class="mt-2 flex items-center justify-between text-[11px] text-white/60 tabular-nums">
                <span>Volume tốt nhất: <strong class="text-white">{{ formatKg(ex.bestVolumeKg) }}</strong></span>
                <span>{{ ex.totalSetsLogged }} hiệp</span>
              </div>
            </article>
          </div>
        </section>

        <!-- Recent Sessions -->
        <section class="space-y-3 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-4">
          <h3 class="text-sm font-extrabold text-white">Buổi tập gần đây</h3>
          <p
            v-if="progressData.recentSessions.length === 0"
            class="py-4 text-center text-xs text-white/55"
          >
            Chưa ghi nhận buổi tập nào.
          </p>
          <ul v-else class="space-y-2">
            <li
              v-for="s in progressData.recentSessions"
              :key="s.id"
              class="flex items-start justify-between gap-2 rounded-2xl border border-white/8 bg-white/[0.03] px-3.5 py-3 text-xs"
            >
              <div class="min-w-0 space-y-0.5">
                <p class="font-bold text-white">
                  {{ formatVietnamDateOnly(s.vietnamDate) }}
                  <span v-if="s.planTitle" class="font-normal text-white/60"> · {{ s.planTitle }}</span>
                </p>
                <p class="text-white/55 tabular-nums">
                  {{ s.setCount }} hiệp · {{ formatKg(s.totalVolumeKg) }}
                </p>
                <p v-if="s.note" class="text-white/45">{{ s.note }}</p>
              </div>
              <span
                class="shrink-0 rounded-full border px-2 py-0.5 text-[10px] font-bold"
                :class="
                  s.finishedAt && s.isDailyPlanCompleted
                    ? 'border-[#c8f135]/35 bg-[#c8f135]/14 text-[#c8f135]'
                    : s.finishedAt
                      ? 'border-white/15 bg-white/[0.06] text-white/75'
                      : 'border-amber-400/35 bg-amber-400/15 text-amber-200'
                "
              >
                {{
                  s.finishedAt && s.isDailyPlanCompleted
                    ? '+1 Streak'
                    : s.finishedAt
                      ? s.plannedExerciseCount > 0
                        ? `Hoàn thành (${s.completedExerciseCount}/${s.plannedExerciseCount} bài)`
                        : 'Hoàn thành'
                      : 'Đang tập'
                }}
              </span>
            </li>
          </ul>
        </section>
      </template>
    </div>

    <!-- Bottom Sheet: ĐỔI BÀI BUỔI NÀY (BR-03, X-05) -->
    <MemberBottomSheet
      :open="alternativesModalOpen"
      title="Đổi bài an toàn buổi này"
      :subtitle="
        alternativesTargetItem
          ? `Thay thế tạm cho: ${alternativesTargetItem.originalDisplayName}`
          : ''
      "
      @close="alternativesModalOpen = false"
    >
      <div class="space-y-3 pb-2">
        <div class="rounded-2xl border border-[#2bc4ff]/30 bg-[#2bc4ff]/10 px-3.5 py-2.5 text-xs text-[#d4f1ff]">
          Chỉ áp dụng cho buổi hiện tại — <strong>giáo án PT gốc không bị thay đổi</strong>.
        </div>

        <div
          v-if="alternativesLoading"
          class="flex items-center justify-center gap-2 py-8 text-xs text-white/55"
        >
          <Loader2 class="h-5 w-5 animate-spin text-[#c8f135]" aria-hidden="true" />
          <span>Đang lọc bài thay thế an toàn...</span>
        </div>

        <div
          v-else-if="alternativesError"
          role="alert"
          class="rounded-2xl border border-rose-400/35 bg-rose-500/14 p-3.5 text-xs text-rose-200"
        >
          {{ alternativesError }}
        </div>

        <template v-else-if="alternativesData">
          <p
            v-if="alternativesData.excludedInjuryLabels.length > 0"
            class="text-xs leading-relaxed text-amber-200"
          >
            <ShieldAlert class="mr-1 inline h-4 w-4" aria-hidden="true" />
            Đã loại trừ bài chống chỉ định với:
            <strong>{{ alternativesData.excludedInjuryLabels.join(', ') }}</strong>
            và thiết bị đang bảo trì / hỏng / ngừng sử dụng.
          </p>

          <div
            v-if="alternativesData.alternatives.length === 0"
            class="rounded-2xl border border-amber-400/35 bg-amber-400/12 p-3.5 text-xs text-amber-100"
          >
            Chưa có bài thay thế an toàn phù hợp trong cùng nhóm cơ
            {{ alternativesData.primaryMuscleLabel }}. Vui lòng hỏi trực tiếp PT.
          </div>

          <ul v-else class="space-y-2.5">
            <li
              v-for="alt in alternativesData.alternatives"
              :key="alt.id"
              class="space-y-2.5 rounded-2xl border border-white/10 bg-white/[0.04] p-3.5"
            >
              <div class="flex items-start justify-between gap-2">
                <div class="min-w-0">
                  <p class="font-bold text-white">{{ alt.name }}</p>
                  <p class="text-[11px] text-white/55">
                    {{ alt.primaryMuscleLabel }} · {{ alt.difficultyLabel }}
                    <span v-if="alt.equipmentName"> · {{ alt.equipmentName }}</span>
                  </p>
                </div>
                <span
                  v-if="alt.equipmentStatusLabel"
                  class="shrink-0 rounded-full border border-[#c8f135]/35 bg-[#c8f135]/14 px-2 py-0.5 text-[10px] font-bold text-[#c8f135]"
                >
                  {{ alt.equipmentStatusLabel }}
                </span>
              </div>
              <p class="text-xs leading-relaxed text-white/65">{{ alt.setupGuide }}</p>
              <button
                type="button"
                class="flex min-h-11 w-full cursor-pointer items-center justify-center rounded-full bg-[#c8f135] text-xs font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e]"
                @click="applyTemporarySubstitution(alt)"
              >
                Chọn bài thay thế này
              </button>
            </li>
          </ul>
        </template>
      </div>
    </MemberBottomSheet>

    <!-- Bottom Sheet: XỬ LÝ XUNG ĐỘT ĐỒNG BỘ (X-08) -->
    <MemberBottomSheet
      :open="conflictModalOpen"
      :title="`Xung đột dữ liệu hiệp tập (${conflictEntries.length})`"
      subtitle="Hệ thống không tự ghi đè — vui lòng chọn bản muốn giữ"
      @close="conflictModalDismissed = true"
    >
      <div class="space-y-3 pb-2">
        <div
          v-for="entry in conflictEntries"
          :key="entry.localRecord.clientUuid"
          class="space-y-3 rounded-2xl border border-white/10 bg-white/[0.04] p-3.5"
        >
          <p class="text-xs text-white/75">{{ entry.message }}</p>

          <div class="grid grid-cols-1 gap-2 sm:grid-cols-2">
            <div class="rounded-xl border border-amber-400/35 bg-amber-400/12 p-3 text-xs text-amber-100">
              <p class="font-bold text-amber-200">Bản trên thiết bị</p>
              <p class="mt-1 tabular-nums">
                Hiệp {{ entry.localRecord.setNumber }}: {{ entry.localRecord.reps }} reps ×
                {{ formatKg(entry.localRecord.weightKg) }}
              </p>
              <p v-if="entry.localRecord.rpe !== undefined">RPE: {{ entry.localRecord.rpe }}</p>
              <p v-if="entry.localRecord.note">Ghi chú: {{ entry.localRecord.note }}</p>
            </div>

            <div class="rounded-xl border border-[#c8f135]/35 bg-[#c8f135]/12 p-3 text-xs text-[#e8ff8c]">
              <p class="font-bold text-[#c8f135]">Bản trên máy chủ</p>
              <template v-if="entry.serverSet">
                <p class="mt-1 tabular-nums">
                  Hiệp {{ entry.serverSet.setNo }}: {{ entry.serverSet.reps }} reps ×
                  {{ formatKg(entry.serverSet.weightKg) }}
                </p>
                <p v-if="entry.serverSet.rpe !== null">RPE: {{ entry.serverSet.rpe }}</p>
                <p v-if="entry.serverSet.note">Ghi chú: {{ entry.serverSet.note }}</p>
              </template>
              <p v-else class="mt-1 text-white/60">
                Không thể hiển thị (mã bản ghi thuộc tài khoản khác).
              </p>
            </div>
          </div>

          <div class="grid grid-cols-2 gap-2">
            <button
              type="button"
              class="min-h-12 cursor-pointer rounded-full border border-white/14 bg-white/[0.06] px-3 text-xs font-extrabold text-white disabled:opacity-50"
              :disabled="resolvingConflictUuid === entry.localRecord.clientUuid"
              @click="resolveKeepServer(entry)"
            >
              Giữ máy chủ
            </button>
            <button
              type="button"
              class="min-h-12 cursor-pointer rounded-full bg-rose-500 px-3 text-xs font-extrabold text-white disabled:opacity-45"
              :disabled="!entry.serverSet || resolvingConflictUuid === entry.localRecord.clientUuid"
              @click="resolveForceOverwrite(entry)"
            >
              Ghi đè thiết bị
            </button>
          </div>
        </div>
      </div>
    </MemberBottomSheet>
  </div>
</template>
