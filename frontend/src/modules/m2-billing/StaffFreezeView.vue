<script setup lang="ts">
import {
  ArrowLeftRight,
  Loader2,
  PauseCircle,
  PlayCircle,
  Search,
  UserCheck,
  X,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import UiInput from '@/components/ui/UiInput.vue'
import { APP_TIMEZONE, formatDateTimeVi } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  SUBSCRIPTION_STATUS_LABELS,
  freezeSubscription,
  getMemberSubscriptionsByIdApi,
  searchMembersForStaff,
  switchPt,
  unfreezeSubscription,
  type MemberSubscriptionsOverviewDto,
  type StaffMemberLookupDto,
  type SubscriptionDto,
} from '@/services/billingApi'
import { listPublicPtsApi, type PublicPtDto } from '@/services/profileApi'

function getTodayVietnamDateIso(): string {
  return new Intl.DateTimeFormat('en-CA', {
    timeZone: APP_TIMEZONE,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).format(new Date())
}

function addDaysIso(isoDate: string, days: number): string {
  const [y, m, d] = isoDate.split('-').map(Number)
  const utc = new Date(Date.UTC(y, m - 1, d + days))
  return utc.toISOString().slice(0, 10)
}

function computeInclusiveDays(startIso: string, endIso: string): number {
  if (!startIso || !endIso) return 0
  const [sy, sm, sd] = startIso.split('-').map(Number)
  const [ey, em, ed] = endIso.split('-').map(Number)
  const startMs = Date.UTC(sy, sm - 1, sd)
  const endMs = Date.UTC(ey, em - 1, ed)
  return Math.floor((endMs - startMs) / 86_400_000) + 1
}

const searchQuery = ref('')
const searchingMembers = ref(false)
const members = ref<StaffMemberLookupDto[]>([])
const selectedMember = ref<StaffMemberLookupDto | null>(null)
const pts = ref<PublicPtDto[]>([])

const loadingSubs = ref(false)
const overview = ref<MemberSubscriptionsOverviewDto | null>(null)
const errorMessage = ref('')
const successMessage = ref('')
const unfreezingId = ref<string | null>(null)

// Freeze modal state
const freezeTarget = ref<SubscriptionDto | null>(null)
const freezeStartDate = ref(getTodayVietnamDateIso())
const freezeEndDate = ref(addDaysIso(getTodayVietnamDateIso(), 6))
const freezeReason = ref('')
const freezeError = ref('')
const freezeSubmitting = ref(false)

const freezeRequestedDays = computed(() =>
  computeInclusiveDays(freezeStartDate.value, freezeEndDate.value),
)

const isFreezeDaysValid = computed(
  () => freezeRequestedDays.value >= 1 && freezeRequestedDays.value <= 30,
)

// Switch PT modal state
const switchTarget = ref<SubscriptionDto | null>(null)
const newPtId = ref('')
const switchReason = ref('')
const switchError = ref('')
const switchSubmitting = ref(false)

const availableNewPts = computed(() =>
  pts.value.filter((pt) => pt.isActive && pt.id !== switchTarget.value?.assignedPtId),
)

function statusLabel(status: string): string {
  return SUBSCRIPTION_STATUS_LABELS[status] ?? status
}

function statusVariant(status: string): 'success' | 'warning' | 'destructive' | 'secondary' {
  if (status === 'Active') return 'success'
  if (status === 'Frozen') return 'warning'
  if (status === 'Expired') return 'destructive'
  return 'secondary'
}

function resolvePtName(ptId: string | null): string {
  if (!ptId) return 'Chưa có'
  return pts.value.find((pt) => pt.id === ptId)?.fullName ?? 'PT ban đầu'
}

async function handleSearchMembers(): Promise<void> {
  searchingMembers.value = true
  errorMessage.value = ''
  try {
    const result = await searchMembersForStaff(searchQuery.value, 1, 20)
    members.value = result.items
  } catch (err) {
    errorMessage.value =
      err instanceof ApiError ? err.message : 'Không thể tìm kiếm hội viên. Vui lòng thử lại.'
  } finally {
    searchingMembers.value = false
  }
}

async function loadSubscriptions(memberId: string): Promise<void> {
  loadingSubs.value = true
  errorMessage.value = ''
  try {
    overview.value = await getMemberSubscriptionsByIdApi(memberId)
  } catch (err) {
    errorMessage.value =
      err instanceof ApiError ? err.message : 'Không thể tải danh sách gói tập của hội viên.'
  } finally {
    loadingSubs.value = false
  }
}

function selectMember(member: StaffMemberLookupDto): void {
  selectedMember.value = member
  successMessage.value = ''
  void loadSubscriptions(member.id)
}

function openFreezeModal(sub: SubscriptionDto): void {
  const today = getTodayVietnamDateIso()
  freezeTarget.value = sub
  freezeStartDate.value = today
  freezeEndDate.value = addDaysIso(today, 6)
  freezeReason.value = ''
  freezeError.value = ''
  successMessage.value = ''
}

function closeFreezeModal(): void {
  if (freezeSubmitting.value) return
  freezeTarget.value = null
}

async function handleConfirmFreeze(): Promise<void> {
  if (!freezeTarget.value || !selectedMember.value) return
  freezeError.value = ''

  if (!isFreezeDaysValid.value) {
    freezeError.value = 'Thời gian bảo lưu chỉ được phép từ 1 đến 30 ngày.'
    return
  }

  freezeSubmitting.value = true
  try {
    const res = await freezeSubscription(freezeTarget.value.id, {
      startDate: freezeStartDate.value,
      endDate: freezeEndDate.value,
      reason: freezeReason.value,
    })
    successMessage.value = `Đã bảo lưu gói "${res.subscription.planName ?? 'Gói hội viên'}" trong ${res.freezeRecord.actualDays} ngày. Hạn mới: ${formatDateTimeVi(res.subscription.endAt)}.`
    freezeTarget.value = null
    await loadSubscriptions(selectedMember.value.id)
  } catch (err) {
    freezeError.value =
      err instanceof ApiError ? err.message : 'Không thể bảo lưu gói hội viên. Vui lòng thử lại.'
  } finally {
    freezeSubmitting.value = false
  }
}

async function handleUnfreeze(sub: SubscriptionDto): Promise<void> {
  if (!selectedMember.value) return
  errorMessage.value = ''
  successMessage.value = ''
  unfreezingId.value = sub.id
  try {
    const res = await unfreezeSubscription(sub.id)
    successMessage.value = `Đã mở lại sớm gói "${res.subscription.planName ?? 'Gói hội viên'}". Số ngày bảo lưu thực tế: ${res.freezeRecord.actualDays} ngày. Hạn mới: ${formatDateTimeVi(res.subscription.endAt)}.`
    await loadSubscriptions(selectedMember.value.id)
  } catch (err) {
    errorMessage.value =
      err instanceof ApiError ? err.message : 'Không thể mở lại gói hội viên. Vui lòng thử lại.'
  } finally {
    unfreezingId.value = null
  }
}

function openSwitchModal(sub: SubscriptionDto): void {
  switchTarget.value = sub
  const candidates = pts.value.filter((pt) => pt.isActive && pt.id !== sub.assignedPtId)
  newPtId.value = candidates.length > 0 ? candidates[0].id : ''
  switchReason.value = ''
  switchError.value = ''
  successMessage.value = ''
}

function closeSwitchModal(): void {
  if (switchSubmitting.value) return
  switchTarget.value = null
}

async function handleConfirmSwitchPt(): Promise<void> {
  if (!switchTarget.value || !selectedMember.value) return
  switchError.value = ''

  if (!newPtId.value) {
    switchError.value = 'Vui lòng chọn huấn luyện viên mới.'
    return
  }
  if (!switchReason.value.trim()) {
    switchError.value = 'Vui lòng nhập lý do đổi huấn luyện viên.'
    return
  }

  switchSubmitting.value = true
  try {
    const res = await switchPt(switchTarget.value.id, {
      newPtId: newPtId.value,
      reason: switchReason.value,
    })
    successMessage.value = `Đã chuyển PT phụ trách từ "${res.reassignment.oldPtName ?? 'PT cũ'}" sang "${res.reassignment.newPtName ?? 'PT mới'}". Hoa hồng gói PT đã được cập nhật cho PT mới.`
    switchTarget.value = null
    await loadSubscriptions(selectedMember.value.id)
  } catch (err) {
    switchError.value =
      err instanceof ApiError ? err.message : 'Không thể đổi huấn luyện viên. Vui lòng thử lại.'
  } finally {
    switchSubmitting.value = false
  }
}

onMounted(async () => {
  try {
    pts.value = await listPublicPtsApi()
  } catch {
    pts.value = []
  }
  await handleSearchMembers()
})
</script>

<template>
  <div class="space-y-6">
    <div>
      <h2 class="text-xl font-bold tracking-tight text-slate-900">Bảo lưu &amp; Đổi PT phụ trách</h2>
      <p class="text-sm text-slate-600">
        Bảo lưu gói hội viên từ 3 tháng (tối đa 1 lần, 1–30 ngày, tách biệt hoàn toàn với khóa tài
        khoản) hoặc chuyển đổi PT phụ trách khi gói PT còn buổi.
      </p>
    </div>

    <UiAlert v-if="errorMessage" variant="destructive">{{ errorMessage }}</UiAlert>
    <UiAlert v-if="successMessage" variant="success">{{ successMessage }}</UiAlert>

    <div class="grid gap-6 lg:grid-cols-12">
      <!-- Member Search Column -->
      <UiCard class="lg:col-span-4">
        <template #header>
          <div class="flex items-center gap-2">
            <Search class="h-5 w-5 text-sky-600" aria-hidden="true" />
            <h3 class="text-base font-bold text-slate-900">Tra cứu hội viên</h3>
          </div>
        </template>

        <form class="flex gap-2" @submit.prevent="handleSearchMembers">
          <UiInput
            v-model="searchQuery"
            placeholder="Tên, email hoặc SĐT..."
            class="flex-1"
          />
          <UiButton type="submit" variant="secondary" :disabled="searchingMembers">
            <Loader2 v-if="searchingMembers" class="h-4 w-4 animate-spin" aria-hidden="true" />
            <Search v-else class="h-4 w-4" aria-hidden="true" />
          </UiButton>
        </form>

        <div class="mt-4 max-h-96 space-y-2 overflow-y-auto pr-1">
          <button
            v-for="member in members"
            :key="member.id"
            type="button"
            class="flex w-full cursor-pointer items-start justify-between gap-2 rounded-xl border p-3 text-left transition-colors"
            :class="
              selectedMember?.id === member.id
                ? 'border-sky-500 bg-sky-50 ring-1 ring-sky-500'
                : 'border-slate-200 bg-white hover:bg-slate-50'
            "
            @click="selectMember(member)"
          >
            <div class="min-w-0">
              <p class="truncate text-sm font-semibold text-slate-900">{{ member.fullName }}</p>
              <p class="truncate text-xs text-slate-500">
                {{ member.phone ?? member.email ?? 'Chưa cập nhật liên hệ' }}
              </p>
            </div>
            <UserCheck
              v-if="selectedMember?.id === member.id"
              class="h-4 w-4 shrink-0 text-sky-600"
              aria-hidden="true"
            />
          </button>

          <p
            v-if="!searchingMembers && members.length === 0"
            class="py-6 text-center text-sm text-slate-500"
          >
            Không tìm thấy hội viên phù hợp.
          </p>
        </div>
      </UiCard>

      <!-- Subscriptions Panel -->
      <div class="space-y-4 lg:col-span-8">
        <UiCard v-if="!selectedMember">
          <p class="py-10 text-center text-sm text-slate-500">
            Vui lòng chọn một hội viên bên trái để xem danh sách gói tập và thực hiện bảo lưu hoặc
            đổi PT phụ trách.
          </p>
        </UiCard>

        <div
          v-else-if="loadingSubs"
          class="flex items-center justify-center gap-2 rounded-xl border border-slate-200 bg-white py-12 text-sm text-slate-500"
        >
          <Loader2 class="h-5 w-5 animate-spin text-sky-600" aria-hidden="true" />
          <span>Đang tải gói tập của {{ selectedMember.fullName }}...</span>
        </div>

        <template v-else-if="overview">
          <!-- HV Subscriptions -->
          <UiCard>
            <template #header>
              <div class="flex flex-wrap items-center justify-between gap-2">
                <h3 class="text-base font-bold text-slate-900">
                  Gói hội viên — {{ selectedMember.fullName }}
                </h3>
                <UiBadge :variant="statusVariant(overview.currentGateStatus)">
                  {{ statusLabel(overview.currentGateStatus) }}
                </UiBadge>
              </div>
            </template>

            <div v-if="overview.hvSubscriptions.length > 0" class="space-y-3">
              <div
                v-for="sub in overview.hvSubscriptions"
                :key="sub.id"
                class="flex flex-col gap-3 rounded-xl border border-slate-200 bg-slate-50 p-4 sm:flex-row sm:items-center sm:justify-between"
              >
                <div class="space-y-1">
                  <div class="flex flex-wrap items-center gap-2">
                    <span class="font-semibold text-slate-900">
                      {{ sub.planName ?? 'Gói hội viên' }}
                    </span>
                    <UiBadge :variant="statusVariant(sub.effectiveStatus)">
                      {{ statusLabel(sub.effectiveStatus) }}
                    </UiBadge>
                    <UiBadge variant="outline">
                      {{ sub.durationMonthsSnapshot }} tháng
                    </UiBadge>
                    <UiBadge v-if="sub.freezeUsed" variant="warning">Đã dùng 1 lần bảo lưu</UiBadge>
                  </div>
                  <p class="text-xs text-slate-600">
                    Hiệu lực: {{ formatDateTimeVi(sub.startAt) }} → {{ formatDateTimeVi(sub.endAt) }}
                  </p>
                  <p v-if="sub.frozenAt" class="text-xs text-amber-700">
                    Bắt đầu bảo lưu lúc: {{ formatDateTimeVi(sub.frozenAt) }}
                  </p>
                  <p
                    v-if="sub.effectiveStatus === 'Active' && sub.durationMonthsSnapshot < 3"
                    class="text-xs text-slate-500"
                  >
                    Chỉ gói từ 3 tháng trở lên mới đủ điều kiện bảo lưu.
                  </p>
                </div>

                <div class="flex shrink-0 gap-2">
                  <UiButton
                    v-if="
                      sub.status === 'Active' &&
                      sub.effectiveStatus === 'Active' &&
                      sub.durationMonthsSnapshot >= 3 &&
                      !sub.freezeUsed
                    "
                    size="sm"
                    variant="outline"
                    @click="openFreezeModal(sub)"
                  >
                    <PauseCircle class="h-4 w-4 text-amber-600" aria-hidden="true" />
                    <span>Bảo lưu</span>
                  </UiButton>

                  <UiButton
                    v-if="sub.status === 'Frozen'"
                    size="sm"
                    :disabled="unfreezingId === sub.id"
                    @click="handleUnfreeze(sub)"
                  >
                    <Loader2
                      v-if="unfreezingId === sub.id"
                      class="h-4 w-4 animate-spin"
                      aria-hidden="true"
                    />
                    <PlayCircle v-else class="h-4 w-4" aria-hidden="true" />
                    <span>Mở lại sớm</span>
                  </UiButton>
                </div>
              </div>
            </div>
            <p v-else class="text-sm text-slate-500">Hội viên chưa có gói hội viên nào.</p>
          </UiCard>

          <!-- PT Subscriptions -->
          <UiCard>
            <template #header>
              <h3 class="text-base font-bold text-slate-900">Gói PT cá nhân</h3>
            </template>

            <div v-if="overview.ptSubscriptions.length > 0" class="space-y-3">
              <div
                v-for="sub in overview.ptSubscriptions"
                :key="sub.id"
                class="flex flex-col gap-3 rounded-xl border border-slate-200 bg-slate-50 p-4 sm:flex-row sm:items-center sm:justify-between"
              >
                <div class="space-y-1">
                  <div class="flex flex-wrap items-center gap-2">
                    <span class="font-semibold text-slate-900">
                      {{ sub.planName ?? 'Gói PT' }}
                    </span>
                    <UiBadge :variant="statusVariant(sub.effectiveStatus)">
                      {{ statusLabel(sub.effectiveStatus) }}
                    </UiBadge>
                  </div>
                  <p class="text-xs text-slate-600">
                    PT phụ trách hiện tại:
                    <strong>{{ sub.assignedPtName ?? resolvePtName(sub.assignedPtId) }}</strong>
                    · PT nhận hoa hồng gói:
                    <strong>{{ resolvePtName(sub.sellerPtId) }}</strong>
                    ({{ sub.commissionRateSnapshot }}%)
                  </p>
                  <p class="text-xs text-slate-600">
                    Còn lại: <strong>{{ sub.remainingSessions ?? 0 }}</strong> /
                    {{ sub.totalSessions ?? 0 }} buổi · Hạn dùng: {{ formatDateTimeVi(sub.endAt) }}
                  </p>
                </div>

                <div class="shrink-0">
                  <UiButton
                    v-if="sub.effectiveStatus === 'Active' && (sub.remainingSessions ?? 0) > 0"
                    size="sm"
                    variant="outline"
                    @click="openSwitchModal(sub)"
                  >
                    <ArrowLeftRight class="h-4 w-4 text-sky-600" aria-hidden="true" />
                    <span>Đổi PT phụ trách</span>
                  </UiButton>
                </div>
              </div>
            </div>
            <p v-else class="text-sm text-slate-500">Hội viên chưa có gói PT nào.</p>
          </UiCard>
        </template>
      </div>
    </div>

    <!-- Freeze Modal -->
    <div
      v-if="freezeTarget"
      class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/50 p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="freeze-modal-title"
    >
      <div class="w-full max-w-md rounded-2xl bg-white p-6 shadow-xl">
        <div class="flex items-start justify-between gap-3">
          <div>
            <h3 id="freeze-modal-title" class="text-lg font-bold text-slate-900">
              Bảo lưu gói hội viên
            </h3>
            <p class="mt-0.5 text-xs text-slate-500">
              {{ freezeTarget.planName ?? 'Gói hội viên' }} · Tối đa 1 lần / gói, 1–30 ngày
            </p>
          </div>
          <button
            type="button"
            class="flex h-8 w-8 cursor-pointer items-center justify-center rounded-lg text-slate-500 hover:bg-slate-100"
            aria-label="Đóng"
            @click="closeFreezeModal"
          >
            <X class="h-4 w-4" aria-hidden="true" />
          </button>
        </div>

        <form class="mt-4 space-y-4" @submit.prevent="handleConfirmFreeze">
          <div class="grid grid-cols-2 gap-3">
            <div class="space-y-1">
              <label for="freeze-start" class="block text-xs font-medium text-slate-700">
                Từ ngày
              </label>
              <input
                id="freeze-start"
                v-model="freezeStartDate"
                type="date"
                class="flex min-h-10 w-full rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus-visible:border-sky-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-sky-600/25"
              />
            </div>
            <div class="space-y-1">
              <label for="freeze-end" class="block text-xs font-medium text-slate-700">
                Đến ngày
              </label>
              <input
                id="freeze-end"
                v-model="freezeEndDate"
                type="date"
                class="flex min-h-10 w-full rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus-visible:border-sky-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-sky-600/25"
              />
            </div>
          </div>

          <div
            class="rounded-lg border px-3 py-2 text-xs"
            :class="
              isFreezeDaysValid
                ? 'border-sky-200 bg-sky-50 text-sky-900'
                : 'border-red-200 bg-red-50 text-red-800'
            "
          >
            Số ngày bảo lưu tính cả ngày đầu &amp; cuối:
            <strong>{{ freezeRequestedDays }} ngày</strong>
            <span v-if="!isFreezeDaysValid"> (phải nằm trong khoảng 1–30 ngày)</span>
          </div>

          <div class="space-y-1">
            <label for="freeze-reason" class="block text-xs font-medium text-slate-700">
              Lý do bảo lưu (không bắt buộc)
            </label>
            <textarea
              id="freeze-reason"
              v-model="freezeReason"
              rows="3"
              maxlength="500"
              placeholder="VD: Đi công tác dài ngày, chấn thương cần nghỉ ngơi..."
              class="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm text-slate-900 focus-visible:border-sky-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-sky-600/25"
            />
          </div>

          <UiAlert v-if="freezeError" variant="destructive">{{ freezeError }}</UiAlert>

          <div class="flex justify-end gap-2 pt-1">
            <UiButton type="button" variant="outline" :disabled="freezeSubmitting" @click="closeFreezeModal">
              Hủy
            </UiButton>
            <UiButton type="submit" :disabled="freezeSubmitting || !isFreezeDaysValid">
              <Loader2 v-if="freezeSubmitting" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <span>Xác nhận bảo lưu</span>
            </UiButton>
          </div>
        </form>
      </div>
    </div>

    <!-- Switch PT Modal -->
    <div
      v-if="switchTarget"
      class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/50 p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="switch-pt-modal-title"
    >
      <div class="w-full max-w-md rounded-2xl bg-white p-6 shadow-xl">
        <div class="flex items-start justify-between gap-3">
          <div>
            <h3 id="switch-pt-modal-title" class="text-lg font-bold text-slate-900">
              Đổi huấn luyện viên phụ trách
            </h3>
            <p class="mt-0.5 text-xs text-slate-500">
              {{ switchTarget.planName ?? 'Gói PT' }} · Hiện tại:
              {{ switchTarget.assignedPtName ?? resolvePtName(switchTarget.assignedPtId) }}
            </p>
          </div>
          <button
            type="button"
            class="flex h-8 w-8 cursor-pointer items-center justify-center rounded-lg text-slate-500 hover:bg-slate-100"
            aria-label="Đóng"
            @click="closeSwitchModal"
          >
            <X class="h-4 w-4" aria-hidden="true" />
          </button>
        </div>

        <UiAlert variant="info" class="mt-4">
          Lưu ý: Khi đổi PT, hoa hồng của gói PT này sẽ được chuyển sang cho PT mới (theo tỷ lệ hoa
          hồng của PT mới hoặc cấu hình gói). Nếu bảng lương tháng trước chưa chốt, hãy tính lại kỳ
          lương để cập nhật.
        </UiAlert>

        <form class="mt-4 space-y-4" @submit.prevent="handleConfirmSwitchPt">
          <div class="space-y-1">
            <label for="switch-new-pt" class="block text-xs font-medium text-slate-700">
              Huấn luyện viên mới
            </label>
            <select
              id="switch-new-pt"
              v-model="newPtId"
              class="flex min-h-10 w-full rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus-visible:border-sky-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-sky-600/25"
            >
              <option v-if="availableNewPts.length === 0" value="">
                Không có huấn luyện viên khác khả dụng
              </option>
              <option v-for="pt in availableNewPts" :key="pt.id" :value="pt.id">
                {{ pt.fullName }} ({{ pt.tier }})
              </option>
            </select>
          </div>

          <div class="space-y-1">
            <label for="switch-reason" class="block text-xs font-medium text-slate-700">
              Lý do đổi PT <span class="text-red-600">*</span>
            </label>
            <textarea
              id="switch-reason"
              v-model="switchReason"
              rows="3"
              maxlength="500"
              placeholder="VD: PT cũ nghỉ phép dài hạn, hội viên yêu cầu đổi khung giờ..."
              class="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm text-slate-900 focus-visible:border-sky-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-sky-600/25"
            />
          </div>

          <UiAlert v-if="switchError" variant="destructive">{{ switchError }}</UiAlert>

          <div class="flex justify-end gap-2 pt-1">
            <UiButton type="button" variant="outline" :disabled="switchSubmitting" @click="closeSwitchModal">
              Hủy
            </UiButton>
            <UiButton
              type="submit"
              :disabled="switchSubmitting || !newPtId || !switchReason.trim()"
            >
              <Loader2 v-if="switchSubmitting" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <span>Xác nhận đổi PT</span>
            </UiButton>
          </div>
        </form>
      </div>
    </div>
  </div>
</template>
