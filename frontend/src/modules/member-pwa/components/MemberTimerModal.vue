<script setup lang="ts">
import {
  ChevronLeft,
  Minus,
  Music2,
  Pause,
  Pencil,
  Play,
  Plus,
  RotateCcw,
  VolumeX,
} from 'lucide-vue-next'
import { computed, nextTick, onBeforeUnmount, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import { playRestTimerBeep, unlockAudioContext } from '@/platform/audio'
import { useAppStore } from '@/stores/app'

export type ToolTimerTab = 'stopwatch' | 'countdown' | 'interval'
export type IntervalPresetKey = 'tabata' | 'emom10' | '30_30' | 'custom'
type IntervalPhase = 'prep' | 'work' | 'rest' | 'done'

const props = defineProps<{
  open: boolean
}>()

const emit = defineEmits<{
  (e: 'close'): void
}>()

const appStore = useAppStore()
const router = useRouter()

const PREP_DURATION_SEC = 5
const RING_RADIUS = 104
const RING_CIRCUMFERENCE = 2 * Math.PI * RING_RADIUS

const activeTab = ref<ToolTimerTab>('interval')
const soundEnabled = ref(true)
const isRunning = ref(false)
const isPaused = ref(false)
const flashAlert = ref(false)

// Chế độ 1: Bấm giờ xuôi (Stopwatch)
const stopwatchElapsedMs = ref(0)
let stopwatchBaseMs = 0
let stopwatchStartedAtMs = 0

// Chế độ 2: Đếm ngược (Countdown)
const WHEEL_ITEM_HEIGHT_PX = 40
const PICKER_VALUES = Array.from({ length: 60 }, (_, idx) => idx)

const countdownTotalSec = ref(60)
const countdownRemainingMs = ref(60_000)
const countdownFinished = ref(false)
const editingCountdown = ref(false)
const pickerMinutes = ref(1)
const pickerSeconds = ref(0)
const minuteWheelRef = ref<HTMLElement | null>(null)
const secondWheelRef = ref<HTMLElement | null>(null)
let countdownEndMs = 0
let lastCountdownBeepSec = -1

// Chế độ 3: Interval (Tabata / EMOM 10' / 30-30 / Tự đặt)
const intervalPreset = ref<IntervalPresetKey>('tabata')
const intervalWorkSec = ref(20)
const intervalRestSec = ref(10)
const intervalRounds = ref(8)
const intervalPhase = ref<IntervalPhase>('prep')
const intervalCurrentRound = ref(1)
const intervalRemainingMs = ref(PREP_DURATION_SEC * 1000)
let intervalStageEndMs = 0
let lastIntervalBeepSec = -1

let rafId: number | null = null
let flashTimeout: ReturnType<typeof setTimeout> | null = null

// Hỗ trợ phím Escape & nút Back trình duyệt tương tự MemberBottomSheet
const modalToken = `sf-timer-${Math.random().toString(36).slice(2, 9)}`
let pushedHistoryState = false
let closingFromPopstate = false
let navigatingAway = false

const removeBeforeEachGuard = router.beforeEach(() => {
  if (props.open) {
    navigatingAway = true
    pushedHistoryState = false
  }
})

function handlePopState(): void {
  if (!props.open) return
  const currentToken =
    typeof window !== 'undefined' && window.history.state
      ? (window.history.state as Record<string, unknown>).sfTimerToken
      : undefined
  if (currentToken !== modalToken) {
    closingFromPopstate = true
    pushedHistoryState = false
    emit('close')
  }
}

function handleKeydown(event: KeyboardEvent): void {
  if (event.key !== 'Escape' || !props.open) return
  if (editingCountdown.value) {
    editingCountdown.value = false
    return
  }
  requestClose()
}

function requestClose(): void {
  stopTicker()
  emit('close')
}

function triggerFlash(): void {
  if (flashTimeout) clearTimeout(flashTimeout)
  flashAlert.value = true
  flashTimeout = setTimeout(() => {
    flashAlert.value = false
  }, 650)
}

function beep(options: Parameters<typeof playRestTimerBeep>[0]): void {
  if (!soundEnabled.value) return
  void playRestTimerBeep(options)
}

function stopTicker(): void {
  if (rafId !== null) {
    cancelAnimationFrame(rafId)
    rafId = null
  }
  isRunning.value = false
}

function getIntervalPhaseDurationSec(phase: IntervalPhase): number {
  if (phase === 'prep') return PREP_DURATION_SEC
  if (phase === 'work') return intervalWorkSec.value
  if (phase === 'rest') return intervalRestSec.value
  return 0
}

function resetStopwatch(): void {
  stopTicker()
  isPaused.value = false
  flashAlert.value = false
  stopwatchBaseMs = 0
  stopwatchElapsedMs.value = 0
}

function resetCountdown(): void {
  stopTicker()
  isPaused.value = false
  countdownFinished.value = false
  flashAlert.value = false
  lastCountdownBeepSec = -1
  countdownRemainingMs.value = countdownTotalSec.value * 1000
}

function resetInterval(): void {
  stopTicker()
  isPaused.value = false
  flashAlert.value = false
  lastIntervalBeepSec = -1
  intervalPhase.value = 'prep'
  intervalCurrentRound.value = 1
  intervalRemainingMs.value = PREP_DURATION_SEC * 1000
}

function resetActiveMode(): void {
  if (activeTab.value === 'stopwatch') resetStopwatch()
  else if (activeTab.value === 'countdown') resetCountdown()
  else resetInterval()
}

function switchTab(tab: ToolTimerTab): void {
  if (activeTab.value === tab) return
  stopTicker()
  editingCountdown.value = false
  activeTab.value = tab
  resetActiveMode()
}

function tickFrame(): void {
  if (!isRunning.value) return

  const now = Date.now()

  if (activeTab.value === 'stopwatch') {
    stopwatchElapsedMs.value = stopwatchBaseMs + Math.max(0, now - stopwatchStartedAtMs)
    rafId = requestAnimationFrame(tickFrame)
    return
  }

  if (activeTab.value === 'countdown') {
    const remain = Math.max(0, countdownEndMs - now)
    countdownRemainingMs.value = remain
    const remainSecCeil = Math.ceil(remain / 1000)

    if (remainSecCeil > 0 && remainSecCeil <= 3 && remainSecCeil !== lastCountdownBeepSec) {
      lastCountdownBeepSec = remainSecCeil
      beep({ frequencyHz: 660, durationMs: 85, count: 1, volume: 0.2 })
    }

    if (remain <= 0) {
      stopTicker()
      isPaused.value = false
      countdownFinished.value = true
      triggerFlash()
      beep({ frequencyHz: 988, durationMs: 220, count: 3, intervalMs: 130, volume: 0.35 })
      return
    }

    rafId = requestAnimationFrame(tickFrame)
    return
  }

  // Chế độ Interval
  let remain = intervalStageEndMs - now
  while (remain <= 0) {
    lastIntervalBeepSec = -1
    if (intervalPhase.value === 'prep') {
      intervalPhase.value = 'work'
      intervalCurrentRound.value = 1
      triggerFlash()
      beep({ frequencyHz: 988, durationMs: 200, count: 1, volume: 0.34 })
      intervalStageEndMs += intervalWorkSec.value * 1000
    } else if (intervalPhase.value === 'work') {
      if (intervalRestSec.value > 0) {
        intervalPhase.value = 'rest'
        triggerFlash()
        beep({ frequencyHz: 540, durationMs: 140, count: 2, intervalMs: 90, volume: 0.28 })
        intervalStageEndMs += intervalRestSec.value * 1000
      } else if (intervalCurrentRound.value < intervalRounds.value) {
        intervalCurrentRound.value += 1
        triggerFlash()
        beep({ frequencyHz: 988, durationMs: 180, count: 2, intervalMs: 90, volume: 0.32 })
        intervalStageEndMs += intervalWorkSec.value * 1000
      } else {
        intervalPhase.value = 'done'
        intervalRemainingMs.value = 0
        stopTicker()
        isPaused.value = false
        triggerFlash()
        beep({ frequencyHz: 1046, durationMs: 220, count: 3, intervalMs: 130, volume: 0.36 })
        return
      }
    } else if (intervalPhase.value === 'rest') {
      if (intervalCurrentRound.value < intervalRounds.value) {
        intervalCurrentRound.value += 1
        intervalPhase.value = 'work'
        triggerFlash()
        beep({ frequencyHz: 988, durationMs: 200, count: 1, volume: 0.34 })
        intervalStageEndMs += intervalWorkSec.value * 1000
      } else {
        intervalPhase.value = 'done'
        intervalRemainingMs.value = 0
        stopTicker()
        isPaused.value = false
        triggerFlash()
        beep({ frequencyHz: 1046, durationMs: 220, count: 3, intervalMs: 130, volume: 0.36 })
        return
      }
    } else {
      intervalRemainingMs.value = 0
      stopTicker()
      return
    }
    remain = intervalStageEndMs - now
  }

  intervalRemainingMs.value = Math.max(0, remain)
  const ceilSec = Math.ceil(intervalRemainingMs.value / 1000)
  if (ceilSec > 0 && ceilSec <= 3 && ceilSec !== lastIntervalBeepSec) {
    lastIntervalBeepSec = ceilSec
    beep({ frequencyHz: 660, durationMs: 80, count: 1, volume: 0.2 })
  }

  rafId = requestAnimationFrame(tickFrame)
}

async function togglePlayPause(): Promise<void> {
  await unlockAudioContext()

  if (isRunning.value) {
    // Tạm dừng và lưu mốc chính xác
    const now = Date.now()
    if (activeTab.value === 'stopwatch') {
      stopwatchElapsedMs.value = stopwatchBaseMs + Math.max(0, now - stopwatchStartedAtMs)
      stopwatchBaseMs = stopwatchElapsedMs.value
    } else if (activeTab.value === 'countdown') {
      countdownRemainingMs.value = Math.max(0, countdownEndMs - now)
    } else {
      intervalRemainingMs.value = Math.max(0, intervalStageEndMs - now)
    }
    stopTicker()
    isPaused.value = true
    return
  }

  editingCountdown.value = false
  flashAlert.value = false
  isPaused.value = false

  if (activeTab.value === 'stopwatch') {
    stopwatchStartedAtMs = Date.now()
    if (stopwatchBaseMs === 0) {
      beep({ frequencyHz: 780, durationMs: 70, count: 1, volume: 0.16 })
    }
    isRunning.value = true
    rafId = requestAnimationFrame(tickFrame)
    return
  }

  if (activeTab.value === 'countdown') {
    if (countdownRemainingMs.value <= 0 || countdownFinished.value) {
      countdownRemainingMs.value = countdownTotalSec.value * 1000
      countdownFinished.value = false
      lastCountdownBeepSec = -1
    }
    countdownEndMs = Date.now() + countdownRemainingMs.value
    isRunning.value = true
    rafId = requestAnimationFrame(tickFrame)
    return
  }

  // Interval
  if (intervalPhase.value === 'done' || intervalRemainingMs.value <= 0) {
    intervalPhase.value = 'prep'
    intervalCurrentRound.value = 1
    intervalRemainingMs.value = PREP_DURATION_SEC * 1000
    lastIntervalBeepSec = -1
  }
  intervalStageEndMs = Date.now() + intervalRemainingMs.value
  isRunning.value = true
  rafId = requestAnimationFrame(tickFrame)
}

async function openCountdownEditor(): Promise<void> {
  if (isRunning.value) return
  pickerMinutes.value = Math.floor(countdownTotalSec.value / 60)
  pickerSeconds.value = countdownTotalSec.value % 60
  editingCountdown.value = true
  await nextTick()
  if (minuteWheelRef.value) {
    minuteWheelRef.value.scrollTop = pickerMinutes.value * WHEEL_ITEM_HEIGHT_PX
  }
  if (secondWheelRef.value) {
    secondWheelRef.value.scrollTop = pickerSeconds.value * WHEEL_ITEM_HEIGHT_PX
  }
}

function onWheelScroll(kind: 'minutes' | 'seconds'): void {
  const el = kind === 'minutes' ? minuteWheelRef.value : secondWheelRef.value
  if (!el) return
  const index = Math.min(59, Math.max(0, Math.round(el.scrollTop / WHEEL_ITEM_HEIGHT_PX)))
  if (kind === 'minutes') {
    pickerMinutes.value = index
  } else {
    pickerSeconds.value = index
  }
}

function scrollWheelTo(kind: 'minutes' | 'seconds', value: number): void {
  const clamped = Math.min(59, Math.max(0, value))
  const el = kind === 'minutes' ? minuteWheelRef.value : secondWheelRef.value
  if (kind === 'minutes') {
    pickerMinutes.value = clamped
  } else {
    pickerSeconds.value = clamped
  }
  el?.scrollTo({
    top: clamped * WHEEL_ITEM_HEIGHT_PX,
    behavior: 'smooth',
  })
}

function confirmCountdownPicker(): void {
  const totalSec = Math.min(3599, Math.max(1, pickerMinutes.value * 60 + pickerSeconds.value))
  countdownTotalSec.value = totalSec
  resetCountdown()
  editingCountdown.value = false
}

function applyIntervalPreset(preset: IntervalPresetKey): void {
  if (isRunning.value) return
  intervalPreset.value = preset
  if (preset === 'tabata') {
    intervalWorkSec.value = 20
    intervalRestSec.value = 10
    intervalRounds.value = 8
  } else if (preset === 'emom10') {
    intervalWorkSec.value = 60
    intervalRestSec.value = 0
    intervalRounds.value = 10
  } else if (preset === '30_30') {
    intervalWorkSec.value = 30
    intervalRestSec.value = 30
    intervalRounds.value = 8
  }
  resetInterval()
}

function adjustIntervalParam(field: 'work' | 'rest' | 'rounds', delta: number): void {
  if (isRunning.value) return
  if (field === 'work') {
    intervalWorkSec.value = Math.min(600, Math.max(5, intervalWorkSec.value + delta))
  } else if (field === 'rest') {
    intervalRestSec.value = Math.min(600, Math.max(0, intervalRestSec.value + delta))
  } else {
    intervalRounds.value = Math.min(30, Math.max(1, intervalRounds.value + delta))
  }

  if (intervalWorkSec.value === 20 && intervalRestSec.value === 10 && intervalRounds.value === 8) {
    intervalPreset.value = 'tabata'
  } else if (
    intervalWorkSec.value === 60 &&
    intervalRestSec.value === 0 &&
    intervalRounds.value === 10
  ) {
    intervalPreset.value = 'emom10'
  } else if (
    intervalWorkSec.value === 30 &&
    intervalRestSec.value === 30 &&
    intervalRounds.value === 8
  ) {
    intervalPreset.value = '30_30'
  } else {
    intervalPreset.value = 'custom'
  }

  resetInterval()
}

const ringProgressRatio = computed(() => {
  if (activeTab.value === 'stopwatch') {
    return (stopwatchElapsedMs.value % 60_000) / 60_000
  }
  if (activeTab.value === 'countdown') {
    const totalMs = Math.max(1000, countdownTotalSec.value * 1000)
    if (!isRunning.value && !isPaused.value && !countdownFinished.value) {
      return 0
    }
    return Math.min(1, Math.max(0, (totalMs - countdownRemainingMs.value) / totalMs))
  }

  // Interval
  if (!isRunning.value && !isPaused.value && intervalPhase.value === 'prep') {
    return 0
  }
  if (intervalPhase.value === 'done') {
    return 1
  }
  const stageTotalMs = Math.max(1000, getIntervalPhaseDurationSec(intervalPhase.value) * 1000)
  return Math.min(1, Math.max(0, (stageTotalMs - intervalRemainingMs.value) / stageTotalMs))
})

const ringDashOffset = computed(() => RING_CIRCUMFERENCE * (1 - ringProgressRatio.value))

const dotCoords = computed(() => {
  const angleRad = ringProgressRatio.value * 2 * Math.PI
  return {
    cx: 120 + RING_RADIUS * Math.sin(angleRad),
    cy: 120 - RING_RADIUS * Math.cos(angleRad),
  }
})

const isRestVisual = computed(
  () => activeTab.value === 'interval' && intervalPhase.value === 'rest',
)

const ringTrackStroke = computed(() =>
  appStore.isMemberLight ? 'rgba(15, 23, 42, 0.1)' : 'rgba(255, 255, 255, 0.1)',
)

const ringActiveStroke = computed(() => {
  if (!flashAlert.value && isRestVisual.value) {
    return appStore.isMemberLight ? '#0284c7' : '#2bc4ff'
  }
  return appStore.isMemberLight ? '#65a30d' : '#c8f135'
})

const ringHaloFill = computed(() => {
  if (isRestVisual.value) {
    return appStore.isMemberLight ? 'rgba(2, 132, 199, 0.22)' : 'rgba(43, 196, 255, 0.28)'
  }
  return appStore.isMemberLight ? 'rgba(101, 163, 13, 0.22)' : 'rgba(200, 241, 53, 0.28)'
})

const centerEyebrow = computed(() => {
  if (activeTab.value === 'stopwatch') {
    return isPaused.value && stopwatchElapsedMs.value > 0 ? 'TẠM DỪNG' : ''
  }
  if (activeTab.value === 'countdown') {
    if (countdownFinished.value) return 'HOÀN TẤT'
    if (isPaused.value) return 'TẠM DỪNG'
    return ''
  }
  if (intervalPhase.value === 'prep') return 'CHUẨN BỊ'
  if (intervalPhase.value === 'work') return `TẬP · HIỆP ${intervalCurrentRound.value}/${intervalRounds.value}`
  if (intervalPhase.value === 'rest') return `NGHỈ · HIỆP ${intervalCurrentRound.value}/${intervalRounds.value}`
  return 'HOÀN THÀNH'
})

const formattedMmSs = computed(() => {
  if (activeTab.value === 'stopwatch') {
    const totalCs = Math.floor(stopwatchElapsedMs.value / 10)
    const totalSec = Math.floor(totalCs / 100)
    const mins = Math.floor(totalSec / 60)
    const secs = totalSec % 60
    const cs = totalCs % 100
    return {
      main: `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`,
      centis: `.${String(cs).padStart(2, '0')}`,
    }
  }

  const ms = activeTab.value === 'countdown' ? countdownRemainingMs.value : intervalRemainingMs.value
  const totalSec = Math.max(0, Math.ceil(ms / 1000))
  const mins = Math.floor(totalSec / 60)
  const secs = totalSec % 60
  return {
    main: `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`,
    centis: '',
  }
})

function formatSecondsCompact(secs: number): string {
  return `${secs} s`
}

watch(
  () => props.open,
  (isOpen) => {
    if (typeof window === 'undefined') return
    if (isOpen) {
      closingFromPopstate = false
      navigatingAway = false
      const nextState = { ...(window.history.state ?? {}), sfTimerToken: modalToken }
      window.history.pushState(nextState, '')
      pushedHistoryState = true
      window.addEventListener('popstate', handlePopState)
      window.addEventListener('keydown', handleKeydown)
      document.body.style.overflow = 'hidden'
    } else {
      stopTicker()
      window.removeEventListener('popstate', handlePopState)
      window.removeEventListener('keydown', handleKeydown)
      document.body.style.overflow = ''
      if (pushedHistoryState && !closingFromPopstate && !navigatingAway) {
        pushedHistoryState = false
        const currentToken = window.history.state
          ? (window.history.state as Record<string, unknown>).sfTimerToken
          : undefined
        if (currentToken === modalToken) {
          window.history.back()
        }
      } else {
        pushedHistoryState = false
      }
      closingFromPopstate = false
      navigatingAway = false
    }
  },
  { immediate: true },
)

onBeforeUnmount(() => {
  removeBeforeEachGuard()
  stopTicker()
  if (flashTimeout) clearTimeout(flashTimeout)
  if (typeof window !== 'undefined') {
    window.removeEventListener('popstate', handlePopState)
    window.removeEventListener('keydown', handleKeydown)
    document.body.style.overflow = ''
  }
})
</script>

<template>
  <Teleport to="body">
    <div
      v-if="open"
      :class="[
        'sf-member-pwa fixed inset-0 z-50 flex flex-col overflow-y-auto bg-[#0b0e11] text-[#f4f7f5]',
        appStore.isMemberLight && 'sf-member-light',
      ]"
      style="min-height: 100dvh; scrollbar-gutter: stable both-edges"
      role="dialog"
      aria-modal="true"
      aria-label="Đồng hồ tập luyện Timer"
    >
      <!-- Ánh sáng dịu trên đầu đồng bộ giao diện Hội viên -->
      <div
        class="pointer-events-none fixed inset-x-0 top-0 h-72 bg-[radial-gradient(ellipse_at_top,rgba(200,241,53,0.12),transparent_68%)]"
        aria-hidden="true"
      />

      <div
        class="relative mx-auto flex w-full max-w-md flex-col px-5 pt-4 pb-8"
        style="padding-bottom: calc(2rem + env(safe-area-inset-bottom, 0px))"
      >
        <!-- Nút quay lại & Tiêu đề Timer -->
        <div class="space-y-4">
          <button
            type="button"
            class="flex h-10 w-10 cursor-pointer items-center justify-center rounded-full border border-white/12 bg-white/[0.06] text-white transition hover:border-[#c8f135]/45"
            aria-label="Quay lại Công cụ"
            @click="requestClose"
          >
            <ChevronLeft class="h-5 w-5" />
          </button>

          <h1 class="text-3xl font-extrabold tracking-tight text-white">Timer</h1>

          <!-- Thanh chọn 3 chế độ: Bấm giờ · Đếm ngược · Interval -->
          <div
            role="tablist"
            aria-label="Chế độ đồng hồ"
            class="grid grid-cols-3 rounded-full border border-white/10 bg-white/[0.04] p-1"
          >
            <button
              v-for="tab in [
                { key: 'stopwatch', label: 'Bấm giờ' },
                { key: 'countdown', label: 'Đếm ngược' },
                { key: 'interval', label: 'Interval' },
              ] as const"
              :key="tab.key"
              type="button"
              role="tab"
              :aria-selected="activeTab === tab.key"
              class="min-h-10 cursor-pointer rounded-full px-3 text-sm font-bold transition"
              :class="
                activeTab === tab.key
                  ? 'bg-[#c8f135] text-[#0b0e11] shadow-[0_0_20px_rgba(200,241,53,0.3)]'
                  : 'text-white/75 hover:text-white'
              "
              @click="switchTab(tab.key)"
            >
              {{ tab.label }}
            </button>
          </div>
        </div>

        <!-- Vòng đồng hồ trung tâm (cố định vị trí từ trên xuống khi chuyển chế độ) -->
        <div class="mt-5 flex flex-col items-center">
          <div class="relative flex h-60 w-60 items-center justify-center">
            <svg viewBox="0 0 240 240" class="h-full w-full" aria-hidden="true">
              <!-- Rãnh tròn nền -->
              <circle
                cx="120"
                cy="120"
                :r="RING_RADIUS"
                fill="none"
                :stroke="ringTrackStroke"
                stroke-width="10"
              />

              <!-- Cung tiến độ quay từ 12 giờ -->
              <circle
                v-if="ringProgressRatio > 0"
                cx="120"
                cy="120"
                :r="RING_RADIUS"
                fill="none"
                :stroke="ringActiveStroke"
                stroke-width="10"
                stroke-linecap="round"
                :stroke-dasharray="RING_CIRCUMFERENCE"
                :stroke-dashoffset="ringDashOffset"
                transform="rotate(-90 120 120)"
              />

              <!-- Hào quang quanh chấm tròn đầu kim -->
              <circle :cx="dotCoords.cx" :cy="dotCoords.cy" r="13" :fill="ringHaloFill" />
              <!-- Chấm tròn đầu kim -->
              <circle :cx="dotCoords.cx" :cy="dotCoords.cy" r="6.5" :fill="ringActiveStroke" />
            </svg>

            <!-- Thời gian ở tâm vòng tròn -->
            <div class="absolute inset-0 flex flex-col items-center justify-center text-center">
              <span
                v-if="centerEyebrow"
                class="mb-1 text-xs font-bold tracking-[0.2em] uppercase"
                :class="
                  flashAlert || intervalPhase === 'done' || countdownFinished
                    ? 'text-[#c8f135]'
                    : isRestVisual
                      ? 'text-[#2bc4ff]'
                      : 'text-white/60'
                "
              >
                {{ centerEyebrow }}
              </span>
              <div class="flex items-baseline justify-center font-black tracking-tight tabular-nums">
                <span class="text-5xl text-white">{{ formattedMmSs.main }}</span>
                <span
                  v-if="formattedMmSs.centis"
                  class="ml-0.5 text-2xl font-bold text-white/65"
                >
                  {{ formattedMmSs.centis }}
                </span>
              </div>
            </div>
          </div>

          <!-- Khu vực điều chỉnh theo từng chế độ -->
          <!-- 1) Đếm ngược: Nút Sửa thời gian -->
          <div v-if="activeTab === 'countdown'" class="mt-3 w-full text-center">
            <button
              type="button"
              class="inline-flex min-h-10 cursor-pointer items-center gap-2 rounded-full border border-white/12 bg-white/[0.06] px-4 py-2 text-xs font-bold text-white/85 transition hover:border-[#c8f135]/50 hover:text-white disabled:opacity-40"
              :disabled="isRunning"
              @click="openCountdownEditor"
            >
              <Pencil class="h-3.5 w-3.5" />
              <span>Sửa thời gian</span>
            </button>
          </div>

          <!-- 2) Interval: 3 thẻ TẬP / NGHỈ / SỐ HIỆP + 4 preset Tabata / EMOM 10' / 30/30 / Tự đặt -->
          <div v-else-if="activeTab === 'interval'" class="mt-3 w-full space-y-3.5">
            <div class="grid grid-cols-3 gap-2.5">
              <!-- TẬP -->
              <div class="rounded-[1.35rem] border border-white/10 bg-[#14181e] p-3">
                <p class="text-[11px] font-bold tracking-[0.14em] text-white/50 uppercase">TẬP</p>
                <p class="mt-1 text-xl font-black text-white tabular-nums">
                  {{ formatSecondsCompact(intervalWorkSec) }}
                </p>
                <div class="mt-2.5 grid grid-cols-2 gap-1.5">
                  <button
                    type="button"
                    aria-label="Giảm thời gian tập"
                    :disabled="isRunning || intervalWorkSec <= 5"
                    class="flex h-8 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:border-[#c8f135]/45 disabled:opacity-35"
                    @click="adjustIntervalParam('work', -5)"
                  >
                    <Minus class="h-3.5 w-3.5" />
                  </button>
                  <button
                    type="button"
                    aria-label="Tăng thời gian tập"
                    :disabled="isRunning || intervalWorkSec >= 600"
                    class="flex h-8 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:border-[#c8f135]/45 disabled:opacity-35"
                    @click="adjustIntervalParam('work', 5)"
                  >
                    <Plus class="h-3.5 w-3.5" />
                  </button>
                </div>
              </div>

              <!-- NGHỈ -->
              <div class="rounded-[1.35rem] border border-white/10 bg-[#14181e] p-3">
                <p class="text-[11px] font-bold tracking-[0.14em] text-white/50 uppercase">NGHỈ</p>
                <p class="mt-1 text-xl font-black text-white tabular-nums">
                  {{ formatSecondsCompact(intervalRestSec) }}
                </p>
                <div class="mt-2.5 grid grid-cols-2 gap-1.5">
                  <button
                    type="button"
                    aria-label="Giảm thời gian nghỉ"
                    :disabled="isRunning || intervalRestSec <= 0"
                    class="flex h-8 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:border-[#c8f135]/45 disabled:opacity-35"
                    @click="adjustIntervalParam('rest', -5)"
                  >
                    <Minus class="h-3.5 w-3.5" />
                  </button>
                  <button
                    type="button"
                    aria-label="Tăng thời gian nghỉ"
                    :disabled="isRunning || intervalRestSec >= 600"
                    class="flex h-8 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:border-[#c8f135]/45 disabled:opacity-35"
                    @click="adjustIntervalParam('rest', 5)"
                  >
                    <Plus class="h-3.5 w-3.5" />
                  </button>
                </div>
              </div>

              <!-- SỐ HIỆP -->
              <div class="rounded-[1.35rem] border border-white/10 bg-[#14181e] p-3">
                <p class="text-[11px] font-bold tracking-[0.14em] text-white/50 uppercase">
                  SỐ HIỆP
                </p>
                <p class="mt-1 text-xl font-black text-white tabular-nums">
                  {{ intervalRounds }} hiệp
                </p>
                <div class="mt-2.5 grid grid-cols-2 gap-1.5">
                  <button
                    type="button"
                    aria-label="Giảm số hiệp"
                    :disabled="isRunning || intervalRounds <= 1"
                    class="flex h-8 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:border-[#c8f135]/45 disabled:opacity-35"
                    @click="adjustIntervalParam('rounds', -1)"
                  >
                    <Minus class="h-3.5 w-3.5" />
                  </button>
                  <button
                    type="button"
                    aria-label="Tăng số hiệp"
                    :disabled="isRunning || intervalRounds >= 30"
                    class="flex h-8 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:border-[#c8f135]/45 disabled:opacity-35"
                    @click="adjustIntervalParam('rounds', 1)"
                  >
                    <Plus class="h-3.5 w-3.5" />
                  </button>
                </div>
              </div>
            </div>

            <!-- 4 nút preset: Tabata · EMOM 10' · 30/30 · Tự đặt -->
            <div class="flex flex-wrap items-center gap-2">
              <button
                v-for="preset in [
                  { key: 'tabata', label: 'Tabata' },
                  { key: 'emom10', label: `EMOM 10'` },
                  { key: '30_30', label: '30/30' },
                  { key: 'custom', label: 'Tự đặt' },
                ] as const"
                :key="preset.key"
                type="button"
                :disabled="isRunning"
                class="min-h-9 cursor-pointer rounded-full border px-4 py-1.5 text-xs font-extrabold transition disabled:opacity-50"
                :class="
                  intervalPreset === preset.key
                    ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                    : 'border-white/10 bg-white/[0.05] text-white/80 hover:border-white/25 hover:text-white'
                "
                @click="applyIntervalPreset(preset.key)"
              >
                {{ preset.label }}
              </button>
            </div>
          </div>

          <!-- Bộ 3 nút điều khiển: Đặt lại | Chạy/Tạm dừng | Âm báo -->
          <div
            class="flex items-center justify-center gap-5"
            :class="activeTab === 'countdown' ? 'mt-5' : 'mt-6'"
          >
            <button
              type="button"
              class="flex h-12 w-12 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.07] text-white/80 transition hover:border-white/25 hover:text-white"
              aria-label="Đặt lại đồng hồ"
              title="Đặt lại"
              @click="resetActiveMode"
            >
              <RotateCcw class="h-5 w-5" />
            </button>

            <button
              type="button"
              class="flex h-18 w-18 cursor-pointer items-center justify-center rounded-full bg-[#c8f135] text-[#0b0e11] shadow-[0_0_32px_rgba(200,241,53,0.42)] transition hover:brightness-105 active:scale-95"
              :aria-label="isRunning ? 'Tạm dừng' : 'Bắt đầu'"
              @click="togglePlayPause"
            >
              <Pause v-if="isRunning" class="h-7 w-7 fill-current" />
              <Play v-else class="ml-0.5 h-7 w-7 fill-current" />
            </button>

            <button
              type="button"
              class="flex h-12 w-12 cursor-pointer items-center justify-center rounded-full border transition"
              :class="
                soundEnabled
                  ? 'border-[#c8f135]/40 bg-white/[0.08] text-white'
                  : 'border-white/10 bg-white/[0.04] text-white/40'
              "
              :aria-label="soundEnabled ? 'Tắt âm thanh báo hiệu' : 'Bật âm thanh báo hiệu'"
              :title="soundEnabled ? 'Âm báo: Đang bật' : 'Âm báo: Đang tắt'"
              @click="soundEnabled = !soundEnabled"
            >
              <Music2 v-if="soundEnabled" class="h-5 w-5" />
              <VolumeX v-else class="h-5 w-5" />
            </button>
          </div>
        </div>
      </div>

      <!-- Bottom Sheet thanh cuộn chọn thời gian đếm ngược (kiểu con lăn Phút / Giây) -->
      <div
        v-if="editingCountdown"
        class="fixed inset-0 z-20 flex items-end justify-center bg-black/75 backdrop-blur-[2px]"
        @click.self="editingCountdown = false"
      >
        <div
          class="w-full max-w-md rounded-t-[1.75rem] border-t border-white/12 bg-[#161b22] px-5 pt-3 pb-6 shadow-[0_-16px_48px_rgba(0,0,0,0.65)]"
          style="padding-bottom: calc(1.5rem + env(safe-area-inset-bottom, 0px))"
        >
          <div class="mb-4 flex justify-center">
            <span class="h-1.25 w-11 rounded-full bg-white/25" aria-hidden="true" />
          </div>

          <h2 class="text-center text-xl font-extrabold tracking-tight text-white">
            Đặt thời gian đếm ngược
          </h2>

          <!-- Con lăn 2 cột Phút · Giây -->
          <div class="relative mx-auto my-5 h-[200px] w-full max-w-[260px] select-none">
            <!-- Thanh chọn nổi bật ở hàng giữa -->
            <div
              class="pointer-events-none absolute inset-x-0 top-[80px] z-10 grid h-10 grid-cols-2 items-center rounded-2xl border border-white/10 bg-white/[0.08] px-3"
              aria-hidden="true"
            >
              <div class="flex items-center justify-end pr-2.5">
                <span class="text-sm font-medium text-white/75">phút</span>
              </div>
              <div class="flex items-center justify-end pr-2.5">
                <span class="text-sm font-medium text-white/75">giây</span>
              </div>
            </div>

            <!-- Grid 2 thanh cuộn -->
            <div class="grid h-full grid-cols-2 gap-1">
              <!-- Cột Phút (0..59) -->
              <div
                ref="minuteWheelRef"
                role="listbox"
                aria-label="Chọn số phút"
                class="h-full snap-y snap-mandatory overflow-y-auto pr-12 [scrollbar-width:none] [&::-webkit-scrollbar]:hidden"
                @scroll="onWheelScroll('minutes')"
              >
                <div class="h-[80px] shrink-0" />
                <button
                  v-for="m in PICKER_VALUES"
                  :key="`m-${m}`"
                  type="button"
                  role="option"
                  :aria-selected="pickerMinutes === m"
                  class="flex h-10 w-full shrink-0 snap-center cursor-pointer items-center justify-center text-xl tabular-nums transition"
                  :class="
                    pickerMinutes === m
                      ? 'font-black text-white'
                      : 'font-semibold text-white/35 hover:text-white/65'
                  "
                  @click="scrollWheelTo('minutes', m)"
                >
                  {{ m }}
                </button>
                <div class="h-[80px] shrink-0" />
              </div>

              <!-- Cột Giây (0..59) -->
              <div
                ref="secondWheelRef"
                role="listbox"
                aria-label="Chọn số giây"
                class="h-full snap-y snap-mandatory overflow-y-auto pr-12 [scrollbar-width:none] [&::-webkit-scrollbar]:hidden"
                @scroll="onWheelScroll('seconds')"
              >
                <div class="h-[80px] shrink-0" />
                <button
                  v-for="s in PICKER_VALUES"
                  :key="`s-${s}`"
                  type="button"
                  role="option"
                  :aria-selected="pickerSeconds === s"
                  class="flex h-10 w-full shrink-0 snap-center cursor-pointer items-center justify-center text-xl tabular-nums transition"
                  :class="
                    pickerSeconds === s
                      ? 'font-black text-white'
                      : 'font-semibold text-white/35 hover:text-white/65'
                  "
                  @click="scrollWheelTo('seconds', s)"
                >
                  {{ s }}
                </button>
                <div class="h-[80px] shrink-0" />
              </div>
            </div>
          </div>

          <button
            type="button"
            class="flex min-h-13 w-full cursor-pointer items-center justify-center rounded-full bg-[#c8f135] text-base font-extrabold text-[#0b0e11] shadow-[0_0_24px_rgba(200,241,53,0.32)] transition hover:brightness-105"
            @click="confirmCountdownPicker"
          >
            Xong
          </button>
        </div>
      </div>
    </div>
  </Teleport>
</template>
