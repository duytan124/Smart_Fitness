<script setup lang="ts">
import {
  Activity,
  AlertTriangle,
  CheckCircle2,
  CreditCard,
  Loader2,
  Plus,
  RotateCcw,
  Ruler,
  Save,
  UserCircle2,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import UiInput from '@/components/ui/UiInput.vue'
import { formatCm, formatDateTimeVi, formatKg } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  ACTIVITY_LEVELS,
  ACTIVITY_LEVEL_LABELS,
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

const loading = ref(true)
const profileError = ref('')
const profileSuccess = ref('')
const measurementError = ref('')
const measurementSuccess = ref('')
const injuryError = ref('')
const injurySuccess = ref('')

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

const selectedCatalogItem = computed(() =>
  injuryCatalog.value.find((item) => item.code === injuryForm.value.injuryCode) ?? null,
)

const latestMeasurement = computed(() => measurements.value[0] ?? profile.value?.latestMeasurement ?? null)

function severityLabel(value: string): string {
  if (value === 'Mild' || value === 'Moderate' || value === 'Severe') {
    return INJURY_SEVERITY_LABELS[value]
  }
  return value
}

function severityBadgeVariant(value: string): 'warning' | 'destructive' | 'secondary' {
  if (value === 'Severe') return 'destructive'
  if (value === 'Moderate') return 'warning'
  return 'secondary'
}

function classifyBmiVi(bmi: number): string {
  if (bmi < 18.5) return 'Thiếu cân'
  if (bmi < 25) return 'Bình thường'
  if (bmi < 30) return 'Thừa cân'
  return 'Béo phì'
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

async function loadAll(): Promise<void> {
  loading.value = true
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
      injuryForm.value.injuryCode = catalogRes[0].code
    }
  } catch (err) {
    profileError.value =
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
  } catch (err) {
    profileError.value =
      err instanceof ApiError ? err.message : 'Không thể lưu thông tin hồ sơ.'
  } finally {
    profileSaving.value = false
  }
}

async function addMeasurement(): Promise<void> {
  measurementError.value = ''
  measurementSuccess.value = ''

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
    measurementSuccess.value = 'Đã ghi nhận bản chụp chỉ số thể trạng mới.'
  } catch (err) {
    measurementError.value =
      err instanceof ApiError ? err.message : 'Không thể lưu chỉ số thể trạng.'
  } finally {
    measurementSaving.value = false
  }
}

async function addInjury(): Promise<void> {
  injuryError.value = ''
  injurySuccess.value = ''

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
    injurySuccess.value =
      'Đã ghi nhận chấn thương và bật cờ cảnh báo. Giáo án hiện tại của bạn được giữ nguyên để PT/hệ thống rà soát.'
  } catch (err) {
    injuryError.value =
      err instanceof ApiError ? err.message : 'Không thể thêm thông tin chấn thương.'
  } finally {
    injurySaving.value = false
  }
}

async function toggleInjuryActive(injury: MemberInjuryDto): Promise<void> {
  togglingInjuryId.value = injury.id
  injuryError.value = ''
  injurySuccess.value = ''
  try {
    await updateMyInjuryApi(injury.id, { isActive: !injury.isActive })
    const [freshProfile, freshInjuries] = await Promise.all([
      getMyMemberProfileApi(),
      listMyInjuriesApi(),
    ])
    profile.value = freshProfile
    injuries.value = freshInjuries
    injurySuccess.value = injury.isActive
      ? 'Đã đánh dấu chấn thương đã hồi phục (vẫn lưu lại lịch sử).'
      : 'Đã kích hoạt lại cảnh báo chấn thương.'
  } catch (err) {
    injuryError.value =
      err instanceof ApiError ? err.message : 'Không thể cập nhật trạng thái chấn thương.'
  } finally {
    togglingInjuryId.value = null
  }
}

onMounted(() => {
  void loadAll()
})
</script>

<template>
  <div class="space-y-5">
    <div class="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
      <div>
        <h2 class="text-xl font-bold tracking-tight text-slate-900">Hồ sơ &amp; Thể trạng cá nhân</h2>
        <p class="text-sm text-slate-600">
          Cập nhật thông tin nền, theo dõi lịch sử chỉ số cơ thể và khai báo chấn thương an toàn.
        </p>
      </div>
      <UiBadge v-if="profile?.hasActiveInjuryAlert" variant="destructive">
        <AlertTriangle class="h-3.5 w-3.5" aria-hidden="true" />
        <span>Đang có cảnh báo chấn thương</span>
      </UiBadge>
      <UiBadge v-else-if="profile" variant="success">
        <CheckCircle2 class="h-3.5 w-3.5" aria-hidden="true" />
        <span>Không có chấn thương hoạt động</span>
      </UiBadge>
    </div>

    <div v-if="loading" class="flex items-center justify-center gap-2 py-12 text-sm text-slate-500">
      <Loader2 class="h-5 w-5 animate-spin text-emerald-600" aria-hidden="true" />
      <span>Đang tải hồ sơ hội viên...</span>
    </div>

    <template v-else>
      <!-- Medical notice for under-18 (BR-06) -->
      <UiAlert
        v-if="profile?.isUnder18"
        variant="warning"
        title="Lưu ý y tế dành cho hội viên dưới 18 tuổi"
      >
        Vì bạn chưa đủ 18 tuổi ({{ profile.ageYears ?? '--' }} tuổi), hệ thống chỉ theo dõi chỉ số
        BMI và <strong>không tự động tính toán REE/TDEE</strong>. Vui lòng tham khảo bác sĩ hoặc
        chuyên gia dinh dưỡng/PT có chứng chỉ trước khi áp dụng chế độ ăn kiêng hoặc tập nặng.
      </UiAlert>

      <!-- Active injury banner (BR-25) -->
      <UiAlert
        v-if="profile?.hasActiveInjuryAlert"
        variant="destructive"
        title="Cảnh báo chấn thương đang hoạt động"
      >
        Bạn đang có {{ profile.activeInjuries.length }} chấn thương cần lưu ý. Hệ thống sẽ gắn cờ
        cảnh báo để PT và trợ lý AI tham chiếu khi điều chỉnh bài tập — giáo án hiện tại của bạn
        không bị tự động xóa.
      </UiAlert>

      <!-- Subscription & Plans Shortcut -->
      <UiCard>
        <div class="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div class="flex items-start gap-3">
            <div class="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-emerald-50 text-emerald-700">
              <CreditCard class="h-5 w-5" aria-hidden="true" />
            </div>
            <div>
              <h3 class="text-sm font-bold text-slate-900">Gói tập &amp; Khuyến mãi của tôi</h3>
              <p class="text-xs text-slate-600">
                Xem gói hội viên, gói PT hiện tại, lịch sử đăng ký và áp thử mã giảm giá.
              </p>
            </div>
          </div>
          <UiButton as-child variant="outline" size="sm">
            <RouterLink to="/member/plans">Xem gói tập</RouterLink>
          </UiButton>
        </div>
      </UiCard>

      <!-- Personal Profile Card -->
      <UiCard>
        <template #header>
          <div class="flex items-center gap-2">
            <UserCircle2 class="h-5 w-5 text-emerald-600" aria-hidden="true" />
            <h3 class="text-base font-bold text-slate-900">Thông tin cá nhân &amp; mục tiêu</h3>
          </div>
        </template>

        <form class="space-y-4" novalidate @submit.prevent="saveProfile">
          <UiAlert v-if="profileSuccess" variant="success">{{ profileSuccess }}</UiAlert>
          <UiAlert v-if="profileError" variant="destructive">{{ profileError }}</UiAlert>

          <div class="grid gap-4 sm:grid-cols-2">
            <div class="space-y-1.5">
              <label for="member-dob" class="block text-sm font-medium text-slate-800">Ngày sinh</label>
              <UiInput id="member-dob" v-model="profileForm.dateOfBirth" type="date" />
            </div>
            <div class="space-y-1.5">
              <label for="member-gender" class="block text-sm font-medium text-slate-800">Giới tính</label>
              <select
                id="member-gender"
                v-model="profileForm.gender"
                class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm text-slate-900 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
              >
                <option value="">-- Chọn giới tính --</option>
                <option v-for="g in GENDERS" :key="g" :value="g">
                  {{ GENDER_LABELS[g] }}
                </option>
              </select>
            </div>
            <div class="space-y-1.5">
              <label for="member-activity" class="block text-sm font-medium text-slate-800">Mức độ vận động</label>
              <select
                id="member-activity"
                v-model="profileForm.activityLevel"
                class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm text-slate-900 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
              >
                <option v-for="level in ACTIVITY_LEVELS" :key="level" :value="level">
                  {{ ACTIVITY_LEVEL_LABELS[level] }}
                </option>
              </select>
            </div>
            <div class="space-y-1.5">
              <label for="member-goal" class="block text-sm font-medium text-slate-800">Mục tiêu tập luyện</label>
              <select
                id="member-goal"
                v-model="profileForm.goal"
                class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm text-slate-900 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
              >
                <option v-for="goal in FITNESS_GOALS" :key="goal" :value="goal">
                  {{ FITNESS_GOAL_LABELS[goal] }}
                </option>
              </select>
            </div>
          </div>

          <div class="flex justify-end">
            <UiButton type="submit" :disabled="profileSaving">
              <Loader2 v-if="profileSaving" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <Save v-else class="h-4 w-4" aria-hidden="true" />
              <span>{{ profileSaving ? 'Đang lưu...' : 'Lưu hồ sơ' }}</span>
            </UiButton>
          </div>
        </form>
      </UiCard>

      <!-- Body Measurements Card -->
      <UiCard>
        <template #header>
          <div class="flex items-center gap-2">
            <Ruler class="h-5 w-5 text-emerald-600" aria-hidden="true" />
            <h3 class="text-base font-bold text-slate-900">Chỉ số thể trạng (bản chụp bất biến)</h3>
          </div>
        </template>

        <div class="space-y-5">
          <!-- Latest Metrics Summary -->
          <div v-if="latestMeasurement" class="grid gap-3 sm:grid-cols-3">
            <div class="rounded-xl border border-slate-200 bg-slate-50 p-4">
              <p class="text-xs font-medium text-slate-500">BMI gần nhất</p>
              <p class="mt-1 text-2xl font-bold text-slate-900">{{ latestMeasurement.bmi }}</p>
              <p class="mt-0.5 text-xs text-emerald-700">{{ classifyBmiVi(latestMeasurement.bmi) }}</p>
            </div>
            <template v-if="!latestMeasurement.isUnder18 && !profile?.isUnder18">
              <div class="rounded-xl border border-slate-200 bg-slate-50 p-4">
                <p class="text-xs font-medium text-slate-500">REE (Mifflin-St Jeor)</p>
                <p class="mt-1 text-2xl font-bold text-slate-900">
                  {{ latestMeasurement.reeKcal !== null ? `${Math.round(latestMeasurement.reeKcal)} kcal` : 'Chưa đủ dữ liệu' }}
                </p>
                <p class="mt-0.5 text-xs text-slate-500">Năng lượng nghỉ/ngày</p>
              </div>
              <div class="rounded-xl border border-slate-200 bg-slate-50 p-4">
                <p class="text-xs font-medium text-slate-500">TDEE (PAL FAO 2004)</p>
                <p class="mt-1 text-2xl font-bold text-emerald-700">
                  {{ latestMeasurement.tdeeKcal !== null ? `${Math.round(latestMeasurement.tdeeKcal)} kcal` : 'Chưa đủ dữ liệu' }}
                </p>
                <p class="mt-0.5 text-xs text-slate-500">Nhu cầu năng lượng/ngày</p>
              </div>
            </template>
            <div
              v-else
              class="flex items-center rounded-xl border border-amber-200 bg-amber-50 p-4 text-xs leading-relaxed text-amber-900 sm:col-span-2"
            >
              Ẩn tự động REE/TDEE do hội viên dưới 18 tuổi. Hãy trao đổi trực tiếp với bác sĩ hoặc PT
              phụ trách để được hướng dẫn dinh dưỡng an toàn.
            </div>
          </div>

          <UiAlert v-if="measurementSuccess" variant="success">{{ measurementSuccess }}</UiAlert>
          <UiAlert v-if="measurementError" variant="destructive">{{ measurementError }}</UiAlert>

          <form class="grid gap-4 sm:grid-cols-3 sm:items-end" novalidate @submit.prevent="addMeasurement">
            <div class="space-y-1.5">
              <label for="measure-height" class="block text-sm font-medium text-slate-800">
                Chiều cao (cm)
              </label>
              <UiInput
                id="measure-height"
                v-model="measurementForm.heightCm"
                type="number"
                min="1"
                max="260"
                step="0.1"
                placeholder="VD: 170"
              />
            </div>
            <div class="space-y-1.5">
              <label for="measure-weight" class="block text-sm font-medium text-slate-800">
                Cân nặng (kg)
              </label>
              <UiInput
                id="measure-weight"
                v-model="measurementForm.weightKg"
                type="number"
                min="1"
                max="350"
                step="0.1"
                placeholder="VD: 65"
              />
            </div>
            <UiButton type="submit" :disabled="measurementSaving" class="min-h-11">
              <Loader2 v-if="measurementSaving" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <Plus v-else class="h-4 w-4" aria-hidden="true" />
              <span>Ghi nhận chỉ số</span>
            </UiButton>
          </form>

          <!-- Measurement History Table -->
          <div v-if="measurements.length > 0" class="overflow-x-auto rounded-xl border border-slate-200">
            <table class="w-full text-left text-sm">
              <thead class="border-b border-slate-200 bg-slate-50 text-xs font-semibold uppercase tracking-wide text-slate-500">
                <tr>
                  <th class="px-4 py-3">Thời điểm đo</th>
                  <th class="px-4 py-3">Chiều cao</th>
                  <th class="px-4 py-3">Cân nặng</th>
                  <th class="px-4 py-3">BMI</th>
                  <th v-if="!profile?.isUnder18" class="px-4 py-3">REE</th>
                  <th v-if="!profile?.isUnder18" class="px-4 py-3">TDEE</th>
                </tr>
              </thead>
              <tbody class="divide-y divide-slate-100">
                <tr v-for="m in measurements" :key="m.id">
                  <td class="px-4 py-3 whitespace-nowrap text-slate-700">
                    {{ formatDateTimeVi(m.measuredAt) }}
                  </td>
                  <td class="px-4 py-3 whitespace-nowrap">{{ formatCm(m.heightCm) }}</td>
                  <td class="px-4 py-3 whitespace-nowrap">{{ formatKg(m.weightKg) }}</td>
                  <td class="px-4 py-3 font-semibold text-slate-900">{{ m.bmi }}</td>
                  <td v-if="!profile?.isUnder18" class="px-4 py-3 whitespace-nowrap text-slate-700">
                    {{ !m.isUnder18 && m.reeKcal !== null ? `${Math.round(m.reeKcal)} kcal` : '—' }}
                  </td>
                  <td v-if="!profile?.isUnder18" class="px-4 py-3 whitespace-nowrap font-medium text-emerald-700">
                    {{ !m.isUnder18 && m.tdeeKcal !== null ? `${Math.round(m.tdeeKcal)} kcal` : '—' }}
                  </td>
                </tr>
              </tbody>
            </table>
          </div>
          <p v-else class="text-sm text-slate-500">
            Chưa có lịch sử đo nào. Nhập chiều cao và cân nặng để lưu bản chụp đầu tiên.
          </p>
        </div>
      </UiCard>

      <!-- Injuries Card -->
      <UiCard>
        <template #header>
          <div class="flex items-center justify-between gap-2">
            <div class="flex items-center gap-2">
              <Activity class="h-5 w-5 text-emerald-600" aria-hidden="true" />
              <h3 class="text-base font-bold text-slate-900">Chấn thương &amp; bệnh lý nền</h3>
            </div>
            <UiBadge v-if="profile?.hasActiveInjuryAlert" variant="destructive">
              Cảnh báo hoạt động
            </UiBadge>
          </div>
        </template>

        <div class="space-y-5">
          <UiAlert v-if="injurySuccess" variant="success">{{ injurySuccess }}</UiAlert>
          <UiAlert v-if="injuryError" variant="destructive">{{ injuryError }}</UiAlert>

          <form class="space-y-4" novalidate @submit.prevent="addInjury">
            <div class="grid gap-4 sm:grid-cols-2">
              <div class="space-y-1.5">
                <label for="injury-code" class="block text-sm font-medium text-slate-800">
                  Loại chấn thương (danh mục chuẩn)
                </label>
                <select
                  id="injury-code"
                  v-model="injuryForm.injuryCode"
                  class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm text-slate-900 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
                >
                  <option v-for="item in injuryCatalog" :key="item.code" :value="item.code">
                    {{ item.labelVi }}
                  </option>
                </select>
                <p v-if="selectedCatalogItem" class="text-xs text-slate-500">
                  {{ selectedCatalogItem.descriptionVi }}
                </p>
              </div>
              <div class="space-y-1.5">
                <label for="injury-severity" class="block text-sm font-medium text-slate-800">
                  Mức độ ảnh hưởng
                </label>
                <select
                  id="injury-severity"
                  v-model="injuryForm.severity"
                  class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm text-slate-900 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
                >
                  <option v-for="sev in INJURY_SEVERITIES" :key="sev" :value="sev">
                    {{ INJURY_SEVERITY_LABELS[sev] }}
                  </option>
                </select>
              </div>
            </div>

            <div class="space-y-1.5">
              <label for="injury-note" class="block text-sm font-medium text-slate-800">
                Ghi chú chi tiết (tùy chọn)
              </label>
              <textarea
                id="injury-note"
                v-model="injuryForm.note"
                rows="2"
                maxlength="500"
                placeholder="VD: Đau khi gập gối sâu, cần tránh bài Squat nặng..."
                class="flex w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2.5 text-sm text-slate-900 placeholder:text-slate-400 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
              />
            </div>

            <div class="flex justify-end">
              <UiButton type="submit" :disabled="injurySaving">
                <Loader2 v-if="injurySaving" class="h-4 w-4 animate-spin" aria-hidden="true" />
                <Plus v-else class="h-4 w-4" aria-hidden="true" />
                <span>Ghi nhận chấn thương</span>
              </UiButton>
            </div>
          </form>

          <!-- Injuries List -->
          <div v-if="injuries.length > 0" class="divide-y divide-slate-100 rounded-xl border border-slate-200">
            <div
              v-for="item in injuries"
              :key="item.id"
              class="flex flex-col gap-3 p-4 sm:flex-row sm:items-start sm:justify-between"
            >
              <div class="space-y-1">
                <div class="flex flex-wrap items-center gap-2">
                  <span class="font-semibold text-slate-900">{{ item.injuryLabelVi }}</span>
                  <UiBadge :variant="severityBadgeVariant(item.severity)">
                    {{ severityLabel(item.severity) }}
                  </UiBadge>
                  <UiBadge :variant="item.isActive ? 'destructive' : 'secondary'">
                    {{ item.isActive ? 'Đang theo dõi' : 'Đã hồi phục' }}
                  </UiBadge>
                </div>
                <p v-if="item.note" class="text-sm text-slate-600">{{ item.note }}</p>
                <p class="text-xs text-slate-400">
                  Ghi nhận lúc {{ formatDateTimeVi(item.createdAt) }}
                </p>
              </div>
              <UiButton
                variant="outline"
                size="sm"
                :disabled="togglingInjuryId === item.id"
                @click="toggleInjuryActive(item)"
              >
                <Loader2
                  v-if="togglingInjuryId === item.id"
                  class="h-3.5 w-3.5 animate-spin"
                  aria-hidden="true"
                />
                <CheckCircle2 v-else-if="item.isActive" class="h-3.5 w-3.5 text-emerald-600" aria-hidden="true" />
                <RotateCcw v-else class="h-3.5 w-3.5 text-amber-600" aria-hidden="true" />
                <span>{{ item.isActive ? 'Đánh dấu đã hồi phục' : 'Kích hoạt lại' }}</span>
              </UiButton>
            </div>
          </div>
          <p v-else class="text-sm text-slate-500">Chưa ghi nhận chấn thương hay bệnh lý nền nào.</p>
        </div>
      </UiCard>
    </template>
  </div>
</template>
