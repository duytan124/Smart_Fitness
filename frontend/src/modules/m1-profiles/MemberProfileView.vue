<script setup lang="ts">
import {
  AlertTriangle,
  ArrowDownRight,
  ArrowUpRight,
  CheckCircle2,
  ChevronRight,
  CreditCard,
  Flame,
  Loader2,
  Minus,
  Plus,
  RefreshCw,
  RotateCcw,
  Ruler,
  Save,
  Scale,
  ShieldAlert,
  ShieldCheck,
  UserCircle2,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import MemberBottomSheet from '@/modules/member-pwa/components/MemberBottomSheet.vue'
import { formatCm, formatDateTimeVi, formatDateVi, formatKg } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  ACTIVITY_LEVELS,
  FITNESS_GOALS,
  FITNESS_GOAL_LABELS,
  GENDERS,
  GENDER_LABELS,
  INJURY_SEVERITIES,
  INJURY_SEVERITY_LABELS,
  addMyBodyMeasurementApi,
  addMyInjuryApi,
  getInjuryCatalogApi,
  getMyMemberProfileApi,
  listMyBodyMeasurementsApi,
  listMyInjuriesApi,
  updateMyInjuryApi,
  updateMyMemberProfileApi,
  type ActivityLevel,
  type BodyMeasurementDto,
  type FitnessGoal,
  type Gender,
  type InjuryCatalogItemDto,
  type InjurySeverity,
  type MemberInjuryDto,
  type MemberProfileDto,
} from '@/services/profileApi'
import { TOAST_KINDS, useAppStore } from '@/stores/app'

type ProfileTab = 'metrics' | 'injuries' | 'profile'

const ACTIVITY_OPTION_META: Record<
  ActivityLevel,
  { title: string; pal: string; hint: string }
> = {
  Sedentary: {
    title: 'Ít vận động',
    pal: 'PAL 1,55',
    hint: 'Ngồi nhiều, ít đi lại hoặc tập 1–2 buổi nhẹ/tuần',
  },
  Moderate: {
    title: 'Vận động vừa',
    pal: 'PAL 1,80',
    hint: 'Tập luyện đều đặn 3–5 buổi/tuần hoặc công việc năng động',
  },
  Active: {
    title: 'Vận động cao',
    pal: 'PAL 2,10',
    hint: 'Tập cường độ cao 6–7 buổi/tuần hoặc lao động thể lực',
  },
}

const GOAL_OPTION_HINTS: Record<FitnessGoal, string> = {
  LoseFat: 'Thâm hụt nhẹ',
  Maintain: 'Cân bằng',
  GainMuscle: 'Dư calo sạch',
}

const appStore = useAppStore()

const activeTab = ref<ProfileTab>('metrics')
const measurementSheetOpen = ref(false)
const injurySheetOpen = ref(false)

const loading = ref(true)
const loadError = ref('')
const profileError = ref('')
const profileSuccess = ref('')
const measurementError = ref('')
const injuryError = ref('')

const profileSaving = ref(false)
const measurementSaving = ref(false)
const injurySaving = ref(false)
const togglingInjuryId = ref<string | null>(null)

const profile = ref<MemberProfileDto | null>(null)
const measurements = ref<BodyMeasurementDto[]>([])
const injuries = ref<MemberInjuryDto[]>([])
const injuryCatalog = ref<InjuryCatalogItemDto[]>([])

const profileForm = ref({
  dateOfBirth: '',
  gender: '' as '' | Gender,
  activityLevel: 'Sedentary' as ActivityLevel,
  goal: 'Maintain' as FitnessGoal,
})

const measurementForm = ref({
  heightCm: '',
  weightKg: '',
})

const injuryForm = ref({
  injuryCode: '',
  severity: 'Moderate' as InjurySeverity,
  note: '',
})

const selectedCatalogItem = computed(
  () => injuryCatalog.value.find((item) => item.code === injuryForm.value.injuryCode) ?? null,
)

const latestMeasurement = computed(
  () => measurements.value[0] ?? profile.value?.latestMeasurement ?? null,
)

const previousMeasurement = computed(() => measurements.value[1] ?? null)

const weightDeltaKg = computed<number | null>(() => {
  if (!latestMeasurement.value || !previousMeasurement.value) return null
  const delta = latestMeasurement.value.weightKg - previousMeasurement.value.weightKg
  return Math.round(delta * 10) / 10
})

const activeInjuries = computed(() => injuries.value.filter((item) => item.isActive))
const recoveredInjuries = computed(() => injuries.value.filter((item) => !item.isActive))

const goalSummaryLabel = computed(() => {
  const g = profile.value?.goal
  if (g === 'LoseFat' || g === 'Maintain' || g === 'GainMuscle') {
    return FITNESS_GOAL_LABELS[g]
  }
  return 'Duy trì vóc dáng'
})

const previewBmi = computed<number | null>(() => {
  const h = Number(measurementForm.value.heightCm)
  const w = Number(measurementForm.value.weightKg)
  if (!Number.isFinite(h) || !Number.isFinite(w) || h <= 0 || h > 260 || w <= 0 || w > 350) {
    return null
  }
  const m = h / 100
  return Math.round((w / (m * m)) * 10) / 10
})

const weightTrend = computed(() => {
  const slice = measurements.value.slice(0, 8).reverse()
  if (slice.length < 2) return null

  const weights = slice.map((item) => item.weightKg)
  const minW = Math.min(...weights)
  const maxW = Math.max(...weights)
  const range = maxW - minW || 2
  const padMin = minW - range * 0.2
  const padMax = maxW + range * 0.2
  const span = padMax - padMin || 1

  const svgW = 280
  const svgH = 74
  const padX = 10
  const padY = 10

  const points = slice.map((item, idx) => {
    const x =
      padX + (slice.length === 1 ? (svgW - padX * 2) / 2 : (idx / (slice.length - 1)) * (svgW - padX * 2))
    const y = padY + (1 - (item.weightKg - padMin) / span) * (svgH - padY * 2)
    return {
      x: Math.round(x * 10) / 10,
      y: Math.round(y * 10) / 10,
      weightKg: item.weightKg,
      dateLabel: formatDateVi(item.measuredAt).slice(0, 5),
    }
  })

  const linePath = points.map((p, i) => `${i === 0 ? 'M' : 'L'} ${p.x} ${p.y}`).join(' ')
  const firstPt = points[0]
  const lastPt = points[points.length - 1]
  const areaPath =
    firstPt && lastPt ? `${linePath} L ${lastPt.x} ${svgH} L ${firstPt.x} ${svgH} Z` : ''

  return {
    svgW,
    svgH,
    points,
    linePath,
    areaPath,
    minLabel: formatKg(minW),
    maxLabel: formatKg(maxW),
    startLabel: firstPt?.dateLabel ?? '',
    endLabel: lastPt?.dateLabel ?? '',
    netDelta: firstPt && lastPt ? Math.round((lastPt.weightKg - firstPt.weightKg) * 10) / 10 : 0,
  }
})

function bmiMeta(bmi: number): {
  label: string
  pillClass: string
  textClass: string
  dotPct: number
} {
  const clamped = Math.min(36, Math.max(14, bmi))
  const dotPct = Math.round(((clamped - 14) / 22) * 1000) / 10

  if (bmi < 18.5) {
    return {
      label: 'Thiếu cân',
      pillClass: 'border-[#2bc4ff]/35 bg-[#2bc4ff]/15 text-[#7bd9ff]',
      textClass: 'text-[#7bd9ff]',
      dotPct,
    }
  }
  if (bmi < 25) {
    return {
      label: 'Bình thường',
      pillClass: 'border-[#c8f135]/40 bg-[#c8f135]/15 text-[#c8f135]',
      textClass: 'text-[#c8f135]',
      dotPct,
    }
  }
  if (bmi < 30) {
    return {
      label: 'Thừa cân',
      pillClass: 'border-amber-400/35 bg-amber-400/15 text-amber-300',
      textClass: 'text-amber-300',
      dotPct,
    }
  }
  return {
    label: 'Béo phì',
    pillClass: 'border-rose-400/35 bg-rose-500/15 text-rose-300',
    textClass: 'text-rose-300',
    dotPct,
  }
}

function formatNumberVi(value: number): string {
  return new Intl.NumberFormat('vi-VN').format(Math.round(value))
}

function formatSignedKg(delta: number): string {
  const formatted = new Intl.NumberFormat('vi-VN', {
    minimumFractionDigits: 0,
    maximumFractionDigits: 1,
  }).format(Math.abs(delta))
  if (delta > 0) return `+${formatted} kg`
  if (delta < 0) return `−${formatted} kg`
  return '0 kg'
}

function measurementDeltaAt(index: number): number | null {
  const current = measurements.value[index]
  const older = measurements.value[index + 1]
  if (!current || !older) return null
  return Math.round((current.weightKg - older.weightKg) * 10) / 10
}

function severityLabel(value: string): string {
  if (value === 'Mild' || value === 'Moderate' || value === 'Severe') {
    return INJURY_SEVERITY_LABELS[value]
  }
  return value
}

function severityBadgeClass(value: string): string {
  if (value === 'Severe') return 'border-rose-400/40 bg-rose-500/18 text-rose-200'
  if (value === 'Moderate') return 'border-amber-400/35 bg-amber-400/15 text-amber-200'
  return 'border-white/15 bg-white/[0.07] text-white/80'
}

function severityButtonClass(sev: InjurySeverity, selected: boolean): string {
  if (!selected) {
    return 'border-white/10 bg-white/[0.04] text-white/70 hover:border-white/20 hover:text-white'
  }
  if (sev === 'Severe') {
    return 'border-rose-400/60 bg-rose-500/20 text-rose-200 ring-1 ring-rose-400/30'
  }
  if (sev === 'Moderate') {
    return 'border-amber-400/60 bg-amber-400/20 text-amber-200 ring-1 ring-amber-400/30'
  }
  return 'border-[#c8f135] bg-[#c8f135]/18 text-[#c8f135] ring-1 ring-[#c8f135]/30'
}

function syncProfileForm(data: MemberProfileDto): void {
  profileForm.value.dateOfBirth = data.dateOfBirth ?? ''
  profileForm.value.gender =
    data.gender === 'Male' || data.gender === 'Female' || data.gender === 'Other'
      ? data.gender
      : ''
  profileForm.value.activityLevel =
    data.activityLevel === 'Moderate' || data.activityLevel === 'Active'
      ? data.activityLevel
      : 'Sedentary'
  profileForm.value.goal =
    data.goal === 'LoseFat' || data.goal === 'GainMuscle' ? data.goal : 'Maintain'

  if (!measurementForm.value.heightCm && data.heightCm !== null) {
    measurementForm.value.heightCm = String(data.heightCm)
  }
  if (!measurementForm.value.weightKg && data.weightKg !== null) {
    measurementForm.value.weightKg = String(data.weightKg)
  }
}

function openMeasurementSheet(): void {
  measurementError.value = ''
  if (latestMeasurement.value) {
    measurementForm.value.heightCm = String(latestMeasurement.value.heightCm)
    measurementForm.value.weightKg = String(latestMeasurement.value.weightKg)
  }
  measurementSheetOpen.value = true
}

function openInjurySheet(): void {
  injuryError.value = ''
  if (!injuryForm.value.injuryCode && injuryCatalog.value.length > 0) {
    const first = injuryCatalog.value[0]
    if (first) {
      injuryForm.value.injuryCode = first.code
    }
  }
  injurySheetOpen.value = true
}

function selectGender(g: Gender): void {
  profileForm.value.gender = profileForm.value.gender === g ? '' : g
}

async function loadAll(): Promise<void> {
  loading.value = true
  loadError.value = ''
  profileError.value = ''
  try {
    const [profileRes, measurementRes, injuryRes, catalogRes] = await Promise.all([
      getMyMemberProfileApi(),
      listMyBodyMeasurementsApi(),
      listMyInjuriesApi(),
      getInjuryCatalogApi(),
    ])
    profile.value = profileRes
    measurements.value = measurementRes
    injuries.value = injuryRes
    injuryCatalog.value = catalogRes
    syncProfileForm(profileRes)
    if (!injuryForm.value.injuryCode && catalogRes.length > 0) {
      const first = catalogRes[0]
      if (first) {
        injuryForm.value.injuryCode = first.code
      }
    }
  } catch (err) {
    loadError.value =
      err instanceof ApiError ? err.message : 'Không thể tải hồ sơ cá nhân. Vui lòng thử lại.'
  } finally {
    loading.value = false
  }
}

async function saveProfile(): Promise<void> {
  profileSaving.value = true
  profileError.value = ''
  profileSuccess.value = ''
  try {
    const updated = await updateMyMemberProfileApi({
      dateOfBirth: profileForm.value.dateOfBirth || null,
      gender: profileForm.value.gender || null,
      activityLevel: profileForm.value.activityLevel,
      goal: profileForm.value.goal,
    })
    profile.value = updated
    syncProfileForm(updated)
    profileSuccess.value = 'Đã lưu thông tin hồ sơ cá nhân.'
    appStore.pushToast({
      kind: TOAST_KINDS.Success,
      message: 'Đã lưu thông tin hồ sơ cá nhân.',
    })
  } catch (err) {
    profileError.value = err instanceof ApiError ? err.message : 'Không thể lưu thông tin hồ sơ.'
  } finally {
    profileSaving.value = false
  }
}

async function addMeasurement(): Promise<void> {
  measurementError.value = ''

  const heightCm = Number(measurementForm.value.heightCm)
  const weightKg = Number(measurementForm.value.weightKg)

  if (!Number.isFinite(heightCm) || heightCm <= 0 || heightCm > 260) {
    measurementError.value = 'Chiều cao phải lớn hơn 0 cm và không vượt quá 260 cm.'
    return
  }
  if (!Number.isFinite(weightKg) || weightKg <= 0 || weightKg > 350) {
    measurementError.value = 'Cân nặng phải lớn hơn 0 kg và không vượt quá 350 kg.'
    return
  }

  measurementSaving.value = true
  try {
    await addMyBodyMeasurementApi({ heightCm, weightKg })
    const [freshProfile, freshMeasurements] = await Promise.all([
      getMyMemberProfileApi(),
      listMyBodyMeasurementsApi(),
    ])
    profile.value = freshProfile
    measurements.value = freshMeasurements
    measurementSheetOpen.value = false
    activeTab.value = 'metrics'
    appStore.pushToast({
      kind: TOAST_KINDS.Success,
      message: 'Đã ghi nhận bản chụp chỉ số thể trạng mới.',
    })
  } catch (err) {
    measurementError.value =
      err instanceof ApiError ? err.message : 'Không thể lưu chỉ số thể trạng.'
  } finally {
    measurementSaving.value = false
  }
}

async function addInjury(): Promise<void> {
  injuryError.value = ''

  if (!injuryForm.value.injuryCode) {
    injuryError.value = 'Vui lòng chọn chấn thương từ danh mục chuẩn.'
    return
  }

  injurySaving.value = true
  try {
    await addMyInjuryApi({
      injuryCode: injuryForm.value.injuryCode,
      severity: injuryForm.value.severity,
      note: injuryForm.value.note.trim() || null,
    })
    injuryForm.value.note = ''
    const [freshProfile, freshInjuries] = await Promise.all([
      getMyMemberProfileApi(),
      listMyInjuriesApi(),
    ])
    profile.value = freshProfile
    injuries.value = freshInjuries
    injurySheetOpen.value = false
    activeTab.value = 'injuries'
    appStore.pushToast({
      kind: TOAST_KINDS.Success,
      title: 'Đã ghi nhận chấn thương',
      message:
        'Cảnh báo đã được bật. Giáo án hiện tại của bạn được giữ nguyên để PT/hệ thống rà soát.',
    })
  } catch (err) {
    injuryError.value =
      err instanceof ApiError ? err.message : 'Không thể thêm thông tin chấn thương.'
  } finally {
    injurySaving.value = false
  }
}

async function toggleInjuryActive(injury: MemberInjuryDto): Promise<void> {
  togglingInjuryId.value = injury.id
  try {
    await updateMyInjuryApi(injury.id, { isActive: !injury.isActive })
    const [freshProfile, freshInjuries] = await Promise.all([
      getMyMemberProfileApi(),
      listMyInjuriesApi(),
    ])
    profile.value = freshProfile
    injuries.value = freshInjuries
    appStore.pushToast({
      kind: TOAST_KINDS.Success,
      message: injury.isActive
        ? 'Đã đánh dấu chấn thương đã hồi phục (vẫn lưu lại lịch sử).'
        : 'Đã kích hoạt lại cảnh báo chấn thương.',
    })
  } catch (err) {
    appStore.pushToast({
      kind: TOAST_KINDS.Error,
      message:
        err instanceof ApiError ? err.message : 'Không thể cập nhật trạng thái chấn thương.',
    })
  } finally {
    togglingInjuryId.value = null
  }
}

onMounted(() => {
  void loadAll()
})
</script>

<template>
  <div class="space-y-4 pt-3">
    <!-- Loading Skeleton -->
    <div v-if="loading" class="space-y-4" aria-label="Đang tải chỉ số và chấn thương">
      <div class="h-56 animate-pulse rounded-[1.8rem] border border-white/8 bg-[#14181e]" />
      <div class="h-12 animate-pulse rounded-full border border-white/8 bg-[#14181e]" />
      <div class="h-28 animate-pulse rounded-[1.6rem] border border-white/8 bg-[#14181e]" />
      <div class="h-24 animate-pulse rounded-[1.6rem] border border-white/8 bg-[#14181e]" />
    </div>

    <!-- Fatal Load Error -->
    <div
      v-else-if="loadError && !profile"
      role="alert"
      class="space-y-3 rounded-[1.8rem] border border-rose-400/30 bg-rose-500/12 p-5 text-center"
    >
      <AlertTriangle class="mx-auto h-7 w-7 text-rose-300" aria-hidden="true" />
      <p class="text-sm font-semibold text-rose-100">{{ loadError }}</p>
      <button
        type="button"
        class="inline-flex min-h-11 cursor-pointer items-center gap-2 rounded-full bg-white/10 px-5 text-sm font-bold text-white transition hover:bg-white/15"
        @click="loadAll"
      >
        <RefreshCw class="h-4 w-4" aria-hidden="true" />
        <span>Thử tải lại</span>
      </button>
    </div>

    <template v-else>
      <!-- Hero Health Snapshot Card -->
      <section
        class="relative overflow-hidden rounded-[1.85rem] border border-white/10 bg-gradient-to-br from-[#182019] via-[#14181e] to-[#12171e] p-5 shadow-[0_12px_36px_rgba(0,0,0,0.35)]"
      >
        <div
          class="pointer-events-none absolute -top-12 -right-10 h-36 w-36 rounded-full blur-3xl"
          :class="profile?.hasActiveInjuryAlert ? 'bg-rose-500/16' : 'bg-[#c8f135]/14'"
          aria-hidden="true"
        />

        <div class="relative space-y-4">
          <!-- Status Pills -->
          <div class="flex flex-wrap items-center justify-between gap-2">
            <span
              v-if="profile?.hasActiveInjuryAlert"
              class="inline-flex items-center gap-1.5 rounded-full border border-rose-400/35 bg-rose-500/18 px-3 py-1 text-xs font-bold text-rose-200"
            >
              <AlertTriangle class="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
              <span>{{ profile.activeInjuries.length }} chấn thương theo dõi</span>
            </span>
            <span
              v-else
              class="inline-flex items-center gap-1.5 rounded-full border border-[#c8f135]/35 bg-[#c8f135]/12 px-3 py-1 text-xs font-bold text-[#c8f135]"
            >
              <ShieldCheck class="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
              <span>Không có chấn thương</span>
            </span>

            <div class="flex items-center gap-1.5">
              <span
                class="rounded-full border border-white/12 bg-white/[0.06] px-2.5 py-1 text-[11px] font-semibold text-white/80"
              >
                {{ goalSummaryLabel }}
              </span>
              <span
                v-if="profile?.ageYears !== null && profile?.ageYears !== undefined"
                class="rounded-full border border-white/12 bg-white/[0.06] px-2.5 py-1 text-[11px] font-semibold text-white/65 tabular-nums"
              >
                {{ profile.ageYears }} tuổi
              </span>
            </div>
          </div>

          <template v-if="latestMeasurement">
            <!-- 3-Column Core Metrics -->
            <div class="grid grid-cols-3 gap-2.5">
              <div class="rounded-2xl border border-white/8 bg-black/25 p-3">
                <p class="text-[11px] font-semibold text-white/55">Cân nặng</p>
                <p class="mt-1 text-xl font-black text-white tabular-nums">
                  {{ latestMeasurement.weightKg }}
                  <span class="text-xs font-bold text-white/50">kg</span>
                </p>
                <span
                  v-if="weightDeltaKg !== null"
                  class="mt-1 inline-flex items-center gap-0.5 text-[11px] font-bold tabular-nums"
                  :class="
                    weightDeltaKg === 0
                      ? 'text-white/45'
                      : weightDeltaKg < 0
                        ? 'text-[#7bd9ff]'
                        : 'text-[#c8f135]'
                  "
                >
                  <ArrowDownRight v-if="weightDeltaKg < 0" class="h-3 w-3" aria-hidden="true" />
                  <ArrowUpRight v-else-if="weightDeltaKg > 0" class="h-3 w-3" aria-hidden="true" />
                  <Minus v-else class="h-3 w-3" aria-hidden="true" />
                  <span>{{ formatSignedKg(weightDeltaKg) }}</span>
                </span>
              </div>

              <div class="rounded-2xl border border-white/8 bg-black/25 p-3">
                <p class="text-[11px] font-semibold text-white/55">Chiều cao</p>
                <p class="mt-1 text-xl font-black text-white tabular-nums">
                  {{ latestMeasurement.heightCm }}
                  <span class="text-xs font-bold text-white/50">cm</span>
                </p>
                <p class="mt-1 text-[11px] text-white/45">
                  {{ formatDateVi(latestMeasurement.measuredAt) }}
                </p>
              </div>

              <div class="rounded-2xl border border-white/8 bg-black/25 p-3">
                <p class="text-[11px] font-semibold text-white/55">BMI</p>
                <p
                  class="mt-1 text-xl font-black tabular-nums"
                  :class="bmiMeta(latestMeasurement.bmi).textClass"
                >
                  {{ latestMeasurement.bmi }}
                </p>
                <p
                  class="mt-1 truncate text-[11px] font-bold"
                  :class="bmiMeta(latestMeasurement.bmi).textClass"
                >
                  {{ bmiMeta(latestMeasurement.bmi).label }}
                </p>
              </div>
            </div>

            <!-- BMI 4-Zone Visual Gauge (14..36 -> 22 units) -->
            <div class="space-y-1.5 pt-0.5">
              <div class="relative h-2.5 w-full overflow-visible rounded-full bg-white/[0.08]">
                <div class="flex h-full w-full overflow-hidden rounded-full">
                  <div class="h-full bg-[#2bc4ff]/75" style="width: 20.5%" />
                  <div class="h-full bg-[#c8f135]/85" style="width: 29.5%" />
                  <div class="h-full bg-amber-400/80" style="width: 22.7%" />
                  <div class="h-full bg-rose-500/80" style="width: 27.3%" />
                </div>
                <span
                  class="absolute top-1/2 h-4 w-4 -translate-x-1/2 -translate-y-1/2 rounded-full border-2 border-[#0b0e11] bg-white shadow-[0_0_10px_rgba(255,255,255,0.75)] transition-all duration-300"
                  :style="{ left: `${bmiMeta(latestMeasurement.bmi).dotPct}%` }"
                  aria-hidden="true"
                />
              </div>
              <div class="relative h-4 text-[10px] font-semibold text-white/45 tabular-nums">
                <span class="absolute left-0 top-0">&lt;18,5</span>
                <span class="absolute top-0 -translate-x-1/2" style="left: 20.5%">18,5</span>
                <span class="absolute top-0 -translate-x-1/2" style="left: 50%">25</span>
                <span class="absolute top-0 -translate-x-1/2" style="left: 72.7%">30</span>
                <span class="absolute right-0 top-0">36+</span>
              </div>
            </div>

            <!-- REE / TDEE Strip (BR-06 compliant: single consolidated medical notice for under-18) -->
            <div
              v-if="!latestMeasurement.isUnder18 && !profile?.isUnder18"
              class="grid grid-cols-2 gap-2.5"
            >
              <div class="flex items-center justify-between rounded-2xl border border-white/8 bg-white/[0.04] px-3.5 py-2.5">
                <div>
                  <p class="text-[11px] font-semibold text-white/50">REE (nghỉ)</p>
                  <p class="mt-0.5 text-base font-black text-white tabular-nums">
                    {{
                      latestMeasurement.reeKcal !== null
                        ? `${formatNumberVi(latestMeasurement.reeKcal)} kcal`
                        : 'Chưa đủ'
                    }}
                  </p>
                </div>
                <Scale class="h-4.5 w-4.5 shrink-0 text-white/35" aria-hidden="true" />
              </div>

              <div class="flex items-center justify-between rounded-2xl border border-[#c8f135]/25 bg-[#c8f135]/[0.08] px-3.5 py-2.5">
                <div>
                  <p class="text-[11px] font-semibold text-[#c8f135]/80">TDEE (ngày)</p>
                  <p class="mt-0.5 text-base font-black text-[#c8f135] tabular-nums">
                    {{
                      latestMeasurement.tdeeKcal !== null
                        ? `${formatNumberVi(latestMeasurement.tdeeKcal)} kcal`
                        : 'Chưa đủ'
                    }}
                  </p>
                </div>
                <Flame class="h-4.5 w-4.5 shrink-0 text-[#c8f135]/80" aria-hidden="true" />
              </div>
            </div>
            <div
              v-else
              role="note"
              class="flex items-start gap-2.5 rounded-2xl border border-amber-400/35 bg-amber-400/12 px-3.5 py-3 text-xs leading-relaxed text-amber-100"
            >
              <AlertTriangle class="mt-0.5 h-4 w-4 shrink-0 text-amber-300" aria-hidden="true" />
              <div>
                <p class="font-bold text-amber-200">Lưu ý y tế dành cho hội viên dưới 18 tuổi</p>
                <p class="mt-0.5 text-amber-100/90">
                  Vì bạn chưa đủ 18 tuổi ({{ profile?.ageYears ?? '--' }} tuổi), hệ thống chỉ theo
                  dõi BMI và <strong>không tự động tính toán REE/TDEE</strong>. Vui lòng tham khảo
                  bác sĩ hoặc chuyên gia/PT có chứng chỉ trước khi ăn kiêng hoặc tập nặng.
                </p>
              </div>
            </div>
          </template>

          <!-- Empty Hero State -->
          <div v-else class="space-y-3 py-2 text-center">
            <div
              class="mx-auto flex h-12 w-12 items-center justify-center rounded-2xl bg-[#c8f135]/12 text-[#c8f135]"
            >
              <Ruler class="h-6 w-6" aria-hidden="true" />
            </div>
            <div>
              <p class="text-base font-extrabold text-white">Chưa có chỉ số thể trạng</p>
              <p class="mt-1 text-xs leading-relaxed text-white/60">
                Nhập chiều cao và cân nặng để hệ thống tính BMI, REE/TDEE và theo dõi tiến độ.
              </p>
            </div>
            <button
              type="button"
              class="inline-flex min-h-12 cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] px-5 text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e]"
              @click="openMeasurementSheet"
            >
              <Plus class="h-4 w-4" aria-hidden="true" />
              <span>Ghi nhận chỉ số đầu tiên</span>
            </button>
          </div>
        </div>
      </section>

      <!-- BR-06 Medical Notice for Under-18 (only when hero has no measurement yet) -->
      <div
        v-if="profile?.isUnder18 && !latestMeasurement"
        role="note"
        class="flex items-start gap-3 rounded-[1.5rem] border border-amber-400/35 bg-amber-400/12 px-4 py-3.5 text-xs leading-relaxed text-amber-100"
      >
        <AlertTriangle class="mt-0.5 h-4 w-4 shrink-0 text-amber-300" aria-hidden="true" />
        <div>
          <p class="font-bold text-amber-200">Lưu ý y tế dành cho hội viên dưới 18 tuổi</p>
          <p class="mt-0.5 text-amber-100/90">
            Vì bạn chưa đủ 18 tuổi ({{ profile.ageYears ?? '--' }} tuổi), hệ thống chỉ theo dõi
            BMI và <strong>không tự động tính toán REE/TDEE</strong>. Vui lòng tham khảo bác sĩ
            hoặc chuyên gia/PT có chứng chỉ trước khi áp dụng chế độ ăn kiêng hoặc tập nặng.
          </p>
        </div>
      </div>

      <!-- BR-25 Active Injury Banner -->
      <div
        v-if="profile?.hasActiveInjuryAlert"
        role="alert"
        class="flex items-start gap-3 rounded-[1.5rem] border border-rose-400/40 bg-rose-500/14 px-4 py-3.5 text-xs leading-relaxed text-rose-100"
      >
        <ShieldAlert class="mt-0.5 h-4 w-4 shrink-0 text-rose-300" aria-hidden="true" />
        <div>
          <p class="font-bold text-rose-200">Cảnh báo chấn thương đang hoạt động</p>
          <p class="mt-0.5 text-rose-100/90">
            Bạn đang có {{ profile.activeInjuries.length }} chấn thương cần lưu ý. Hệ thống gắn cờ
            cảnh báo để PT và trợ lý AI tham chiếu khi điều chỉnh bài tập — giáo án hiện tại của
            bạn không bị tự động xóa.
          </p>
        </div>
      </div>

      <!-- Segmented Tab Switcher -->
      <div
        role="tablist"
        aria-label="Phân mục chỉ số và hồ sơ"
        class="flex items-center gap-1 rounded-full border border-white/10 bg-[#14181e] p-1"
      >
        <button
          type="button"
          role="tab"
          :aria-selected="activeTab === 'metrics'"
          class="flex min-h-11 flex-1 cursor-pointer items-center justify-center rounded-full px-3 text-xs font-extrabold whitespace-nowrap transition"
          :class="
            activeTab === 'metrics'
              ? 'bg-[#c8f135] text-[#0b0e11] shadow-[0_0_16px_rgba(200,241,53,0.28)]'
              : 'text-white/65 hover:text-white'
          "
          @click="activeTab = 'metrics'"
        >
          Chỉ số
        </button>

        <button
          type="button"
          role="tab"
          :aria-selected="activeTab === 'injuries'"
          class="flex min-h-11 flex-[1.25] cursor-pointer items-center justify-center gap-1.5 rounded-full px-3 text-xs font-extrabold whitespace-nowrap transition"
          :class="
            activeTab === 'injuries'
              ? 'bg-[#c8f135] text-[#0b0e11] shadow-[0_0_16px_rgba(200,241,53,0.28)]'
              : 'text-white/65 hover:text-white'
          "
          @click="activeTab = 'injuries'"
        >
          <span>Chấn thương</span>
          <span
            v-if="activeInjuries.length > 0"
            class="flex h-4.5 min-w-4.5 items-center justify-center rounded-full px-1 text-[10px] font-black tabular-nums"
            :class="
              activeTab === 'injuries' ? 'bg-[#0b0e11] text-rose-300' : 'bg-rose-500 text-white'
            "
          >
            {{ activeInjuries.length }}
          </span>
        </button>

        <button
          type="button"
          role="tab"
          :aria-selected="activeTab === 'profile'"
          class="flex min-h-11 flex-1 cursor-pointer items-center justify-center rounded-full px-3 text-xs font-extrabold whitespace-nowrap transition"
          :class="
            activeTab === 'profile'
              ? 'bg-[#c8f135] text-[#0b0e11] shadow-[0_0_16px_rgba(200,241,53,0.28)]'
              : 'text-white/65 hover:text-white'
          "
          @click="activeTab = 'profile'"
        >
          Hồ sơ
        </button>
      </div>

      <!-- TAB 1: BODY MEASUREMENTS -->
      <div v-if="activeTab === 'metrics'" class="space-y-4">
        <!-- Weight Trend Sparkline -->
        <section
          v-if="weightTrend"
          class="rounded-[1.75rem] border border-white/8 bg-[#14181e] p-4"
        >
          <div class="flex items-center justify-between gap-2">
            <div>
              <h2 class="text-sm font-extrabold text-white">Xu hướng cân nặng</h2>
              <p class="text-[11px] text-white/50">
                {{ weightTrend.points.length }} lần đo gần nhất ({{ weightTrend.startLabel }} →
                {{ weightTrend.endLabel }})
              </p>
            </div>
            <span
              class="rounded-full border px-2.5 py-1 text-xs font-bold tabular-nums"
              :class="
                weightTrend.netDelta === 0
                  ? 'border-white/12 bg-white/[0.06] text-white/75'
                  : weightTrend.netDelta < 0
                    ? 'border-[#2bc4ff]/35 bg-[#2bc4ff]/14 text-[#7bd9ff]'
                    : 'border-[#c8f135]/35 bg-[#c8f135]/14 text-[#c8f135]'
              "
            >
              {{ formatSignedKg(weightTrend.netDelta) }}
            </span>
          </div>

          <div class="mt-3">
            <svg
              :viewBox="`0 0 ${weightTrend.svgW} ${weightTrend.svgH}`"
              class="h-20 w-full overflow-visible"
              role="img"
              aria-label="Biểu đồ xu hướng cân nặng"
            >
              <defs>
                <linearGradient id="sfWeightAreaGrad" x1="0" y1="0" x2="0" y2="1">
                  <stop offset="0%" stop-color="#c8f135" stop-opacity="0.28" />
                  <stop offset="100%" stop-color="#c8f135" stop-opacity="0" />
                </linearGradient>
              </defs>
              <path :d="weightTrend.areaPath" fill="url(#sfWeightAreaGrad)" />
              <path
                :d="weightTrend.linePath"
                fill="none"
                stroke="#c8f135"
                stroke-width="2.5"
                stroke-linecap="round"
                stroke-linejoin="round"
              />
              <circle
                v-for="(pt, idx) in weightTrend.points"
                :key="`${pt.dateLabel}-${idx}`"
                :cx="pt.x"
                :cy="pt.y"
                :r="idx === weightTrend.points.length - 1 ? 4.5 : 3"
                :fill="idx === weightTrend.points.length - 1 ? '#c8f135' : '#14181e'"
                stroke="#c8f135"
                stroke-width="2"
              />
            </svg>
            <div class="mt-1 flex items-center justify-between text-[11px] text-white/45 tabular-nums">
              <span>Thấp nhất: {{ weightTrend.minLabel }}</span>
              <span>Cao nhất: {{ weightTrend.maxLabel }}</span>
            </div>
          </div>
        </section>

        <!-- Action Header -->
        <div class="flex items-center justify-between gap-3 pt-1">
          <div>
            <h2 class="text-base font-extrabold text-white">
              Lịch sử đo
              <span class="text-white/45 tabular-nums">({{ measurements.length }})</span>
            </h2>
            <p class="text-xs text-white/50">Bản chụp bất biến theo từng thời điểm đo</p>
          </div>
          <button
            type="button"
            class="inline-flex min-h-11 shrink-0 cursor-pointer items-center gap-1.5 rounded-full bg-[#c8f135] px-4 text-xs font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e]"
            @click="openMeasurementSheet"
          >
            <Plus class="h-4 w-4" aria-hidden="true" />
            <span>Ghi nhận</span>
          </button>
        </div>

        <!-- Measurement History Cards (mobile-first, no horizontal scroll table) -->
        <div v-if="measurements.length > 0" class="space-y-2.5">
          <article
            v-for="(m, idx) in measurements"
            :key="m.id"
            class="rounded-[1.6rem] border p-4 transition"
            :class="
              idx === 0 ? 'border-[#c8f135]/30 bg-[#161c18]' : 'border-white/8 bg-[#14181e]'
            "
          >
            <div class="flex items-start justify-between gap-3">
              <div class="min-w-0">
                <div class="flex flex-wrap items-center gap-2">
                  <span class="text-xs font-semibold text-white/65 tabular-nums">
                    {{ formatDateTimeVi(m.measuredAt) }}
                  </span>
                  <span
                    v-if="idx === 0"
                    class="rounded-full bg-[#c8f135]/18 px-2 py-0.5 text-[10px] font-extrabold text-[#c8f135]"
                  >
                    Mới nhất
                  </span>
                </div>
                <div class="mt-2 flex flex-wrap items-baseline gap-x-3 gap-y-1">
                  <span class="text-lg font-black text-white tabular-nums">
                    {{ formatKg(m.weightKg) }}
                  </span>
                  <span class="text-sm font-semibold text-white/55 tabular-nums">
                    {{ formatCm(m.heightCm) }}
                  </span>
                  <span
                    v-if="measurementDeltaAt(idx) !== null"
                    class="text-xs font-bold tabular-nums"
                    :class="
                      (measurementDeltaAt(idx) ?? 0) === 0
                        ? 'text-white/40'
                        : (measurementDeltaAt(idx) ?? 0) < 0
                          ? 'text-[#7bd9ff]'
                          : 'text-[#c8f135]'
                    "
                  >
                    {{ formatSignedKg(measurementDeltaAt(idx) ?? 0) }}
                  </span>
                </div>
              </div>

              <span
                class="shrink-0 rounded-full border px-2.5 py-1 text-xs font-bold tabular-nums"
                :class="bmiMeta(m.bmi).pillClass"
              >
                BMI {{ m.bmi }}
              </span>
            </div>

            <div
              v-if="!profile?.isUnder18 && !m.isUnder18"
              class="mt-3 grid grid-cols-2 gap-2 border-t border-white/8 pt-3 text-xs"
            >
              <div class="flex items-center justify-between rounded-xl bg-white/[0.04] px-3 py-2">
                <span class="text-white/50">REE</span>
                <span class="font-bold text-white tabular-nums">
                  {{ m.reeKcal !== null ? `${formatNumberVi(m.reeKcal)} kcal` : '—' }}
                </span>
              </div>
              <div class="flex items-center justify-between rounded-xl bg-white/[0.04] px-3 py-2">
                <span class="text-white/50">TDEE</span>
                <span class="font-bold text-[#c8f135] tabular-nums">
                  {{ m.tdeeKcal !== null ? `${formatNumberVi(m.tdeeKcal)} kcal` : '—' }}
                </span>
              </div>
            </div>
          </article>
        </div>

        <div
          v-else
          class="rounded-[1.6rem] border border-dashed border-white/14 bg-[#14181e]/70 p-6 text-center text-sm text-white/60"
        >
          Chưa có lịch sử đo nào. Chạm <strong class="text-[#c8f135]">Ghi nhận</strong> để lưu bản
          chụp đầu tiên.
        </div>
      </div>

      <!-- TAB 2: INJURIES -->
      <div v-else-if="activeTab === 'injuries'" class="space-y-4">
        <div class="flex items-center justify-between gap-3 pt-1">
          <div>
            <h2 class="text-base font-extrabold text-white">Chấn thương &amp; bệnh lý nền</h2>
            <p class="text-xs text-white/50">
              Hệ thống lọc bài an toàn dựa trên các mục đang theo dõi
            </p>
          </div>
          <button
            type="button"
            class="inline-flex min-h-11 shrink-0 cursor-pointer items-center gap-1.5 rounded-full bg-[#c8f135] px-4 text-xs font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e]"
            @click="openInjurySheet"
          >
            <Plus class="h-4 w-4" aria-hidden="true" />
            <span>Khai báo</span>
          </button>
        </div>

        <!-- Active Injuries -->
        <section v-if="activeInjuries.length > 0" class="space-y-2.5">
          <h3 class="text-xs font-bold tracking-[0.14em] text-rose-300 uppercase">
            Đang theo dõi ({{ activeInjuries.length }})
          </h3>
          <article
            v-for="item in activeInjuries"
            :key="item.id"
            class="space-y-3 rounded-[1.6rem] border border-rose-400/28 bg-[#1c1518] p-4"
          >
            <div class="flex items-start justify-between gap-2">
              <div class="min-w-0 space-y-1.5">
                <div class="flex flex-wrap items-center gap-1.5">
                  <span class="text-sm font-extrabold text-white">{{ item.injuryLabelVi }}</span>
                  <span
                    class="rounded-full border px-2 py-0.5 text-[11px] font-bold"
                    :class="severityBadgeClass(item.severity)"
                  >
                    {{ severityLabel(item.severity) }}
                  </span>
                </div>
                <p v-if="item.note" class="text-xs leading-relaxed text-white/75">
                  {{ item.note }}
                </p>
                <p class="text-[11px] text-white/45 tabular-nums">
                  Ghi nhận {{ formatDateTimeVi(item.createdAt) }}
                </p>
              </div>
              <span
                class="shrink-0 rounded-full border border-rose-400/35 bg-rose-500/18 px-2 py-0.5 text-[10px] font-extrabold text-rose-200"
              >
                Cảnh báo
              </span>
            </div>

            <button
              type="button"
              class="flex min-h-11 w-full cursor-pointer items-center justify-center gap-2 rounded-full border border-white/12 bg-white/[0.06] text-xs font-bold text-white transition hover:border-[#c8f135]/45 hover:text-[#c8f135] disabled:opacity-50"
              :disabled="togglingInjuryId === item.id"
              @click="toggleInjuryActive(item)"
            >
              <Loader2
                v-if="togglingInjuryId === item.id"
                class="h-3.5 w-3.5 animate-spin"
                aria-hidden="true"
              />
              <CheckCircle2 v-else class="h-4 w-4 text-[#c8f135]" aria-hidden="true" />
              <span>Đánh dấu đã hồi phục</span>
            </button>
          </article>
        </section>

        <!-- Recovered Injuries History -->
        <section v-if="recoveredInjuries.length > 0" class="space-y-2.5 pt-1">
          <h3 class="text-xs font-bold tracking-[0.14em] text-white/45 uppercase">
            Lịch sử đã hồi phục ({{ recoveredInjuries.length }})
          </h3>
          <article
            v-for="item in recoveredInjuries"
            :key="item.id"
            class="space-y-3 rounded-[1.6rem] border border-white/8 bg-[#14181e] p-4 opacity-85"
          >
            <div class="flex items-start justify-between gap-2">
              <div class="min-w-0 space-y-1">
                <div class="flex flex-wrap items-center gap-1.5">
                  <span class="text-sm font-bold text-white/90">{{ item.injuryLabelVi }}</span>
                  <span
                    class="rounded-full border px-2 py-0.5 text-[11px] font-semibold"
                    :class="severityBadgeClass(item.severity)"
                  >
                    {{ severityLabel(item.severity) }}
                  </span>
                </div>
                <p v-if="item.note" class="text-xs leading-relaxed text-white/60">
                  {{ item.note }}
                </p>
                <p class="text-[11px] text-white/40 tabular-nums">
                  Ghi nhận {{ formatDateTimeVi(item.createdAt) }}
                </p>
              </div>
              <span
                class="shrink-0 rounded-full border border-white/12 bg-white/[0.06] px-2 py-0.5 text-[10px] font-bold text-white/65"
              >
                Đã hồi phục
              </span>
            </div>

            <button
              type="button"
              class="flex min-h-11 w-full cursor-pointer items-center justify-center gap-2 rounded-full border border-white/10 bg-white/[0.04] text-xs font-bold text-white/80 transition hover:border-amber-400/45 hover:text-amber-200 disabled:opacity-50"
              :disabled="togglingInjuryId === item.id"
              @click="toggleInjuryActive(item)"
            >
              <Loader2
                v-if="togglingInjuryId === item.id"
                class="h-3.5 w-3.5 animate-spin"
                aria-hidden="true"
              />
              <RotateCcw v-else class="h-3.5 w-3.5 text-amber-300" aria-hidden="true" />
              <span>Kích hoạt lại cảnh báo</span>
            </button>
          </article>
        </section>

        <!-- Empty Injuries State -->
        <div
          v-if="injuries.length === 0"
          class="space-y-2 rounded-[1.75rem] border border-white/8 bg-[#14181e] p-6 text-center"
        >
          <div
            class="mx-auto flex h-12 w-12 items-center justify-center rounded-2xl bg-[#c8f135]/12 text-[#c8f135]"
          >
            <ShieldCheck class="h-6 w-6" aria-hidden="true" />
          </div>
          <p class="text-sm font-extrabold text-white">Chưa ghi nhận chấn thương nào</p>
          <p class="text-xs leading-relaxed text-white/55">
            Nếu bạn từng chấn thương khớp, lưng hoặc bệnh lý nền, hãy khai báo để PT và trợ lý AI
            gợi ý bài tập an toàn hơn.
          </p>
        </div>
      </div>

      <!-- TAB 3: PERSONAL PROFILE -->
      <div v-else class="space-y-4">
        <form
          class="space-y-5 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-5"
          novalidate
          @submit.prevent="saveProfile"
        >
          <div class="flex items-center gap-2.5">
            <UserCircle2 class="h-5 w-5 text-[#c8f135]" aria-hidden="true" />
            <div>
              <h2 class="text-base font-extrabold text-white">Thông tin cá nhân &amp; mục tiêu</h2>
              <p class="text-xs text-white/50">
                Dùng để tính chính xác năng lượng REE/TDEE mỗi ngày
              </p>
            </div>
          </div>

          <div
            v-if="profileSuccess"
            role="status"
            class="flex items-center gap-2 rounded-2xl border border-[#c8f135]/35 bg-[#c8f135]/12 px-3.5 py-2.5 text-xs font-semibold text-[#d7fa5a]"
          >
            <CheckCircle2 class="h-4 w-4 shrink-0" aria-hidden="true" />
            <span>{{ profileSuccess }}</span>
          </div>

          <div
            v-if="profileError"
            role="alert"
            class="flex items-center gap-2 rounded-2xl border border-rose-400/35 bg-rose-500/14 px-3.5 py-2.5 text-xs font-semibold text-rose-200"
          >
            <AlertTriangle class="h-4 w-4 shrink-0" aria-hidden="true" />
            <span>{{ profileError }}</span>
          </div>

          <!-- Date of Birth -->
          <div class="space-y-1.5">
            <label for="member-dob" class="block text-xs font-bold text-white/75">
              Ngày sinh
            </label>
            <input
              id="member-dob"
              v-model="profileForm.dateOfBirth"
              type="date"
              class="flex min-h-12 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-4 py-2 text-base font-semibold text-white [color-scheme:dark] focus:border-[#c8f135] focus:outline-none"
            />
          </div>

          <!-- Gender Pill Selector -->
          <div class="space-y-2">
            <span class="block text-xs font-bold text-white/75">Giới tính</span>
            <div class="grid grid-cols-3 gap-2">
              <button
                v-for="g in GENDERS"
                :key="g"
                type="button"
                class="min-h-12 cursor-pointer rounded-2xl border px-3 text-sm font-bold transition"
                :class="
                  profileForm.gender === g
                    ? 'border-[#c8f135] bg-[#c8f135]/16 text-[#c8f135]'
                    : 'border-white/10 bg-white/[0.04] text-white/75 hover:border-white/20 hover:text-white'
                "
                :aria-pressed="profileForm.gender === g"
                @click="selectGender(g)"
              >
                {{ GENDER_LABELS[g] }}
              </button>
            </div>
          </div>

          <!-- Activity Level Cards -->
          <div class="space-y-2">
            <span class="block text-xs font-bold text-white/75">Mức độ vận động</span>
            <div class="space-y-2">
              <button
                v-for="level in ACTIVITY_LEVELS"
                :key="level"
                type="button"
                class="flex w-full cursor-pointer items-center justify-between gap-3 rounded-2xl border px-4 py-3 text-left transition"
                :class="
                  profileForm.activityLevel === level
                    ? 'border-[#c8f135] bg-[#c8f135]/12'
                    : 'border-white/10 bg-white/[0.03] hover:border-white/20'
                "
                :aria-pressed="profileForm.activityLevel === level"
                @click="profileForm.activityLevel = level"
              >
                <div class="min-w-0">
                  <div class="flex items-center gap-2">
                    <span
                      class="text-sm font-extrabold"
                      :class="profileForm.activityLevel === level ? 'text-[#c8f135]' : 'text-white'"
                    >
                      {{ ACTIVITY_OPTION_META[level].title }}
                    </span>
                    <span
                      class="rounded-full bg-white/[0.08] px-2 py-0.5 text-[10px] font-bold text-white/70 tabular-nums"
                    >
                      {{ ACTIVITY_OPTION_META[level].pal }}
                    </span>
                  </div>
                  <p class="mt-0.5 text-[11px] leading-snug text-white/55">
                    {{ ACTIVITY_OPTION_META[level].hint }}
                  </p>
                </div>
                <span
                  class="flex h-5 w-5 shrink-0 items-center justify-center rounded-full border"
                  :class="
                    profileForm.activityLevel === level
                      ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                      : 'border-white/20 bg-transparent'
                  "
                  aria-hidden="true"
                >
                  <CheckCircle2
                    v-if="profileForm.activityLevel === level"
                    class="h-3.5 w-3.5"
                  />
                </span>
              </button>
            </div>
          </div>

          <!-- Fitness Goal Cards -->
          <div class="space-y-2">
            <span class="block text-xs font-bold text-white/75">Mục tiêu tập luyện</span>
            <div class="grid grid-cols-3 gap-2">
              <button
                v-for="goal in FITNESS_GOALS"
                :key="goal"
                type="button"
                class="flex min-h-16 cursor-pointer flex-col items-center justify-center rounded-2xl border px-2 py-2.5 text-center transition"
                :class="
                  profileForm.goal === goal
                    ? 'border-[#c8f135] bg-[#c8f135]/16 text-[#c8f135]'
                    : 'border-white/10 bg-white/[0.04] text-white/75 hover:border-white/20 hover:text-white'
                "
                :aria-pressed="profileForm.goal === goal"
                @click="profileForm.goal = goal"
              >
                <span class="text-xs font-extrabold leading-tight">
                  {{
                    goal === 'Maintain' ? 'Duy trì' : FITNESS_GOAL_LABELS[goal]
                  }}
                </span>
                <span
                  class="mt-0.5 text-[10px]"
                  :class="profileForm.goal === goal ? 'text-[#c8f135]/80' : 'text-white/45'"
                >
                  {{ GOAL_OPTION_HINTS[goal] }}
                </span>
              </button>
            </div>
          </div>

          <button
            type="submit"
            :disabled="profileSaving"
            class="flex min-h-13 w-full cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e] disabled:cursor-not-allowed disabled:opacity-60"
          >
            <Loader2 v-if="profileSaving" class="h-4 w-4 animate-spin" aria-hidden="true" />
            <Save v-else class="h-4 w-4" aria-hidden="true" />
            <span>{{ profileSaving ? 'Đang lưu...' : 'Lưu hồ sơ' }}</span>
          </button>
        </form>

        <!-- Clean Plans Shortcut -->
        <RouterLink
          to="/member/plans"
          class="flex min-h-15 items-center justify-between gap-3 rounded-[1.6rem] border border-white/8 bg-[#14181e] px-4 py-3.5 transition hover:border-[#2bc4ff]/45"
        >
          <div class="flex items-center gap-3">
            <div
              class="flex h-10 w-10 shrink-0 items-center justify-center rounded-2xl bg-[#2bc4ff]/14 text-[#2bc4ff]"
            >
              <CreditCard class="h-5 w-5" aria-hidden="true" />
            </div>
            <div>
              <p class="text-sm font-bold text-white">Gói tập &amp; Khuyến mãi của tôi</p>
              <p class="text-xs text-white/55">Gia hạn VNPay, ví vé giảm giá và hóa đơn</p>
            </div>
          </div>
          <ChevronRight class="h-5 w-5 shrink-0 text-white/40" aria-hidden="true" />
        </RouterLink>
      </div>
    </template>

    <!-- Bottom Sheet: Add Measurement -->
    <MemberBottomSheet
      :open="measurementSheetOpen"
      title="Ghi nhận chỉ số mới"
      subtitle="Hệ thống tự lưu bản chụp bất biến để theo dõi tiến độ"
      @close="measurementSheetOpen = false"
    >
      <form class="space-y-4 pb-2" novalidate @submit.prevent="addMeasurement">
        <div
          v-if="measurementError"
          role="alert"
          class="flex items-center gap-2 rounded-2xl border border-rose-400/35 bg-rose-500/14 px-3.5 py-2.5 text-xs font-semibold text-rose-200"
        >
          <AlertTriangle class="h-4 w-4 shrink-0" aria-hidden="true" />
          <span>{{ measurementError }}</span>
        </div>

        <div class="grid grid-cols-2 gap-3">
          <div class="space-y-1.5">
            <label for="measure-height" class="block text-xs font-bold text-white/70">
              Chiều cao (cm)
            </label>
            <input
              id="measure-height"
              v-model="measurementForm.heightCm"
              type="number"
              inputmode="decimal"
              min="1"
              max="260"
              step="0.1"
              placeholder="170"
              class="flex min-h-14 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-4 text-center text-xl font-black text-white tabular-nums placeholder:text-white/30 focus:border-[#c8f135] focus:outline-none"
            />
          </div>

          <div class="space-y-1.5">
            <label for="measure-weight" class="block text-xs font-bold text-white/70">
              Cân nặng (kg)
            </label>
            <input
              id="measure-weight"
              v-model="measurementForm.weightKg"
              type="number"
              inputmode="decimal"
              min="1"
              max="350"
              step="0.1"
              placeholder="65"
              class="flex min-h-14 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-4 text-center text-xl font-black text-white tabular-nums placeholder:text-white/30 focus:border-[#c8f135] focus:outline-none"
            />
          </div>
        </div>

        <!-- Live BMI Preview -->
        <div
          v-if="previewBmi !== null"
          class="flex items-center justify-between rounded-2xl border border-white/10 bg-white/[0.04] px-4 py-3"
        >
          <div>
            <p class="text-[11px] font-semibold text-white/55">BMI dự kiến</p>
            <p
              class="text-2xl font-black tabular-nums"
              :class="bmiMeta(previewBmi).textClass"
            >
              {{ previewBmi }}
            </p>
          </div>
          <span
            class="rounded-full border px-3 py-1 text-xs font-bold"
            :class="bmiMeta(previewBmi).pillClass"
          >
            {{ bmiMeta(previewBmi).label }}
          </span>
        </div>

        <button
          type="submit"
          :disabled="measurementSaving"
          class="flex min-h-13 w-full cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e] disabled:cursor-not-allowed disabled:opacity-60"
        >
          <Loader2 v-if="measurementSaving" class="h-4 w-4 animate-spin" aria-hidden="true" />
          <Plus v-else class="h-4 w-4" aria-hidden="true" />
          <span>{{ measurementSaving ? 'Đang lưu...' : 'Lưu chỉ số' }}</span>
        </button>
      </form>
    </MemberBottomSheet>

    <!-- Bottom Sheet: Add Injury -->
    <MemberBottomSheet
      :open="injurySheetOpen"
      title="Khai báo chấn thương"
      subtitle="Giáo án hiện tại được giữ nguyên để PT và AI rà soát an toàn"
      @close="injurySheetOpen = false"
    >
      <form class="space-y-4 pb-2" novalidate @submit.prevent="addInjury">
        <div
          v-if="injuryError"
          role="alert"
          class="flex items-center gap-2 rounded-2xl border border-rose-400/35 bg-rose-500/14 px-3.5 py-2.5 text-xs font-semibold text-rose-200"
        >
          <AlertTriangle class="h-4 w-4 shrink-0" aria-hidden="true" />
          <span>{{ injuryError }}</span>
        </div>

        <div class="space-y-1.5">
          <label for="injury-code" class="block text-xs font-bold text-white/75">
            Loại chấn thương (danh mục chuẩn)
          </label>
          <select
            id="injury-code"
            v-model="injuryForm.injuryCode"
            class="flex min-h-12 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-4 py-2 text-base font-semibold text-white focus:border-[#c8f135] focus:outline-none"
          >
            <option v-for="item in injuryCatalog" :key="item.code" :value="item.code">
              {{ item.labelVi }}
            </option>
          </select>
          <p
            v-if="selectedCatalogItem"
            class="rounded-xl border border-white/8 bg-white/[0.04] px-3 py-2 text-xs leading-relaxed text-white/65"
          >
            {{ selectedCatalogItem.descriptionVi }}
          </p>
        </div>

        <div class="space-y-2">
          <span class="block text-xs font-bold text-white/75">Mức độ ảnh hưởng</span>
          <div class="grid grid-cols-3 gap-2">
            <button
              v-for="sev in INJURY_SEVERITIES"
              :key="sev"
              type="button"
              class="min-h-12 cursor-pointer rounded-2xl border px-2 text-xs font-extrabold transition"
              :class="severityButtonClass(sev, injuryForm.severity === sev)"
              :aria-pressed="injuryForm.severity === sev"
              @click="injuryForm.severity = sev"
            >
              {{ INJURY_SEVERITY_LABELS[sev] }}
            </button>
          </div>
        </div>

        <div class="space-y-1.5">
          <div class="flex items-center justify-between">
            <label for="injury-note" class="text-xs font-bold text-white/75">
              Ghi chú chi tiết (tùy chọn)
            </label>
            <span class="text-[11px] text-white/40 tabular-nums">
              {{ injuryForm.note.length }}/500
            </span>
          </div>
          <textarea
            id="injury-note"
            v-model="injuryForm.note"
            rows="3"
            maxlength="500"
            placeholder="VD: Đau khi gập gối sâu, cần tránh bài Squat nặng..."
            class="flex w-full rounded-2xl border border-white/12 bg-[#0f1318] px-4 py-3 text-base text-white placeholder:text-white/35 focus:border-[#c8f135] focus:outline-none"
          />
        </div>

        <button
          type="submit"
          :disabled="injurySaving"
          class="flex min-h-13 w-full cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e] disabled:cursor-not-allowed disabled:opacity-60"
        >
          <Loader2 v-if="injurySaving" class="h-4 w-4 animate-spin" aria-hidden="true" />
          <Plus v-else class="h-4 w-4" aria-hidden="true" />
          <span>{{ injurySaving ? 'Đang ghi nhận...' : 'Ghi nhận chấn thương' }}</span>
        </button>
      </form>
    </MemberBottomSheet>
  </div>
</template>
