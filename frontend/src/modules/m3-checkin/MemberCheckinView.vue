<script setup lang="ts">
import {
  AlertTriangle,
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
const qrLocalDeadlineMs = ref(0)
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
        dark: '#0b0e11',
        light: '#ffffff',
      },
    })

    if (isDisposed) {
      return
    }

    qrData.value = response
    qrImageDataUrl.value = dataUrl
    qrLocalDeadlineMs.value = Date.now() + Math.max(1, response.ttlSeconds) * 1000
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
  if (!qrData.value || qrLocalDeadlineMs.value <= 0) {
    remainingSeconds.value = 0
    return
  }

  const diffSeconds = Math.max(0, Math.ceil((qrLocalDeadlineMs.value - Date.now()) / 1000))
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
  <div class="space-y-4 pt-3">
    <!-- Trạng thái gói HV chưa hoạt động / bảo lưu / hết hạn (BR-36) -->
    <section
      v-if="blockedCode === 'MEMBERSHIP_INACTIVE'"
      class="space-y-4 rounded-[1.85rem] border border-amber-400/35 bg-gradient-to-br from-[#231d12] via-[#14181e] to-[#14181e] p-6 text-center"
    >
      <div
        class="mx-auto flex h-16 w-16 items-center justify-center rounded-2xl border border-amber-400/30 bg-amber-400/15 text-amber-300"
      >
        <Lock class="h-8 w-8" aria-hidden="true" />
      </div>
      <div class="space-y-1.5">
        <h2 class="text-lg font-extrabold text-white">Mã QR check-in tạm khóa</h2>
        <p class="text-xs leading-relaxed text-amber-100/85">
          {{
            qrErrorMessage ||
              'Gói hội viên của bạn chưa kích hoạt, đang bảo lưu hoặc đã hết hạn. Vui lòng đăng ký hoặc gia hạn gói để mở khóa check-in.'
          }}
        </p>
      </div>
      <div class="flex flex-col gap-2 sm:flex-row">
        <RouterLink
          to="/member/plans"
          class="flex min-h-12 flex-1 items-center justify-center rounded-full bg-[#c8f135] px-5 text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e]"
        >
          Xem &amp; gia hạn gói tập
        </RouterLink>
        <button
          type="button"
          class="flex min-h-12 cursor-pointer items-center justify-center gap-2 rounded-full border border-white/14 bg-white/[0.06] px-5 text-sm font-bold text-white transition hover:bg-white/[0.1] disabled:opacity-50"
          :disabled="isLoadingQr"
          @click="handleManualRefresh"
        >
          <RefreshCw class="h-4 w-4" :class="isLoadingQr && 'animate-spin'" aria-hidden="true" />
          <span>Kiểm tra lại</span>
        </button>
      </div>
    </section>

    <!-- Tài khoản bị khóa -->
    <section
      v-else-if="blockedCode === 'ACCOUNT_LOCKED'"
      role="alert"
      class="flex items-start gap-3 rounded-[1.75rem] border border-rose-400/40 bg-rose-500/14 p-5 text-sm text-rose-100"
    >
      <AlertTriangle class="mt-0.5 h-5 w-5 shrink-0 text-rose-300" aria-hidden="true" />
      <div class="space-y-1">
        <h2 class="font-extrabold text-rose-200">Tài khoản đang bị khóa</h2>
        <p class="text-xs leading-relaxed text-rose-100/90">{{ qrErrorMessage }}</p>
      </div>
    </section>

    <!-- Thẻ mã QR động chính (Digital Access Pass) -->
    <section
      v-else
      class="relative overflow-hidden rounded-[1.85rem] border border-[#c8f135]/28 bg-gradient-to-br from-[#182217] via-[#14181e] to-[#111922] p-5 shadow-[0_14px_40px_rgba(0,0,0,0.45)]"
    >
      <div
        class="pointer-events-none absolute -top-12 -right-10 h-40 w-40 rounded-full blur-3xl"
        :class="isExpiringSoon ? 'bg-amber-400/16' : 'bg-[#c8f135]/14'"
        aria-hidden="true"
      />

      <div class="relative flex flex-col items-center space-y-4">
        <div class="flex w-full items-center justify-between gap-3">
          <div class="flex min-w-0 items-center gap-2.5">
            <div
              class="flex h-10 w-10 shrink-0 items-center justify-center rounded-2xl border border-[#c8f135]/35 bg-[#c8f135]/14 text-[#c8f135]"
            >
              <QrCode class="h-5 w-5" aria-hidden="true" />
            </div>
            <div class="min-w-0">
              <h2 class="truncate text-base font-extrabold text-white">Mã QR vào cửa</h2>
              <p class="truncate text-xs text-white/55">Dùng 1 lần · Tự làm mới bảo mật</p>
            </div>
          </div>

          <span
            class="inline-flex shrink-0 items-center gap-1 rounded-full border px-3 py-1 text-xs font-black tabular-nums"
            :class="
              isExpiringSoon
                ? 'border-amber-400/40 bg-amber-400/16 text-amber-200'
                : 'border-[#c8f135]/40 bg-[#c8f135]/16 text-[#c8f135]'
            "
          >
            <Clock class="h-3.5 w-3.5" aria-hidden="true" />
            <span>{{ remainingSeconds }}s</span>
          </span>
        </div>

        <div
          v-if="qrErrorMessage"
          role="alert"
          class="flex w-full items-start gap-2 rounded-2xl border border-rose-400/35 bg-rose-500/14 px-3.5 py-2.5 text-xs text-rose-200"
        >
          <AlertTriangle class="mt-0.5 h-4 w-4 shrink-0 text-rose-300" aria-hidden="true" />
          <p>{{ qrErrorMessage }}</p>
        </div>

        <!-- Khung QR nền trắng tương phản cao để máy quét đọc chuẩn -->
        <div
          class="flex h-68 w-68 max-w-full items-center justify-center rounded-[1.5rem] bg-white p-3.5 shadow-[0_0_32px_rgba(200,241,53,0.16)] ring-2 ring-white/20"
        >
          <img
            v-if="qrImageDataUrl"
            :src="qrImageDataUrl"
            alt="Mã QR động check-in phòng tập Smart Fitness"
            class="h-full w-full rounded-xl object-contain"
          />
          <div
            v-else-if="isLoadingQr"
            class="flex flex-col items-center gap-2 text-sm text-slate-600"
          >
            <RefreshCw class="h-7 w-7 animate-spin text-emerald-600" aria-hidden="true" />
            <span class="font-medium">Đang tạo mã QR...</span>
          </div>
          <div v-else class="flex flex-col items-center gap-2 text-center text-sm text-slate-500">
            <QrCode class="h-10 w-10 text-slate-300" aria-hidden="true" />
            <span>Chưa có mã QR. Nhấn "Làm mới mã QR".</span>
          </div>
        </div>

        <!-- Thanh đếm ngược -->
        <div class="w-full max-w-xs space-y-1.5">
          <div class="h-2 w-full overflow-hidden rounded-full bg-white/[0.1]">
            <div
              class="h-full rounded-full transition-all duration-300"
              :class="isExpiringSoon ? 'bg-amber-400' : 'bg-gradient-to-r from-[#96c91e] to-[#c8f135]'"
              :style="{ width: `${progressPercent}%` }"
            />
          </div>
          <p class="text-center text-xs text-white/55">
            <template v-if="qrData">
              Tự động làm mới khi còn 3 giây (hiệu lực {{ qrData.ttlSeconds }}s).
            </template>
            <template v-else>Đang chờ kết nối máy chủ...</template>
          </p>
        </div>

        <!-- Mã ngắn dự phòng 8 ký tự -->
        <div
          v-if="qrData"
          class="flex w-full items-center justify-between gap-3 rounded-2xl border border-white/10 bg-black/30 px-4 py-3"
        >
          <div class="min-w-0">
            <p class="text-[10px] font-bold tracking-[0.14em] text-white/50 uppercase whitespace-nowrap">
              Mã dự phòng lễ tân
            </p>
            <p class="mt-0.5 font-mono text-lg font-black tracking-[0.16em] text-white tabular-nums">
              {{ formattedShortCode }}
            </p>
          </div>
          <button
            type="button"
            class="inline-flex min-h-11 shrink-0 cursor-pointer items-center gap-1.5 rounded-full border px-3.5 text-xs font-extrabold transition"
            :class="
              copiedShortCode
                ? 'border-[#c8f135] bg-[#c8f135]/18 text-[#c8f135]'
                : 'border-white/14 bg-white/[0.06] text-white hover:border-[#c8f135]/45'
            "
            aria-label="Sao chép mã check-in ngắn"
            @click="copyShortCode"
          >
            <Check v-if="copiedShortCode" class="h-4 w-4" aria-hidden="true" />
            <Copy v-else class="h-4 w-4" aria-hidden="true" />
            <span>{{ copiedShortCode ? 'Đã chép' : 'Chép' }}</span>
          </button>
        </div>

        <button
          type="button"
          class="flex min-h-13 w-full cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e] disabled:cursor-not-allowed disabled:opacity-55"
          :disabled="isLoadingQr"
          @click="handleManualRefresh"
        >
          <RefreshCw class="h-4 w-4" :class="isLoadingQr && 'animate-spin'" aria-hidden="true" />
          <span>Làm mới mã QR</span>
        </button>

        <div
          class="flex w-full items-start gap-2.5 rounded-2xl border border-white/8 bg-white/[0.04] px-3.5 py-2.5 text-[11px] leading-relaxed text-white/65"
        >
          <ShieldCheck class="mt-0.5 h-4 w-4 shrink-0 text-[#c8f135]" aria-hidden="true" />
          <p>
            Mã QR ký bảo mật HMAC và không chứa email, SĐT hay họ tên. Ra/vào nhiều lần trong ngày
            tự do, chuỗi Streak chỉ cộng tối đa 1 lần/ngày.
          </p>
        </div>
      </div>
    </section>

    <!-- Lịch sử check-in gần đây (vẫn xem được ngay cả khi gói đã hết hạn) -->
    <section class="space-y-3 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-5">
      <div class="flex items-center justify-between gap-3">
        <div class="flex items-center gap-2.5">
          <History class="h-5 w-5 text-[#2bc4ff]" aria-hidden="true" />
          <div>
            <h2 class="text-base font-extrabold text-white">Lịch sử check-in</h2>
            <p class="text-xs text-white/50 tabular-nums">
              Tổng cộng {{ historyTotal }} lượt ghi nhận
            </p>
          </div>
        </div>
        <button
          type="button"
          class="inline-flex min-h-10 cursor-pointer items-center gap-1.5 rounded-full border border-white/12 bg-white/[0.05] px-3 text-xs font-bold text-white/80 transition hover:text-white disabled:opacity-50"
          :disabled="isLoadingHistory"
          @click="loadHistory"
        >
          <RefreshCw class="h-3.5 w-3.5" :class="isLoadingHistory && 'animate-spin'" aria-hidden="true" />
          <span>Tải lại</span>
        </button>
      </div>

      <div
        v-if="historyError"
        role="alert"
        class="rounded-2xl border border-rose-400/35 bg-rose-500/14 px-3.5 py-2.5 text-xs font-semibold text-rose-200"
      >
        {{ historyError }}
      </div>

      <div v-if="isLoadingHistory && historyItems.length === 0" class="space-y-2">
        <div v-for="i in 3" :key="i" class="h-14 animate-pulse rounded-2xl bg-white/[0.04]" />
      </div>

      <div
        v-else-if="historyItems.length === 0"
        class="rounded-2xl border border-dashed border-white/12 py-8 text-center text-xs text-white/55"
      >
        Chưa có lượt check-in nào được ghi nhận.
      </div>

      <ul v-else class="space-y-2">
        <li
          v-for="item in historyItems"
          :key="item.id"
          class="rounded-2xl border border-white/8 bg-white/[0.03] px-3.5 py-3"
        >
          <div class="flex flex-wrap items-center justify-between gap-2">
            <span class="text-sm font-extrabold text-white tabular-nums">
              {{ formatDateTimeVi(item.checkedInAt) }}
            </span>
            <div class="flex flex-wrap items-center gap-1.5">
              <span
                class="rounded-full border px-2 py-0.5 text-[10px] font-bold"
                :class="
                  item.status === 'Success'
                    ? 'border-[#c8f135]/35 bg-[#c8f135]/14 text-[#c8f135]'
                    : 'border-rose-400/35 bg-rose-500/16 text-rose-200'
                "
              >
                {{ CHECKIN_STATUS_LABELS[item.status] ?? item.status }}
              </span>
              <span
                v-if="item.status === 'Success' && item.isFirstCheckinToday"
                class="inline-flex items-center gap-1 rounded-full border border-amber-400/35 bg-amber-400/14 px-2 py-0.5 text-[10px] font-bold text-amber-200"
              >
                <Flame class="h-3 w-3" aria-hidden="true" />
                <span>+1 Streak</span>
              </span>
            </div>
          </div>
          <p class="mt-1 text-xs text-white/55">
            {{ CHECKIN_METHOD_LABELS[item.method] ?? item.method }}
            <template v-if="item.staffName"> · Lễ tân: {{ item.staffName }}</template>
            <template v-if="item.status === 'Rejected' && item.rejectReason">
              · <span class="text-rose-300">{{ formatRejectReasonVi(item.rejectReason) }}</span>
            </template>
          </p>
        </li>
      </ul>
    </section>
  </div>
</template>
