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
  X,
} from 'lucide-vue-next'
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { RouterLink } from 'vue-router'
import { UiAlert, UiBadge, UiButton, UiCard, UiInput } from '@/components/ui'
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

const conflictModalOpen = computed(() => conflictEntries.value.length > 0)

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
    const created = await startWorkoutSessionApi({
      planId: activePlan.value?.id ?? null,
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
    feedbackSuccess.value = `Đã kết thúc buổi tập (${finished.sets.length} hiệp đã lưu trên máy chủ).`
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

    for (const [sessionId, records] of bySession.entries()) {
      const payloads = records.map((r) => toSyncPayload(r, false))
      const response = await syncWorkoutSetsApi(sessionId, payloads)

      totalCreated += response.createdCount
      totalSkipped += response.duplicateSkippedCount
      totalUpdated += response.updatedCount

      const localByUuid = new Map(records.map((r) => [r.clientUuid, r]))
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
    }

    await refreshPendingQueue()
    conflictEntries.value = newConflicts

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
  <div class="space-y-4">
    <!-- Shortcuts Row -->
    <div class="grid grid-cols-2 gap-3">
      <RouterLink
        to="/member/bookings"
        class="flex min-h-12 items-center justify-center gap-2 rounded-xl border border-emerald-200 bg-emerald-50 px-3 py-2.5 text-sm font-semibold text-emerald-800 transition-colors hover:bg-emerald-100"
      >
        <CalendarClock class="h-4 w-4 shrink-0" aria-hidden="true" />
        <span>Đặt lịch PT</span>
      </RouterLink>
      <RouterLink
        to="/equipment/scan"
        class="flex min-h-12 items-center justify-center gap-2 rounded-xl border border-slate-200 bg-white px-3 py-2.5 text-sm font-semibold text-slate-800 shadow-xs transition-colors hover:bg-slate-50"
      >
        <QrCode class="h-4 w-4 shrink-0 text-emerald-600" aria-hidden="true" />
        <span>Quét QR máy</span>
      </RouterLink>
    </div>

    <!-- Navigation Tabs (BR-05) -->
    <div
      class="grid grid-cols-3 gap-1.5 rounded-2xl border border-slate-200 bg-slate-100 p-1"
      role="tablist"
      aria-label="Chế độ xem lịch tập"
    >
      <button
        type="button"
        role="tab"
        :aria-selected="activeTab === 'pt-plan'"
        class="min-h-12 cursor-pointer rounded-xl px-2 py-2 text-xs font-semibold leading-tight transition-colors sm:text-sm"
        :class="
          activeTab === 'pt-plan'
            ? 'bg-white text-emerald-700 shadow-xs'
            : 'text-slate-600 hover:text-slate-900'
        "
        @click="activeTab = 'pt-plan'"
      >
        Giáo án PT (Mặc định)
      </button>
      <button
        type="button"
        role="tab"
        :aria-selected="activeTab === 'ai-reference'"
        class="min-h-12 cursor-pointer rounded-xl px-2 py-2 text-xs font-semibold leading-tight transition-colors sm:text-sm"
        :class="
          activeTab === 'ai-reference'
            ? 'bg-white text-emerald-700 shadow-xs'
            : 'text-slate-600 hover:text-slate-900'
        "
        @click="activeTab = 'ai-reference'"
      >
        Lộ trình AI (Tham khảo)
      </button>
      <button
        type="button"
        role="tab"
        :aria-selected="activeTab === 'progress'"
        class="min-h-12 cursor-pointer rounded-xl px-2 py-2 text-xs font-semibold leading-tight transition-colors sm:text-sm"
        :class="
          activeTab === 'progress'
            ? 'bg-white text-emerald-700 shadow-xs'
            : 'text-slate-600 hover:text-slate-900'
        "
        @click="activeTab = 'progress'"
      >
        Tiến độ &amp; Streak
      </button>
    </div>

    <!-- Offline / Sync Status Strip -->
    <div
      class="flex flex-wrap items-center justify-between gap-2 rounded-2xl border border-slate-200 bg-white px-4 py-3 text-xs shadow-xs"
    >
      <div class="flex min-w-0 items-center gap-2">
        <CloudOff v-if="appStore.isOffline" class="h-4 w-4 shrink-0 text-amber-600" aria-hidden="true" />
        <UploadCloud v-else class="h-4 w-4 shrink-0 text-emerald-600" aria-hidden="true" />
        <span class="font-medium text-slate-700">
          {{ appStore.isOnline ? 'Trực tuyến' : 'Ngoại tuyến' }}
        </span>
        <UiBadge :variant="pendingCount > 0 ? 'warning' : 'success'">
          {{ pendingCount > 0 ? `${pendingCount} hiệp chờ đồng bộ` : 'Đã đồng bộ' }}
        </UiBadge>
      </div>
      <UiButton
        variant="outline"
        size="mobile"
        class="min-h-12 px-3.5 text-xs"
        :disabled="syncingQueue || appStore.isOffline"
        @click="syncPendingSets(true)"
      >
        <Loader2 v-if="syncingQueue" class="h-4 w-4 animate-spin" aria-hidden="true" />
        <RefreshCw v-else class="h-4 w-4" aria-hidden="true" />
        <span>Đồng bộ ngay</span>
      </UiButton>
    </div>

    <UiAlert v-if="feedbackError" variant="destructive" title="Có vấn đề xảy ra">
      {{ feedbackError }}
    </UiAlert>
    <UiAlert v-if="feedbackSuccess" variant="success">
      {{ feedbackSuccess }}
    </UiAlert>

    <!-- TAB 1: GIÁO ÁN PT (MẶC ĐỊNH) & WORKOUT PLAYER -->
    <div v-if="activeTab === 'pt-plan'" class="space-y-4">
      <UiAlert v-if="hasActiveInjuryAlert" variant="destructive" title="Cảnh báo chấn thương đang hoạt động (BR-25)">
        <p>
          Hồ sơ của bạn ghi nhận:
          <strong class="font-semibold">{{ activeInjuryLabels.join(', ') }}</strong>.
          Hệ thống sẽ tự động loại trừ các bài tập chống chỉ định khi bạn chọn <em>Đổi bài buổi này</em>.
        </p>
      </UiAlert>

      <UiAlert v-if="planError" variant="warning">
        {{ planError }}
      </UiAlert>

      <!-- Session Status & Start/Finish -->
      <UiCard>
        <template #header>
          <div class="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 class="text-base font-bold text-slate-900">
                {{ activePlan ? activePlan.title : 'Tự tập theo thư viện bài tập' }}
              </h2>
              <p class="mt-0.5 text-xs text-slate-500">
                {{ primarySourceNote }}
              </p>
            </div>
            <UiBadge variant="secondary">BR-34: Tự tập không giới hạn 120 phút</UiBadge>
          </div>
        </template>

        <div class="space-y-3">
          <div v-if="activeSession" class="rounded-xl border border-emerald-200 bg-emerald-50/70 p-3.5 text-sm">
            <div class="flex flex-wrap items-center justify-between gap-2">
              <div class="flex items-center gap-2 font-semibold text-emerald-900">
                <CheckCircle2 class="h-4 w-4 text-emerald-700" aria-hidden="true" />
                <span>Đang trong buổi tập</span>
              </div>
              <span class="text-xs font-medium text-emerald-800">
                Bắt đầu: {{ formatDateTimeVi(activeSession.startedAt) }}
              </span>
            </div>
            <p v-if="activeSession.planTitle" class="mt-1 text-xs text-emerald-800">
              Giáo án: {{ activeSession.planTitle }}
            </p>
          </div>

          <div v-if="!activeSession" class="space-y-2.5">
            <UiInput
              v-model="sessionNote"
              placeholder="Ghi chú buổi tập (tùy chọn, ví dụ: buổi chân nhẹ)"
            />
            <UiButton
              size="mobile"
              class="w-full"
              :disabled="sessionLoading || loadingPlan"
              @click="handleStartSession"
            >
              <Loader2 v-if="sessionLoading" class="h-5 w-5 animate-spin" aria-hidden="true" />
              <Play v-else class="h-5 w-5" aria-hidden="true" />
              <span>Bắt đầu buổi tập</span>
            </UiButton>
          </div>

          <div v-else class="space-y-2.5">
            <UiInput
              v-model="finishNote"
              placeholder="Ghi chú tổng kết buổi tập (tùy chọn)"
            />
            <UiButton
              variant="secondary"
              size="mobile"
              class="w-full"
              :disabled="sessionLoading"
              @click="handleFinishSession"
            >
              <Loader2 v-if="sessionLoading" class="h-5 w-5 animate-spin" aria-hidden="true" />
              <Square v-else class="h-5 w-5" aria-hidden="true" />
              <span>Kết thúc buổi tập</span>
            </UiButton>
          </div>

          <!-- Wake Lock Toggle -->
          <div class="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-slate-200 bg-slate-50 px-3.5 py-2.5">
            <div class="flex items-center gap-2 text-sm text-slate-700">
              <Sun
                class="h-4 w-4 shrink-0"
                :class="wakeLockActive ? 'text-amber-500' : 'text-slate-400'"
                aria-hidden="true"
              />
              <span>Giữ sáng màn hình khi tập</span>
            </div>
            <UiButton
              :variant="wakeLockActive ? 'default' : 'outline'"
              size="mobile"
              class="min-h-12 px-4 text-xs"
              @click="handleToggleWakeLock"
            >
              {{ wakeLockActive ? 'Đang bật' : wakeLockSupported ? 'Bật giữ sáng' : 'Xem hướng dẫn' }}
            </UiButton>
          </div>
          <UiAlert v-if="wakeLockMessage" variant="info" class="text-xs">
            {{ wakeLockMessage }}
          </UiAlert>
        </div>
      </UiCard>

      <!-- Loading state -->
      <div v-if="loadingPlan" class="flex items-center justify-center gap-2 py-8 text-sm text-slate-500">
        <Loader2 class="h-5 w-5 animate-spin text-emerald-600" aria-hidden="true" />
        <span>Đang tải giáo án tập luyện...</span>
      </div>

      <!-- Day Selector or Free Exercise Picker -->
      <template v-else>
        <div v-if="activePlan && availableDays.length > 0" class="flex flex-wrap gap-2">
          <button
            v-for="day in availableDays"
            :key="day"
            type="button"
            class="min-h-12 cursor-pointer rounded-xl border px-4 py-2 text-sm font-semibold transition-colors"
            :class="
              selectedDay === day
                ? 'border-emerald-600 bg-emerald-600 text-white'
                : 'border-slate-200 bg-white text-slate-700 hover:bg-slate-50'
            "
            @click="selectedDay = day"
          >
            Ngày {{ day }}
          </button>
        </div>

        <UiCard v-else>
          <div class="space-y-2">
            <label for="free-exercise-select" class="block text-sm font-semibold text-slate-900">
              Chọn bài tập để tự tập
            </label>
            <p class="text-xs text-slate-500">
              Bạn chưa có giáo án PT xuất bản. Bạn vẫn có thể chọn bài tập từ thư viện và ghi nhận hiệp tập.
            </p>
            <select
              id="free-exercise-select"
              v-model="selectedFreeExerciseId"
              class="flex min-h-12 w-full rounded-xl border border-slate-300 bg-white px-3.5 text-sm text-slate-900 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-emerald-600/25"
            >
              <option v-for="ex in exercisesCatalog" :key="ex.id" :value="ex.id">
                {{ ex.name }} ({{ ex.primaryMuscleLabel }})
              </option>
            </select>
          </div>
        </UiCard>

        <!-- Exercise Selector Pills -->
        <div v-if="displayItems.length > 1" class="flex gap-2 overflow-x-auto pb-1">
          <button
            v-for="item in displayItems"
            :key="item.key"
            type="button"
            class="min-h-12 shrink-0 cursor-pointer rounded-xl border px-3.5 py-2 text-left text-xs font-semibold transition-colors"
            :class="
              currentItem?.key === item.key
                ? 'border-emerald-600 bg-emerald-50 text-emerald-900'
                : 'border-slate-200 bg-white text-slate-700 hover:bg-slate-50'
            "
            @click="selectedItemKey = item.key"
          >
            <span>{{ item.orderIndex }}. {{ item.effectiveName }}</span>
            <span v-if="item.isSubstituted" class="ml-1 text-[10px] text-amber-700">(Tạm đổi)</span>
          </button>
        </div>

        <!-- Active Exercise Player Card -->
        <UiCard v-if="currentItem">
          <template #header>
            <div class="flex flex-wrap items-start justify-between gap-2">
              <div class="min-w-0">
                <div class="flex flex-wrap items-center gap-2">
                  <h3 class="text-base font-bold text-slate-900">
                    {{ currentItem.effectiveName }}
                  </h3>
                  <UiBadge v-if="currentItem.isSubstituted" variant="warning">
                    Tạm đổi buổi này
                  </UiBadge>
                  <UiBadge v-if="currentItem.difficultyLabel" variant="outline">
                    {{ currentItem.difficultyLabel }}
                  </UiBadge>
                </div>
                <p class="mt-1 text-xs text-slate-600">
                  Mục tiêu: <strong>{{ currentItem.setsTarget }} hiệp</strong> ×
                  <strong>{{ currentItem.repsTarget }} reps</strong> · Nghỉ gợi ý
                  <strong>{{ currentItem.restSeconds }} giây</strong>
                  <span v-if="currentItem.equipmentName"> · {{ currentItem.equipmentName }}</span>
                </p>
                <p v-if="currentItem.isSubstituted" class="mt-1 text-xs font-medium text-amber-800">
                  Đang thay thế tạm cho "{{ currentItem.originalExerciseName }}" — giáo án PT gốc không thay đổi.
                </p>
              </div>
              <div class="flex flex-wrap gap-2">
                <UiButton
                  v-if="currentItem.isSubstituted"
                  variant="outline"
                  size="mobile"
                  class="min-h-12 px-3 text-xs"
                  @click="revertSubstitution(currentItem.key)"
                >
                  <RotateCcw class="h-4 w-4" aria-hidden="true" />
                  <span>Bài gốc</span>
                </UiButton>
                <UiButton
                  variant="outline"
                  size="mobile"
                  class="min-h-12 px-3 text-xs"
                  :disabled="!currentItem.originalExerciseId"
                  @click="openAlternativesModal(currentItem)"
                >
                  <ArrowLeftRight class="h-4 w-4" aria-hidden="true" />
                  <span>Đổi bài buổi này</span>
                </UiButton>
              </div>
            </div>
          </template>

          <div class="space-y-4">
            <!-- Video / Setup Guide Fallback -->
            <div class="overflow-hidden rounded-xl border border-slate-200 bg-slate-900">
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
                class="flex flex-col items-start gap-2 bg-slate-50 p-4 text-sm text-slate-700"
              >
                <div class="flex items-center gap-2 font-semibold text-slate-900">
                  <Dumbbell class="h-4 w-4 text-emerald-600" aria-hidden="true" />
                  <span>Hướng dẫn kỹ thuật (chưa có video minh họa)</span>
                </div>
                <p class="leading-relaxed">{{ currentItem.setupGuide }}</p>
              </div>
            </div>

            <p v-if="currentItem.videoUrl && !videoLoadError" class="text-xs leading-relaxed text-slate-600">
              <strong>Hướng dẫn:</strong> {{ currentItem.setupGuide }}
            </p>
            <p v-if="currentItem.note" class="rounded-lg bg-amber-50 px-3 py-2 text-xs text-amber-900">
              <strong>Lưu ý PT:</strong> {{ currentItem.note }}
            </p>

            <!-- Server-Anchored Rest Timer -->
            <div class="rounded-2xl border border-slate-200 bg-slate-50 p-4 space-y-3">
              <div class="flex items-center justify-between gap-2">
                <div class="flex items-center gap-2 text-sm font-bold text-slate-900">
                  <Timer class="h-4 w-4 text-emerald-600" aria-hidden="true" />
                  <span>Đồng hồ nghỉ giữa hiệp</span>
                </div>
                <div class="flex items-center gap-1.5 text-[11px] text-slate-500">
                  <Volume2 class="h-3.5 w-3.5" aria-hidden="true" />
                  <span>{{ timerUsingLocalClock ? 'Đồng hồ cục bộ' : 'Neo giờ máy chủ (±1s)' }}</span>
                </div>
              </div>

              <div class="flex items-center justify-between gap-4">
                <div class="text-4xl font-extrabold tabular-nums tracking-tight text-slate-900">
                  {{ timerRunning ? timerFormatted : `${restSecondsInput}s` }}
                </div>
                <div class="flex gap-2">
                  <UiButton
                    v-if="!timerRunning"
                    size="mobile"
                    :disabled="timerLoading"
                    @click="handleStartRestTimer()"
                  >
                    <Play class="h-4 w-4" aria-hidden="true" />
                    <span>Bắt đầu nghỉ</span>
                  </UiButton>
                  <UiButton
                    v-else
                    variant="destructive"
                    size="mobile"
                    @click="stopRestTimer"
                  >
                    <Square class="h-4 w-4" aria-hidden="true" />
                    <span>Dừng</span>
                  </UiButton>
                </div>
              </div>

              <div v-if="timerRunning" class="h-2 w-full overflow-hidden rounded-full bg-slate-200">
                <div
                  class="h-full bg-emerald-600 transition-all duration-200"
                  :style="{ width: `${timerProgressPercent}%` }"
                />
              </div>

              <div class="grid grid-cols-4 gap-2">
                <button
                  v-for="preset in REST_PRESETS"
                  :key="preset"
                  type="button"
                  class="min-h-12 cursor-pointer rounded-xl border border-slate-300 bg-white text-sm font-semibold text-slate-800 transition-colors hover:bg-emerald-50 hover:border-emerald-400"
                  @click="handleStartRestTimer(preset)"
                >
                  {{ preset }}s
                </button>
              </div>
              <p class="text-[11px] text-slate-500">
                Tự động phát âm báo Web Audio khi hết giờ
                <span v-if="vibrationSupported">và rung thiết bị.</span>
                <span v-else>(thiết bị không hỗ trợ rung nên chỉ phát âm thanh).</span>
              </p>
            </div>

            <!-- Offline-first Set Logging Form -->
            <div class="rounded-2xl border border-emerald-200 bg-white p-4 space-y-3">
              <div class="flex flex-wrap items-center justify-between gap-2">
                <h4 class="text-sm font-bold text-slate-900">Ghi nhận hiệp tập</h4>
                <span class="text-[11px] font-medium text-slate-500">Lưu tạm ngoại tuyến qua IndexedDB</span>
              </div>

              <div class="grid grid-cols-2 gap-3 sm:grid-cols-4">
                <label class="space-y-1 text-xs font-medium text-slate-700">
                  <span>Hiệp số</span>
                  <UiInput v-model="setNumberInput" type="number" class="min-h-12" />
                </label>
                <label class="space-y-1 text-xs font-medium text-slate-700">
                  <span>Số reps</span>
                  <UiInput v-model="repsInput" type="number" class="min-h-12" />
                </label>
                <label class="space-y-1 text-xs font-medium text-slate-700">
                  <span>Mức tạ (kg)</span>
                  <UiInput v-model="weightKgInput" type="number" class="min-h-12" />
                </label>
                <label class="space-y-1 text-xs font-medium text-slate-700">
                  <span>RPE (1–10)</span>
                  <UiInput v-model="rpeInput" type="number" placeholder="Tùy chọn" class="min-h-12" />
                </label>
              </div>

              <UiInput
                v-model="setNoteInput"
                placeholder="Ghi chú hiệp (ví dụ: form tốt, mỏi tay sau)"
                class="min-h-12"
              />

              <UiButton
                size="mobile"
                class="w-full"
                :disabled="loggingSet || !activeSession"
                @click="handleLogSet"
              >
                <Loader2 v-if="loggingSet" class="h-5 w-5 animate-spin" aria-hidden="true" />
                <CheckCircle2 v-else class="h-5 w-5" aria-hidden="true" />
                <span>Ghi nhận hiệp tập</span>
              </UiButton>

              <p class="rounded-lg bg-slate-50 px-3 py-2 text-[11px] leading-relaxed text-slate-600">
                <strong>Lưu ý bảo mật (X-08):</strong> Bộ nhớ ngoại tuyến IndexedDB
                <em>chỉ lưu tạm hiệp tập, số reps và mức tạ</em> — tuyệt đối không bao giờ lưu thanh toán,
                đặt lịch PT hay check-in.
              </p>
            </div>
          </div>
        </UiCard>

        <!-- Session Logged Sets -->
        <UiCard v-if="mergedSessionLogs.length > 0">
          <template #header>
            <div class="flex items-center justify-between gap-2">
              <h3 class="text-sm font-bold text-slate-900">
                Các hiệp đã ghi trong buổi ({{ mergedSessionLogs.length }})
              </h3>
            </div>
          </template>
          <ul class="divide-y divide-slate-100">
            <li
              v-for="row in mergedSessionLogs"
              :key="row.clientUuid"
              class="flex flex-wrap items-center justify-between gap-2 py-2.5 text-sm"
            >
              <div class="min-w-0">
                <p class="font-semibold text-slate-900">
                  {{ row.exerciseName }} · Hiệp {{ row.setNo }}
                </p>
                <p class="text-xs text-slate-600">
                  {{ row.reps }} reps × {{ formatKg(row.weightKg) }}
                  <span v-if="row.rpe !== null"> · RPE {{ row.rpe }}</span>
                  <span v-if="row.substitutedFromName"> · Thay cho {{ row.substitutedFromName }}</span>
                </p>
                <p v-if="row.note" class="text-xs text-slate-500">{{ row.note }}</p>
              </div>
              <UiBadge
                :variant="
                  row.status === 'synced'
                    ? 'success'
                    : row.status === 'conflict'
                      ? 'destructive'
                      : 'warning'
                "
              >
                {{
                  row.status === 'synced'
                    ? 'Đã đồng bộ'
                    : row.status === 'conflict'
                      ? 'Xung đột'
                      : 'Chờ đồng bộ'
                }}
              </UiBadge>
            </li>
          </ul>
        </UiCard>
      </template>
    </div>

    <!-- TAB 2: LỘ TRÌNH AI (THAM KHẢO - BR-05) -->
    <div v-else-if="activeTab === 'ai-reference'" class="space-y-4">
      <UiCard>
        <template #header>
          <div class="flex flex-wrap items-center justify-between gap-2">
            <div class="flex items-center gap-2">
              <Sparkles class="h-5 w-5 text-emerald-600" aria-hidden="true" />
              <h2 class="text-base font-bold text-slate-900">Lộ trình AI (Tham khảo)</h2>
            </div>
            <UiBadge v-if="aiRoadmap" :variant="aiRoadmap.generatedSource === 'Gemini' ? 'success' : 'secondary'">
              {{
                aiRoadmap.generatedSource === 'Gemini'
                  ? 'Gemini AI'
                  : aiRoadmap.isUnder18
                    ? 'Lộ trình mẫu an toàn (<18 tuổi)'
                    : 'Lộ trình mẫu theo TDEE'
              }}
            </UiBadge>
          </div>
        </template>
        <div class="space-y-3 text-sm text-slate-700">
          <UiAlert variant="info" title="Nguyên tắc ưu tiên giáo án (BR-05)">
            Giáo án do Huấn luyện viên (PT) xây dựng và xuất bản luôn là lộ trình mặc định chính.
            Lộ trình gợi ý bởi AI <strong>chỉ mang tính tham khảo (chỉ đọc)</strong> và
            <strong>không bao giờ tự động ghi đè giáo án PT</strong>.
          </UiAlert>
          <div class="rounded-xl border border-amber-200 bg-amber-50 p-3 text-xs leading-relaxed text-amber-950">
            <span class="font-bold">Nội dung tạo bởi AI · Miễn trừ trách nhiệm y khoa:</span>
            {{ aiRoadmap?.aiDisclosureVi ?? AI_DISCLOSURE_VI }}
            {{ aiRoadmap?.disclaimerVi ?? AI_MEDICAL_DISCLAIMER_VI }}
          </div>

          <div
            v-if="aiRoadmapLoading"
            class="flex items-center justify-center gap-2 py-6 text-sm text-slate-500"
          >
            <Loader2 class="h-5 w-5 animate-spin text-emerald-600" aria-hidden="true" />
            <span>Đang tải lộ trình AI tham khảo...</span>
          </div>

          <UiAlert v-else-if="aiRoadmapError" variant="destructive">
            {{ aiRoadmapError }}
          </UiAlert>

          <p v-else-if="!aiRoadmap" class="rounded-xl border border-dashed border-slate-300 bg-slate-50 px-4 py-6 text-center text-sm text-slate-500">
            Bạn chưa tạo lộ trình AI nào. Mở mục <strong>AI / Dinh dưỡng (M7)</strong> để tạo gợi ý tham khảo an toàn.
          </p>

          <template v-else>
            <p class="leading-relaxed text-slate-700">{{ aiRoadmap.payload.summary }}</p>
            <p class="text-xs text-slate-500">
              Cập nhật lúc {{ formatDateTimeVi(aiRoadmap.createdAt) }} · {{ aiRoadmap.daysPerWeek }} ngày/tuần
            </p>

            <div class="space-y-3">
              <div
                v-for="day in aiRoadmap.payload.workoutDays"
                :key="day.dayIndex"
                class="rounded-xl border border-slate-200 bg-slate-50 p-3.5"
              >
                <div class="flex items-center justify-between gap-2 pb-2">
                  <h3 class="text-sm font-bold text-slate-900">
                    Ngày {{ day.dayIndex }} — {{ day.focus }}
                  </h3>
                  <UiBadge variant="outline">{{ day.exercises.length }} bài</UiBadge>
                </div>
                <ul class="divide-y divide-slate-200/70">
                  <li
                    v-for="ex in day.exercises"
                    :key="`${day.dayIndex}-${ex.exerciseId}`"
                    class="py-2 first:pt-0 last:pb-0 text-xs"
                  >
                    <p class="font-semibold text-slate-900">
                      {{ ex.exerciseName }}
                      <span class="font-normal text-slate-500">· {{ ex.primaryMuscleLabel }}</span>
                    </p>
                    <p class="text-slate-600">
                      {{ ex.sets }} hiệp × {{ ex.reps }} reps · Nghỉ {{ ex.restSeconds }} giây
                    </p>
                  </li>
                </ul>
              </div>
            </div>
          </template>

          <div class="flex flex-wrap gap-3 pt-1">
            <RouterLink
              to="/member/nutrition"
              class="inline-flex min-h-12 items-center justify-center gap-2 rounded-xl bg-emerald-600 px-5 py-3 text-sm font-semibold text-white transition-colors hover:bg-emerald-700"
            >
              <Sparkles class="h-4 w-4" aria-hidden="true" />
              <span>Mở mục AI / Dinh dưỡng (M7)</span>
            </RouterLink>
            <UiButton variant="outline" size="mobile" @click="loadAiRoadmapReference">
              <RefreshCw :class="['h-4 w-4', aiRoadmapLoading ? 'animate-spin' : '']" aria-hidden="true" />
              <span>Làm mới</span>
            </UiButton>
            <UiButton variant="outline" size="mobile" @click="activeTab = 'pt-plan'">
              Quay lại Giáo án PT
            </UiButton>
          </div>
        </div>
      </UiCard>
    </div>

    <!-- TAB 3: TIẾN ĐỘ & STREAK (BR-14) -->
    <div v-else class="space-y-4">
      <div v-if="progressLoading" class="flex items-center justify-center gap-2 py-8 text-sm text-slate-500">
        <Loader2 class="h-5 w-5 animate-spin text-emerald-600" aria-hidden="true" />
        <span>Đang tải tiến độ và chuỗi ngày tập...</span>
      </div>

      <UiAlert v-else-if="progressError" variant="destructive">
        {{ progressError }}
      </UiAlert>

      <template v-else-if="progressData">
        <div class="grid grid-cols-3 gap-3">
          <UiCard class="p-0">
            <div class="text-center">
              <Flame class="mx-auto h-5 w-5 text-orange-500" aria-hidden="true" />
              <p class="mt-1 text-2xl font-extrabold text-slate-900">
                {{ progressData.streak.currentStreak }}
              </p>
              <p class="text-[11px] font-medium text-slate-500">Streak hiện tại</p>
            </div>
          </UiCard>
          <UiCard class="p-0">
            <div class="text-center">
              <Trophy class="mx-auto h-5 w-5 text-amber-500" aria-hidden="true" />
              <p class="mt-1 text-2xl font-extrabold text-slate-900">
                {{ progressData.streak.longestStreak }}
              </p>
              <p class="text-[11px] font-medium text-slate-500">Kỷ lục dài nhất</p>
            </div>
          </UiCard>
          <UiCard class="p-0">
            <div class="text-center">
              <TrendingUp class="mx-auto h-5 w-5 text-emerald-600" aria-hidden="true" />
              <p class="mt-1 text-2xl font-extrabold text-slate-900">
                {{ progressData.streak.totalActiveDays }}
              </p>
              <p class="text-[11px] font-medium text-slate-500">Tổng ngày hoạt động</p>
            </div>
          </UiCard>
        </div>

        <UiAlert variant="info" title="Quy tắc tính chuỗi ngày tập (BR-14)">
          <p>
            Check-in thành công hoặc hoàn thành buổi tập trong cùng ngày được tính là 1 ngày hoạt động.
            <strong>Nghỉ 1 ngày vẫn giữ nguyên Streak</strong> (ví dụ: Thứ 2 → Thứ 4).
            <strong>Nghỉ từ 2 ngày liên tiếp trở lên</strong> (ví dụ: Thứ 2 → Thứ 5) sẽ đặt lại chuỗi.
          </p>
          <p class="mt-1 text-xs">
            Ngày hoạt động gần nhất:
            <strong>{{ formatVietnamDateOnly(progressData.streak.lastActiveDate) }}</strong>
          </p>
        </UiAlert>

        <!-- Exercise Max Weight / Volume Table -->
        <UiCard>
          <template #header>
            <div class="flex items-center justify-between">
              <h3 class="text-sm font-bold text-slate-900">Kỷ lục mức tạ &amp; khối lượng theo bài tập</h3>
              <UiButton variant="ghost" size="sm" @click="loadProgress">
                <RefreshCw class="h-4 w-4" aria-hidden="true" />
              </UiButton>
            </div>
          </template>

          <p v-if="progressData.exerciseProgress.length === 0" class="text-sm text-slate-500">
            Chưa có hiệp tập nào được đồng bộ để thống kê.
          </p>
          <div v-else class="overflow-x-auto">
            <table class="w-full text-left text-xs">
              <thead>
                <tr class="border-b border-slate-200 text-slate-500">
                  <th class="pb-2 pr-3 font-semibold">Bài tập</th>
                  <th class="pb-2 px-2 font-semibold text-right">Tạ cao nhất</th>
                  <th class="pb-2 px-2 font-semibold text-right">Volume tốt nhất</th>
                  <th class="pb-2 pl-2 font-semibold text-right">Tổng hiệp</th>
                </tr>
              </thead>
              <tbody class="divide-y divide-slate-100">
                <tr v-for="ex in progressData.exerciseProgress" :key="ex.exerciseId">
                  <td class="py-2.5 pr-3">
                    <p class="font-semibold text-slate-900">{{ ex.exerciseName }}</p>
                    <p class="text-[11px] text-slate-500">{{ ex.primaryMuscleLabel }}</p>
                  </td>
                  <td class="py-2.5 px-2 text-right font-semibold text-emerald-700">
                    {{ formatKg(ex.bestWeightKg) }}
                  </td>
                  <td class="py-2.5 px-2 text-right text-slate-700">
                    {{ formatKg(ex.bestVolumeKg) }}
                  </td>
                  <td class="py-2.5 pl-2 text-right text-slate-600">
                    {{ ex.totalSetsLogged }}
                  </td>
                </tr>
              </tbody>
            </table>
          </div>
        </UiCard>

        <!-- Recent Sessions -->
        <UiCard>
          <template #header>
            <h3 class="text-sm font-bold text-slate-900">Buổi tập gần đây</h3>
          </template>
          <p v-if="progressData.recentSessions.length === 0" class="text-sm text-slate-500">
            Chưa ghi nhận buổi tập nào.
          </p>
          <ul v-else class="divide-y divide-slate-100">
            <li
              v-for="s in progressData.recentSessions"
              :key="s.id"
              class="flex flex-wrap items-center justify-between gap-2 py-2.5 text-sm"
            >
              <div>
                <p class="font-semibold text-slate-900">
                  {{ formatVietnamDateOnly(s.vietnamDate) }}
                  <span v-if="s.planTitle" class="font-normal text-slate-600"> · {{ s.planTitle }}</span>
                </p>
                <p class="text-xs text-slate-500">
                  {{ s.setCount }} hiệp · Tổng khối lượng {{ formatKg(s.totalVolumeKg) }}
                </p>
                <p v-if="s.note" class="text-xs text-slate-500">{{ s.note }}</p>
              </div>
              <UiBadge :variant="s.finishedAt ? 'success' : 'warning'">
                {{ s.finishedAt ? 'Hoàn thành' : 'Đang tập' }}
              </UiBadge>
            </li>
          </ul>
        </UiCard>
      </template>
    </div>

    <!-- MODAL: ĐỔI BÀI BUỔI NÀY (BR-03, X-05) -->
    <div
      v-if="alternativesModalOpen"
      class="fixed inset-0 z-50 flex items-end justify-center bg-slate-900/60 p-4 sm:items-center"
      role="dialog"
      aria-modal="true"
      aria-labelledby="alternatives-modal-title"
    >
      <div class="max-h-[85svh] w-full max-w-lg overflow-y-auto rounded-2xl bg-white shadow-xl">
        <div class="sticky top-0 flex items-center justify-between gap-2 border-b border-slate-200 bg-white px-5 py-4">
          <div class="min-w-0">
            <h2 id="alternatives-modal-title" class="text-base font-bold text-slate-900">
              Đổi bài tập an toàn cho buổi này
            </h2>
            <p v-if="alternativesTargetItem" class="truncate text-xs text-slate-500">
              Thay thế tạm cho: {{ alternativesTargetItem.originalDisplayName }}
            </p>
          </div>
          <button
            type="button"
            class="flex min-h-12 min-w-12 cursor-pointer items-center justify-center rounded-xl text-slate-600 hover:bg-slate-100"
            aria-label="Đóng hộp thoại đổi bài"
            @click="alternativesModalOpen = false"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <div class="space-y-3 p-5">
          <UiAlert variant="info" class="text-xs">
            Chỉ áp dụng cho buổi tập hiện tại — <strong>giáo án PT gốc hoàn toàn không bị thay đổi</strong>.
          </UiAlert>

          <div v-if="alternativesLoading" class="flex items-center justify-center gap-2 py-8 text-sm text-slate-500">
            <Loader2 class="h-5 w-5 animate-spin text-emerald-600" aria-hidden="true" />
            <span>Đang lọc bài tập an toàn theo chấn thương và thiết bị...</span>
          </div>

          <UiAlert v-else-if="alternativesError" variant="destructive">
            {{ alternativesError }}
          </UiAlert>

          <template v-else-if="alternativesData">
            <p
              v-if="alternativesData.excludedInjuryLabels.length > 0"
              class="text-xs text-amber-800"
            >
              <ShieldAlert class="mr-1 inline h-4 w-4" aria-hidden="true" />
              Đã loại trừ các bài chống chỉ định với:
              <strong>{{ alternativesData.excludedInjuryLabels.join(', ') }}</strong>
              và thiết bị đang bảo trì / hỏng / ngừng sử dụng.
            </p>

            <UiAlert v-if="alternativesData.alternatives.length === 0" variant="warning">
              Hiện chưa có bài tập thay thế an toàn phù hợp trong cùng nhóm cơ
              {{ alternativesData.primaryMuscleLabel }}. Vui lòng hỏi trực tiếp huấn luyện viên.
            </UiAlert>

            <ul v-else class="space-y-2.5">
              <li
                v-for="alt in alternativesData.alternatives"
                :key="alt.id"
                class="rounded-xl border border-slate-200 p-3.5"
              >
                <div class="flex items-start justify-between gap-2">
                  <div>
                    <p class="font-semibold text-slate-900">{{ alt.name }}</p>
                    <p class="text-xs text-slate-500">
                      {{ alt.primaryMuscleLabel }} · {{ alt.difficultyLabel }}
                      <span v-if="alt.equipmentName"> · {{ alt.equipmentName }}</span>
                    </p>
                  </div>
                  <UiBadge v-if="alt.equipmentStatusLabel" variant="success">
                    {{ alt.equipmentStatusLabel }}
                  </UiBadge>
                </div>
                <p class="mt-1.5 text-xs leading-relaxed text-slate-600">{{ alt.setupGuide }}</p>
                <UiButton
                  size="mobile"
                  class="mt-3 w-full"
                  @click="applyTemporarySubstitution(alt)"
                >
                  Chọn bài thay thế này
                </UiButton>
              </li>
            </ul>
          </template>
        </div>
      </div>
    </div>

    <!-- MODAL: XỬ LÝ XUNG ĐỘT ĐỒNG BỘ (X-08) -->
    <div
      v-if="conflictModalOpen"
      class="fixed inset-0 z-50 flex items-end justify-center bg-slate-900/60 p-4 sm:items-center"
      role="dialog"
      aria-modal="true"
      aria-labelledby="conflict-modal-title"
    >
      <div class="max-h-[85svh] w-full max-w-lg overflow-y-auto rounded-2xl bg-white shadow-xl">
        <div class="sticky top-0 flex items-center gap-2 border-b border-red-200 bg-red-50 px-5 py-4">
          <AlertTriangle class="h-5 w-5 shrink-0 text-red-600" aria-hidden="true" />
          <div>
            <h2 id="conflict-modal-title" class="text-base font-bold text-red-900">
              Xung đột dữ liệu hiệp tập ({{ conflictEntries.length }})
            </h2>
            <p class="text-xs text-red-800">
              Hệ thống không tự động ghi đè. Vui lòng chọn bản dữ liệu muốn giữ lại.
            </p>
          </div>
        </div>

        <div class="space-y-4 p-5">
          <div
            v-for="entry in conflictEntries"
            :key="entry.localRecord.clientUuid"
            class="space-y-3 rounded-xl border border-slate-200 p-4"
          >
            <p class="text-xs text-slate-700">{{ entry.message }}</p>

            <div class="grid grid-cols-1 gap-2 sm:grid-cols-2">
              <div class="rounded-lg border border-amber-200 bg-amber-50 p-3 text-xs">
                <p class="font-bold text-amber-900">Bản trên thiết bị</p>
                <p class="mt-1">
                  Hiệp {{ entry.localRecord.setNumber }}: {{ entry.localRecord.reps }} reps ×
                  {{ formatKg(entry.localRecord.weightKg) }}
                </p>
                <p v-if="entry.localRecord.rpe !== undefined">RPE: {{ entry.localRecord.rpe }}</p>
                <p v-if="entry.localRecord.note">Ghi chú: {{ entry.localRecord.note }}</p>
              </div>

              <div class="rounded-lg border border-emerald-200 bg-emerald-50 p-3 text-xs">
                <p class="font-bold text-emerald-900">Bản trên máy chủ</p>
                <template v-if="entry.serverSet">
                  <p class="mt-1">
                    Hiệp {{ entry.serverSet.setNo }}: {{ entry.serverSet.reps }} reps ×
                    {{ formatKg(entry.serverSet.weightKg) }}
                  </p>
                  <p v-if="entry.serverSet.rpe !== null">RPE: {{ entry.serverSet.rpe }}</p>
                  <p v-if="entry.serverSet.note">Ghi chú: {{ entry.serverSet.note }}</p>
                </template>
                <p v-else class="mt-1 text-slate-600">
                  Không thể hiển thị (mã bản ghi thuộc tài khoản khác).
                </p>
              </div>
            </div>

            <div class="grid grid-cols-1 gap-2 sm:grid-cols-2">
              <UiButton
                variant="outline"
                size="mobile"
                :disabled="resolvingConflictUuid === entry.localRecord.clientUuid"
                @click="resolveKeepServer(entry)"
              >
                Giữ bản máy chủ
              </UiButton>
              <UiButton
                variant="destructive"
                size="mobile"
                :disabled="!entry.serverSet || resolvingConflictUuid === entry.localRecord.clientUuid"
                @click="resolveForceOverwrite(entry)"
              >
                Ghi đè bằng bản thiết bị
              </UiButton>
            </div>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>
