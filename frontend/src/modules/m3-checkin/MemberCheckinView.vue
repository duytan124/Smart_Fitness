<script setup lang="ts">
import {
  Check,
  Clock,
  Copy,
  Flame,
  History,
  Lock,
  QrCode,
  RefreshCw,
  ShieldCheck,
} from 'lucide-vue-next'
import QRCode from 'qrcode'
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import { formatDateTimeVi } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  CHECKIN_METHOD_LABELS,
  CHECKIN_STATUS_LABELS,
  formatRejectReasonVi,
  generateQrTokenApi,
  listMyCheckinsApi,
  type CheckinLogDto,
  type QrTokenResponse,
} from '@/services/checkinApi'

const AUTO_REFRESH_THRESHOLD_SECONDS = 3

const qrData = ref<QrTokenResponse | null>(null)
const qrImageDataUrl = ref('')
const isLoadingQr = ref(false)
const qrErrorMessage = ref('')
const blockedCode = ref<'MEMBERSHIP_INACTIVE' | 'ACCOUNT_LOCKED' | null>(null)
const remainingSeconds = ref(0)
const copiedShortCode = ref(false)

const historyItems = ref<CheckinLogDto[]>([])
const historyTotal = ref(0)
const isLoadingHistory = ref(false)
const historyError = ref('')

let countdownTimer: ReturnType<typeof setInterval> | null = null
let copiedResetTimer: ReturnType<typeof setTimeout> | null = null
let isDisposed = false

const formattedShortCode = computed(() => {
  const code = qrData.value?.shortCode ?? ''
  if (code.length === 8) {
    return `${code.slice(0, 4)} - ${code.slice(4)}`
  }
  return code
})

const progressPercent = computed(() => {
  const ttl = qrData.value?.ttlSeconds ?? 45
  if (ttl <= 0) {
    return 0
  }
  return Math.max(0, Math.min(100, (remainingSeconds.value / ttl) * 100))
})

const isExpiringSoon = computed(() => remainingSeconds.value <= 10)

async function loadQrToken(): Promise<void> {
  if (isLoadingQr.value || isDisposed) {
    return
  }

  isLoadingQr.value = true
  qrErrorMessage.value = ''

  try {
    const response = await generateQrTokenApi()
    if (isDisposed) {
      return
    }

    const dataUrl = await QRCode.toDataURL(response.token, {
      width: 320,
      margin: 2,
      errorCorrectionLevel: 'M',
      color: {
        dark: '#0f172a',
        light: '#ffffff',
      },
    })

    if (isDisposed) {
      return
    }

    qrData.value = response
    qrImageDataUrl.value = dataUrl
    blockedCode.value = null
    updateRemainingSeconds()
  } catch (error: unknown) {
    if (isDisposed) {
      return
    }

    qrData.value = null
    qrImageDataUrl.value = ''
    remainingSeconds.value = 0

    if (error instanceof ApiError) {
      if (error.status === 403 && error.code === 'MEMBERSHIP_INACTIVE') {
        blockedCode.value = 'MEMBERSHIP_INACTIVE'
        qrErrorMessage.value = error.message
        return
      }
      if (error.status === 403 && error.code === 'ACCOUNT_LOCKED') {
        blockedCode.value = 'ACCOUNT_LOCKED'
        qrErrorMessage.value = error.message
        return
      }
      qrErrorMessage.value = error.message
      return
    }

    qrErrorMessage.value = 'Không thể tạo mã QR check-in. Vui lòng thử lại.'
  } finally {
    isLoadingQr.value = false
  }
}

async function loadHistory(): Promise<void> {
  if (isLoadingHistory.value || isDisposed) {
    return
  }

  isLoadingHistory.value = true
  historyError.value = ''

  try {
    const result = await listMyCheckinsApi(1, 15)
    if (isDisposed) {
      return
    }
    historyItems.value = result.items
    historyTotal.value = result.totalCount
  } catch (error: unknown) {
    if (isDisposed) {
      return
    }
    historyError.value =
      error instanceof ApiError
        ? error.message
        : 'Không thể tải lịch sử check-in lúc này.'
  } finally {
    isLoadingHistory.value = false
  }
}

function updateRemainingSeconds(): void {
  if (!qrData.value) {
    remainingSeconds.value = 0
    return
  }

  const expiresAtMs = Date.parse(qrData.value.expiresAt)
  if (Number.isNaN(expiresAtMs)) {
    remainingSeconds.value = 0
    return
  }

  const diffSeconds = Math.max(0, Math.ceil((expiresAtMs - Date.now()) / 1000))
  remainingSeconds.value = diffSeconds

  if (
    diffSeconds <= AUTO_REFRESH_THRESHOLD_SECONDS &&
    !isLoadingQr.value &&
    blockedCode.value === null
  ) {
    void loadQrToken()
  }
}

async function handleManualRefresh(): Promise<void> {
  blockedCode.value = null
  await Promise.all([loadQrToken(), loadHistory()])
}

async function copyShortCode(): Promise<void> {
  const code = qrData.value?.shortCode
  if (!code || typeof navigator === 'undefined' || !navigator.clipboard) {
    return
  }

  try {
    await navigator.clipboard.writeText(code)
    copiedShortCode.value = true
    if (copiedResetTimer) {
      clearTimeout(copiedResetTimer)
    }
    copiedResetTimer = setTimeout(() => {
      copiedShortCode.value = false
    }, 2000)
  } catch {
    // Bỏ qua nếu trình duyệt từ chối quyền clipboard.
  }
}

function handleVisibilityChange(): void {
  if (typeof document === 'undefined' || document.visibilityState !== 'visible') {
    return
  }

  if (blockedCode.value === null) {
    updateRemainingSeconds()
  }
}

onMounted(() => {
  void loadQrToken()
  void loadHistory()

  countdownTimer = setInterval(() => {
    updateRemainingSeconds()
  }, 500)

  if (typeof document !== 'undefined') {
    document.addEventListener('visibilitychange', handleVisibilityChange)
  }
})

onBeforeUnmount(() => {
  isDisposed = true
  if (countdownTimer) {
    clearInterval(countdownTimer)
    countdownTimer = null
  }
  if (copiedResetTimer) {
    clearTimeout(copiedResetTimer)
    copiedResetTimer = null
  }
  if (typeof document !== 'undefined') {
    document.removeEventListener('visibilitychange', handleVisibilityChange)
  }
})
</script>

<template>
  <div class="space-y-5">
    <!-- Trạng thái gói HV chưa hoạt động / bảo lưu / hết hạn (BR-36) -->
    <UiCard v-if="blockedCode === 'MEMBERSHIP_INACTIVE'" class="border-amber-200 bg-amber-50/70">
      <div class="flex flex-col items-center space-y-4 py-4 text-center">
        <div
          class="flex h-16 w-16 items-center justify-center rounded-2xl bg-amber-100 text-amber-700"
        >
          <Lock class="h-8 w-8" aria-hidden="true" />
        </div>
        <div class="space-y-1.5">
          <h2 class="text-lg font-bold text-slate-900">Mã QR check-in tạm khóa</h2>
          <p class="mx-auto max-w-md text-sm leading-relaxed text-slate-700">
            {{
              qrErrorMessage ||
                'Gói hội viên của bạn chưa kích hoạt, đang bảo lưu hoặc đã hết hạn. Vui lòng đăng ký hoặc gia hạn gói để mở khóa check-in.'
            }}
          </p>
        </div>
        <div class="flex flex-wrap items-center justify-center gap-2.5">
          <UiButton as-child size="mobile">
            <RouterLink to="/member/plans">Xem & gia hạn gói tập</RouterLink>
          </UiButton>
          <UiButton variant="outline" size="mobile" :disabled="isLoadingQr" @click="handleManualRefresh">
            <RefreshCw class="h-4 w-4" :class="isLoadingQr && 'animate-spin'" aria-hidden="true" />
            <span>Kiểm tra lại</span>
          </UiButton>
        </div>
      </div>
    </UiCard>

    <!-- Tài khoản bị khóa -->
    <UiAlert
      v-else-if="blockedCode === 'ACCOUNT_LOCKED'"
      variant="destructive"
      title="Tài khoản đang bị khóa"
    >
      <p>{{ qrErrorMessage }}</p>
    </UiAlert>

    <!-- Thẻ mã QR động chính -->
    <UiCard v-else class="overflow-hidden border-emerald-200/80 shadow-sm">
      <template #header>
        <div class="flex items-center justify-between gap-3">
          <div class="flex items-center gap-2.5">
            <div
              class="flex h-9 w-9 items-center justify-center rounded-xl bg-emerald-100 text-emerald-700"
            >
              <QrCode class="h-5 w-5" aria-hidden="true" />
            </div>
            <div>
              <h2 class="text-base font-bold text-slate-900">Mã QR động vào phòng tập</h2>
              <p class="text-xs text-slate-500">Chỉ dùng 1 lần · Tự làm mới bảo mật</p>
            </div>
          </div>

          <UiBadge :variant="isExpiringSoon ? 'warning' : 'success'">
            <Clock class="h-3.5 w-3.5" aria-hidden="true" />
            <span>{{ remainingSeconds }}s</span>
          </UiBadge>
        </div>
      </template>

      <div class="flex flex-col items-center space-y-5">
        <UiAlert v-if="qrErrorMessage" variant="destructive" title="Không tải được mã QR" class="w-full">
          <p>{{ qrErrorMessage }}</p>
        </UiAlert>

        <!-- Khung ảnh QR -->
        <div
          class="flex h-72 w-72 max-w-full items-center justify-center rounded-2xl border-2 border-slate-200 bg-white p-3 shadow-inner"
        >
          <img
            v-if="qrImageDataUrl"
            :src="qrImageDataUrl"
            alt="Mã QR động check-in phòng tập Smart Fitness"
            class="h-full w-full rounded-lg object-contain"
          />
          <div
            v-else-if="isLoadingQr"
            class="flex flex-col items-center gap-2 text-sm text-slate-500"
          >
            <RefreshCw class="h-7 w-7 animate-spin text-emerald-600" aria-hidden="true" />
            <span>Đang tạo mã QR...</span>
          </div>
          <div v-else class="flex flex-col items-center gap-2 text-center text-sm text-slate-500">
            <QrCode class="h-10 w-10 text-slate-300" aria-hidden="true" />
            <span>Chưa có mã QR. Nhấn "Làm mới mã QR".</span>
          </div>
        </div>

        <!-- Thanh đếm ngược -->
        <div class="w-full max-w-xs space-y-2">
          <div class="h-2.5 w-full overflow-hidden rounded-full bg-slate-100">
            <div
              class="h-full rounded-full transition-all duration-300"
              :class="isExpiringSoon ? 'bg-amber-500' : 'bg-emerald-600'"
              :style="{ width: `${progressPercent}%` }"
            />
          </div>
          <p class="text-center text-xs text-slate-600">
            <template v-if="qrData">
              Mã tự động làm mới khi còn 3 giây (hiệu lực {{ qrData.ttlSeconds }}s).
            </template>
            <template v-else>Đang chờ kết nối máy chủ...</template>
          </p>
        </div>

        <!-- Mã ngắn dự phòng 8 ký tự -->
        <div
          v-if="qrData"
          class="flex w-full max-w-xs items-center justify-between gap-3 rounded-xl border border-slate-200 bg-slate-50 px-4 py-3"
        >
          <div class="min-w-0">
            <p class="text-[11px] font-medium uppercase tracking-wide text-slate-500">
              Mã dự phòng đọc cho lễ tân
            </p>
            <p class="font-mono text-lg font-bold tracking-widest text-slate-900">
              {{ formattedShortCode }}
            </p>
          </div>
          <UiButton
            variant="outline"
            size="sm"
            aria-label="Sao chép mã check-in ngắn"
            @click="copyShortCode"
          >
            <Check v-if="copiedShortCode" class="h-4 w-4 text-emerald-600" aria-hidden="true" />
            <Copy v-else class="h-4 w-4" aria-hidden="true" />
            <span>{{ copiedShortCode ? 'Đã chép' : 'Sao chép' }}</span>
          </UiButton>
        </div>

        <div class="flex w-full max-w-xs flex-col gap-2 sm:flex-row">
          <UiButton
            class="flex-1"
            size="mobile"
            :disabled="isLoadingQr"
            @click="handleManualRefresh"
          >
            <RefreshCw class="h-4 w-4" :class="isLoadingQr && 'animate-spin'" aria-hidden="true" />
            <span>Làm mới mã QR</span>
          </UiButton>
        </div>

        <div
          class="flex w-full items-start gap-2 rounded-xl bg-emerald-50/70 px-3.5 py-2.5 text-xs text-emerald-900"
        >
          <ShieldCheck class="mt-0.5 h-4 w-4 shrink-0 text-emerald-600" aria-hidden="true" />
          <p>
            Mã QR được ký bảo mật HMAC và không chứa email, số điện thoại hay họ tên của bạn.
            Bạn có thể ra/vào nhiều lần trong ngày, chuỗi Streak chỉ cộng tối đa 1 lần/ngày.
          </p>
        </div>
      </div>
    </UiCard>

    <!-- Lịch sử check-in gần đây (vẫn xem được ngay cả khi gói đã hết hạn) -->
    <UiCard>
      <template #header>
        <div class="flex items-center justify-between gap-3">
          <div class="flex items-center gap-2.5">
            <History class="h-5 w-5 text-slate-600" aria-hidden="true" />
            <div>
              <h2 class="text-base font-bold text-slate-900">Lịch sử check-in gần đây</h2>
              <p class="text-xs text-slate-500">Tổng cộng {{ historyTotal }} lượt ghi nhận</p>
            </div>
          </div>
          <UiButton variant="ghost" size="sm" :disabled="isLoadingHistory" @click="loadHistory">
            <RefreshCw class="h-4 w-4" :class="isLoadingHistory && 'animate-spin'" aria-hidden="true" />
            <span>Tải lại</span>
          </UiButton>
        </div>
      </template>

      <UiAlert v-if="historyError" variant="destructive" class="mb-3">
        {{ historyError }}
      </UiAlert>

      <div v-if="isLoadingHistory && historyItems.length === 0" class="py-6 text-center text-sm text-slate-500">
        Đang tải lịch sử check-in...
      </div>

      <div v-else-if="historyItems.length === 0" class="py-8 text-center text-sm text-slate-500">
        Chưa có lượt check-in nào được ghi nhận.
      </div>

      <ul v-else class="divide-y divide-slate-100">
        <li
          v-for="item in historyItems"
          :key="item.id"
          class="flex flex-wrap items-center justify-between gap-2 py-3"
        >
          <div class="min-w-0 space-y-0.5">
            <div class="flex flex-wrap items-center gap-2">
              <span class="text-sm font-semibold text-slate-900">
                {{ formatDateTimeVi(item.checkedInAt) }}
              </span>
              <UiBadge :variant="item.status === 'Success' ? 'success' : 'destructive'">
                {{ CHECKIN_STATUS_LABELS[item.status] ?? item.status }}
              </UiBadge>
              <UiBadge v-if="item.status === 'Success' && item.isFirstCheckinToday" variant="warning">
                <Flame class="h-3 w-3" aria-hidden="true" />
                <span>+1 Streak</span>
              </UiBadge>
            </div>
            <p class="text-xs text-slate-500">
              Phương thức: {{ CHECKIN_METHOD_LABELS[item.method] ?? item.method }}
              <template v-if="item.staffName"> · Lễ tân: {{ item.staffName }}</template>
              <template v-if="item.status === 'Rejected' && item.rejectReason">
                · Lý do: {{ formatRejectReasonVi(item.rejectReason) }}
              </template>
            </p>
          </div>
        </li>
      </ul>
    </UiCard>
  </div>
</template>
