<script setup lang="ts">
import { ClipboardCheck, Loader2, ReceiptText, RefreshCw, Users } from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import { APP_TIMEZONE, formatDateTimeVi, formatDateVi, formatVnd } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  getDailyReconciliation,
  type DailyReconciliationDto,
} from '@/services/billingApi'

function getTodayVietnamDateIso(): string {
  return new Intl.DateTimeFormat('en-CA', {
    timeZone: APP_TIMEZONE,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).format(new Date())
}

const selectedDate = ref(getTodayVietnamDateIso())
const loading = ref(false)
const errorMessage = ref('')
const report = ref<DailyReconciliationDto | null>(null)

const displayDateLabel = computed(() => {
  if (!selectedDate.value) return ''
  return formatDateVi(`${selectedDate.value}T12:00:00+07:00`)
})

async function loadReconciliation(): Promise<void> {
  if (!selectedDate.value) {
    errorMessage.value = 'Vui lòng chọn ngày cần đối soát.'
    return
  }

  loading.value = true
  errorMessage.value = ''
  try {
    report.value = await getDailyReconciliation(selectedDate.value)
  } catch (err) {
    errorMessage.value =
      err instanceof ApiError ? err.message : 'Không thể tải dữ liệu đối soát ngày.'
  } finally {
    loading.value = false
  }
}

onMounted(() => {
  void loadReconciliation()
})
</script>

<template>
  <div class="space-y-6">
    <div class="flex flex-col gap-3 sm:flex-row sm:items-end sm:justify-between">
      <div>
        <h2 class="text-xl font-bold tracking-tight text-slate-900">Đối soát tiền mặt theo ngày</h2>
        <p class="text-sm text-slate-600">
          Tổng hợp phiếu thu tiền mặt đã xác nhận theo ngày giờ Việt Nam (Asia/Ho_Chi_Minh).
        </p>
      </div>

      <div class="flex flex-wrap items-end gap-2">
        <div class="space-y-1">
          <label for="recon-date" class="block text-xs font-medium text-slate-700">
            Ngày đối soát
          </label>
          <input
            id="recon-date"
            v-model="selectedDate"
            type="date"
            class="flex min-h-10 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus-visible:border-sky-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-sky-600/25"
            @change="loadReconciliation"
          />
        </div>
        <UiButton variant="outline" :disabled="loading" @click="loadReconciliation">
          <Loader2 v-if="loading" class="h-4 w-4 animate-spin" aria-hidden="true" />
          <RefreshCw v-else class="h-4 w-4" aria-hidden="true" />
          <span>Tải lại</span>
        </UiButton>
      </div>
    </div>

    <UiAlert v-if="errorMessage" variant="destructive">{{ errorMessage }}</UiAlert>

    <div
      v-if="loading && !report"
      class="flex items-center justify-center gap-2 py-12 text-sm text-slate-500"
    >
      <Loader2 class="h-5 w-5 animate-spin text-sky-600" aria-hidden="true" />
      <span>Đang tải báo cáo đối soát...</span>
    </div>

    <template v-else-if="report">
      <!-- KPI Cards -->
      <div class="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
        <UiCard>
          <p class="text-xs font-medium uppercase tracking-wide text-slate-500">
            Tổng phiếu thu ({{ displayDateLabel }})
          </p>
          <p class="mt-2 text-3xl font-bold tracking-tight text-slate-900">
            {{ report.totalCount }}
          </p>
        </UiCard>
        <UiCard>
          <p class="text-xs font-medium uppercase tracking-wide text-slate-500">
            Tổng thực thu tiền mặt
          </p>
          <p class="mt-2 text-3xl font-bold tracking-tight text-emerald-700">
            {{ formatVnd(report.totalCashVnd) }}
          </p>
        </UiCard>
        <UiCard class="sm:col-span-2 lg:col-span-1">
          <p class="text-xs font-medium uppercase tracking-wide text-slate-500">
            Số nhân viên phát sinh phiếu
          </p>
          <p class="mt-2 text-3xl font-bold tracking-tight text-sky-700">
            {{ report.staffBreakdown.length }}
          </p>
        </UiCard>
      </div>

      <!-- Staff Breakdown -->
      <UiCard>
        <template #header>
          <div class="flex items-center gap-2">
            <Users class="h-5 w-5 text-sky-600" aria-hidden="true" />
            <h3 class="text-base font-bold text-slate-900">Phân bổ theo nhân viên thu</h3>
          </div>
        </template>

        <div v-if="report.staffBreakdown.length > 0" class="overflow-x-auto">
          <table class="w-full min-w-[420px] text-left text-sm">
            <thead class="border-b border-slate-200 text-xs uppercase text-slate-500">
              <tr>
                <th class="py-2.5 pr-4 font-semibold">Nhân viên thu</th>
                <th class="px-4 py-2.5 text-right font-semibold">Số phiếu</th>
                <th class="py-2.5 pl-4 text-right font-semibold">Tổng tiền mặt</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-slate-100">
              <tr v-for="row in report.staffBreakdown" :key="row.staffId ?? row.staffName">
                <td class="py-3 pr-4 font-medium text-slate-900">{{ row.staffName }}</td>
                <td class="px-4 py-3 text-right text-slate-700">{{ row.receiptCount }}</td>
                <td class="py-3 pl-4 text-right font-bold text-emerald-700">
                  {{ formatVnd(row.totalCashVnd) }}
                </td>
              </tr>
            </tbody>
          </table>
        </div>
        <p v-else class="text-sm text-slate-500">
          Không có phiếu thu tiền mặt nào trong ngày {{ displayDateLabel }}.
        </p>
      </UiCard>

      <!-- Receipts Table -->
      <UiCard>
        <template #header>
          <div class="flex items-center justify-between gap-2">
            <div class="flex items-center gap-2">
              <ReceiptText class="h-5 w-5 text-emerald-600" aria-hidden="true" />
              <h3 class="text-base font-bold text-slate-900">Danh sách phiếu thu trong ngày</h3>
            </div>
            <UiBadge variant="outline">
              <ClipboardCheck class="mr-1 h-3.5 w-3.5" aria-hidden="true" />
              <span>{{ report.totalCount }} phiếu</span>
            </UiBadge>
          </div>
        </template>

        <div v-if="report.receipts.length > 0" class="overflow-x-auto">
          <table class="w-full min-w-[760px] text-left text-sm">
            <thead class="border-b border-slate-200 text-xs uppercase text-slate-500">
              <tr>
                <th class="py-2.5 pr-3 font-semibold">Mã phiếu</th>
                <th class="px-3 py-2.5 font-semibold">Thời gian thu</th>
                <th class="px-3 py-2.5 font-semibold">Hội viên</th>
                <th class="px-3 py-2.5 font-semibold">Gói tập</th>
                <th class="px-3 py-2.5 font-semibold">Nhân viên thu</th>
                <th class="py-2.5 pl-3 text-right font-semibold">Thực thu</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-slate-100">
              <tr v-for="receipt in report.receipts" :key="receipt.invoiceId">
                <td class="py-3 pr-3 font-mono text-xs text-slate-700">
                  {{ receipt.vnpTxnRef }}
                </td>
                <td class="px-3 py-3 text-xs text-slate-600">
                  {{ formatDateTimeVi(receipt.paidAt) }}
                </td>
                <td class="px-3 py-3 font-medium text-slate-900">
                  {{ receipt.memberName }}
                </td>
                <td class="px-3 py-3">
                  <div class="flex items-center gap-1.5">
                    <UiBadge variant="secondary">{{ receipt.planKind }}</UiBadge>
                    <span class="text-slate-700">{{ receipt.planName ?? '—' }}</span>
                  </div>
                </td>
                <td class="px-3 py-3 text-slate-700">{{ receipt.staffName }}</td>
                <td class="py-3 pl-3 text-right">
                  <div class="font-bold text-emerald-700">
                    {{ formatVnd(receipt.finalAmountVnd) }}
                  </div>
                  <div v-if="receipt.discountAmountVnd > 0" class="text-xs text-slate-400">
                    Giảm {{ formatVnd(receipt.discountAmountVnd) }}
                  </div>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
        <p v-else class="text-sm text-slate-500">Chưa phát sinh phiếu thu tiền mặt nào trong ngày.</p>
      </UiCard>
    </template>
  </div>
</template>
