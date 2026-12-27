<script setup lang="ts">
import {
  AlertTriangle,
  Calculator,
  ChevronDown,
  ChevronUp,
  Gavel,
  Loader2,
  Lock,
  Plus,
  RefreshCw,
  ShieldAlert,
  ShieldCheck,
  Wallet,
  X,
} from 'lucide-vue-next'
import { computed, onMounted, ref, watch } from 'vue'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import UiInput from '@/components/ui/UiInput.vue'
import { formatDateTimeVi, formatVnd } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  adminResolveBookingApi,
  getBookingStatusLabelVi,
  getBookingStatusVariant,
  listDisputedBookingsApi,
  type AdminResolveOutcome,
  type PtBookingDto,
} from '@/services/bookingApi'
import {
  addPayrollAdjustmentApi,
  formatPointsVi,
  generatePayrollApi,
  getCurrentVietnamYearMonth,
  getLineKindVariant,
  getNextYearMonth,
  getPayrollStatusVariant,
  getRiskLevelBadgeLabel,
  getRiskLevelVariant,
  listAdminPayrollApi,
  listAdminViolationsApi,
  lockPayrollPeriodApi,
  waiveViolationApi,
  type PayrollPeriodDto,
  type PtViolationDto,
  type PtViolationListResponse,
} from '@/services/payrollApi'
import { listPtsApi, type PtSummaryDto } from '@/services/profileApi'

type AdminPayrollTab = 'payroll' | 'disputes' | 'violations'

const activeTab = ref<AdminPayrollTab>('payroll')
const selectedMonth = ref(getCurrentVietnamYearMonth())
const violationMonth = ref('')

const loadingPayroll = ref(false)
const generatingPayroll = ref(false)
const lockingPeriodId = ref('')
const loadingDisputes = ref(false)
const loadingViolations = ref(false)

const errorMessage = ref('')
const successMessage = ref('')

const payrollPeriods = ref<PayrollPeriodDto[]>([])
const ptDirectory = ref<PtSummaryDto[]>([])
const expandedPeriodIds = ref<string[]>([])
const disputedBookings = ref<PtBookingDto[]>([])
const violationsData = ref<PtViolationListResponse>({
  items: [],
  summaries: [],
  totalActivePoints: 0,
  highestRiskLevel: 'Normal',
  highestRiskLevelLabel: 'Bình thường',
})

// Modal chốt kỳ lương
const lockConfirmPeriod = ref<PayrollPeriodDto | null>(null)

// Modal thêm bù trừ kỳ sau
const adjustmentModalOpen = ref(false)
const adjustmentPtId = ref('')
const adjustmentTargetMonth = ref(getNextYearMonth(selectedMonth.value))
const adjustmentAmount = ref('')
const adjustmentDescription = ref('')
const adjustmentSubmitting = ref(false)
const adjustmentError = ref('')

// Modal phân xử khiếu nại
const resolveModalBooking = ref<PtBookingDto | null>(null)
const resolveOutcome = ref<AdminResolveOutcome>('RefundMember')
const resolveRecordViolation = ref(false)
const resolveNote = ref('')
const resolveSubmitting = ref(false)
const resolveError = ref('')

// Modal miễn trừ vi phạm
const waiveModalViolation = ref<PtViolationDto | null>(null)
const waiveReason = ref('')
const waiveSubmitting = ref(false)
const waiveError = ref('')

const totalPayrollFund = computed(() =>
  payrollPeriods.value.reduce((acc, p) => acc + p.totalVnd, 0),
)
const totalSessionPay = computed(() =>
  payrollPeriods.value.reduce((acc, p) => acc + p.sessionPayVnd, 0),
)
const totalCommission = computed(() =>
  payrollPeriods.value.reduce((acc, p) => acc + p.commissionVnd, 0),
)
const lockedCount = computed(() =>
  payrollPeriods.value.filter((p) => p.status === 'Locked').length,
)

const availablePtOptions = computed(() => {
  const seen = new Map<string, string>()
  for (const pt of ptDirectory.value) {
    seen.set(pt.userId, pt.fullName || pt.email || pt.userId)
  }
  for (const period of payrollPeriods.value) {
    if (!seen.has(period.ptId)) {
      seen.set(period.ptId, period.ptName || period.ptEmail || period.ptId)
    }
  }
  for (const summary of violationsData.value.summaries) {
    if (!seen.has(summary.ptId)) {
      seen.set(summary.ptId, summary.ptName || summary.ptId)
    }
  }
  return Array.from(seen.entries()).map(([id, name]) => ({ id, name }))
})

watch(resolveOutcome, (next) => {
  if (next === 'CompleteSession') {
    resolveRecordViolation.value = false
  }
})

function extractError(error: unknown, fallback: string): string {
  if (error instanceof ApiError) {
    return error.message
  }
  if (error instanceof Error && error.message.trim().length > 0) {
    return error.message
  }
  return fallback
}

function clearAlerts(): void {
  errorMessage.value = ''
  successMessage.value = ''
}

function isExpanded(periodId: string): boolean {
  return expandedPeriodIds.value.includes(periodId)
}

function toggleExpand(periodId: string): void {
  if (isExpanded(periodId)) {
    expandedPeriodIds.value = expandedPeriodIds.value.filter((id) => id !== periodId)
  } else {
    expandedPeriodIds.value = [...expandedPeriodIds.value, periodId]
  }
}

async function loadPayroll(): Promise<void> {
  loadingPayroll.value = true
  try {
    payrollPeriods.value = await listAdminPayrollApi(selectedMonth.value || undefined)
  } catch (error) {
    errorMessage.value = extractError(error, 'Không thể tải bảng lương tháng.')
  } finally {
    loadingPayroll.value = false
  }
}

async function handleGeneratePayroll(): Promise<void> {
  clearAlerts()
  if (!selectedMonth.value) {
    errorMessage.value = 'Vui lòng chọn tháng cần tính bảng lương.'
    return
  }
  generatingPayroll.value = true
  try {
    payrollPeriods.value = await generatePayrollApi(selectedMonth.value)
    successMessage.value = `Đã tính bảng lương kỳ ${selectedMonth.value}. Các kỳ đã chốt được giữ nguyên bất biến.`
  } catch (error) {
    errorMessage.value = extractError(error, 'Không thể tính bảng lương tháng.')
  } finally {
    generatingPayroll.value = false
  }
}

function openLockModal(period: PayrollPeriodDto): void {
  clearAlerts()
  lockConfirmPeriod.value = period
}

function closeLockModal(): void {
  lockConfirmPeriod.value = null
}

async function confirmLockPeriod(): Promise<void> {
  const period = lockConfirmPeriod.value
  if (!period) return
  lockingPeriodId.value = period.id
  errorMessage.value = ''
  try {
    const updated = await lockPayrollPeriodApi(period.id)
    payrollPeriods.value = payrollPeriods.value.map((p) => (p.id === updated.id ? updated : p))
    successMessage.value = `Đã chốt kỳ lương ${updated.yearMonth} của ${updated.ptName}.`
    closeLockModal()
  } catch (error) {
    errorMessage.value = extractError(error, 'Không thể chốt kỳ lương.')
    closeLockModal()
  } finally {
    lockingPeriodId.value = ''
  }
}

function openAdjustmentModal(period?: PayrollPeriodDto): void {
  clearAlerts()
  adjustmentError.value = ''
  adjustmentPtId.value = period?.ptId ?? availablePtOptions.value[0]?.id ?? ''
  adjustmentTargetMonth.value = getNextYearMonth(period?.yearMonth ?? selectedMonth.value)
  adjustmentAmount.value = ''
  adjustmentDescription.value = ''
  adjustmentModalOpen.value = true
}

function closeAdjustmentModal(): void {
  adjustmentModalOpen.value = false
  adjustmentError.value = ''
}

async function submitAdjustment(): Promise<void> {
  adjustmentError.value = ''
  if (!adjustmentPtId.value) {
    adjustmentError.value = 'Vui lòng chọn huấn luyện viên.'
    return
  }
  if (!/^\d{4}-(0[1-9]|1[0-2])$/.test(adjustmentTargetMonth.value.trim())) {
    adjustmentError.value = 'Vui lòng chọn kỳ lương đích hợp lệ (YYYY-MM).'
    return
  }
  const amount = Number(adjustmentAmount.value)
  if (!Number.isFinite(amount) || Math.round(amount) === 0) {
    adjustmentError.value = 'Số tiền bù trừ phải là số khác 0 VNĐ (âm để khấu trừ, dương để cộng thêm).'
    return
  }
  const description = adjustmentDescription.value.trim()
  if (!description) {
    adjustmentError.value = 'Vui lòng nhập lý do/nội dung điều chỉnh bù trừ.'
    return
  }

  adjustmentSubmitting.value = true
  try {
    const updated = await addPayrollAdjustmentApi({
      ptId: adjustmentPtId.value,
      targetYearMonth: adjustmentTargetMonth.value.trim(),
      amountVnd: Math.round(amount),
      description,
    })
    if (updated.yearMonth === selectedMonth.value) {
      const exists = payrollPeriods.value.some((p) => p.id === updated.id)
      payrollPeriods.value = exists
        ? payrollPeriods.value.map((p) => (p.id === updated.id ? updated : p))
        : [...payrollPeriods.value, updated]
    }
    successMessage.value = `Đã ghi dòng bù trừ ${formatVnd(Math.round(amount))} vào kỳ ${updated.yearMonth} của ${updated.ptName}.`
    closeAdjustmentModal()
  } catch (error) {
    adjustmentError.value = extractError(error, 'Không thể ghi dòng điều chỉnh bù trừ.')
  } finally {
    adjustmentSubmitting.value = false
  }
}

async function loadDisputes(): Promise<void> {
  loadingDisputes.value = true
  try {
    disputedBookings.value = await listDisputedBookingsApi()
  } catch (error) {
    errorMessage.value = extractError(error, 'Không thể tải danh sách khiếu nại buổi tập.')
  } finally {
    loadingDisputes.value = false
  }
}

function openResolveModal(booking: PtBookingDto): void {
  clearAlerts()
  resolveModalBooking.value = booking
  resolveOutcome.value = 'RefundMember'
  resolveRecordViolation.value = booking.status === 'PtNoShowPendingResolution'
  resolveNote.value = ''
  resolveError.value = ''
}

function closeResolveModal(): void {
  resolveModalBooking.value = null
  resolveError.value = ''
}

async function submitResolveDispute(): Promise<void> {
  const booking = resolveModalBooking.value
  if (!booking) return
  resolveError.value = ''
  const note = resolveNote.value.trim()
  if (!note) {
    resolveError.value = 'Bắt buộc phải nhập lý do/ghi chú phân xử.'
    return
  }

  resolveSubmitting.value = true
  try {
    await adminResolveBookingApi(booking.id, {
      outcome: resolveOutcome.value,
      recordPtNoShowViolation: resolveRecordViolation.value,
      note,
    })
    disputedBookings.value = disputedBookings.value.filter((b) => b.id !== booking.id)
    successMessage.value = `Đã phân xử khiếu nại buổi tập của ${booking.memberName} (${booking.ptName}).`
    closeResolveModal()
    if (resolveRecordViolation.value) {
      await loadViolations()
    }
  } catch (error) {
    resolveError.value = extractError(error, 'Không thể phân xử khiếu nại.')
  } finally {
    resolveSubmitting.value = false
  }
}

async function loadViolations(): Promise<void> {
  loadingViolations.value = true
  try {
    violationsData.value = await listAdminViolationsApi({
      yearMonth: violationMonth.value || undefined,
    })
  } catch (error) {
    errorMessage.value = extractError(error, 'Không thể tải sổ vi phạm PT.')
  } finally {
    loadingViolations.value = false
  }
}

function openWaiveModal(violation: PtViolationDto): void {
  clearAlerts()
  waiveModalViolation.value = violation
  waiveReason.value = ''
  waiveError.value = ''
}

function closeWaiveModal(): void {
  waiveModalViolation.value = null
  waiveError.value = ''
}

async function submitWaiveViolation(): Promise<void> {
  const violation = waiveModalViolation.value
  if (!violation) return
  waiveError.value = ''
  const reason = waiveReason.value.trim()
  if (!reason) {
    waiveError.value = 'Bắt buộc phải nhập lý do miễn trừ vi phạm.'
    return
  }

  waiveSubmitting.value = true
  try {
    await waiveViolationApi(violation.id, reason)
    successMessage.value = `Đã miễn trừ vi phạm của ${violation.ptName} và ghi nhật ký kiểm toán.`
    closeWaiveModal()
    await loadViolations()
  } catch (error) {
    waiveError.value = extractError(error, 'Không thể miễn trừ vi phạm.')
  } finally {
    waiveSubmitting.value = false
  }
}

async function refreshCurrentTab(): Promise<void> {
  clearAlerts()
  if (activeTab.value === 'payroll') {
    await loadPayroll()
  } else if (activeTab.value === 'disputes') {
    await loadDisputes()
  } else {
    await loadViolations()
  }
}

async function switchTab(tab: AdminPayrollTab): Promise<void> {
  activeTab.value = tab
  clearAlerts()
  if (tab === 'payroll' && payrollPeriods.value.length === 0) {
    await loadPayroll()
  } else if (tab === 'disputes') {
    await loadDisputes()
  } else if (tab === 'violations') {
    await loadViolations()
  }
}

onMounted(async () => {
  await Promise.all([
    loadPayroll(),
    loadDisputes(),
    loadViolations(),
    listPtsApi({ isActive: true, page: 1, pageSize: 100 })
      .then((res) => {
        ptDirectory.value = res.items
      })
      .catch(() => null),
  ])
})
</script>

<template>
  <div class="space-y-6">
    <!-- Header Tabs -->
    <div class="flex flex-col gap-4 sm:flex-row sm:items-center sm:justify-between">
      <div class="flex flex-wrap gap-2" role="tablist" aria-label="Quản lý lương và vi phạm PT">
        <button
          type="button"
          role="tab"
          :aria-selected="activeTab === 'payroll'"
          class="inline-flex min-h-11 cursor-pointer items-center gap-2 rounded-xl border px-4 py-2 text-sm font-semibold transition-colors"
          :class="
            activeTab === 'payroll'
              ? 'border-emerald-600 bg-emerald-600 text-white shadow-xs'
              : 'border-slate-200 bg-white text-slate-700 hover:bg-slate-50'
          "
          @click="switchTab('payroll')"
        >
          <Wallet class="h-4 w-4" aria-hidden="true" />
          <span>Bảng lương tháng</span>
        </button>

        <button
          type="button"
          role="tab"
          :aria-selected="activeTab === 'disputes'"
          class="inline-flex min-h-11 cursor-pointer items-center gap-2 rounded-xl border px-4 py-2 text-sm font-semibold transition-colors"
          :class="
            activeTab === 'disputes'
              ? 'border-amber-600 bg-amber-600 text-white shadow-xs'
              : 'border-slate-200 bg-white text-slate-700 hover:bg-slate-50'
          "
          @click="switchTab('disputes')"
        >
          <Gavel class="h-4 w-4" aria-hidden="true" />
          <span>Khiếu nại buổi tập</span>
          <UiBadge
            v-if="disputedBookings.length > 0"
            :variant="activeTab === 'disputes' ? 'secondary' : 'warning'"
          >
            {{ disputedBookings.length }}
          </UiBadge>
        </button>

        <button
          type="button"
          role="tab"
          :aria-selected="activeTab === 'violations'"
          class="inline-flex min-h-11 cursor-pointer items-center gap-2 rounded-xl border px-4 py-2 text-sm font-semibold transition-colors"
          :class="
            activeTab === 'violations'
              ? 'border-red-600 bg-red-600 text-white shadow-xs'
              : 'border-slate-200 bg-white text-slate-700 hover:bg-slate-50'
          "
          @click="switchTab('violations')"
        >
          <ShieldAlert class="h-4 w-4" aria-hidden="true" />
          <span>Sổ vi phạm PT</span>
        </button>
      </div>

      <UiButton variant="outline" @click="refreshCurrentTab">
        <RefreshCw class="h-4 w-4" aria-hidden="true" />
        <span>Làm mới</span>
      </UiButton>
    </div>

    <UiAlert v-if="errorMessage" variant="destructive">
      <AlertTriangle class="h-4 w-4 shrink-0" aria-hidden="true" />
      <span>{{ errorMessage }}</span>
    </UiAlert>
    <UiAlert v-if="successMessage" variant="success">
      <ShieldCheck class="h-4 w-4 shrink-0" aria-hidden="true" />
      <span>{{ successMessage }}</span>
    </UiAlert>

    <!-- TAB 1: BẢNG LƯƠNG THÁNG -->
    <div v-if="activeTab === 'payroll'" class="space-y-5">
      <UiCard class="p-4 sm:p-5">
        <div class="flex flex-col gap-3 lg:flex-row lg:items-end lg:justify-between">
          <div class="flex flex-col gap-2 sm:flex-row sm:items-end">
            <div class="space-y-1.5">
              <label for="admin-payroll-month" class="block text-sm font-medium text-slate-700">
                Chọn kỳ lương (Tháng/Năm VN)
              </label>
              <input
                id="admin-payroll-month"
                v-model="selectedMonth"
                type="month"
                class="min-h-11 rounded-xl border border-slate-300 bg-white px-3.5 text-sm text-slate-900 focus:border-emerald-500 focus:ring-2 focus:ring-emerald-500/20 focus:outline-none"
                @change="loadPayroll"
              />
            </div>
            <UiButton
              :disabled="generatingPayroll || !selectedMonth"
              @click="handleGeneratePayroll"
            >
              <Loader2 v-if="generatingPayroll" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <Calculator v-else class="h-4 w-4" aria-hidden="true" />
              <span>Tính bảng lương</span>
            </UiButton>
          </div>

          <UiButton
            variant="outline"
            :disabled="availablePtOptions.length === 0"
            @click="openAdjustmentModal()"
          >
            <Plus class="h-4 w-4" aria-hidden="true" />
            <span>Thêm bù trừ kỳ sau</span>
          </UiButton>
        </div>
      </UiCard>

      <!-- KPI Cards -->
      <div class="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <UiCard class="p-4">
          <p class="text-xs font-medium text-slate-500">Tổng thực lĩnh kỳ {{ selectedMonth }}</p>
          <p class="mt-1 text-xl font-bold text-emerald-700">{{ formatVnd(totalPayrollFund) }}</p>
        </UiCard>
        <UiCard class="p-4">
          <p class="text-xs font-medium text-slate-500">Tổng tiền buổi hợp lệ</p>
          <p class="mt-1 text-xl font-bold text-slate-900">{{ formatVnd(totalSessionPay) }}</p>
        </UiCard>
        <UiCard class="p-4">
          <p class="text-xs font-medium text-slate-500">Tổng hoa hồng thực thu</p>
          <p class="mt-1 text-xl font-bold text-slate-900">{{ formatVnd(totalCommission) }}</p>
        </UiCard>
        <UiCard class="p-4">
          <p class="text-xs font-medium text-slate-500">Kỳ đã chốt / Tổng PT</p>
          <p class="mt-1 text-xl font-bold text-slate-900">
            {{ lockedCount }} / {{ payrollPeriods.length }}
          </p>
        </UiCard>
      </div>

      <!-- Payroll Table -->
      <UiCard class="overflow-hidden">
        <div v-if="loadingPayroll" class="flex items-center justify-center gap-2 py-12 text-slate-500">
          <Loader2 class="h-5 w-5 animate-spin" aria-hidden="true" />
          <span>Đang tải bảng lương...</span>
        </div>

        <div
          v-else-if="payrollPeriods.length === 0"
          class="px-6 py-12 text-center text-sm text-slate-500"
        >
          Chưa có dữ liệu bảng lương cho kỳ {{ selectedMonth }}. Nhấn <strong>Tính bảng lương</strong> để tổng hợp từ dữ liệu buổi tập và hóa đơn thực thu.
        </div>

        <div v-else class="overflow-x-auto">
          <table class="min-w-full divide-y divide-slate-200 text-sm">
            <thead class="bg-slate-50 text-left text-xs font-semibold tracking-wide text-slate-600 uppercase">
              <tr>
                <th class="px-4 py-3">Huấn luyện viên</th>
                <th class="px-3 py-3 text-right">Lương cứng</th>
                <th class="px-3 py-3 text-center">Buổi hợp lệ</th>
                <th class="px-3 py-3 text-right">Tiền buổi</th>
                <th class="px-3 py-3 text-right">Hoa hồng</th>
                <th class="px-3 py-3 text-right">Bù trừ</th>
                <th class="px-3 py-3 text-right">Tổng thực lĩnh</th>
                <th class="px-3 py-3 text-center">Trạng thái</th>
                <th class="px-4 py-3 text-right">Thao tác</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-slate-200 bg-white">
              <template v-for="period in payrollPeriods" :key="period.id">
                <tr class="hover:bg-slate-50/80">
                  <td class="px-4 py-3.5">
                    <div class="font-semibold text-slate-900">{{ period.ptName }}</div>
                    <div v-if="period.ptEmail" class="text-xs text-slate-500">
                      {{ period.ptEmail }}
                    </div>
                  </td>
                  <td class="px-3 py-3.5 text-right whitespace-nowrap text-slate-700">
                    {{ formatVnd(period.baseSalaryVnd) }}
                  </td>
                  <td class="px-3 py-3.5 text-center font-medium text-slate-900">
                    {{ period.payableSessionsCount }}
                  </td>
                  <td class="px-3 py-3.5 text-right whitespace-nowrap text-slate-700">
                    {{ formatVnd(period.sessionPayVnd) }}
                  </td>
                  <td class="px-3 py-3.5 text-right whitespace-nowrap text-slate-700">
                    {{ formatVnd(period.commissionVnd) }}
                  </td>
                  <td
                    class="px-3 py-3.5 text-right whitespace-nowrap font-medium"
                    :class="
                      period.adjustmentVnd > 0
                        ? 'text-emerald-700'
                        : period.adjustmentVnd < 0
                          ? 'text-red-600'
                          : 'text-slate-500'
                    "
                  >
                    {{ formatVnd(period.adjustmentVnd) }}
                  </td>
                  <td class="px-3 py-3.5 text-right whitespace-nowrap font-bold text-slate-900">
                    {{ formatVnd(period.totalVnd) }}
                  </td>
                  <td class="px-3 py-3.5 text-center">
                    <UiBadge :variant="getPayrollStatusVariant(period.status)">
                      <Lock v-if="period.status === 'Locked'" class="h-3 w-3" aria-hidden="true" />
                      <span>{{ period.statusLabel }}</span>
                    </UiBadge>
                  </td>
                  <td class="px-4 py-3.5 text-right whitespace-nowrap">
                    <div class="inline-flex items-center justify-end gap-1.5">
                      <UiButton
                        variant="outline"
                        size="sm"
                        @click="toggleExpand(period.id)"
                      >
                        <ChevronUp v-if="isExpanded(period.id)" class="h-3.5 w-3.5" aria-hidden="true" />
                        <ChevronDown v-else class="h-3.5 w-3.5" aria-hidden="true" />
                        <span>Chi tiết ({{ period.lines.length }})</span>
                      </UiButton>
                      <UiButton
                        v-if="period.status !== 'Locked'"
                        variant="default"
                        size="sm"
                        :disabled="lockingPeriodId === period.id"
                        @click="openLockModal(period)"
                      >
                        <Lock class="h-3.5 w-3.5" aria-hidden="true" />
                        <span>Chốt kỳ</span>
                      </UiButton>
                      <UiButton
                        variant="outline"
                        size="sm"
                        @click="openAdjustmentModal(period)"
                      >
                        <Plus class="h-3.5 w-3.5" aria-hidden="true" />
                        <span>Bù trừ</span>
                      </UiButton>
                    </div>
                  </td>
                </tr>

                <!-- Expanded Lines Detail -->
                <tr v-if="isExpanded(period.id)" class="bg-slate-50/70">
                  <td colspan="9" class="px-4 py-4">
                    <div class="space-y-2">
                      <div class="flex flex-wrap items-center justify-between gap-2 text-xs text-slate-600">
                        <span class="font-semibold text-slate-800">
                          Chi tiết dòng lương kỳ {{ period.yearMonth }} — {{ period.ptName }}
                        </span>
                        <span v-if="period.lockedAt">
                          Đã chốt lúc {{ formatDateTimeVi(period.lockedAt) }}
                        </span>
                      </div>

                      <div
                        v-if="period.lines.length === 0"
                        class="rounded-lg border border-dashed border-slate-300 bg-white px-4 py-3 text-xs text-slate-500"
                      >
                        Chưa có dòng phát sinh (chỉ có lương cứng cơ bản).
                      </div>

                      <div v-else class="divide-y divide-slate-200 rounded-xl border border-slate-200 bg-white">
                        <div
                          v-for="line in period.lines"
                          :key="line.id"
                          class="flex flex-col gap-2 px-4 py-2.5 sm:flex-row sm:items-center sm:justify-between"
                        >
                          <div class="min-w-0 space-y-0.5">
                            <div class="flex flex-wrap items-center gap-2">
                              <UiBadge :variant="getLineKindVariant(line.kind)">
                                {{ line.kindLabel }}
                              </UiBadge>
                              <span class="text-sm text-slate-800">{{ line.description }}</span>
                            </div>
                          </div>
                          <span
                            class="shrink-0 text-sm font-semibold whitespace-nowrap"
                            :class="line.amountVnd < 0 ? 'text-red-600' : 'text-slate-900'"
                          >
                            {{ formatVnd(line.amountVnd) }}
                          </span>
                        </div>
                      </div>
                    </div>
                  </td>
                </tr>
              </template>
            </tbody>
          </table>
        </div>
      </UiCard>
    </div>

    <!-- TAB 2: KHIẾU NẠI BUỔI TẬP -->
    <div v-else-if="activeTab === 'disputes'" class="space-y-4">
      <div v-if="loadingDisputes" class="flex items-center justify-center gap-2 py-12 text-slate-500">
        <Loader2 class="h-5 w-5 animate-spin" aria-hidden="true" />
        <span>Đang tải danh sách khiếu nại...</span>
      </div>

      <UiCard
        v-else-if="disputedBookings.length === 0"
        class="px-6 py-12 text-center text-sm text-slate-500"
      >
        Hiện không có buổi tập nào đang chờ Quản trị viên phân xử khiếu nại hoặc báo cáo PT vắng mặt.
      </UiCard>

      <div v-else class="grid gap-4">
        <UiCard
          v-for="booking in disputedBookings"
          :key="booking.id"
          class="space-y-3 p-5"
        >
          <div class="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
            <div class="space-y-1.5">
              <div class="flex flex-wrap items-center gap-2">
                <UiBadge :variant="getBookingStatusVariant(booking.status)">
                  {{ booking.statusLabel || getBookingStatusLabelVi(booking.status) }}
                </UiBadge>
                <span class="text-sm font-semibold text-slate-900">
                  {{ formatDateTimeVi(booking.startAt) }} — {{ formatDateTimeVi(booking.endAt) }}
                </span>
              </div>
              <p class="text-sm text-slate-700">
                Hội viên: <strong>{{ booking.memberName }}</strong> · PT:
                <strong>{{ booking.ptName }}</strong> · Đơn giá snapshot:
                <strong>{{ formatVnd(booking.sessionRateSnapshotVnd) }}</strong>
              </p>
              <p v-if="booking.disputeReason" class="rounded-lg bg-amber-50 px-3 py-2 text-sm text-amber-900">
                <strong>Lý do khiếu nại:</strong> {{ booking.disputeReason }}
              </p>
              <p v-if="booking.disputeDeadlineAt" class="text-xs text-slate-500">
                Hạn khiếu nại: {{ formatDateTimeVi(booking.disputeDeadlineAt) }}
              </p>
            </div>

            <UiButton @click="openResolveModal(booking)">
              <Gavel class="h-4 w-4" aria-hidden="true" />
              <span>Phân xử</span>
            </UiButton>
          </div>
        </UiCard>
      </div>
    </div>

    <!-- TAB 3: SỔ VI PHẠM PT -->
    <div v-else class="space-y-5">
      <UiCard class="p-4 sm:p-5">
        <div class="flex flex-col gap-3 sm:flex-row sm:items-end sm:justify-between">
          <div class="space-y-1.5">
            <label for="admin-violation-month" class="block text-sm font-medium text-slate-700">
              Lọc theo tháng (bỏ trống để xem tất cả)
            </label>
            <div class="flex items-center gap-2">
              <input
                id="admin-violation-month"
                v-model="violationMonth"
                type="month"
                class="min-h-11 rounded-xl border border-slate-300 bg-white px-3.5 text-sm text-slate-900 focus:border-emerald-500 focus:ring-2 focus:ring-emerald-500/20 focus:outline-none"
                @change="loadViolations"
              />
              <UiButton
                v-if="violationMonth"
                variant="outline"
                @click="
                  () => {
                    violationMonth = ''
                    loadViolations()
                  }
                "
              >
                Tất cả các tháng
              </UiButton>
            </div>
          </div>

          <div class="flex items-center gap-2">
            <span class="text-sm text-slate-600">Mức rủi ro cao nhất:</span>
            <UiBadge :variant="getRiskLevelVariant(violationsData.highestRiskLevel)">
              {{ getRiskLevelBadgeLabel(violationsData.highestRiskLevel) }}
            </UiBadge>
          </div>
        </div>
      </UiCard>

      <!-- Summaries by PT -->
      <div v-if="violationsData.summaries.length > 0" class="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
        <UiCard
          v-for="summary in violationsData.summaries"
          :key="summary.ptId"
          class="flex items-center justify-between gap-3 p-4"
        >
          <div class="min-w-0">
            <p class="truncate font-semibold text-slate-900">{{ summary.ptName }}</p>
            <p class="text-xs text-slate-500">
              {{ summary.activeCount }} hiệu lực · {{ summary.waivedCount }} đã miễn trừ
            </p>
          </div>
          <div class="text-right">
            <p class="text-lg font-bold text-slate-900">
              {{ formatPointsVi(summary.activePoints) }} điểm
            </p>
            <UiBadge :variant="getRiskLevelVariant(summary.riskLevel)">
              {{ getRiskLevelBadgeLabel(summary.riskLevel) }}
            </UiBadge>
          </div>
        </UiCard>
      </div>

      <!-- Violations Table -->
      <UiCard class="overflow-hidden">
        <div v-if="loadingViolations" class="flex items-center justify-center gap-2 py-12 text-slate-500">
          <Loader2 class="h-5 w-5 animate-spin" aria-hidden="true" />
          <span>Đang tải sổ vi phạm...</span>
        </div>

        <div
          v-else-if="violationsData.items.length === 0"
          class="px-6 py-12 text-center text-sm text-slate-500"
        >
          Không có bản ghi vi phạm nào trong bộ lọc hiện tại.
        </div>

        <div v-else class="overflow-x-auto">
          <table class="min-w-full divide-y divide-slate-200 text-sm">
            <thead class="bg-slate-50 text-left text-xs font-semibold tracking-wide text-slate-600 uppercase">
              <tr>
                <th class="px-4 py-3">Thời gian</th>
                <th class="px-3 py-3">Huấn luyện viên</th>
                <th class="px-3 py-3">Loại vi phạm</th>
                <th class="px-3 py-3 text-center">Điểm</th>
                <th class="px-3 py-3">Lý do &amp; Giải trình</th>
                <th class="px-3 py-3">Trạng thái</th>
                <th class="px-4 py-3 text-right">Thao tác</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-slate-200 bg-white">
              <tr v-for="item in violationsData.items" :key="item.id" class="align-top hover:bg-slate-50/70">
                <td class="px-4 py-3.5 whitespace-nowrap text-xs text-slate-600">
                  <div>{{ formatDateTimeVi(item.createdAt) }}</div>
                  <div class="mt-0.5 text-[11px] text-slate-400">
                    Hạn giải trình: {{ formatDateTimeVi(item.explanationDeadlineAt) }}
                  </div>
                </td>
                <td class="px-3 py-3.5 font-medium text-slate-900">
                  {{ item.ptName }}
                </td>
                <td class="px-3 py-3.5 whitespace-nowrap text-slate-800">
                  {{ item.violationTypeLabel }}
                </td>
                <td class="px-3 py-3.5 text-center font-bold whitespace-nowrap" :class="item.isWaived ? 'text-slate-400 line-through' : 'text-red-600'">
                  {{ formatPointsVi(item.points) }}
                </td>
                <td class="max-w-sm px-3 py-3.5 space-y-1.5">
                  <p class="text-slate-800">{{ item.reason }}</p>
                  <p v-if="item.explanation" class="rounded-lg bg-slate-100 px-2.5 py-1.5 text-xs text-slate-700">
                    <strong>Giải trình PT:</strong> {{ item.explanation }}
                    <span v-if="item.explanationSubmittedAt" class="block text-[11px] text-slate-500">
                      Gửi lúc {{ formatDateTimeVi(item.explanationSubmittedAt) }}
                    </span>
                  </p>
                  <p v-if="item.isWaived && item.waiveReason" class="rounded-lg bg-emerald-50 px-2.5 py-1.5 text-xs text-emerald-800">
                    <strong>Lý do miễn trừ:</strong> {{ item.waiveReason }}
                    <span v-if="item.waivedAt" class="block text-[11px] text-emerald-700">
                      {{ item.waivedByUserName || 'Admin' }} · {{ formatDateTimeVi(item.waivedAt) }}
                    </span>
                  </p>
                </td>
                <td class="px-3 py-3.5 whitespace-nowrap">
                  <UiBadge :variant="item.isWaived ? 'success' : 'destructive'">
                    {{ item.isWaived ? 'Đã miễn trừ' : 'Đang hiệu lực' }}
                  </UiBadge>
                </td>
                <td class="px-4 py-3.5 text-right whitespace-nowrap">
                  <UiButton
                    v-if="!item.isWaived"
                    variant="outline"
                    size="sm"
                    @click="openWaiveModal(item)"
                  >
                    <ShieldCheck class="h-3.5 w-3.5" aria-hidden="true" />
                    <span>Miễn trừ</span>
                  </UiButton>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </UiCard>
    </div>

    <!-- MODAL: XÁC NHẬN CHỐT KỲ -->
    <div
      v-if="lockConfirmPeriod"
      class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/60 p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="lock-period-title"
    >
      <div class="w-full max-w-md rounded-2xl bg-white p-6 shadow-xl">
        <div class="flex items-start justify-between gap-3">
          <h2 id="lock-period-title" class="text-lg font-bold text-slate-900">
            Xác nhận chốt kỳ lương
          </h2>
          <button
            type="button"
            class="flex h-9 w-9 cursor-pointer items-center justify-center rounded-lg text-slate-500 hover:bg-slate-100"
            aria-label="Đóng"
            @click="closeLockModal"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <p class="mt-3 text-sm text-slate-600">
          Sau khi chốt kỳ lương <strong>{{ lockConfirmPeriod.yearMonth }}</strong> của
          <strong>{{ lockConfirmPeriod.ptName }}</strong> với tổng thực lĩnh
          <strong>{{ formatVnd(lockConfirmPeriod.totalVnd) }}</strong>, bảng lương sẽ trở nên
          <strong>bất biến</strong>. Mọi điều chỉnh phát sinh sau đó bắt buộc phải ghi thành dòng bù
          trừ ở kỳ lương kế tiếp chưa chốt.
        </p>

        <div class="mt-5 flex justify-end gap-2">
          <UiButton variant="outline" @click="closeLockModal">Hủy</UiButton>
          <UiButton :disabled="Boolean(lockingPeriodId)" @click="confirmLockPeriod">
            <Loader2 v-if="lockingPeriodId" class="h-4 w-4 animate-spin" aria-hidden="true" />
            <Lock v-else class="h-4 w-4" aria-hidden="true" />
            <span>Xác nhận chốt kỳ</span>
          </UiButton>
        </div>
      </div>
    </div>

    <!-- MODAL: THÊM BÙ TRỪ KỲ SAU -->
    <div
      v-if="adjustmentModalOpen"
      class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/60 p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="adjustment-modal-title"
    >
      <div class="w-full max-w-lg rounded-2xl bg-white p-6 shadow-xl">
        <div class="flex items-start justify-between gap-3">
          <h2 id="adjustment-modal-title" class="text-lg font-bold text-slate-900">
            Thêm bù trừ kỳ sau
          </h2>
          <button
            type="button"
            class="flex h-9 w-9 cursor-pointer items-center justify-center rounded-lg text-slate-500 hover:bg-slate-100"
            aria-label="Đóng"
            @click="closeAdjustmentModal"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <form class="mt-4 space-y-4" @submit.prevent="submitAdjustment">
          <UiAlert v-if="adjustmentError" variant="destructive">
            {{ adjustmentError }}
          </UiAlert>

          <div class="space-y-1.5">
            <label for="adj-pt" class="block text-sm font-medium text-slate-700">
              Huấn luyện viên
            </label>
            <select
              id="adj-pt"
              v-model="adjustmentPtId"
              class="min-h-11 w-full rounded-xl border border-slate-300 bg-white px-3 text-sm text-slate-900 focus:border-emerald-500 focus:ring-2 focus:ring-emerald-500/20 focus:outline-none"
            >
              <option v-for="pt in availablePtOptions" :key="pt.id" :value="pt.id">
                {{ pt.name }}
              </option>
            </select>
          </div>

          <div class="space-y-1.5">
            <label for="adj-month" class="block text-sm font-medium text-slate-700">
              Kỳ lương đích chưa chốt (YYYY-MM)
            </label>
            <input
              id="adj-month"
              v-model="adjustmentTargetMonth"
              type="month"
              required
              class="min-h-11 w-full rounded-xl border border-slate-300 bg-white px-3.5 text-sm text-slate-900 focus:border-emerald-500 focus:ring-2 focus:ring-emerald-500/20 focus:outline-none"
            />
          </div>

          <div class="space-y-1.5">
            <label for="adj-amount" class="block text-sm font-medium text-slate-700">
              Số tiền điều chỉnh (VNĐ — số âm để khấu trừ)
            </label>
            <UiInput
              id="adj-amount"
              v-model="adjustmentAmount"
              type="number"
              step="1000"
              placeholder="Ví dụ: 350000 hoặc -200000"
              required
            />
          </div>

          <div class="space-y-1.5">
            <label for="adj-desc" class="block text-sm font-medium text-slate-700">
              Nội dung / lý do điều chỉnh (bắt buộc)
            </label>
            <textarea
              id="adj-desc"
              v-model="adjustmentDescription"
              rows="3"
              maxlength="500"
              required
              placeholder="Ví dụ: Bù 1 buổi dạy ngày 25/02 chưa kịp ghi nhận trước khi chốt kỳ"
              class="w-full rounded-xl border border-slate-300 px-3.5 py-2.5 text-sm text-slate-900 focus:border-emerald-500 focus:ring-2 focus:ring-emerald-500/20 focus:outline-none"
            />
          </div>

          <div class="flex justify-end gap-2 pt-2">
            <UiButton variant="outline" @click="closeAdjustmentModal">Hủy</UiButton>
            <UiButton type="submit" :disabled="adjustmentSubmitting">
              <Loader2 v-if="adjustmentSubmitting" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <span>Ghi dòng bù trừ</span>
            </UiButton>
          </div>
        </form>
      </div>
    </div>

    <!-- MODAL: PHÂN XỬ KHIẾU NẠI -->
    <div
      v-if="resolveModalBooking"
      class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/60 p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="resolve-modal-title"
    >
      <div class="w-full max-w-lg rounded-2xl bg-white p-6 shadow-xl">
        <div class="flex items-start justify-between gap-3">
          <h2 id="resolve-modal-title" class="text-lg font-bold text-slate-900">
            Phân xử khiếu nại buổi tập
          </h2>
          <button
            type="button"
            class="flex h-9 w-9 cursor-pointer items-center justify-center rounded-lg text-slate-500 hover:bg-slate-100"
            aria-label="Đóng"
            @click="closeResolveModal"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <form class="mt-4 space-y-4" @submit.prevent="submitResolveDispute">
          <UiAlert v-if="resolveError" variant="destructive">
            {{ resolveError }}
          </UiAlert>

          <p class="rounded-xl bg-slate-50 px-3.5 py-2.5 text-sm text-slate-700">
            Buổi tập <strong>{{ formatDateTimeVi(resolveModalBooking.startAt) }}</strong> ·
            HV <strong>{{ resolveModalBooking.memberName }}</strong> · PT
            <strong>{{ resolveModalBooking.ptName }}</strong>
          </p>

          <div class="space-y-2">
            <p class="text-sm font-medium text-slate-700">Quyết định phân xử</p>
            <label class="flex cursor-pointer items-start gap-2.5 rounded-xl border border-slate-200 p-3 hover:bg-slate-50">
              <input
                v-model="resolveOutcome"
                type="radio"
                value="RefundMember"
                class="mt-1 h-4 w-4 text-emerald-600"
              />
              <span class="text-sm text-slate-800">
                <strong>Hoàn buổi cho hội viên (RefundMember)</strong>
                <span class="block text-xs text-slate-500">Hội viên không mất buổi, PT không được tính tiền buổi này.</span>
              </span>
            </label>
            <label class="flex cursor-pointer items-start gap-2.5 rounded-xl border border-slate-200 p-3 hover:bg-slate-50">
              <input
                v-model="resolveOutcome"
                type="radio"
                value="CompleteSession"
                class="mt-1 h-4 w-4 text-emerald-600"
              />
              <span class="text-sm text-slate-800">
                <strong>Công nhận hoàn thành buổi tập (CompleteSession)</strong>
                <span class="block text-xs text-slate-500">Trừ 1 buổi của hội viên và tính tiền buổi dạy cho PT.</span>
              </span>
            </label>
          </div>

          <label
            class="flex items-center gap-2.5 rounded-xl border border-amber-200 bg-amber-50 p-3"
            :class="resolveOutcome === 'CompleteSession' ? 'cursor-not-allowed opacity-55' : 'cursor-pointer'"
          >
            <input
              v-model="resolveRecordViolation"
              type="checkbox"
              :disabled="resolveOutcome === 'CompleteSession'"
              class="h-4 w-4 rounded text-amber-600 disabled:opacity-50"
            />
            <span class="text-sm font-medium text-amber-900">
              Ghi nhận vi phạm PT vắng mặt (+2,0 điểm vào sổ vi phạm)
            </span>
          </label>

          <div class="space-y-1.5">
            <label for="resolve-note" class="block text-sm font-medium text-slate-700">
              Lý do phân xử (bắt buộc)
            </label>
            <textarea
              id="resolve-note"
              v-model="resolveNote"
              rows="3"
              maxlength="500"
              required
              placeholder="Ghi rõ căn cứ xác minh camera/check-in..."
              class="w-full rounded-xl border border-slate-300 px-3.5 py-2.5 text-sm text-slate-900 focus:border-emerald-500 focus:ring-2 focus:ring-emerald-500/20 focus:outline-none"
            />
          </div>

          <div class="flex justify-end gap-2 pt-2">
            <UiButton variant="outline" @click="closeResolveModal">Hủy</UiButton>
            <UiButton type="submit" :disabled="resolveSubmitting">
              <Loader2 v-if="resolveSubmitting" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <span>Lưu phân xử</span>
            </UiButton>
          </div>
        </form>
      </div>
    </div>

    <!-- MODAL: MIỄN TRỪ VI PHẠM -->
    <div
      v-if="waiveModalViolation"
      class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/60 p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="waive-modal-title"
    >
      <div class="w-full max-w-lg rounded-2xl bg-white p-6 shadow-xl">
        <div class="flex items-start justify-between gap-3">
          <h2 id="waive-modal-title" class="text-lg font-bold text-slate-900">
            Miễn trừ vi phạm PT
          </h2>
          <button
            type="button"
            class="flex h-9 w-9 cursor-pointer items-center justify-center rounded-lg text-slate-500 hover:bg-slate-100"
            aria-label="Đóng"
            @click="closeWaiveModal"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <form class="mt-4 space-y-4" @submit.prevent="submitWaiveViolation">
          <UiAlert v-if="waiveError" variant="destructive">
            {{ waiveError }}
          </UiAlert>

          <p class="rounded-xl bg-slate-50 px-3.5 py-2.5 text-sm text-slate-700">
            PT: <strong>{{ waiveModalViolation.ptName }}</strong> ·
            {{ waiveModalViolation.violationTypeLabel }} (<strong>{{ formatPointsVi(waiveModalViolation.points) }} điểm</strong>)
          </p>

          <div class="space-y-1.5">
            <label for="waive-reason" class="block text-sm font-medium text-slate-700">
              Lý do miễn trừ (bắt buộc — lưu nhật ký kiểm toán)
            </label>
            <textarea
              id="waive-reason"
              v-model="waiveReason"
              rows="3"
              maxlength="500"
              required
              placeholder="Ví dụ: Đã xác minh giấy xác nhận khám chữa bệnh đột xuất..."
              class="w-full rounded-xl border border-slate-300 px-3.5 py-2.5 text-sm text-slate-900 focus:border-emerald-500 focus:ring-2 focus:ring-emerald-500/20 focus:outline-none"
            />
          </div>

          <div class="flex justify-end gap-2 pt-2">
            <UiButton variant="outline" @click="closeWaiveModal">Hủy</UiButton>
            <UiButton type="submit" :disabled="waiveSubmitting">
              <Loader2 v-if="waiveSubmitting" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <ShieldCheck v-else class="h-4 w-4" aria-hidden="true" />
              <span>Xác nhận miễn trừ</span>
            </UiButton>
          </div>
        </form>
      </div>
    </div>
  </div>
</template>
