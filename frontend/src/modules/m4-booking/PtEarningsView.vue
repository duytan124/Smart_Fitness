<script setup lang="ts">
import {
  AlertTriangle,
  Loader2,
  Lock,
  MessageSquareText,
  RefreshCw,
  ShieldAlert,
  ShieldCheck,
  Wallet,
  X,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import { formatDateTimeVi, formatVnd } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  explainViolationApi,
  formatPointsVi,
  getCurrentVietnamYearMonth,
  getLineKindVariant,
  getPayrollStatusVariant,
  getPtEarningsApi,
  getRiskLevelBadgeLabel,
  getRiskLevelVariant,
  listPtViolationsApi,
  type PayrollPeriodDto,
  type PtViolationDto,
  type PtViolationListResponse,
} from '@/services/payrollApi'

const selectedMonth = ref(getCurrentVietnamYearMonth())
const loading = ref(true)
const errorMessage = ref('')
const successMessage = ref('')

const earningsPeriods = ref<PayrollPeriodDto[]>([])
const violationsData = ref<PtViolationListResponse>({
  items: [],
  summaries: [],
  totalActivePoints: 0,
  highestRiskLevel: 'Normal',
  highestRiskLevelLabel: 'Bình thường',
})

const explainModalViolation = ref<PtViolationDto | null>(null)
const explanationText = ref('')
const explainSubmitting = ref(false)
const explainError = ref('')

const currentPeriod = computed<PayrollPeriodDto | null>(
  () => earningsPeriods.value.find((p) => p.yearMonth === selectedMonth.value) ?? null,
)

function extractError(error: unknown, fallback: string): string {
  if (error instanceof ApiError) {
    return error.message
  }
  if (error instanceof Error && error.message.trim().length > 0) {
    return error.message
  }
  return fallback
}

async function loadData(): Promise<void> {
  loading.value = true
  errorMessage.value = ''
  try {
    const [earnings, violations] = await Promise.all([
      getPtEarningsApi(selectedMonth.value || undefined),
      listPtViolationsApi(selectedMonth.value || undefined),
    ])
    earningsPeriods.value = earnings
    violationsData.value = violations
  } catch (error) {
    errorMessage.value = extractError(error, 'Không thể tải dữ liệu thu nhập và vi phạm.')
  } finally {
    loading.value = false
  }
}

function openExplainModal(violation: PtViolationDto): void {
  explainModalViolation.value = violation
  explanationText.value = violation.explanation ?? ''
  explainError.value = ''
  successMessage.value = ''
}

function closeExplainModal(): void {
  explainModalViolation.value = null
  explainError.value = ''
}

async function submitExplanation(): Promise<void> {
  const violation = explainModalViolation.value
  if (!violation) return
  explainError.value = ''
  const trimmed = explanationText.value.trim()
  if (!trimmed) {
    explainError.value = 'Vui lòng nhập nội dung giải trình vi phạm.'
    return
  }

  explainSubmitting.value = true
  try {
    await explainViolationApi(violation.id, trimmed)
    successMessage.value = 'Đã gửi giải trình vi phạm thành công.'
    closeExplainModal()
    await loadData()
  } catch (error) {
    explainError.value = extractError(error, 'Không thể gửi giải trình vi phạm.')
  } finally {
    explainSubmitting.value = false
  }
}

onMounted(async () => {
  await loadData()
})
</script>

<template>
  <div class="space-y-6">
    <!-- Filter Bar -->
    <UiCard class="p-4 sm:p-5">
      <div class="flex flex-col gap-3 sm:flex-row sm:items-end sm:justify-between">
        <div class="space-y-1.5">
          <label for="pt-earnings-month" class="block text-sm font-medium text-slate-700">
            Chọn tháng (Múi giờ Việt Nam)
          </label>
          <input
            id="pt-earnings-month"
            v-model="selectedMonth"
            type="month"
            class="min-h-11 rounded-xl border border-slate-300 bg-white px-3.5 text-sm text-slate-900 focus:border-amber-500 focus:ring-2 focus:ring-amber-500/20 focus:outline-none"
            @change="loadData"
          />
        </div>
        <UiButton variant="outline" :disabled="loading" @click="loadData">
          <RefreshCw class="h-4 w-4" aria-hidden="true" />
          <span>Làm mới</span>
        </UiButton>
      </div>
    </UiCard>

    <UiAlert v-if="errorMessage" variant="destructive">
      <AlertTriangle class="h-4 w-4 shrink-0" aria-hidden="true" />
      <span>{{ errorMessage }}</span>
    </UiAlert>
    <UiAlert v-if="successMessage" variant="success">
      <ShieldCheck class="h-4 w-4 shrink-0" aria-hidden="true" />
      <span>{{ successMessage }}</span>
    </UiAlert>

    <div v-if="loading" class="flex items-center justify-center gap-2 py-12 text-slate-500">
      <Loader2 class="h-5 w-5 animate-spin" aria-hidden="true" />
      <span>Đang tải thu nhập tháng {{ selectedMonth }}...</span>
    </div>

    <template v-else>
      <!-- Earnings Summary -->
      <section class="space-y-4">
        <div class="flex flex-wrap items-center justify-between gap-2">
          <h2 class="flex items-center gap-2 text-base font-bold text-slate-900">
            <Wallet class="h-5 w-5 text-amber-600" aria-hidden="true" />
            <span>Thu nhập tháng {{ selectedMonth }}</span>
          </h2>
          <UiBadge
            v-if="currentPeriod"
            :variant="getPayrollStatusVariant(currentPeriod.status)"
          >
            <Lock v-if="currentPeriod.status === 'Locked'" class="h-3 w-3" aria-hidden="true" />
            <span>{{ currentPeriod.statusLabel }}</span>
          </UiBadge>
        </div>

        <UiCard
          v-if="!currentPeriod"
          class="px-6 py-10 text-center text-sm text-slate-500"
        >
          Chưa có bảng lương được tính cho tháng {{ selectedMonth }}. Quản trị viên sẽ tổng hợp vào cuối kỳ.
        </UiCard>

        <template v-else>
          <div class="grid gap-3 sm:grid-cols-2 lg:grid-cols-5">
            <UiCard class="p-4">
              <p class="text-xs font-medium text-slate-500">Lương cứng</p>
              <p class="mt-1 text-lg font-bold text-slate-900">
                {{ formatVnd(currentPeriod.baseSalaryVnd) }}
              </p>
            </UiCard>
            <UiCard class="p-4">
              <p class="text-xs font-medium text-slate-500">
                Tiền buổi ({{ currentPeriod.payableSessionsCount }} buổi)
              </p>
              <p class="mt-1 text-lg font-bold text-slate-900">
                {{ formatVnd(currentPeriod.sessionPayVnd) }}
              </p>
            </UiCard>
            <UiCard class="p-4">
              <p class="text-xs font-medium text-slate-500">Hoa hồng thực thu</p>
              <p class="mt-1 text-lg font-bold text-slate-900">
                {{ formatVnd(currentPeriod.commissionVnd) }}
              </p>
            </UiCard>
            <UiCard class="p-4">
              <p class="text-xs font-medium text-slate-500">Bù trừ kỳ trước</p>
              <p
                class="mt-1 text-lg font-bold"
                :class="currentPeriod.adjustmentVnd < 0 ? 'text-red-600' : 'text-slate-900'"
              >
                {{ formatVnd(currentPeriod.adjustmentVnd) }}
              </p>
            </UiCard>
            <UiCard class="border-emerald-200 bg-emerald-50/70 p-4">
              <p class="text-xs font-medium text-emerald-700">Tổng thực lĩnh</p>
              <p class="mt-1 text-xl font-bold text-emerald-800">
                {{ formatVnd(currentPeriod.totalVnd) }}
              </p>
            </UiCard>
          </div>

          <UiCard class="overflow-hidden">
            <div class="border-b border-slate-200 px-5 py-3.5">
              <h3 class="text-sm font-semibold text-slate-800">
                Chi tiết từng dòng thu nhập ({{ currentPeriod.lines.length }})
              </h3>
              <p v-if="currentPeriod.lockedAt" class="text-xs text-slate-500">
                Kỳ lương đã chốt lúc {{ formatDateTimeVi(currentPeriod.lockedAt) }}
              </p>
            </div>

            <div
              v-if="currentPeriod.lines.length === 0"
              class="px-5 py-8 text-center text-sm text-slate-500"
            >
              Chưa có dòng buổi dạy, hoa hồng hay bù trừ trong kỳ này.
            </div>

            <div v-else class="divide-y divide-slate-200">
              <div
                v-for="line in currentPeriod.lines"
                :key="line.id"
                class="flex flex-col gap-2 px-5 py-3 sm:flex-row sm:items-center sm:justify-between"
              >
                <div class="flex flex-wrap items-center gap-2">
                  <UiBadge :variant="getLineKindVariant(line.kind)">
                    {{ line.kindLabel }}
                  </UiBadge>
                  <span class="text-sm text-slate-800">{{ line.description }}</span>
                </div>
                <span
                  class="shrink-0 text-sm font-semibold whitespace-nowrap"
                  :class="line.amountVnd < 0 ? 'text-red-600' : 'text-slate-900'"
                >
                  {{ formatVnd(line.amountVnd) }}
                </span>
              </div>
            </div>
          </UiCard>
        </template>
      </section>

      <!-- Own Violation Ledger -->
      <section class="space-y-4">
        <div class="flex flex-wrap items-center justify-between gap-2">
          <h2 class="flex items-center gap-2 text-base font-bold text-slate-900">
            <ShieldAlert class="h-5 w-5 text-red-600" aria-hidden="true" />
            <span>Sổ vi phạm của bạn</span>
          </h2>
          <div class="flex items-center gap-2">
            <span class="text-sm font-semibold text-slate-700">
              {{ formatPointsVi(violationsData.totalActivePoints) }} điểm hiệu lực
            </span>
            <UiBadge :variant="getRiskLevelVariant(violationsData.highestRiskLevel)">
              {{ getRiskLevelBadgeLabel(violationsData.highestRiskLevel) }}
            </UiBadge>
          </div>
        </div>

        <UiCard
          v-if="violationsData.items.length === 0"
          class="px-6 py-10 text-center text-sm text-slate-500"
        >
          Bạn không có vi phạm nào trong tháng {{ selectedMonth }}. Tiếp tục phát huy nhé!
        </UiCard>

        <div v-else class="grid gap-3">
          <UiCard
            v-for="item in violationsData.items"
            :key="item.id"
            class="space-y-3 p-4 sm:p-5"
          >
            <div class="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
              <div class="space-y-1.5">
                <div class="flex flex-wrap items-center gap-2">
                  <UiBadge :variant="item.isWaived ? 'success' : 'destructive'">
                    {{ item.isWaived ? 'Đã miễn trừ' : `${formatPointsVi(item.points)} điểm` }}
                  </UiBadge>
                  <span class="font-semibold text-slate-900">{{ item.violationTypeLabel }}</span>
                  <span class="text-xs text-slate-500">{{ formatDateTimeVi(item.createdAt) }}</span>
                </div>
                <p class="text-sm text-slate-700">
                  <strong>Lý do ghi nhận:</strong> {{ item.reason }}
                </p>
                <p v-if="item.explanation" class="rounded-lg bg-slate-100 px-3 py-2 text-xs text-slate-700">
                  <strong>Giải trình đã gửi:</strong> {{ item.explanation }}
                  <span v-if="item.explanationSubmittedAt" class="block text-[11px] text-slate-500">
                    Gửi lúc {{ formatDateTimeVi(item.explanationSubmittedAt) }}
                  </span>
                </p>
                <p v-if="item.isWaived && item.waiveReason" class="rounded-lg bg-emerald-50 px-3 py-2 text-xs text-emerald-800">
                  <strong>Đã miễn trừ:</strong> {{ item.waiveReason }}
                </p>
                <p v-if="!item.isWaived" class="text-xs text-slate-500">
                  Hạn giải trình 24h: {{ formatDateTimeVi(item.explanationDeadlineAt) }}
                  <span v-if="!item.isExplanationWindowOpen" class="font-medium text-red-600">
                    (Đã hết hạn)
                  </span>
                </p>
              </div>

              <UiButton
                v-if="item.isExplanationWindowOpen"
                variant="outline"
                size="sm"
                @click="openExplainModal(item)"
              >
                <MessageSquareText class="h-4 w-4" aria-hidden="true" />
                <span>{{ item.explanation ? 'Cập nhật giải trình' : 'Gửi giải trình 24h' }}</span>
              </UiButton>
            </div>
          </UiCard>
        </div>
      </section>
    </template>

    <!-- MODAL: GỬI GIẢI TRÌNH 24H -->
    <div
      v-if="explainModalViolation"
      class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/60 p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="explain-modal-title"
    >
      <div class="w-full max-w-lg rounded-2xl bg-white p-6 shadow-xl">
        <div class="flex items-start justify-between gap-3">
          <h2 id="explain-modal-title" class="text-lg font-bold text-slate-900">
            Gửi giải trình vi phạm (24h)
          </h2>
          <button
            type="button"
            class="flex h-9 w-9 cursor-pointer items-center justify-center rounded-lg text-slate-500 hover:bg-slate-100"
            aria-label="Đóng"
            @click="closeExplainModal"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <form class="mt-4 space-y-4" @submit.prevent="submitExplanation">
          <UiAlert v-if="explainError" variant="destructive">
            {{ explainError }}
          </UiAlert>

          <p class="rounded-xl bg-slate-50 px-3.5 py-2.5 text-sm text-slate-700">
            {{ explainModalViolation.violationTypeLabel }} ({{ formatPointsVi(explainModalViolation.points) }} điểm)
            · Hạn cuối: <strong>{{ formatDateTimeVi(explainModalViolation.explanationDeadlineAt) }}</strong>
          </p>

          <div class="space-y-1.5">
            <label for="pt-explain-text" class="block text-sm font-medium text-slate-700">
              Nội dung giải trình
            </label>
            <textarea
              id="pt-explain-text"
              v-model="explanationText"
              rows="4"
              maxlength="1000"
              required
              placeholder="Trình bày cụ thể nguyên nhân khách quan và bằng chứng liên quan..."
              class="w-full rounded-xl border border-slate-300 px-3.5 py-2.5 text-sm text-slate-900 focus:border-amber-500 focus:ring-2 focus:ring-amber-500/20 focus:outline-none"
            />
          </div>

          <div class="flex justify-end gap-2 pt-2">
            <UiButton variant="outline" @click="closeExplainModal">Hủy</UiButton>
            <UiButton type="submit" :disabled="explainSubmitting">
              <Loader2 v-if="explainSubmitting" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <span>Gửi giải trình</span>
            </UiButton>
          </div>
        </form>
      </div>
    </div>
  </div>
</template>
