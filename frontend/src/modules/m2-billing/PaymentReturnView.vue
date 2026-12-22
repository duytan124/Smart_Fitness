<script setup lang="ts">
import {
  AlertTriangle,
  CheckCircle2,
  Clock,
  Home,
  Loader2,
  ReceiptText,
  XCircle,
} from 'lucide-vue-next'
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import { formatVnd } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  INVOICE_STATUS_LABELS,
  checkVnPayReturn,
  getOrder,
  type VnPayReturnResultDto,
} from '@/services/billingApi'
import { useAuthStore } from '@/stores/auth'

const MAX_POLL_ATTEMPTS = 5 as const
const POLL_INTERVAL_MS = 2000 as const

const authStore = useAuthStore()

const loading = ref(true)
const errorMessage = ref('')
const result = ref<VnPayReturnResultDto | null>(null)
const currentStatus = ref<string | null>(null)
const pollAttempts = ref(0)
const polling = ref(false)

let pollTimer: ReturnType<typeof setTimeout> | null = null

const statusLabel = computed(() => {
  if (!currentStatus.value) {
    return 'Không xác định'
  }
  return INVOICE_STATUS_LABELS[currentStatus.value] ?? currentStatus.value
})

const statusVariant = computed<'success' | 'warning' | 'destructive' | 'secondary'>(() => {
  if (!result.value || !result.value.signatureValid) return 'destructive'
  if (currentStatus.value === 'Paid') return 'success'
  if (currentStatus.value === 'Pending') return 'warning'
  if (currentStatus.value === 'Failed' || currentStatus.value === 'Expired') return 'destructive'
  return 'secondary'
})

function clearPollTimer(): void {
  if (pollTimer !== null) {
    clearTimeout(pollTimer)
    pollTimer = null
  }
}

function scheduleNextPoll(orderId: string): void {
  if (!authStore.isAuthenticated) {
    return
  }
  if (currentStatus.value !== 'Pending' || pollAttempts.value >= MAX_POLL_ATTEMPTS) {
    polling.value = false
    return
  }

  polling.value = true
  pollTimer = setTimeout(() => {
    void pollOrderStatus(orderId)
  }, POLL_INTERVAL_MS)
}

async function pollOrderStatus(orderId: string): Promise<void> {
  pollAttempts.value += 1
  try {
    const invoice = await getOrder(orderId)
    currentStatus.value = invoice.status
    if (invoice.status === 'Paid' && result.value) {
      result.value = {
        ...result.value,
        invoiceStatus: invoice.status,
        message: 'Thanh toán thành công. Gói tập của bạn đã được kích hoạt.',
      }
      polling.value = false
      return
    }
    if (invoice.status === 'Failed' && result.value) {
      result.value = {
        ...result.value,
        invoiceStatus: invoice.status,
        message: 'Giao dịch thanh toán không thành công hoặc đã bị hủy.',
      }
      polling.value = false
      return
    }
    if (invoice.status === 'Expired' && result.value) {
      result.value = {
        ...result.value,
        invoiceStatus: invoice.status,
        message: 'Đơn hàng đã quá thời hạn thanh toán.',
      }
      polling.value = false
      return
    }
  } catch {
    // Dừng nhẹ nhàng nếu phiên đăng nhập hết hạn hoặc lỗi mạng tạm thời khi hỏi lại.
    polling.value = false
    return
  }

  scheduleNextPoll(orderId)
}

async function loadReturnResult(): Promise<void> {
  loading.value = true
  errorMessage.value = ''
  try {
    const query = typeof window !== 'undefined' ? window.location.search : ''
    const data = await checkVnPayReturn(query)
    result.value = data
    currentStatus.value = data.invoiceStatus

    if (data.signatureValid && data.orderId && data.invoiceStatus === 'Pending') {
      scheduleNextPoll(data.orderId)
    }
  } catch (err) {
    errorMessage.value =
      err instanceof ApiError
        ? err.message
        : 'Không thể kiểm tra kết quả thanh toán từ VNPay.'
  } finally {
    loading.value = false
  }
}

onMounted(() => {
  void loadReturnResult()
})

onBeforeUnmount(() => {
  clearPollTimer()
})
</script>

<template>
  <div class="mx-auto flex min-h-[70vh] max-w-xl items-center justify-center px-4 py-10">
    <UiCard class="w-full">
      <template #header>
        <div class="flex items-center justify-between gap-2">
          <div class="flex items-center gap-2">
            <ReceiptText class="h-5 w-5 text-emerald-600" aria-hidden="true" />
            <h1 class="text-lg font-bold text-slate-900">Kết quả thanh toán VNPay</h1>
          </div>
          <UiBadge v-if="result" :variant="statusVariant">{{ statusLabel }}</UiBadge>
        </div>
      </template>

      <div
        v-if="loading"
        class="flex flex-col items-center justify-center gap-3 py-8 text-sm text-slate-600"
      >
        <Loader2 class="h-7 w-7 animate-spin text-emerald-600" aria-hidden="true" />
        <span>Đang kiểm tra phản hồi giao dịch từ VNPay...</span>
      </div>

      <UiAlert v-else-if="errorMessage" variant="destructive">
        {{ errorMessage }}
      </UiAlert>

      <div v-else-if="result" class="space-y-4">
        <!-- Invalid Signature -->
        <div v-if="!result.signatureValid" class="flex flex-col items-center gap-3 py-3 text-center">
          <AlertTriangle class="h-12 w-12 text-red-600" aria-hidden="true" />
          <h2 class="text-base font-bold text-red-700">Chữ ký giao dịch không hợp lệ</h2>
          <p class="text-sm text-slate-600">{{ result.message }}</p>
        </div>

        <!-- Paid -->
        <div
          v-else-if="currentStatus === 'Paid'"
          class="flex flex-col items-center gap-3 py-3 text-center"
        >
          <CheckCircle2 class="h-12 w-12 text-emerald-600" aria-hidden="true" />
          <h2 class="text-base font-bold text-emerald-800">Thanh toán thành công</h2>
          <p class="text-sm text-slate-600">{{ result.message }}</p>
        </div>

        <!-- Pending -->
        <div
          v-else-if="currentStatus === 'Pending'"
          class="flex flex-col items-center gap-3 py-3 text-center"
        >
          <Clock class="h-12 w-12 text-amber-600" aria-hidden="true" />
          <h2 class="text-base font-bold text-amber-800">
            Hệ thống đang chờ xác nhận IPN từ VNPay
          </h2>
          <p class="text-sm text-slate-600">{{ result.message }}</p>
          <p v-if="polling" class="inline-flex items-center gap-2 text-xs text-slate-500">
            <Loader2 class="h-3.5 w-3.5 animate-spin text-amber-600" aria-hidden="true" />
            <span>Đang tự động cập nhật trạng thái ({{ pollAttempts }}/{{ MAX_POLL_ATTEMPTS }})...</span>
          </p>
        </div>

        <!-- Failed / Expired -->
        <div v-else class="flex flex-col items-center gap-3 py-3 text-center">
          <XCircle class="h-12 w-12 text-red-600" aria-hidden="true" />
          <h2 class="text-base font-bold text-red-700">Giao dịch chưa hoàn tất</h2>
          <p class="text-sm text-slate-600">{{ result.message }}</p>
        </div>

        <div class="space-y-2 rounded-xl border border-slate-200 bg-slate-50 p-4 text-sm">
          <div v-if="result.vnpTxnRef" class="flex justify-between gap-2">
            <span class="text-slate-500">Mã đơn hàng:</span>
            <span class="font-mono font-semibold text-slate-900">{{ result.vnpTxnRef }}</span>
          </div>
          <div v-if="result.amountVnd !== null" class="flex justify-between gap-2">
            <span class="text-slate-500">Số tiền:</span>
            <span class="font-semibold text-emerald-700">{{ formatVnd(result.amountVnd) }}</span>
          </div>
          <div v-if="result.vnpResponseCode" class="flex justify-between gap-2">
            <span class="text-slate-500">Mã phản hồi VNPay:</span>
            <span class="font-mono text-slate-800">{{ result.vnpResponseCode }}</span>
          </div>
        </div>

        <div class="flex flex-col gap-2 pt-2 sm:flex-row">
          <RouterLink v-if="authStore.isAuthenticated" to="/member/plans" class="flex-1">
            <UiButton class="w-full">Xem gói tập &amp; hóa đơn</UiButton>
          </RouterLink>
          <RouterLink to="/" class="flex-1">
            <UiButton variant="outline" class="w-full">
              <Home class="h-4 w-4" aria-hidden="true" />
              <span>Về trang chủ</span>
            </UiButton>
          </RouterLink>
        </div>
      </div>
    </UiCard>
  </div>
</template>
