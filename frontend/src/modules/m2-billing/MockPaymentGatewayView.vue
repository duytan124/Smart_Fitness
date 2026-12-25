<script setup lang="ts">
import {
  ArrowLeft,
  Building2,
  CheckCircle2,
  Clock,
  CreditCard,
  Loader2,
  QrCode,
  ShieldCheck,
  Smartphone,
  Wallet,
  XCircle,
} from 'lucide-vue-next'
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import UiInput from '@/components/ui/UiInput.vue'
import { formatDateTimeVi, formatVnd } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  INVOICE_STATUS_LABELS,
  completeMockPaymentApi,
  getMockPaymentSessionApi,
  type MockPaymentOutcome,
  type MockPaymentSessionDto,
} from '@/services/billingApi'

interface BankOption {
  code: 'NCB' | 'VNPAYQR' | 'EWALLET' | 'VISA'
  label: string
  subtitle: string
}

const BANK_OPTIONS: BankOption[] = [
  { code: 'NCB', label: 'Thẻ ATM nội địa (NCB Test)', subtitle: 'Thẻ nội địa / Internet Banking' },
  { code: 'VNPAYQR', label: 'Quét mã VNPAY-QR', subtitle: 'Ứng dụng Mobile Banking giả lập' },
  { code: 'EWALLET', label: 'Ví điện tử giả lập', subtitle: 'Thanh toán nhanh qua ví' },
  { code: 'VISA', label: 'Thẻ quốc tế VISA / Master', subtitle: 'Cổng thẻ quốc tế sandbox' },
]

const loading = ref(true)
const loadError = ref('')
const submitError = ref('')
const session = ref<MockPaymentSessionDto | null>(null)
const selectedBank = ref<BankOption['code']>('NCB')
const otpCode = ref('123456')
const sendIpnImmediately = ref(true)
const submittingOutcome = ref<MockPaymentOutcome | null>(null)
const remainingSeconds = ref(0)

let countdownTimer: ReturnType<typeof setInterval> | null = null

const isPayable = computed(() => {
  if (!session.value || !session.value.signatureValid || !session.value.orderId) {
    return false
  }
  return session.value.invoiceStatus === 'Pending' && remainingSeconds.value > 0
})

const countdownLabel = computed(() => {
  const secs = Math.max(0, remainingSeconds.value)
  const mm = String(Math.floor(secs / 60)).padStart(2, '0')
  const ss = String(secs % 60).padStart(2, '0')
  return `${mm}:${ss}`
})

function updateCountdown(): void {
  if (!session.value?.expiresAt) {
    remainingSeconds.value = 0
    return
  }
  const diff = Math.floor((new Date(session.value.expiresAt).getTime() - Date.now()) / 1000)
  remainingSeconds.value = Math.max(0, diff)
}

async function loadSession(): Promise<void> {
  loading.value = true
  loadError.value = ''
  try {
    const query = typeof window !== 'undefined' ? window.location.search : ''
    const data = await getMockPaymentSessionApi(query)
    session.value = data
    updateCountdown()
  } catch (err) {
    loadError.value =
      err instanceof ApiError
        ? err.message
        : 'Không thể khởi tạo phiên Cổng thanh toán giả lập (chỉ khả dụng ở chế độ Development).'
  } finally {
    loading.value = false
  }
}

async function submitOutcome(outcome: MockPaymentOutcome): Promise<void> {
  if (submittingOutcome.value || !isPayable.value) {
    return
  }
  submitError.value = ''
  submittingOutcome.value = outcome
  try {
    const query = typeof window !== 'undefined' ? window.location.search : ''
    const res = await completeMockPaymentApi(
      query,
      outcome,
      selectedBank.value,
      sendIpnImmediately.value,
    )
    window.location.assign(res.redirectUrl)
  } catch (err) {
    submitError.value =
      err instanceof ApiError
        ? err.message
        : 'Không thể xử lý giao dịch giả lập. Vui lòng thử lại.'
    submittingOutcome.value = null
  }
}

function bankIcon(code: BankOption['code']) {
  switch (code) {
    case 'VNPAYQR':
      return QrCode
    case 'EWALLET':
      return Wallet
    case 'VISA':
      return CreditCard
    default:
      return Building2
  }
}

onMounted(() => {
  void loadSession()
  countdownTimer = setInterval(updateCountdown, 1000)
})

onBeforeUnmount(() => {
  if (countdownTimer !== null) {
    clearInterval(countdownTimer)
    countdownTimer = null
  }
})
</script>

<template>
  <div class="min-h-dvh bg-slate-100 px-4 py-6 sm:py-10">
    <div class="mx-auto max-w-2xl space-y-4">
      <div class="flex items-center justify-between">
        <RouterLink
          to="/member/plans"
          class="inline-flex min-h-11 items-center gap-1.5 text-sm font-medium text-slate-700 hover:text-slate-900"
        >
          <ArrowLeft class="h-4 w-4" aria-hidden="true" />
          <span>Quay lại Gói tập</span>
        </RouterLink>
        <UiBadge variant="warning">Mock Payment Gateway · Dev</UiBadge>
      </div>

      <UiCard>
        <template #header>
          <div class="flex flex-wrap items-center justify-between gap-3">
            <div class="flex items-center gap-2.5">
              <div
                class="flex h-10 w-10 items-center justify-center rounded-xl bg-emerald-600 text-white"
              >
                <ShieldCheck class="h-5 w-5" aria-hidden="true" />
              </div>
              <div>
                <h1 class="text-base font-bold text-slate-900 sm:text-lg">
                  Cổng thanh toán giả lập (Mock VNPay)
                </h1>
                <p class="text-xs text-slate-500">
                  Mô phỏng ký HMAC-SHA512, IPN Webhook và QueryDR nội bộ
                </p>
              </div>
            </div>

            <div
              v-if="session?.invoiceStatus === 'Pending'"
              class="inline-flex items-center gap-1.5 rounded-full bg-amber-50 px-3 py-1 text-xs font-semibold text-amber-800 ring-1 ring-amber-200"
            >
              <Clock class="h-3.5 w-3.5" aria-hidden="true" />
              <span class="tabular-nums">Còn {{ countdownLabel }}</span>
            </div>
          </div>
        </template>

        <div
          v-if="loading"
          class="flex flex-col items-center justify-center gap-3 py-10 text-sm text-slate-600"
        >
          <Loader2 class="h-7 w-7 animate-spin text-emerald-600" aria-hidden="true" />
          <span>Đang xác thực chữ ký đơn hàng giả lập...</span>
        </div>

        <UiAlert v-else-if="loadError" variant="destructive">
          {{ loadError }}
        </UiAlert>

        <div v-else-if="session" class="space-y-5">
          <UiAlert
            v-if="!session.signatureValid || !session.orderId"
            variant="destructive"
            title="Phiên thanh toán không hợp lệ"
          >
            {{ session.message }}
          </UiAlert>

          <template v-else>
            <!-- Order Details -->
            <div class="space-y-2.5 rounded-xl border border-slate-200 bg-slate-50 p-4 text-sm">
              <div class="flex justify-between gap-2">
                <span class="text-slate-500">Mã đơn hàng:</span>
                <span class="font-mono font-semibold text-slate-900">{{ session.vnpTxnRef }}</span>
              </div>
              <div v-if="session.memberName" class="flex justify-between gap-2">
                <span class="text-slate-500">Hội viên:</span>
                <span class="font-medium text-slate-900">{{ session.memberName }}</span>
              </div>
              <div class="flex justify-between gap-2">
                <span class="text-slate-500">Sản phẩm / Gói:</span>
                <span class="font-semibold text-slate-900">{{ session.planName }}</span>
              </div>
              <div class="flex justify-between gap-2">
                <span class="text-slate-500">Giá gốc:</span>
                <span class="text-slate-700">{{ formatVnd(session.originalAmountVnd) }}</span>
              </div>
              <div v-if="session.discountAmountVnd > 0" class="flex justify-between gap-2 text-emerald-700">
                <span>
                  Giảm giá
                  <span v-if="session.promotionCode" class="font-mono font-semibold">
                    ({{ session.promotionCode }})
                  </span>:
                </span>
                <span>-{{ formatVnd(session.discountAmountVnd) }}</span>
              </div>
              <div class="flex items-baseline justify-between gap-2 border-t border-slate-200 pt-2.5">
                <span class="font-semibold text-slate-900">Số tiền thanh toán:</span>
                <span class="text-xl font-extrabold text-emerald-700">
                  {{ formatVnd(session.finalAmountVnd) }}
                </span>
              </div>
              <div class="flex justify-between gap-2 text-xs text-slate-500">
                <span>Trạng thái đơn hàng:</span>
                <span>
                  {{
                    INVOICE_STATUS_LABELS[session.invoiceStatus ?? ''] ??
                    session.invoiceStatus ??
                    '—'
                  }}
                </span>
              </div>
              <div v-if="session.expiresAt" class="flex justify-between gap-2 text-xs text-slate-500">
                <span>Hạn thanh toán:</span>
                <span>{{ formatDateTimeVi(session.expiresAt) }}</span>
              </div>
            </div>

            <UiAlert v-if="!isPayable" variant="warning">
              {{
                remainingSeconds <= 0 && session.invoiceStatus === 'Pending'
                  ? 'Đơn hàng đã hết thời hạn thanh toán (15 phút).'
                  : session.message
              }}
            </UiAlert>

            <template v-else>
              <!-- Simulated Payment Method -->
              <div class="space-y-2">
                <p class="text-sm font-semibold text-slate-900">
                  1. Chọn phương thức thanh toán giả lập
                </p>
                <div class="grid gap-2 sm:grid-cols-2">
                  <button
                    v-for="opt in BANK_OPTIONS"
                    :key="opt.code"
                    type="button"
                    class="flex min-h-13 cursor-pointer items-center gap-3 rounded-xl border p-3 text-left transition-colors"
                    :class="
                      selectedBank === opt.code
                        ? 'border-emerald-600 bg-emerald-50 ring-1 ring-emerald-600'
                        : 'border-slate-200 bg-white hover:bg-slate-50'
                    "
                    @click="selectedBank = opt.code"
                  >
                    <component
                      :is="bankIcon(opt.code)"
                      class="h-5 w-5 shrink-0 text-emerald-700"
                      aria-hidden="true"
                    />
                    <div class="min-w-0">
                      <p class="truncate text-sm font-semibold text-slate-900">{{ opt.label }}</p>
                      <p class="truncate text-xs text-slate-500">{{ opt.subtitle }}</p>
                    </div>
                  </button>
                </div>
              </div>

              <!-- Simulated OTP & IPN behavior -->
              <div class="grid gap-3 rounded-xl border border-slate-200 bg-slate-50 p-3.5 sm:grid-cols-2">
                <div class="space-y-1">
                  <label for="mock-otp" class="flex items-center gap-1.5 text-xs font-semibold text-slate-700">
                    <Smartphone class="h-3.5 w-3.5 text-slate-500" aria-hidden="true" />
                    <span>Mã OTP giả lập</span>
                  </label>
                  <UiInput
                    id="mock-otp"
                    v-model="otpCode"
                    placeholder="123456"
                    class="text-base sm:text-sm"
                  />
                </div>
                <label class="flex min-h-11 cursor-pointer items-start gap-2.5 self-end pb-1 text-xs text-slate-700">
                  <input
                    v-model="sendIpnImmediately"
                    type="checkbox"
                    class="mt-0.5 h-4 w-4 accent-emerald-600"
                  />
                  <span>
                    <strong>Gửi IPN Webhook ngay</strong> trước khi chuyển về Return URL (bỏ chọn
                    để test luồng IPN đến trễ + QueryDR sync)
                  </span>
                </label>
              </div>

              <UiAlert v-if="submitError" variant="destructive">{{ submitError }}</UiAlert>

              <!-- Outcome Triggers -->
              <div class="space-y-2.5">
                <p class="text-sm font-semibold text-slate-900">
                  2. Mô phỏng kết quả giao dịch
                </p>

                <UiButton
                  class="w-full min-h-12"
                  size="lg"
                  :disabled="submittingOutcome !== null"
                  @click="submitOutcome('Success')"
                >
                  <Loader2
                    v-if="submittingOutcome === 'Success'"
                    class="h-4 w-4 animate-spin"
                    aria-hidden="true"
                  />
                  <CheckCircle2 v-else class="h-4 w-4" aria-hidden="true" />
                  <span>Xác nhận thanh toán thành công (Mã 00)</span>
                </UiButton>

                <div class="grid gap-2 sm:grid-cols-3">
                  <UiButton
                    variant="outline"
                    class="min-h-11"
                    :disabled="submittingOutcome !== null"
                    @click="submitOutcome('InsufficientFunds')"
                  >
                    <Loader2
                      v-if="submittingOutcome === 'InsufficientFunds'"
                      class="h-4 w-4 animate-spin"
                      aria-hidden="true"
                    />
                    <span>Không đủ số dư (51)</span>
                  </UiButton>
                  <UiButton
                    variant="outline"
                    class="min-h-11"
                    :disabled="submittingOutcome !== null"
                    @click="submitOutcome('Error')"
                  >
                    <Loader2
                      v-if="submittingOutcome === 'Error'"
                      class="h-4 w-4 animate-spin"
                      aria-hidden="true"
                    />
                    <span>Lỗi cổng (99)</span>
                  </UiButton>
                  <UiButton
                    variant="destructive"
                    class="min-h-11"
                    :disabled="submittingOutcome !== null"
                    @click="submitOutcome('Cancelled')"
                  >
                    <Loader2
                      v-if="submittingOutcome === 'Cancelled'"
                      class="h-4 w-4 animate-spin"
                      aria-hidden="true"
                    />
                    <XCircle v-else class="h-4 w-4" aria-hidden="true" />
                    <span>Hủy giao dịch (24)</span>
                  </UiButton>
                </div>
              </div>
            </template>
          </template>
        </div>
      </UiCard>
    </div>
  </div>
</template>
