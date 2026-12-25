<script setup lang="ts">
import {
  AlertTriangle,
  CheckCircle2,
  Clock,
  Home,
  Loader2,
  LogIn,
  ReceiptText,
  RefreshCw,
  ShieldCheck,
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
  confirmSandboxVnPayReturn,
  syncVnPayReturn,
  type VnPayReturnResultDto,
} from '@/services/billingApi'
import { useAuthStore } from '@/stores/auth'
import { useNotificationStore } from '@/stores/notifications'

const MAX_POLL_ATTEMPTS = 5 as const
const POLL_INTERVAL_MS = 2000 as const

const authStore = useAuthStore()
const notificationStore = useNotificationStore()

const loading = ref(true)
const errorMessage = ref('')
const actionError = ref('')
const result = ref<VnPayReturnResultDto | null>(null)
const currentStatus = ref<string | null>(null)
const pollAttempts = ref(0)
const polling = ref(false)
const syncing = ref(false)
const confirmingSandbox = ref(false)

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

const canCheckAgain = computed(() => {
  if (!result.value || !result.value.signatureValid) return false
  return (
    currentStatus.value === 'Pending' ||
    (currentStatus.value === 'Expired' && result.value.vnpResponseCode === '00')
  )
})

function clearPollTimer(): void {
  if (pollTimer !== null) {
    clearTimeout(pollTimer)
    pollTimer = null
  }
}

function applyResultUpdate(updated: VnPayReturnResultDto): void {
  result.value = updated
  currentStatus.value = updated.invoiceStatus
  if (updated.invoiceStatus !== 'Pending') {
    clearPollTimer()
    polling.value = false
  }
  if (updated.invoiceStatus === 'Paid' && authStore.isAuthenticated) {
    void notificationStore.loadUnreadCount()
  }
}

function scheduleNextPoll(): void {
  if (currentStatus.value !== 'Pending' || pollAttempts.value >= MAX_POLL_ATTEMPTS) {
    polling.value = false
    return
  }

  polling.value = true
  pollTimer = setTimeout(() => {
    void pollReturnStatus()
  }, POLL_INTERVAL_MS)
}

async function pollReturnStatus(): Promise<void> {
  pollAttempts.value += 1
  try {
    const query = typeof window !== 'undefined' ? window.location.search : ''
    const updated = await checkVnPayReturn(query)
    applyResultUpdate(updated)
    if (updated.invoiceStatus === 'Paid' || updated.invoiceStatus === 'Failed') {
      return
    }
  } catch {
    polling.value = false
    return
  }

  scheduleNextPoll()
}

async function handleSyncNow(manual = true): Promise<void> {
  if (syncing.value || confirmingSandbox.value) {
    return
  }
  if (manual) {
    actionError.value = ''
  }
  syncing.value = true
  try {
    const query = typeof window !== 'undefined' ? window.location.search : ''
    const updated = await syncVnPayReturn(query)
    applyResultUpdate(updated)
  } catch (err) {
    if (manual) {
      actionError.value =
        err instanceof ApiError
          ? err.message
          : 'Không thể đồng bộ trạng thái thanh toán lúc này.'
    }
  } finally {
    syncing.value = false
  }
}

async function handleSandboxConfirm(): Promise<void> {
  if (confirmingSandbox.value) {
    return
  }
  actionError.value = ''
  confirmingSandbox.value = true
  try {
    const query = typeof window !== 'undefined' ? window.location.search : ''
    const confirmed = await confirmSandboxVnPayReturn(query)
    applyResultUpdate(confirmed)
  } catch (err) {
    actionError.value =
      err instanceof ApiError
        ? err.message
        : 'Không thể xác nhận giao dịch bằng chữ ký VNPay Sandbox.'
  } finally {
    confirmingSandbox.value = false
  }
}

async function loadReturnResult(): Promise<void> {
  loading.value = true
  errorMessage.value = ''
  actionError.value = ''
  try {
    const query = typeof window !== 'undefined' ? window.location.search : ''
    const data = await checkVnPayReturn(query)
    applyResultUpdate(data)

    if (
      data.signatureValid &&
      data.orderId &&
      (data.invoiceStatus === 'Pending' ||
        (data.invoiceStatus === 'Expired' && data.vnpResponseCode === '00'))
    ) {
      await handleSyncNow(false)
      if (currentStatus.value === 'Pending') {
        scheduleNextPoll()
      }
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
  <div class="mx-auto flex min-h-[75dvh] max-w-xl items-center justify-center px-4 py-8">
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

        <UiAlert v-if="actionError" variant="destructive">{{ actionError }}</UiAlert>

        <UiAlert v-if="result.syncNote && currentStatus !== 'Paid'" variant="warning">
          {{ result.syncNote }}
        </UiAlert>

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

        <!-- Sandbox Dev Fallback Confirmation when localhost IPN tunnel is unavailable -->
        <div
          v-if="result.sandboxFallbackAvailable && currentStatus !== 'Paid'"
          class="space-y-3 rounded-xl border border-emerald-200 bg-emerald-50/70 p-4"
        >
          <div class="flex items-start gap-2.5 text-sm text-emerald-950">
            <ShieldCheck class="mt-0.5 h-5 w-5 shrink-0 text-emerald-700" aria-hidden="true" />
            <div class="space-y-1">
              <p class="font-semibold">Xác nhận Sandbox bằng chữ ký HMAC-SHA512 VNPay</p>
              <p class="text-xs leading-relaxed text-emerald-900/85">
                Phản hồi trả về từ VNPay Sandbox đã được kiểm tra chữ ký hợp lệ với mã thành công
                <code>00</code>. Nếu máy chủ local chưa mở tunnel IPN khớp với Cổng VNPay, bạn có
                thể xác nhận kích hoạt gói tập ngay tại đây (chỉ bật ở chế độ Development).
              </p>
            </div>
          </div>
          <UiButton
            class="w-full min-h-12"
            :disabled="confirmingSandbox || syncing"
            @click="handleSandboxConfirm"
          >
            <Loader2 v-if="confirmingSandbox" class="h-4 w-4 animate-spin" aria-hidden="true" />
            <ShieldCheck v-else class="h-4 w-4" aria-hidden="true" />
            <span>Xác nhận thanh toán ngay (Sandbox Dev)</span>
          </UiButton>
        </div>

        <UiButton
          v-if="canCheckAgain"
          variant="outline"
          class="w-full min-h-12"
          :disabled="syncing || confirmingSandbox"
          @click="handleSyncNow(true)"
        >
          <Loader2 v-if="syncing" class="h-4 w-4 animate-spin" aria-hidden="true" />
          <RefreshCw v-else class="h-4 w-4" aria-hidden="true" />
          <span>Kiểm tra &amp; đối soát lại trạng thái VNPay</span>
        </UiButton>

        <div class="flex flex-col gap-2 pt-1 sm:flex-row">
          <RouterLink v-if="authStore.isAuthenticated" to="/member/plans" class="flex-1">
            <UiButton class="w-full min-h-12">Xem gói tập &amp; hóa đơn</UiButton>
          </RouterLink>
          <RouterLink v-else to="/login" class="flex-1">
            <UiButton class="w-full min-h-12">
              <LogIn class="h-4 w-4" aria-hidden="true" />
              <span>Đăng nhập để xem gói tập</span>
            </UiButton>
          </RouterLink>
          <RouterLink to="/" class="flex-1">
            <UiButton variant="outline" class="w-full min-h-12">
              <Home class="h-4 w-4" aria-hidden="true" />
              <span>Về trang chủ</span>
            </UiButton>
          </RouterLink>
        </div>
      </div>
    </UiCard>
  </div>
</template>
