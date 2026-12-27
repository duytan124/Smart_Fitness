<script setup lang="ts">
import {
  Activity,
  AlertTriangle,
  BarChart3,
  BellRing,
  CheckCircle2,
  Clock3,
  Download,
  Eye,
  FileSpreadsheet,
  KeyRound,
  Loader2,
  Play,
  Plus,
  ReceiptText,
  RefreshCw,
  ShieldAlert,
  ShieldCheck,
  Trash2,
  TrendingUp,
  Wallet,
  X,
  XCircle,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import UiInput from '@/components/ui/UiInput.vue'
import { formatDateTimeVi, formatDateVi, formatVnd } from '@/platform/format'
import {
  addAiKeyApi,
  deleteAiKeyApi,
  listAiKeysApi,
  type AiApiKeyDto,
} from '@/services/aiKeyPoolApi'
import { ApiError } from '@/services/api'
import {
  REPORT_EXPORT_FORMATS,
  approveAndNotifyRetentionApi,
  exportAdminReportApi,
  getAdminDashboardKpiApi,
  getChurnMlGateStatusApi,
  getChurnRiskBadgeVariant,
  getChurnRiskDetailApi,
  getDefaultDateRangeLast30DaysVn,
  listChurnRisksApi,
  runChurnAssessmentApi,
  type AdminDashboardKpiDto,
  type ChurnMlGateStatusDto,
  type ChurnRiskDetailDto,
  type ChurnRiskItemDto,
  type ChurnRiskListResponseDto,
  type ReportExportFormat,
} from '@/services/dashboardApi'

const defaultRange = getDefaultDateRangeLast30DaysVn()
const fromDate = ref(defaultRange.from)
const toDate = ref(defaultRange.to)

const loadingKpi = ref(false)
const loadingChurn = ref(false)
const loadingGate = ref(false)
const exportingFormat = ref<ReportExportFormat | null>(null)
const runningAssessment = ref(false)
const approvingId = ref<string | null>(null)

const errorMessage = ref('')
const successMessage = ref('')
const rateLimitWarning = ref('')

const kpi = ref<AdminDashboardKpiDto | null>(null)
const churnList = ref<ChurnRiskListResponseDto>({
  assessmentDate: null,
  totalCount: 0,
  highCount: 0,
  mediumCount: 0,
  lowCount: 0,
  items: [],
})
const mlGate = ref<ChurnMlGateStatusDto | null>(null)

// Modal xem chi tiết định danh (ghi audit CHURN_DETAIL_VIEWED)
const detailModalOpen = ref(false)
const detailLoading = ref(false)
const detailError = ref('')
const selectedDetail = ref<ChurnRiskDetailDto | null>(null)
const customRetentionMessage = ref('')
const modalApproving = ref(false)
const modalFeedback = ref('')
const modalRateLimited = ref(false)

// AI Key Pool (Gemini) management
const aiKeys = ref<AiApiKeyDto[]>([])
const loadingAiKeys = ref(false)
const addingAiKey = ref(false)
const deletingAiKeyId = ref<string | null>(null)
const aiKeyLabel = ref('')
const aiKeySecret = ref('')
const aiKeyError = ref('')
const aiKeySuccess = ref('')

const maxPeakCheckinCount = computed(() => {
  const counts = kpi.value?.peakHours.map((h) => h.checkinCount) ?? []
  return Math.max(1, ...counts)
})

const peakHourSummary = computed(() => {
  const hours = kpi.value?.peakHours ?? []
  if (hours.length === 0) return null
  const top = [...hours].sort((a, b) => b.checkinCount - a.checkinCount)[0]
  return top && top.checkinCount > 0 ? top : null
})

const dailyRevenuesNewestFirst = computed(() => {
  const list = kpi.value?.dailyRevenues ?? []
  return [...list].reverse()
})

const totalPaidRevenueDaily = computed(() =>
  (kpi.value?.dailyRevenues ?? []).reduce((sum, item) => sum + item.totalRevenueVnd, 0),
)

function clearBanners(): void {
  errorMessage.value = ''
  successMessage.value = ''
  rateLimitWarning.value = ''
}

function getFriendlyError(err: unknown, fallback: string): string {
  if (err instanceof ApiError) {
    return err.message || fallback
  }
  return fallback
}

async function loadKpi(): Promise<void> {
  if (!fromDate.value || !toDate.value) {
    errorMessage.value = 'Vui lòng chọn đầy đủ từ ngày và đến ngày.'
    return
  }
  if (toDate.value < fromDate.value) {
    errorMessage.value = 'Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.'
    return
  }

  loadingKpi.value = true
  try {
    kpi.value = await getAdminDashboardKpiApi(fromDate.value, toDate.value)
  } catch (err) {
    errorMessage.value = getFriendlyError(err, 'Không thể tải dữ liệu KPI quản trị.')
  } finally {
    loadingKpi.value = false
  }
}

async function loadChurnRisks(): Promise<void> {
  loadingChurn.value = true
  try {
    churnList.value = await listChurnRisksApi()
  } catch (err) {
    errorMessage.value = getFriendlyError(err, 'Không thể tải danh sách nguy cơ bỏ tập.')
  } finally {
    loadingChurn.value = false
  }
}

async function loadMlGate(): Promise<void> {
  loadingGate.value = true
  try {
    mlGate.value = await getChurnMlGateStatusApi()
  } catch (err) {
    errorMessage.value = getFriendlyError(err, 'Không thể tải trạng thái kiểm định Gate ML.')
  } finally {
    loadingGate.value = false
  }
}

async function loadAiKeys(): Promise<void> {
  loadingAiKeys.value = true
  aiKeyError.value = ''
  try {
    aiKeys.value = await listAiKeysApi()
  } catch (err) {
    aiKeyError.value = getFriendlyError(err, 'Không thể tải danh sách khóa AI Key Pool.')
  } finally {
    loadingAiKeys.value = false
  }
}

async function handleAddAiKey(): Promise<void> {
  aiKeyError.value = ''
  aiKeySuccess.value = ''
  const label = aiKeyLabel.value.trim()
  const secret = aiKeySecret.value.trim()
  if (!label) {
    aiKeyError.value = 'Vui lòng nhập tên gợi nhớ cho khóa API.'
    return
  }
  if (secret.length < 10) {
    aiKeyError.value = 'Khóa Gemini API không hợp lệ (quá ngắn).'
    return
  }
  addingAiKey.value = true
  try {
    const created = await addAiKeyApi({
      provider: 'gemini',
      label,
      apiKey: secret,
    })
    aiKeys.value = [created, ...aiKeys.value]
    aiKeyLabel.value = ''
    aiKeySecret.value = ''
    aiKeySuccess.value = `Đã mã hóa AES-256-GCM và thêm khóa "${created.label}" (${created.keyHint}).`
  } catch (err) {
    aiKeyError.value = getFriendlyError(err, 'Không thể thêm khóa API vào Key Pool.')
  } finally {
    addingAiKey.value = false
  }
}

async function handleDeleteAiKey(item: AiApiKeyDto): Promise<void> {
  aiKeyError.value = ''
  aiKeySuccess.value = ''
  deletingAiKeyId.value = item.id
  try {
    await deleteAiKeyApi(item.id)
    aiKeys.value = aiKeys.value.filter((k) => k.id !== item.id)
    aiKeySuccess.value = `Đã xóa khóa "${item.label}" (${item.keyHint}) khỏi Pool.`
  } catch (err) {
    aiKeyError.value = getFriendlyError(err, 'Không thể xóa khóa API.')
  } finally {
    deletingAiKeyId.value = null
  }
}

function getAiKeyStatusVariant(status: string): 'success' | 'warning' | 'destructive' {
  if (status === 'Active') return 'success'
  if (status === 'CoolingDown') return 'warning'
  return 'destructive'
}

async function refreshAll(): Promise<void> {
  clearBanners()
  await Promise.all([loadKpi(), loadChurnRisks(), loadMlGate(), loadAiKeys()])
}

async function handleExport(format: ReportExportFormat): Promise<void> {
  clearBanners()
  if (toDate.value < fromDate.value) {
    errorMessage.value = 'Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.'
    return
  }

  exportingFormat.value = format
  try {
    const fileName = await exportAdminReportApi(fromDate.value, toDate.value, format)
    successMessage.value = `Đã xuất báo cáo thành công: ${fileName}`
  } catch (err) {
    errorMessage.value = getFriendlyError(err, 'Không thể xuất báo cáo quản trị.')
  } finally {
    exportingFormat.value = null
  }
}

async function handleRunAssessment(): Promise<void> {
  clearBanners()
  runningAssessment.value = true
  try {
    const result = await runChurnAssessmentApi()
    successMessage.value = `Đã chạy đánh giá nguy cơ bỏ tập ngày ${formatDateVi(result.assessmentDate)}: ${result.evaluatedMembersCount} hội viên (Cao: ${result.highCount}, Trung bình: ${result.mediumCount}, Thấp: ${result.lowCount}).`
    await Promise.all([loadChurnRisks(), loadKpi(), loadMlGate()])
  } catch (err) {
    errorMessage.value = getFriendlyError(err, 'Không thể chạy đánh giá nguy cơ bỏ tập.')
  } finally {
    runningAssessment.value = false
  }
}

async function openDetailModal(item: ChurnRiskItemDto): Promise<void> {
  detailModalOpen.value = true
  detailLoading.value = true
  detailError.value = ''
  modalFeedback.value = ''
  modalRateLimited.value = false
  customRetentionMessage.value = ''
  selectedDetail.value = null

  try {
    selectedDetail.value = await getChurnRiskDetailApi(item.id)
  } catch (err) {
    detailError.value = getFriendlyError(err, 'Không thể mở chi tiết định danh hội viên.')
  } finally {
    detailLoading.value = false
  }
}

function closeDetailModal(): void {
  detailModalOpen.value = false
  selectedDetail.value = null
  detailError.value = ''
  modalFeedback.value = ''
  modalRateLimited.value = false
  customRetentionMessage.value = ''
}

async function handleApproveRow(item: ChurnRiskItemDto): Promise<void> {
  clearBanners()
  approvingId.value = item.id
  try {
    const result = await approveAndNotifyRetentionApi(item.id)
    successMessage.value = `${item.maskedCode}: ${result.messageVi}`
    await loadChurnRisks()
  } catch (err) {
    if (err instanceof ApiError && err.status === 429) {
      rateLimitWarning.value = `${item.maskedCode}: ${err.message || 'Hội viên đã nhận thông báo giữ chân trong vòng 7 ngày qua.'}`
    } else {
      errorMessage.value = getFriendlyError(err, 'Không thể phê duyệt và gửi thông báo giữ chân.')
    }
  } finally {
    approvingId.value = null
  }
}

async function handleApproveFromModal(): Promise<void> {
  if (!selectedDetail.value) return
  modalApproving.value = true
  detailError.value = ''
  modalFeedback.value = ''
  modalRateLimited.value = false

  try {
    const result = await approveAndNotifyRetentionApi(
      selectedDetail.value.id,
      customRetentionMessage.value,
    )
    modalFeedback.value = result.messageVi
    selectedDetail.value = {
      ...selectedDetail.value,
      adminApprovedAt: result.adminApprovedAt,
      adminApprovedByUserId: result.adminApprovedByUserId,
    }
    successMessage.value = `${selectedDetail.value.maskedCode}: ${result.messageVi}`
    await loadChurnRisks()
  } catch (err) {
    if (err instanceof ApiError && err.status === 429) {
      modalRateLimited.value = true
      detailError.value =
        err.message ||
        'Hội viên đã nhận thông báo giữ chân trong vòng 7 ngày qua. Vui lòng thử lại sau.'
    } else {
      detailError.value = getFriendlyError(err, 'Không thể gửi thông báo giữ chân.')
    }
  } finally {
    modalApproving.value = false
  }
}

function barHeightPercent(count: number): string {
  if (count <= 0) return '6%'
  const pct = Math.round((count / maxPeakCheckinCount.value) * 100)
  return `${Math.max(12, pct)}%`
}

function formatPercentVi(value: number): string {
  return `${value.toLocaleString('vi-VN', { minimumFractionDigits: 0, maximumFractionDigits: 2 })}%`
}

onMounted(() => {
  void refreshAll()
})
</script>

<template>
  <div class="space-y-6">
    <!-- Thanh tiêu đề & bộ lọc -->
    <div class="flex flex-col gap-4 xl:flex-row xl:items-end xl:justify-between">
      <div class="space-y-1">
        <div class="flex flex-wrap items-center gap-2">
          <h1 class="text-2xl font-bold tracking-tight text-slate-900">
            Tổng quan Quản trị & Nguy cơ bỏ tập
          </h1>
          <UiBadge variant="secondary">M8 · Asia/Ho_Chi_Minh</UiBadge>
        </div>
        <p class="text-sm text-slate-600">
          Doanh thu thực thu (chỉ hóa đơn Paid), mật độ giờ cao điểm 05:00–22:00, xuất báo cáo và
          đánh giá nguy cơ rời bỏ Rule-based.
        </p>
      </div>

      <div class="flex flex-wrap items-end gap-2.5">
        <div class="w-40">
          <label for="dashboard-from" class="mb-1 block text-xs font-medium text-slate-700">
            Từ ngày
          </label>
          <UiInput id="dashboard-from" v-model="fromDate" type="date" />
        </div>
        <div class="w-40">
          <label for="dashboard-to" class="mb-1 block text-xs font-medium text-slate-700">
            Đến ngày
          </label>
          <UiInput id="dashboard-to" v-model="toDate" type="date" />
        </div>
        <UiButton variant="outline" :disabled="loadingKpi" @click="refreshAll">
          <Loader2 v-if="loadingKpi" class="h-4 w-4 animate-spin" />
          <RefreshCw v-else class="h-4 w-4" />
          Lọc dữ liệu
        </UiButton>
        <UiButton
          :disabled="exportingFormat !== null"
          @click="handleExport(REPORT_EXPORT_FORMATS.Xlsx)"
        >
          <Loader2
            v-if="exportingFormat === REPORT_EXPORT_FORMATS.Xlsx"
            class="h-4 w-4 animate-spin"
          />
          <FileSpreadsheet v-else class="h-4 w-4" />
          Xuất Excel (.xlsx)
        </UiButton>
        <UiButton
          variant="secondary"
          :disabled="exportingFormat !== null"
          @click="handleExport(REPORT_EXPORT_FORMATS.Csv)"
        >
          <Loader2
            v-if="exportingFormat === REPORT_EXPORT_FORMATS.Csv"
            class="h-4 w-4 animate-spin"
          />
          <Download v-else class="h-4 w-4" />
          Xuất CSV (.csv)
        </UiButton>
      </div>
    </div>

    <!-- Thông báo phản hồi -->
    <UiAlert v-if="errorMessage" variant="destructive" title="Có lỗi xảy ra">
      {{ errorMessage }}
    </UiAlert>
    <UiAlert v-if="rateLimitWarning" variant="warning" title="Giới hạn tần suất gửi (429)">
      {{ rateLimitWarning }}
    </UiAlert>
    <UiAlert v-if="successMessage" variant="success" title="Thành công">
      {{ successMessage }}
    </UiAlert>

    <!-- 4 thẻ KPI -->
    <section class="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
      <UiCard>
        <div class="flex items-start justify-between gap-3">
          <div class="space-y-1.5">
            <p class="text-xs font-medium uppercase tracking-wide text-slate-500">
              Doanh thu thực thu
            </p>
            <p class="text-2xl font-bold tabular-nums text-emerald-700">
              {{ formatVnd(kpi?.totalRevenueVnd ?? 0) }}
            </p>
            <p class="text-xs text-slate-600">
              VNPay: {{ formatVnd(kpi?.vnPayRevenueVnd ?? 0) }} · Tiền mặt:
              {{ formatVnd(kpi?.cashRevenueVnd ?? 0) }}
            </p>
          </div>
          <div class="rounded-xl bg-emerald-50 p-2.5 text-emerald-700">
            <Wallet class="h-5 w-5" />
          </div>
        </div>
      </UiCard>

      <UiCard>
        <div class="flex items-start justify-between gap-3">
          <div class="space-y-1.5">
            <p class="text-xs font-medium uppercase tracking-wide text-slate-500">
              Hóa đơn đã thanh toán
            </p>
            <p class="text-2xl font-bold tabular-nums text-slate-900">
              {{ (kpi?.paidInvoicesCount ?? 0).toLocaleString('vi-VN') }}
            </p>
            <p class="text-xs text-slate-600">
              {{ (kpi?.totalCheckinsInRange ?? 0).toLocaleString('vi-VN') }} lượt check-in trong kỳ
            </p>
          </div>
          <div class="rounded-xl bg-sky-50 p-2.5 text-sky-700">
            <ReceiptText class="h-5 w-5" />
          </div>
        </div>
      </UiCard>

      <UiCard>
        <div class="flex items-start justify-between gap-3">
          <div class="space-y-1.5">
            <p class="text-xs font-medium uppercase tracking-wide text-slate-500">
              Tỷ lệ gia hạn
            </p>
            <p class="text-2xl font-bold tabular-nums text-slate-900">
              {{ formatPercentVi(kpi?.renewalRatePercent ?? 0) }}
            </p>
            <p class="text-xs text-slate-600">
              {{ kpi?.renewedMembersCount ?? 0 }}/{{ kpi?.totalDistinctPayingMembers ?? 0 }} hội
              viên HV có ≥ 2 hóa đơn Paid
            </p>
          </div>
          <div class="rounded-xl bg-indigo-50 p-2.5 text-indigo-700">
            <TrendingUp class="h-5 w-5" />
          </div>
        </div>
      </UiCard>

      <UiCard>
        <div class="flex items-start justify-between gap-3">
          <div class="space-y-1.5">
            <p class="text-xs font-medium uppercase tracking-wide text-slate-500">
              Nguy cơ bỏ tập cao
            </p>
            <p class="text-2xl font-bold tabular-nums text-red-600">
              {{ (kpi?.churnDistribution.highCount ?? 0).toLocaleString('vi-VN') }}
            </p>
            <p class="text-xs text-slate-600">
              Trung bình: {{ kpi?.churnDistribution.mediumCount ?? 0 }} · Thấp:
              {{ kpi?.churnDistribution.lowCount ?? 0 }}
            </p>
          </div>
          <div class="rounded-xl bg-red-50 p-2.5 text-red-600">
            <AlertTriangle class="h-5 w-5" />
          </div>
        </div>
      </UiCard>
    </section>

    <!-- Biểu đồ giờ cao điểm & Bảng doanh thu ngày -->
    <section class="grid grid-cols-1 gap-6 xl:grid-cols-5">
      <UiCard class="xl:col-span-3">
        <template #header>
          <div class="flex flex-wrap items-center justify-between gap-2">
            <div class="flex items-center gap-2">
              <Clock3 class="h-5 w-5 text-emerald-700" />
              <div>
                <h2 class="text-base font-semibold text-slate-900">
                  Mật độ giờ cao điểm (05:00–22:00)
                </h2>
                <p class="text-xs text-slate-500">
                  Tổng hợp từ các lượt check-in thành công theo giờ Việt Nam.
                </p>
              </div>
            </div>
            <UiBadge v-if="peakHourSummary" variant="success">
              Đông nhất: {{ peakHourSummary.hourLabel }} ({{ peakHourSummary.checkinCount }} lượt)
            </UiBadge>
            <UiBadge v-else variant="secondary">Chưa có check-in trong kỳ</UiBadge>
          </div>
        </template>

        <div v-if="loadingKpi" class="flex h-56 items-center justify-center text-sm text-slate-500">
          <Loader2 class="mr-2 h-4 w-4 animate-spin" />
          Đang tải dữ liệu giờ cao điểm...
        </div>

        <div v-else class="overflow-x-auto pb-2">
          <div class="flex h-56 min-w-[600px] items-end gap-1.5 px-1 pt-6">
            <div
              v-for="slot in kpi?.peakHours ?? []"
              :key="slot.hour"
              class="flex h-full flex-1 flex-col items-center justify-end gap-1.5"
              :title="`${slot.hourLabel}: ${slot.checkinCount} lượt check-in`"
            >
              <span class="text-[10px] font-medium tabular-nums text-slate-600">
                {{ slot.checkinCount > 0 ? slot.checkinCount : '' }}
              </span>
              <div class="flex h-40 w-full items-end rounded-t-md bg-slate-100/80 px-0.5">
                <div
                  class="w-full rounded-t-md transition-all duration-300"
                  :class="
                    slot.checkinCount === 0
                      ? 'bg-slate-200'
                      : slot.checkinCount === maxPeakCheckinCount
                        ? 'bg-emerald-700'
                        : 'bg-emerald-500'
                  "
                  :style="{ height: barHeightPercent(slot.checkinCount) }"
                />
              </div>
              <span class="text-[10px] font-medium tabular-nums text-slate-500">
                {{ String(slot.hour).padStart(2, '0') }}h
              </span>
            </div>
          </div>
        </div>
      </UiCard>

      <UiCard class="xl:col-span-2">
        <template #header>
          <div class="flex items-center justify-between gap-2">
            <div class="flex items-center gap-2">
              <BarChart3 class="h-5 w-5 text-emerald-700" />
              <div>
                <h2 class="text-base font-semibold text-slate-900">Doanh thu theo ngày</h2>
                <p class="text-xs text-slate-500">
                  Tổng: {{ formatVnd(totalPaidRevenueDaily) }} (chỉ hóa đơn Paid)
                </p>
              </div>
            </div>
          </div>
        </template>

        <div class="max-h-64 overflow-auto">
          <table class="w-full text-left text-xs">
            <thead class="sticky top-0 bg-slate-50 text-slate-600">
              <tr class="border-b border-slate-200">
                <th class="px-2.5 py-2 font-semibold">Ngày</th>
                <th class="px-2.5 py-2 text-right font-semibold">Tổng</th>
                <th class="px-2.5 py-2 text-right font-semibold">VNPay</th>
                <th class="px-2.5 py-2 text-right font-semibold">Tiền mặt</th>
                <th class="px-2.5 py-2 text-right font-semibold">HĐ</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-slate-100">
              <tr
                v-if="!dailyRevenuesNewestFirst.length"
                class="text-center text-slate-500"
              >
                <td colspan="5" class="py-8">Chưa có dữ liệu doanh thu trong khoảng ngày đã chọn.</td>
              </tr>
              <tr
                v-for="row in dailyRevenuesNewestFirst"
                :key="row.date"
                :class="row.totalRevenueVnd > 0 ? 'bg-emerald-50/30' : ''"
              >
                <td class="whitespace-nowrap px-2.5 py-2 font-medium text-slate-800">
                  {{ row.dateLabel }}
                </td>
                <td class="whitespace-nowrap px-2.5 py-2 text-right font-semibold tabular-nums text-slate-900">
                  {{ formatVnd(row.totalRevenueVnd) }}
                </td>
                <td class="whitespace-nowrap px-2.5 py-2 text-right tabular-nums text-slate-600">
                  {{ formatVnd(row.vnPayRevenueVnd) }}
                </td>
                <td class="whitespace-nowrap px-2.5 py-2 text-right tabular-nums text-slate-600">
                  {{ formatVnd(row.cashRevenueVnd) }}
                </td>
                <td class="whitespace-nowrap px-2.5 py-2 text-right tabular-nums text-slate-600">
                  {{ row.paidInvoicesCount }}
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </UiCard>
    </section>

    <!-- Quản lý AI Key Pool (Gemini AES-256-GCM) -->
    <UiCard>
      <template #header>
        <div class="flex flex-wrap items-center justify-between gap-2">
          <div class="flex items-center gap-2">
            <KeyRound class="h-5 w-5 text-emerald-700" aria-hidden="true" />
            <div>
              <h2 class="text-base font-semibold text-slate-900">
                Quản lý AI Key Pool (Gemini Failover)
              </h2>
              <p class="text-xs text-slate-500">
                Khóa API được mã hóa AES-256-GCM trên CSDL và tự động luân chuyển khi gặp 429/503.
              </p>
            </div>
          </div>
          <UiButton variant="outline" size="sm" :disabled="loadingAiKeys" @click="loadAiKeys">
            <Loader2 v-if="loadingAiKeys" class="h-4 w-4 animate-spin" aria-hidden="true" />
            <RefreshCw v-else class="h-4 w-4" aria-hidden="true" />
            <span>Làm mới</span>
          </UiButton>
        </div>
      </template>

      <div class="space-y-4">
        <UiAlert v-if="aiKeyError" variant="destructive">
          {{ aiKeyError }}
        </UiAlert>
        <UiAlert v-if="aiKeySuccess" variant="success">
          {{ aiKeySuccess }}
        </UiAlert>

        <form class="grid grid-cols-1 gap-3 sm:grid-cols-12 sm:items-end" @submit.prevent="handleAddAiKey">
          <div class="sm:col-span-4">
            <label for="ai-key-label" class="mb-1 block text-xs font-medium text-slate-700">
              Tên gợi nhớ
            </label>
            <UiInput
              id="ai-key-label"
              v-model="aiKeyLabel"
              placeholder="VD: Gemini Key Chính #1"
              maxlength="100"
            />
          </div>
          <div class="sm:col-span-5">
            <label for="ai-key-secret" class="mb-1 block text-xs font-medium text-slate-700">
              Gemini API Key (bắt đầu bằng AIza...)
            </label>
            <UiInput
              id="ai-key-secret"
              v-model="aiKeySecret"
              type="password"
              autocomplete="off"
              placeholder="Nhập khóa API Gemini mới..."
            />
          </div>
          <div class="sm:col-span-3">
            <UiButton type="submit" class="w-full" :disabled="addingAiKey">
              <Loader2 v-if="addingAiKey" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <Plus v-else class="h-4 w-4" aria-hidden="true" />
              <span>Thêm khóa API</span>
            </UiButton>
          </div>
        </form>

        <div v-if="loadingAiKeys" class="flex items-center gap-2 py-4 text-sm text-slate-500">
          <Loader2 class="h-4 w-4 animate-spin" aria-hidden="true" />
          <span>Đang tải danh sách khóa AI...</span>
        </div>

        <div v-else-if="aiKeys.length === 0" class="rounded-xl border border-dashed border-slate-200 py-6 text-center text-sm text-slate-500">
          Chưa có khóa Gemini nào trong Pool. Thêm ít nhất 1 khóa để bật gợi ý lộ trình &amp; hỏi đáp AI.
        </div>

        <div v-else class="overflow-x-auto">
          <table class="w-full min-w-[680px] text-left text-sm">
            <thead>
              <tr class="border-b border-slate-200 bg-slate-50 text-xs uppercase tracking-wide text-slate-600">
                <th class="px-3 py-2 font-semibold">Tên khóa</th>
                <th class="px-3 py-2 font-semibold">Mã ẩn</th>
                <th class="px-3 py-2 font-semibold">Trạng thái</th>
                <th class="px-3 py-2 text-center font-semibold">Lỗi 429/503</th>
                <th class="px-3 py-2 font-semibold">Dùng gần nhất</th>
                <th class="px-3 py-2 text-right font-semibold">Xóa</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-slate-100">
              <tr v-for="item in aiKeys" :key="item.id" class="hover:bg-slate-50/70">
                <td class="px-3 py-2.5 font-medium text-slate-900">
                  {{ item.label }}
                  <span class="ml-1 text-xs uppercase text-slate-400">{{ item.provider }}</span>
                </td>
                <td class="px-3 py-2.5 font-mono text-xs text-slate-700">{{ item.keyHint }}</td>
                <td class="px-3 py-2.5">
                  <UiBadge :variant="getAiKeyStatusVariant(item.status)">
                    {{ item.statusLabel }}
                  </UiBadge>
                </td>
                <td class="px-3 py-2.5 text-center tabular-nums text-slate-700">
                  {{ item.failureCount }}
                </td>
                <td class="px-3 py-2.5 text-xs text-slate-500">
                  {{ item.lastUsedAt ? formatDateTimeVi(item.lastUsedAt) : 'Chưa dùng' }}
                </td>
                <td class="px-3 py-2.5 text-right">
                  <UiButton
                    variant="ghost"
                    size="sm"
                    class="text-rose-600 hover:bg-rose-50 hover:text-rose-700"
                    :disabled="deletingAiKeyId === item.id"
                    @click="handleDeleteAiKey(item)"
                  >
                    <Loader2 v-if="deletingAiKeyId === item.id" class="h-4 w-4 animate-spin" aria-hidden="true" />
                    <Trash2 v-else class="h-4 w-4" aria-hidden="true" />
                  </UiButton>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </UiCard>

    <!-- Danh sách nguy cơ bỏ tập (Rule-based) -->
    <UiCard>
      <template #header>
        <div class="flex flex-col gap-3 lg:flex-row lg:items-center lg:justify-between">
          <div class="space-y-1">
            <div class="flex flex-wrap items-center gap-2">
              <ShieldAlert class="h-5 w-5 text-red-600" />
              <h2 class="text-base font-semibold text-slate-900">
                Nguy cơ bỏ tập (Rule-based)
              </h2>
              <UiBadge v-if="churnList.assessmentDate" variant="secondary">
                Ngày {{ formatDateVi(churnList.assessmentDate) }}
              </UiBadge>
              <UiBadge variant="destructive">Cao: {{ churnList.highCount }}</UiBadge>
              <UiBadge variant="warning">Trung bình: {{ churnList.mediumCount }}</UiBadge>
              <UiBadge variant="success">Thấp: {{ churnList.lowCount }}</UiBadge>
            </div>
            <p class="text-xs text-slate-600">
              Bảo vệ dữ liệu cá nhân (BR-29): danh sách mặc định ẩn danh mã
              <strong>HV-XXXXXX</strong>. Mọi lượt mở xem chi tiết định danh đều được ghi nhật ký
              kiểm toán <code>CHURN_DETAIL_VIEWED</code>.
            </p>
          </div>

          <UiButton :disabled="runningAssessment" @click="handleRunAssessment">
            <Loader2 v-if="runningAssessment" class="h-4 w-4 animate-spin" />
            <Play v-else class="h-4 w-4" />
            Chạy đánh giá ngay
          </UiButton>
        </div>
      </template>

      <div v-if="loadingChurn" class="flex items-center justify-center py-10 text-sm text-slate-500">
        <Loader2 class="mr-2 h-4 w-4 animate-spin" />
        Đang tải danh sách nguy cơ bỏ tập...
      </div>

      <div v-else class="overflow-x-auto">
        <table class="w-full min-w-[820px] text-left text-sm">
          <thead>
            <tr class="border-b border-slate-200 bg-slate-50 text-xs uppercase tracking-wide text-slate-600">
              <th class="px-3 py-2.5 font-semibold">Mã ẩn danh</th>
              <th class="px-3 py-2.5 font-semibold">Điểm / Mức độ</th>
              <th class="px-3 py-2.5 font-semibold">Vắng mặt</th>
              <th class="px-3 py-2.5 font-semibold">Lý do chính (tối đa 3)</th>
              <th class="px-3 py-2.5 font-semibold">Giữ chân</th>
              <th class="px-3 py-2.5 text-right font-semibold">Thao tác</th>
            </tr>
          </thead>
          <tbody class="divide-y divide-slate-100">
            <tr v-if="!churnList.items.length">
              <td colspan="6" class="py-10 text-center text-sm text-slate-500">
                Chưa có bản ghi đánh giá nguy cơ bỏ tập. Nhấn <strong>Chạy đánh giá ngay</strong> để
                phân tích toàn bộ hội viên đang còn hạn gói HV.
              </td>
            </tr>
            <tr
              v-for="item in churnList.items"
              :key="item.id"
              class="hover:bg-slate-50/70"
            >
              <td class="whitespace-nowrap px-3 py-3 font-mono text-sm font-semibold text-slate-900">
                {{ item.maskedCode }}
              </td>
              <td class="whitespace-nowrap px-3 py-3">
                <div class="flex items-center gap-2">
                  <span class="font-bold tabular-nums text-slate-900">{{ item.riskScore }}</span>
                  <UiBadge :variant="getChurnRiskBadgeVariant(item.riskLevel)">
                    {{ item.riskLevelLabel }}
                  </UiBadge>
                </div>
              </td>
              <td class="whitespace-nowrap px-3 py-3 tabular-nums text-slate-700">
                {{ item.daysSinceLastActivity }} ngày
              </td>
              <td class="px-3 py-3">
                <ul v-if="item.topReasons.length" class="space-y-0.5 text-xs text-slate-700">
                  <li v-for="reason in item.topReasons" :key="reason.code">
                    • {{ reason.labelVi }} (+{{ reason.weight }})
                  </li>
                </ul>
                <span v-else class="text-xs text-slate-500">Duy trì tập luyện ổn định</span>
              </td>
              <td class="whitespace-nowrap px-3 py-3 text-xs">
                <span v-if="item.adminApprovedAt" class="inline-flex items-center gap-1 text-emerald-700">
                  <CheckCircle2 class="h-3.5 w-3.5" />
                  Đã gửi {{ formatDateTimeVi(item.adminApprovedAt) }}
                </span>
                <span v-else class="text-slate-500">Chưa phê duyệt</span>
              </td>
              <td class="whitespace-nowrap px-3 py-3 text-right">
                <div class="inline-flex items-center gap-2">
                  <UiButton variant="outline" size="sm" @click="openDetailModal(item)">
                    <Eye class="h-3.5 w-3.5" />
                    Xem chi tiết (ghi audit)
                  </UiButton>
                  <UiButton
                    size="sm"
                    variant="secondary"
                    :disabled="approvingId === item.id"
                    @click="handleApproveRow(item)"
                  >
                    <Loader2 v-if="approvingId === item.id" class="h-3.5 w-3.5 animate-spin" />
                    <BellRing v-else class="h-3.5 w-3.5" />
                    Duyệt & Gửi giữ chân
                  </UiButton>
                </div>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </UiCard>

    <!-- Bảng điều kiện Gate ML (TBD-05) -->
    <UiCard>
      <template #header>
        <div class="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
          <div class="flex items-center gap-2">
            <Activity class="h-5 w-5 text-slate-700" />
            <div>
              <h2 class="text-base font-semibold text-slate-900">
                Bảng điều kiện Gate ML — LightGBM (TBD-05)
              </h2>
              <p class="text-xs text-slate-500">
                Minh bạch 7 tiêu chí kiểm định từ CSDL thực tế. Tuyệt đối không ngụy tạo chỉ số AUC,
                Recall, Precision hay FPR gap.
              </p>
            </div>
          </div>
          <UiBadge :variant="mlGate?.isEligible ? 'success' : 'warning'">
            {{
              mlGate?.isEligible
                ? 'Đã đạt đủ điều kiện kiểm định'
                : 'Chưa đủ điều kiện — đang dùng Rule-based'
            }}
          </UiBadge>
        </div>
      </template>

      <div v-if="loadingGate" class="flex items-center justify-center py-8 text-sm text-slate-500">
        <Loader2 class="mr-2 h-4 w-4 animate-spin" />
        Đang kiểm tra dữ liệu thực tế cho Gate ML...
      </div>

      <div v-else-if="mlGate" class="space-y-4">
        <UiAlert :variant="mlGate.isEligible ? 'success' : 'info'" :title="mlGate.currentModeLabel">
          {{ mlGate.messageVi }}
        </UiAlert>

        <div class="grid grid-cols-1 gap-3 sm:grid-cols-3">
          <div class="rounded-xl border border-slate-200 bg-slate-50 p-3">
            <p class="text-xs text-slate-500">Thời lượng dữ liệu thực tế</p>
            <p class="mt-0.5 text-lg font-bold tabular-nums text-slate-900">
              {{ mlGate.monthsOfData }} tháng
            </p>
          </div>
          <div class="rounded-xl border border-slate-200 bg-slate-50 p-3">
            <p class="text-xs text-slate-500">Hội viên có gói HV</p>
            <p class="mt-0.5 text-lg font-bold tabular-nums text-slate-900">
              {{ mlGate.distinctMembers }} hội viên
            </p>
          </div>
          <div class="rounded-xl border border-slate-200 bg-slate-50 p-3">
            <p class="text-xs text-slate-500">Mẫu rời bỏ thực tế (Churn)</p>
            <p class="mt-0.5 text-lg font-bold tabular-nums text-slate-900">
              {{ mlGate.churnSampleCount }} mẫu
            </p>
          </div>
        </div>

        <div class="overflow-x-auto">
          <table class="w-full min-w-[680px] text-left text-sm">
            <thead>
              <tr class="border-b border-slate-200 bg-slate-50 text-xs uppercase tracking-wide text-slate-600">
                <th class="px-3 py-2 font-semibold">Tiêu chí</th>
                <th class="px-3 py-2 font-semibold">Ngưỡng yêu cầu</th>
                <th class="px-3 py-2 font-semibold">Thực tế</th>
                <th class="px-3 py-2 font-semibold">Trạng thái</th>
                <th class="px-3 py-2 font-semibold">Ghi chú</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-slate-100">
              <tr v-for="criterion in mlGate.criteria" :key="criterion.key">
                <td class="px-3 py-2.5 font-medium text-slate-900">{{ criterion.label }}</td>
                <td class="whitespace-nowrap px-3 py-2.5 tabular-nums text-slate-700">
                  {{ criterion.threshold }}
                </td>
                <td class="whitespace-nowrap px-3 py-2.5 font-semibold tabular-nums text-slate-900">
                  {{ criterion.actualDisplay }}
                </td>
                <td class="whitespace-nowrap px-3 py-2.5">
                  <UiBadge :variant="criterion.passed ? 'success' : 'secondary'">
                    <ShieldCheck v-if="criterion.passed" class="h-3.5 w-3.5" />
                    <XCircle v-else class="h-3.5 w-3.5" />
                    {{ criterion.passed ? 'Đạt' : 'Chưa đạt' }}
                  </UiBadge>
                </td>
                <td class="px-3 py-2.5 text-xs text-slate-600">{{ criterion.note }}</td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </UiCard>

    <!-- Modal xem chi tiết định danh (ghi audit) -->
    <div
      v-if="detailModalOpen"
      class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/50 p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="churn-detail-modal-title"
      @click.self="closeDetailModal"
    >
      <div class="w-full max-w-xl rounded-2xl border border-slate-200 bg-white shadow-xl">
        <div class="flex items-start justify-between gap-3 border-b border-slate-100 px-5 py-4">
          <div>
            <h3 id="churn-detail-modal-title" class="text-lg font-semibold text-slate-900">
              Chi tiết định danh hội viên
            </h3>
            <p class="mt-0.5 text-xs text-slate-500">
              Thao tác này đã được ghi nhận vào nhật ký kiểm toán (<code>CHURN_DETAIL_VIEWED</code>).
            </p>
          </div>
          <button
            type="button"
            class="rounded-lg p-1.5 text-slate-500 hover:bg-slate-100 hover:text-slate-900"
            aria-label="Đóng hộp thoại"
            @click="closeDetailModal"
          >
            <X class="h-5 w-5" />
          </button>
        </div>

        <div class="space-y-4 p-5">
          <div v-if="detailLoading" class="flex items-center justify-center py-8 text-sm text-slate-500">
            <Loader2 class="mr-2 h-4 w-4 animate-spin" />
            Đang tải thông tin và ghi nhật ký kiểm toán...
          </div>

          <template v-else>
            <UiAlert
              v-if="detailError"
              :variant="modalRateLimited ? 'warning' : 'destructive'"
              :title="modalRateLimited ? 'Giới hạn tần suất gửi (429)' : 'Không thể thực hiện'"
            >
              {{ detailError }}
            </UiAlert>
            <UiAlert v-if="modalFeedback" variant="success" title="Đã gửi thông báo giữ chân">
              {{ modalFeedback }}
            </UiAlert>

            <div v-if="selectedDetail" class="space-y-4">
              <div class="grid grid-cols-1 gap-3 rounded-xl border border-slate-200 bg-slate-50 p-4 sm:grid-cols-2">
                <div>
                  <p class="text-xs text-slate-500">Mã ẩn danh</p>
                  <p class="font-mono text-sm font-semibold text-slate-900">
                    {{ selectedDetail.maskedCode }}
                  </p>
                </div>
                <div>
                  <p class="text-xs text-slate-500">Họ và tên</p>
                  <p class="text-sm font-semibold text-slate-900">
                    {{ selectedDetail.fullName }}
                  </p>
                </div>
                <div>
                  <p class="text-xs text-slate-500">Email</p>
                  <p class="text-sm text-slate-800">
                    {{ selectedDetail.email || 'Chưa cập nhật' }}
                  </p>
                </div>
                <div>
                  <p class="text-xs text-slate-500">Số điện thoại</p>
                  <p class="text-sm text-slate-800">
                    {{ selectedDetail.phone || 'Chưa cập nhật' }}
                  </p>
                </div>
                <div>
                  <p class="text-xs text-slate-500">Điểm & Mức độ nguy cơ</p>
                  <div class="mt-0.5 flex items-center gap-2">
                    <span class="font-bold text-slate-900">{{ selectedDetail.riskScore }}</span>
                    <UiBadge :variant="getChurnRiskBadgeVariant(selectedDetail.riskLevel)">
                      {{ selectedDetail.riskLevelLabel }}
                    </UiBadge>
                  </div>
                </div>
                <div>
                  <p class="text-xs text-slate-500">Số ngày vắng mặt</p>
                  <p class="text-sm font-semibold text-slate-900">
                    {{ selectedDetail.daysSinceLastActivity }} ngày
                  </p>
                </div>
              </div>

              <div class="space-y-1.5">
                <p class="text-xs font-semibold uppercase tracking-wide text-slate-500">
                  Lý do đánh giá
                </p>
                <ul v-if="selectedDetail.topReasons.length" class="space-y-1 text-sm text-slate-700">
                  <li v-for="r in selectedDetail.topReasons" :key="r.code">
                    • {{ r.labelVi }} (+{{ r.weight }} điểm)
                  </li>
                </ul>
                <p v-else class="text-sm text-slate-500">Không có lý do cảnh báo.</p>
              </div>

              <div class="space-y-1.5">
                <label
                  for="retention-custom-message"
                  class="block text-xs font-medium text-slate-700"
                >
                  Lời nhắn giữ chân tùy chỉnh (tối đa 1 thông báo / 7 ngày)
                </label>
                <textarea
                  id="retention-custom-message"
                  v-model="customRetentionMessage"
                  rows="3"
                  maxlength="800"
                  placeholder="Để trống để dùng nội dung gợi ý thân thiện mặc định..."
                  class="w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm text-slate-900 placeholder:text-slate-400 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
                />
              </div>

              <p v-if="selectedDetail.adminApprovedAt" class="text-xs text-emerald-700">
                Lần phê duyệt gần nhất: {{ formatDateTimeVi(selectedDetail.adminApprovedAt) }}
              </p>
            </div>
          </template>
        </div>

        <div class="flex flex-wrap items-center justify-end gap-2 border-t border-slate-100 px-5 py-3.5">
          <UiButton variant="outline" @click="closeDetailModal">Đóng</UiButton>
          <UiButton
            v-if="selectedDetail"
            :disabled="modalApproving || detailLoading"
            @click="handleApproveFromModal"
          >
            <Loader2 v-if="modalApproving" class="h-4 w-4 animate-spin" />
            <BellRing v-else class="h-4 w-4" />
            Duyệt & Gửi giữ chân
          </UiButton>
        </div>
      </div>
    </div>
  </div>
</template>
