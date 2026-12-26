<script setup lang="ts">
import {
  Bot,
  Calculator,
  ChevronRight,
  Dumbbell,
  Flame,
  Link2,
  MessageSquare,
  Music2,
  QrCode,
  ScanLine,
  Search,
  Timer,
} from 'lucide-vue-next'
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import { playRestTimerBeep, unlockAudioContext } from '@/platform/audio'
import {
  disconnectStravaApi,
  exchangeStravaCodeApi,
  getStravaAuthorizeUrlApi,
  getStravaStatusApi,
  type StravaStatusDto,
} from '@/services/memberPwaApi'
import {
  addMyBodyMeasurementApi,
  getMyMemberProfileApi,
  type MemberProfileDto,
} from '@/services/profileApi'
import { TOAST_KINDS, useAppStore } from '@/stores/app'
import { useAuthStore } from '@/stores/auth'
import MemberBottomSheet from './components/MemberBottomSheet.vue'
import MemberNotificationButton from './components/MemberNotificationButton.vue'
import MuscleFigureSvg from './components/MuscleFigureSvg.vue'
import { useMemberWeeklyWorkout } from './useMemberWeeklyWorkout'

const route = useRoute()
const router = useRouter()
const appStore = useAppStore()
const authStore = useAuthStore()
const { catalog, loadWeeklyBundle } = useMemberWeeklyWorkout()

const searchQuery = ref('')
const activeToolSheet = ref<
  null | 'stretch' | 'timer' | 'tempo' | 'calo' | '1rm' | 'tdee' | 'strava'
>(null)

// Stretch state
const stretchZone = ref<'Shoulders' | 'LowerBack' | 'Legs'>('Shoulders')

// Real-clock Timer / Tabata state (no vibration reliance)
const timerMode = ref<'stopwatch' | 'tabata'>('tabata')
const timerRunning = ref(false)
const timerFlash = ref(false)
const timerDisplaySec = ref(20)
const tabataPhase = ref<'work' | 'rest'>('work')
const tabataRound = ref(1)
let timerAnchorMs = 0
let timerTicker: ReturnType<typeof setInterval> | null = null

// Tempo 3-1-1 state
const tempoRunning = ref(false)
const tempoEccentric = ref(3)
const tempoPause = ref(1)
const tempoConcentric = ref(1)
const tempoPhaseText = ref('Sẵn sàng nhịp 3 - 1 - 1')
const tempoBeatCount = ref(0)
let tempoTicker: ReturnType<typeof setInterval> | null = null

// Calorie <-> minutes converter
const converterWeightKg = ref('68')
const converterMets = ref('6')
const converterMinutes = ref('45')

// 1RM calculator
const rmWeightInput = ref('60')
const rmRepsInput = ref('8')

// TDEE / BMI state
const memberProfile = ref<MemberProfileDto | null>(null)
const tdeeHeightCm = ref('170')
const tdeeWeightKg = ref('68')
const tdeeAge = ref('24')
const tdeeGender = ref<'Male' | 'Female'>('Male')
const tdeePal = ref('1.55')
const savingMeasurement = ref(false)

// Strava Web OAuth state (Bỏ hoàn toàn Apple Health)
const stravaStatus = ref<StravaStatusDto | null>(null)
const stravaLoading = ref(false)

const totalExercisesLabel = computed(() => {
  const count = catalog.value.length > 0 ? catalog.value.length : 35
  return new Intl.NumberFormat('vi-VN').format(count)
})

const estimatedBurnedKcal = computed(() => {
  const w = Math.max(30, Number.parseFloat(converterWeightKg.value) || 68)
  const met = Math.max(1, Number.parseFloat(converterMets.value) || 6)
  const mins = Math.max(1, Number.parseFloat(converterMinutes.value) || 45)
  return Math.round((met * 3.5 * w * mins) / 200)
})

const oneRmKg = computed(() => {
  const w = Math.max(1, Number.parseFloat(rmWeightInput.value) || 60)
  const r = Math.min(20, Math.max(1, Number.parseInt(rmRepsInput.value, 10) || 8))
  if (r === 1) return w
  return Math.round(w * (1 + r / 30) * 10) / 10
})

const computedBmiAndTdee = computed(() => {
  const h = Math.max(100, Number.parseFloat(tdeeHeightCm.value) || 170)
  const w = Math.max(25, Number.parseFloat(tdeeWeightKg.value) || 68)
  const age = Math.max(10, Number.parseInt(tdeeAge.value, 10) || 24)
  const pal = Number.parseFloat(tdeePal.value) || 1.55
  const bmi = Math.round((w / ((h / 100) * (h / 100))) * 10) / 10
  const under18 = Boolean(memberProfile.value?.isUnder18) || age < 18
  if (under18) {
    return { bmi, ree: null, tdee: null, under18: true }
  }
  const genderOffset = tdeeGender.value === 'Male' ? 5 : -161
  const ree = Math.round(10 * w + 6.25 * h - 5 * age + genderOffset)
  const tdee = Math.round(ree * pal)
  return { bmi, ree, tdee, under18: false }
})

function submitLibrarySearch(): void {
  const q = searchQuery.value.trim()
  void router.push(q ? `/member/exercises?q=${encodeURIComponent(q)}` : '/member/exercises')
}

function stopTimers(): void {
  if (timerTicker) {
    clearInterval(timerTicker)
    timerTicker = null
  }
  timerRunning.value = false
  if (tempoTicker) {
    clearInterval(tempoTicker)
    tempoTicker = null
  }
  tempoRunning.value = false
}

async function toggleToolTimer(): Promise<void> {
  if (timerRunning.value) {
    stopTimers()
    return
  }
  await unlockAudioContext()
  timerFlash.value = false
  timerRunning.value = true

  if (timerMode.value === 'stopwatch') {
    timerAnchorMs = Date.now()
    timerDisplaySec.value = 0
    timerTicker = setInterval(() => {
      timerDisplaySec.value = Math.floor((Date.now() - timerAnchorMs) / 1000)
    }, 250)
    return
  }

  tabataPhase.value = 'work'
  tabataRound.value = 1
  timerAnchorMs = Date.now() + 20_000
  timerDisplaySec.value = 20

  timerTicker = setInterval(() => {
    const remain = Math.max(0, Math.ceil((timerAnchorMs - Date.now()) / 1000))
    timerDisplaySec.value = remain
    if (remain === 0) {
      timerFlash.value = true
      void playRestTimerBeep({ frequencyHz: 940, durationMs: 180, count: 2, volume: 0.3 })
      setTimeout(() => {
        timerFlash.value = false
      }, 600)

      if (tabataPhase.value === 'work') {
        tabataPhase.value = 'rest'
        timerAnchorMs = Date.now() + 10_000
      } else if (tabataRound.value < 8) {
        tabataRound.value += 1
        tabataPhase.value = 'work'
        timerAnchorMs = Date.now() + 20_000
      } else {
        stopTimers()
      }
    }
  }, 200)
}

async function toggleTempoMetronome(): Promise<void> {
  if (tempoRunning.value) {
    stopTimers()
    tempoPhaseText.value = 'Đã dừng nhịp tempo'
    return
  }
  await unlockAudioContext()
  tempoRunning.value = true
  const e = Math.max(1, tempoEccentric.value)
  const p = Math.max(0, tempoPause.value)
  const c = Math.max(1, tempoConcentric.value)
  const cycle = e + p + c
  let step = 0

  const tick = () => {
    const pos = step % cycle
    tempoBeatCount.value = pos + 1
    if (pos === 0) {
      tempoPhaseText.value = `Hạ tạ chậm (${e}s)`
      void playRestTimerBeep({ frequencyHz: 520, durationMs: 90, count: 1, volume: 0.25 })
    } else if (pos < e) {
      tempoPhaseText.value = `Hạ tạ chậm (${pos + 1}/${e})`
      void playRestTimerBeep({ frequencyHz: 440, durationMs: 70, count: 1, volume: 0.18 })
    } else if (pos < e + p) {
      tempoPhaseText.value = `Giữ cuối biên độ (${p}s)`
      void playRestTimerBeep({ frequencyHz: 660, durationMs: 90, count: 1, volume: 0.24 })
    } else {
      tempoPhaseText.value = `Đẩy / Kéo phát lực (${c}s)!`
      void playRestTimerBeep({ frequencyHz: 988, durationMs: 130, count: 1, volume: 0.32 })
    }
    step += 1
  }

  tick()
  tempoTicker = setInterval(tick, 1000)
}

async function saveTdeeMeasurement(): Promise<void> {
  const heightCm = Number.parseFloat(tdeeHeightCm.value)
  const weightKg = Number.parseFloat(tdeeWeightKg.value)
  if (!Number.isFinite(heightCm) || !Number.isFinite(weightKg)) return

  savingMeasurement.value = true
  try {
    await addMyBodyMeasurementApi({ heightCm, weightKg })
    appStore.pushToast({
      kind: TOAST_KINDS.Success,
      message: 'Đã lưu snapshot chỉ số cơ thể mới vào hồ sơ.',
    })
  } catch {
    appStore.pushToast({
      kind: TOAST_KINDS.Warning,
      message: 'Không thể lưu lên máy chủ lúc này. Kết quả tính nhanh vẫn hiển thị bên trên.',
    })
  } finally {
    savingMeasurement.value = false
  }
}

async function startStravaWebOAuth(): Promise<void> {
  stravaLoading.value = true
  try {
    const redirectUri = `${window.location.origin}/member/tools`
    const res = await getStravaAuthorizeUrlApi(redirectUri)
    window.location.href = res.authorizeUrl
  } catch {
    appStore.pushToast({
      kind: TOAST_KINDS.Error,
      message: 'Không thể khởi tạo phiên OAuth Strava. Vui lòng kiểm tra kết nối mạng.',
    })
  } finally {
    stravaLoading.value = false
  }
}

async function handleDisconnectStrava(): Promise<void> {
  stravaLoading.value = true
  try {
    stravaStatus.value = await disconnectStravaApi()
    appStore.pushToast({
      kind: TOAST_KINDS.Info,
      message: 'Đã ngắt kết nối tài khoản Strava.',
    })
  } finally {
    stravaLoading.value = false
  }
}

onMounted(async () => {
  if (authStore.user?.id) {
    void loadWeeklyBundle(authStore.user.id)
  }

  getMyMemberProfileApi()
    .then((p) => {
      memberProfile.value = p
      if (p.heightCm) tdeeHeightCm.value = String(p.heightCm)
      if (p.weightKg) tdeeWeightKg.value = String(p.weightKg)
      if (p.ageYears) tdeeAge.value = String(p.ageYears)
      if (p.gender === 'Female') tdeeGender.value = 'Female'
    })
    .catch(() => null)

  // Xử lý callback OAuth Strava trên Web (?strava_code=... hoặc ?code=...)
  const oauthCode =
    (typeof route.query.strava_code === 'string' && route.query.strava_code) ||
    (typeof route.query.code === 'string' && route.query.code) ||
    ''
  const oauthState = typeof route.query.state === 'string' ? route.query.state : null

  if (oauthCode) {
    stravaLoading.value = true
    try {
      stravaStatus.value = await exchangeStravaCodeApi(
        oauthCode,
        oauthState,
        `${window.location.origin}/member/tools`,
      )
      appStore.pushToast({
        kind: TOAST_KINDS.Success,
        title: 'Đã kết nối Strava',
        message: 'Liên kết Strava qua Web OAuth đã hoàn tất.',
      })
      await router.replace({ path: '/member/tools', query: {} })
    } catch {
      appStore.pushToast({
        kind: TOAST_KINDS.Error,
        message: 'Không thể xác thực mã trả về từ Strava OAuth.',
      })
    } finally {
      stravaLoading.value = false
    }
  } else {
    getStravaStatusApi()
      .then((s) => {
        stravaStatus.value = s
      })
      .catch(() => null)
  }
})

onBeforeUnmount(() => {
  stopTimers()
})
</script>

<template>
  <div class="space-y-5">
    <!-- Top Header (Image #4) -->
    <div class="flex items-start justify-between gap-3 pt-1">
      <div>
        <h1 class="text-3xl font-extrabold tracking-tight text-white">Công cụ</h1>
        <p class="mt-1 text-sm text-white/60">Thư viện bài tập, giãn cơ và công cụ tính nhanh</p>
      </div>

      <div class="flex shrink-0 items-center gap-2">
        <MemberNotificationButton />
      </div>
    </div>

    <!-- Thanh tìm kiếm bài tập (>= 16px để iOS không tự zoom — Image #4) -->
    <form
      class="flex min-h-14 items-center gap-3 rounded-full border border-white/10 bg-[#14181e] px-4 transition focus-within:border-[#c8f135]/60"
      @submit.prevent="submitLibrarySearch"
    >
      <Search class="h-5 w-5 shrink-0 text-white/50" />
      <input
        v-model="searchQuery"
        type="search"
        placeholder="Tìm bài tập, nhóm cơ..."
        class="min-w-0 flex-1 bg-transparent text-base text-white placeholder:text-white/45 focus:outline-none"
      />
      <button
        type="submit"
        class="flex h-10 w-10 shrink-0 cursor-pointer items-center justify-center rounded-full text-white/60 hover:text-white"
        aria-label="Mở thư viện bài tập"
      >
        <ChevronRight class="h-5 w-5" />
      </button>
    </form>

    <!-- Thẻ Thư viện bài tập (Image #4) -->
    <RouterLink
      to="/member/exercises"
      class="flex items-center justify-between gap-4 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-5 transition hover:border-[#c8f135]/40"
    >
      <div class="min-w-0 flex-1">
        <p class="text-xs font-bold tracking-[0.14em] text-white/55 uppercase">
          {{ totalExercisesLabel }} BÀI
        </p>
        <h2 class="mt-1 text-xl font-extrabold text-white">Thư viện bài tập</h2>
        <p class="mt-1 text-xs leading-relaxed text-white/55">
          Lọc theo nhóm cơ, dụng cụ, độ khó
        </p>
      </div>

      <div class="flex shrink-0 items-center gap-2">
        <div class="flex -space-x-3">
          <div class="h-20 w-14 overflow-hidden rounded-2xl border border-white/12 shadow-md">
            <MuscleFigureSvg muscle="Legs" />
          </div>
          <div class="h-20 w-14 overflow-hidden rounded-2xl border border-white/12 shadow-md">
            <MuscleFigureSvg muscle="Core" />
          </div>
          <div class="h-20 w-14 overflow-hidden rounded-2xl border border-white/12 shadow-md">
            <MuscleFigureSvg muscle="Chest" />
          </div>
        </div>
        <ChevronRight class="h-5 w-5 text-white/45" />
      </div>
    </RouterLink>

    <!-- Bento Grid: Giãn cơ (trái cao 2 hàng) + Timer & Đếm tempo (phải — Image #4) -->
    <div class="grid grid-cols-2 gap-3">
      <button
        type="button"
        class="row-span-2 flex cursor-pointer flex-col justify-between rounded-[1.8rem] border border-white/8 bg-[#14181e] p-4 text-left transition hover:border-[#c8f135]/40"
        @click="activeToolSheet = 'stretch'"
      >
        <div class="mx-auto h-40 w-32">
          <MuscleFigureSvg muscle="Shoulders" view="back" />
        </div>
        <div class="mt-3 flex items-end justify-between gap-2">
          <div>
            <h3 class="text-lg font-extrabold text-white">Giãn cơ</h3>
            <p class="mt-0.5 text-xs leading-relaxed text-white/55">
              Chọn chỗ mỏi, nhận bài 5–10 phút
            </p>
          </div>
          <ChevronRight class="h-5 w-5 shrink-0 text-white/45" />
        </div>
      </button>

      <button
        type="button"
        class="flex min-h-33 cursor-pointer flex-col justify-between rounded-[1.8rem] border border-white/8 bg-[#14181e] p-4 text-left transition hover:border-[#c8f135]/40"
        @click="activeToolSheet = 'timer'"
      >
        <div class="flex items-center justify-between">
          <Timer class="h-6 w-6 text-white/85" />
          <ChevronRight class="h-5 w-5 text-white/40" />
        </div>
        <div>
          <h3 class="text-lg font-extrabold text-white">Timer</h3>
          <p class="mt-0.5 text-xs text-white/55">Bấm giờ · Interval · Tabata</p>
        </div>
      </button>

      <button
        type="button"
        class="flex min-h-33 cursor-pointer flex-col justify-between rounded-[1.8rem] border border-white/8 bg-[#14181e] p-4 text-left transition hover:border-[#c8f135]/40"
        @click="activeToolSheet = 'tempo'"
      >
        <div class="flex items-center justify-between">
          <Music2 class="h-6 w-6 text-white/85" />
          <ChevronRight class="h-5 w-5 text-white/40" />
        </div>
        <div>
          <h3 class="text-lg font-extrabold text-white">Đếm tempo</h3>
          <p class="mt-0.5 text-xs text-white/55">Nhịp 3-1-1 có tiếng</p>
        </div>
      </button>
    </div>

    <!-- Hàng 3 công cụ tính nhanh: Đổi calo · 1RM · TDEE/BMI (Image #4) -->
    <div class="grid grid-cols-3 gap-2.5">
      <button
        type="button"
        class="flex min-h-29 cursor-pointer flex-col justify-between rounded-[1.6rem] border border-white/8 bg-[#14181e] p-3.5 text-left transition hover:border-[#c8f135]/40"
        @click="activeToolSheet = 'calo'"
      >
        <div class="flex items-center justify-between">
          <Flame class="h-5 w-5 text-white/85" />
          <ChevronRight class="h-4 w-4 text-white/40" />
        </div>
        <div>
          <p class="text-sm font-extrabold text-white">Đổi calo</p>
          <p class="mt-0.5 text-[11px] text-white/55">kcal ↔ phút tập</p>
        </div>
      </button>

      <button
        type="button"
        class="flex min-h-29 cursor-pointer flex-col justify-between rounded-[1.6rem] border border-white/8 bg-[#14181e] p-3.5 text-left transition hover:border-[#c8f135]/40"
        @click="activeToolSheet = '1rm'"
      >
        <div class="flex items-center justify-between">
          <Dumbbell class="h-5 w-5 text-white/85" />
          <ChevronRight class="h-4 w-4 text-white/40" />
        </div>
        <div>
          <p class="text-sm font-extrabold text-white">1RM</p>
          <p class="mt-0.5 text-[11px] text-white/55">Mức tạ tối đa</p>
        </div>
      </button>

      <button
        type="button"
        class="flex min-h-29 cursor-pointer flex-col justify-between rounded-[1.6rem] border border-white/8 bg-[#14181e] p-3.5 text-left transition hover:border-[#c8f135]/40"
        @click="activeToolSheet = 'tdee'"
      >
        <div class="flex items-center justify-between">
          <Calculator class="h-5 w-5 text-white/85" />
          <ChevronRight class="h-4 w-4 text-white/40" />
        </div>
        <div>
          <p class="text-sm font-extrabold text-white">TDEE · BMI</p>
          <p class="mt-0.5 text-[11px] text-white/55">Calo mỗi ngày</p>
        </div>
      </button>
    </div>

    <!-- Tiện ích tại Phòng tập Smart Fitness (QR Check-in, Quét QR máy, Trợ lý AI, Chat PT) -->
    <div class="grid grid-cols-2 gap-2.5">
      <RouterLink
        to="/member/check-in"
        class="flex min-h-20 items-center gap-3 rounded-[1.5rem] border border-white/8 bg-[#14181e] p-3.5 transition hover:border-[#c8f135]/40"
      >
        <div class="flex h-11 w-11 shrink-0 items-center justify-center rounded-2xl bg-[#c8f135]/14 text-[#c8f135]">
          <QrCode class="h-5 w-5" />
        </div>
        <div class="min-w-0">
          <p class="truncate text-sm font-bold text-white">QR Check-in</p>
          <p class="truncate text-xs text-white/55">Mã vào cửa 45 giây</p>
        </div>
      </RouterLink>

      <RouterLink
        to="/equipment/scan"
        class="flex min-h-20 items-center gap-3 rounded-[1.5rem] border border-white/8 bg-[#14181e] p-3.5 transition hover:border-[#c8f135]/40"
      >
        <div class="flex h-11 w-11 shrink-0 items-center justify-center rounded-2xl bg-[#2bc4ff]/14 text-[#2bc4ff]">
          <ScanLine class="h-5 w-5" />
        </div>
        <div class="min-w-0">
          <p class="truncate text-sm font-bold text-white">Quét QR máy</p>
          <p class="truncate text-xs text-white/55">Hướng dẫn & chấn thương</p>
        </div>
      </RouterLink>

      <RouterLink
        to="/member/ai-nutrition"
        class="flex min-h-20 items-center gap-3 rounded-[1.5rem] border border-white/8 bg-[#14181e] p-3.5 transition hover:border-[#c8f135]/40"
      >
        <div class="flex h-11 w-11 shrink-0 items-center justify-center rounded-2xl bg-purple-400/15 text-purple-300">
          <Bot class="h-5 w-5" />
        </div>
        <div class="min-w-0">
          <p class="truncate text-sm font-bold text-white">Trợ lý AI</p>
          <p class="truncate text-xs text-white/55">Hỏi đáp RAG & lộ trình</p>
        </div>
      </RouterLink>

      <RouterLink
        to="/member/chat"
        class="flex min-h-20 items-center gap-3 rounded-[1.5rem] border border-white/8 bg-[#14181e] p-3.5 transition hover:border-[#c8f135]/40"
      >
        <div class="flex h-11 w-11 shrink-0 items-center justify-center rounded-2xl bg-emerald-400/15 text-emerald-300">
          <MessageSquare class="h-5 w-5" />
        </div>
        <div class="min-w-0">
          <p class="truncate text-sm font-bold text-white">Chat với PT</p>
          <p class="truncate text-xs text-white/55">Trao đổi trực tiếp 1-1</p>
        </div>
      </RouterLink>
    </div>

    <!-- Kết nối Strava qua Web OAuth (ĐÃ BỎ Apple Health theo đúng yêu cầu!) -->
    <button
      type="button"
      class="flex min-h-18 w-full cursor-pointer items-center justify-between gap-3 rounded-[1.6rem] border border-white/8 bg-[#14181e] px-4 py-3.5 text-left transition hover:border-[#fc4c02]/50"
      @click="activeToolSheet = 'strava'"
    >
      <div class="flex items-center gap-3.5">
        <Link2 class="h-5 w-5 shrink-0 text-white/75" />
        <div>
          <p class="text-sm font-extrabold text-white">Strava</p>
          <p class="text-xs text-white/55">
            {{
              stravaStatus?.connected
                ? `Đã liên kết Web OAuth (${stravaStatus.athleteName ?? 'Athlete'})`
                : 'Kết nối hoạt động ngoài trời qua Web OAuth'
            }}
          </p>
        </div>
      </div>

      <span
        class="rounded-full px-3.5 py-1.5 text-xs font-bold"
        :class="
          stravaStatus?.connected
            ? 'bg-[#c8f135]/18 text-[#c8f135]'
            : 'bg-white/[0.08] text-white/70'
        "
      >
        {{ stravaStatus?.connected ? 'Đã bật' : 'Chưa bật' }}
      </span>
    </button>

    <!-- Sheet 1: Giãn cơ -->
    <MemberBottomSheet
      :open="activeToolSheet === 'stretch'"
      title="Giãn cơ phục hồi"
      subtitle="Chọn vùng mỏi để nhận chuỗi giãn 5–10 phút"
      @close="activeToolSheet = null"
    >
      <div class="space-y-4 pb-2">
        <div class="grid grid-cols-3 gap-2">
          <button
            v-for="z in (['Shoulders', 'LowerBack', 'Legs'] as const)"
            :key="z"
            type="button"
            class="min-h-12 cursor-pointer rounded-2xl border px-3 text-xs font-bold"
            :class="
              stretchZone === z
                ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                : 'border-white/12 bg-white/[0.04] text-white/80'
            "
            @click="stretchZone = z"
          >
            {{ z === 'Shoulders' ? 'Vai & Lưng trên' : z === 'LowerBack' ? 'Thắt lưng' : 'Chân & Hông' }}
          </button>
        </div>
        <div class="mx-auto h-36 w-32">
          <MuscleFigureSvg :muscle="stretchZone" view="back" />
        </div>
        <p class="rounded-2xl bg-white/[0.04] p-4 text-sm leading-relaxed text-white/80">
          {{
            stretchZone === 'Shoulders'
              ? '1. Xoay khớp vai 60s · 2. Mở ngực khung cửa 60s · 3. Kéo giãn cầu vai 45s mỗi bên · 4. Hít sâu thả lỏng bả vai 60s.'
              : stretchZone === 'LowerBack'
                ? '1. Tư thế Cat-Cow 60s · 2. Tư thế Child’s Pose 90s · 3. Xoay lưng dưới nằm ngửa 45s mỗi bên.'
                : '1. Giãn gập hông 60s mỗi bên · 2. Giãn cơ đùi sau 60s · 3. Giãn bắp chân tỳ tường 45s mỗi bên.'
          }}
        </p>
      </div>
    </MemberBottomSheet>

    <!-- Sheet 2: Timer / Tabata mốc thời gian thực -->
    <MemberBottomSheet
      :open="activeToolSheet === 'timer'"
      title="Timer · Interval · Tabata"
      subtitle="Tính theo mốc thời gian thực — báo bằng âm thanh và đổi màu"
      @close="
        stopTimers();
        activeToolSheet = null
      "
    >
      <div class="space-y-4 pb-2">
        <div class="grid grid-cols-2 gap-2">
          <button
            type="button"
            class="min-h-12 cursor-pointer rounded-2xl border text-xs font-bold"
            :class="
              timerMode === 'tabata'
                ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                : 'border-white/12 bg-white/[0.04] text-white'
            "
            @click="
              stopTimers();
              timerMode = 'tabata';
              timerDisplaySec = 20
            "
          >
            Tabata (20s Tập / 10s Nghỉ × 8)
          </button>
          <button
            type="button"
            class="min-h-12 cursor-pointer rounded-2xl border text-xs font-bold"
            :class="
              timerMode === 'stopwatch'
                ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                : 'border-white/12 bg-white/[0.04] text-white'
            "
            @click="
              stopTimers();
              timerMode = 'stopwatch';
              timerDisplaySec = 0
            "
          >
            Bấm giờ xuôi
          </button>
        </div>

        <div
          class="rounded-3xl border p-6 text-center transition-colors"
          :class="
            timerFlash
              ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
              : tabataPhase === 'rest' && timerMode === 'tabata' && timerRunning
                ? 'border-[#2bc4ff]/50 bg-[#0f222d] text-white'
                : 'border-white/10 bg-white/[0.04] text-white'
          "
        >
          <p v-if="timerMode === 'tabata'" class="text-xs font-bold tracking-wider uppercase opacity-75">
            Hiệp {{ tabataRound }}/8 · {{ tabataPhase === 'work' ? 'PHÁT LỰC' : 'NGHỈ' }}
          </p>
          <p class="mt-1 text-5xl font-black tabular-nums">
            {{ String(Math.floor(timerDisplaySec / 60)).padStart(2, '0') }}:{{
              String(timerDisplaySec % 60).padStart(2, '0')
            }}
          </p>
        </div>

        <button
          type="button"
          class="flex min-h-13 w-full cursor-pointer items-center justify-center rounded-full bg-[#c8f135] text-base font-extrabold text-[#0b0e11]"
          @click="toggleToolTimer"
        >
          {{ timerRunning ? 'Dừng đồng hồ' : 'Bắt đầu' }}
        </button>
      </div>
    </MemberBottomSheet>

    <!-- Sheet 3: Đếm Tempo 3-1-1 -->
    <MemberBottomSheet
      :open="activeToolSheet === 'tempo'"
      title="Đếm tempo có tiếng"
      subtitle="Kiểm soát thời gian cơ chịu áp lực (Time Under Tension)"
      @close="
        stopTimers();
        activeToolSheet = null
      "
    >
      <div class="space-y-4 pb-2">
        <div class="grid grid-cols-3 gap-2.5">
          <label class="block">
            <span class="mb-1 block text-xs text-white/60">Hạ tạ (s)</span>
            <input
              v-model.number="tempoEccentric"
              type="number"
              min="1"
              max="8"
              class="min-h-12 w-full rounded-2xl border border-white/12 bg-[#11151c] px-3 text-center text-base font-bold text-white"
            />
          </label>
          <label class="block">
            <span class="mb-1 block text-xs text-white/60">Giữ đáy (s)</span>
            <input
              v-model.number="tempoPause"
              type="number"
              min="0"
              max="5"
              class="min-h-12 w-full rounded-2xl border border-white/12 bg-[#11151c] px-3 text-center text-base font-bold text-white"
            />
          </label>
          <label class="block">
            <span class="mb-1 block text-xs text-white/60">Phát lực (s)</span>
            <input
              v-model.number="tempoConcentric"
              type="number"
              min="1"
              max="5"
              class="min-h-12 w-full rounded-2xl border border-white/12 bg-[#11151c] px-3 text-center text-base font-bold text-white"
            />
          </label>
        </div>

        <div class="rounded-3xl border border-white/10 bg-white/[0.04] p-5 text-center">
          <p class="text-sm font-bold text-[#c8f135]">{{ tempoPhaseText }}</p>
          <p class="mt-1 text-3xl font-black text-white tabular-nums">Nhịp {{ tempoBeatCount }}</p>
        </div>

        <button
          type="button"
          class="flex min-h-13 w-full cursor-pointer items-center justify-center rounded-full bg-[#c8f135] text-base font-extrabold text-[#0b0e11]"
          @click="toggleTempoMetronome"
        >
          {{ tempoRunning ? 'Dừng nhịp Tempo' : 'Bắt đầu phát tiếng nhịp' }}
        </button>
      </div>
    </MemberBottomSheet>

    <!-- Sheet 4: Đổi Calo <-> Phút tập -->
    <MemberBottomSheet
      :open="activeToolSheet === 'calo'"
      title="Đổi calo ↔ phút tập"
      subtitle="Ước tính năng lượng tiêu hao theo hệ số METs"
      @close="activeToolSheet = null"
    >
      <div class="space-y-3.5 pb-2">
        <div class="grid grid-cols-2 gap-3">
          <label class="block">
            <span class="mb-1 block text-xs text-white/60">Cân nặng (kg)</span>
            <input
              v-model="converterWeightKg"
              type="number"
              inputmode="decimal"
              class="min-h-12 w-full rounded-2xl border border-white/12 bg-[#11151c] px-3.5 text-base font-bold text-white"
            />
          </label>
          <label class="block">
            <span class="mb-1 block text-xs text-white/60">Thời lượng (phút)</span>
            <input
              v-model="converterMinutes"
              type="number"
              inputmode="numeric"
              class="min-h-12 w-full rounded-2xl border border-white/12 bg-[#11151c] px-3.5 text-base font-bold text-white"
            />
          </label>
        </div>
        <label class="block">
          <span class="mb-1 block text-xs text-white/60">Hình thức vận động</span>
          <select
            v-model="converterMets"
            class="min-h-12 w-full rounded-2xl border border-white/12 bg-[#11151c] px-3.5 text-base font-semibold text-white"
          >
            <option value="5">Tập tạ vừa phải (MET 5.0)</option>
            <option value="6">Tập tạ cường độ cao / Compound (MET 6.0)</option>
            <option value="8">HIIT / Circuit / Chạy bộ 8 km/h (MET 8.0)</option>
            <option value="3.5">Đi bộ nhanh / Giãn cơ phục hồi (MET 3.5)</option>
          </select>
        </label>
        <div class="rounded-3xl border border-[#c8f135]/30 bg-[#c8f135]/10 p-4 text-center">
          <p class="text-xs font-semibold text-white/65">Năng lượng tiêu hao ước tính</p>
          <p class="mt-1 text-3xl font-black text-[#c8f135] tabular-nums">
            ~{{ estimatedBurnedKcal }} kcal
          </p>
        </div>
      </div>
    </MemberBottomSheet>

    <!-- Sheet 5: 1RM Calculator -->
    <MemberBottomSheet
      :open="activeToolSheet === '1rm'"
      title="Tính 1RM (Mức tạ tối đa)"
      subtitle="Công thức Epley cho số lần lặp từ 1–15 reps"
      @close="activeToolSheet = null"
    >
      <div class="space-y-4 pb-2">
        <div class="grid grid-cols-2 gap-3">
          <label class="block">
            <span class="mb-1 block text-xs text-white/60">Mức tạ nâng được (kg)</span>
            <input
              v-model="rmWeightInput"
              type="number"
              inputmode="decimal"
              class="min-h-12 w-full rounded-2xl border border-white/12 bg-[#11151c] px-3.5 text-base font-bold text-white"
            />
          </label>
          <label class="block">
            <span class="mb-1 block text-xs text-white/60">Số lần lặp tối đa (Reps)</span>
            <input
              v-model="rmRepsInput"
              type="number"
              inputmode="numeric"
              min="1"
              max="20"
              class="min-h-12 w-full rounded-2xl border border-white/12 bg-[#11151c] px-3.5 text-base font-bold text-white"
            />
          </label>
        </div>
        <div class="rounded-3xl border border-[#c8f135]/30 bg-[#c8f135]/10 p-4 text-center">
          <p class="text-xs text-white/65">1RM ước tính</p>
          <p class="mt-1 text-4xl font-black text-[#c8f135] tabular-nums">{{ oneRmKg }} kg</p>
        </div>
        <div class="grid grid-cols-3 gap-2 text-center text-xs">
          <div
            v-for="pct in [90, 80, 70]"
            :key="pct"
            class="rounded-2xl border border-white/10 bg-white/[0.04] p-2.5"
          >
            <p class="text-white/55">{{ pct }}% 1RM</p>
            <p class="mt-0.5 text-sm font-extrabold text-white tabular-nums">
              {{ Math.round(oneRmKg * (pct / 100) * 10) / 10 }} kg
            </p>
          </div>
        </div>
      </div>
    </MemberBottomSheet>

    <!-- Sheet 6: TDEE · BMI -->
    <MemberBottomSheet
      :open="activeToolSheet === 'tdee'"
      title="Tính TDEE · BMI"
      subtitle="Theo chuẩn Mifflin-St Jeor & FAO/WHO/UNU 2004"
      @close="activeToolSheet = null"
    >
      <div class="space-y-3.5 pb-2">
        <div class="grid grid-cols-3 gap-2.5">
          <label class="block">
            <span class="mb-1 block text-xs text-white/60">Cao (cm)</span>
            <input
              v-model="tdeeHeightCm"
              type="number"
              inputmode="decimal"
              class="min-h-12 w-full rounded-2xl border border-white/12 bg-[#11151c] px-3 text-base font-bold text-white"
            />
          </label>
          <label class="block">
            <span class="mb-1 block text-xs text-white/60">Nặng (kg)</span>
            <input
              v-model="tdeeWeightKg"
              type="number"
              inputmode="decimal"
              class="min-h-12 w-full rounded-2xl border border-white/12 bg-[#11151c] px-3 text-base font-bold text-white"
            />
          </label>
          <label class="block">
            <span class="mb-1 block text-xs text-white/60">Tuổi</span>
            <input
              v-model="tdeeAge"
              type="number"
              inputmode="numeric"
              class="min-h-12 w-full rounded-2xl border border-white/12 bg-[#11151c] px-3 text-base font-bold text-white"
            />
          </label>
        </div>

        <div class="grid grid-cols-2 gap-2.5">
          <select
            v-model="tdeeGender"
            class="min-h-12 rounded-2xl border border-white/12 bg-[#11151c] px-3 text-base font-semibold text-white"
          >
            <option value="Male">Nam</option>
            <option value="Female">Nữ</option>
          </select>
          <select
            v-model="tdeePal"
            class="min-h-12 rounded-2xl border border-white/12 bg-[#11151c] px-3 text-base font-semibold text-white"
          >
            <option value="1.55">Vận động nhẹ (1,55)</option>
            <option value="1.80">Tập 3-5 buổi/tuần (1,80)</option>
            <option value="2.10">Tập nặng hằng ngày (2,10)</option>
          </select>
        </div>

        <div class="grid grid-cols-2 gap-3">
          <div class="rounded-2xl border border-white/10 bg-white/[0.04] p-3.5 text-center">
            <p class="text-xs text-white/55">BMI</p>
            <p class="mt-1 text-2xl font-black text-white tabular-nums">
              {{ computedBmiAndTdee.bmi }}
            </p>
          </div>
          <div class="rounded-2xl border border-[#c8f135]/30 bg-[#c8f135]/10 p-3.5 text-center">
            <p class="text-xs text-white/65">TDEE mỗi ngày</p>
            <p class="mt-1 text-2xl font-black text-[#c8f135] tabular-nums">
              {{
                computedBmiAndTdee.under18
                  ? 'Ẩn (<18 tuổi)'
                  : `${computedBmiAndTdee.tdee} kcal`
              }}
            </p>
          </div>
        </div>

        <button
          type="button"
          class="flex min-h-12 w-full cursor-pointer items-center justify-center rounded-full bg-[#c8f135] text-sm font-extrabold text-[#0b0e11]"
          :disabled="savingMeasurement"
          @click="saveTdeeMeasurement"
        >
          {{ savingMeasurement ? 'Đang lưu...' : 'Lưu chỉ số chiều cao & cân nặng vào Hồ sơ' }}
        </button>
      </div>
    </MemberBottomSheet>

    <!-- Sheet 7: Kết nối Strava qua Web OAuth (Bỏ Apple Health) -->
    <MemberBottomSheet
      :open="activeToolSheet === 'strava'"
      title="Kết nối Strava (Web OAuth)"
      subtitle="Đồng bộ hoạt động chạy bộ, đạp xe qua API Web OAuth 2.0 chuẩn của Strava"
      @close="activeToolSheet = null"
    >
      <div class="space-y-4 pb-2">
        <div class="rounded-2xl border border-white/10 bg-white/[0.04] p-4 text-sm text-white/80">
          <p v-if="stravaStatus?.connected" class="font-semibold text-[#c8f135]">
            Tài khoản Strava đã kết nối: {{ stravaStatus.athleteName ?? stravaStatus.athleteId }}
          </p>
          <p v-else class="leading-relaxed">
            Ứng dụng là PWA chạy đa nền tảng trên trình duyệt nên kết nối trực tiếp với
            <strong>Strava Web OAuth</strong> (không phụ thuộc Apple Health cục bộ).
          </p>
        </div>

        <button
          v-if="!stravaStatus?.connected"
          type="button"
          class="flex min-h-13 w-full cursor-pointer items-center justify-center rounded-full bg-[#fc4c02] px-5 text-base font-extrabold text-white transition hover:brightness-110"
          :disabled="stravaLoading"
          @click="startStravaWebOAuth"
        >
          {{ stravaLoading ? 'Đang chuyển hướng OAuth...' : 'Kết nối với Strava (Web OAuth)' }}
        </button>

        <button
          v-else
          type="button"
          class="flex min-h-12 w-full cursor-pointer items-center justify-center rounded-full border border-red-400/40 bg-red-500/15 px-5 text-sm font-bold text-red-300"
          :disabled="stravaLoading"
          @click="handleDisconnectStrava"
        >
          Ngắt kết nối Strava
        </button>
      </div>
    </MemberBottomSheet>
  </div>
</template>
