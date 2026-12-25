<script setup lang="ts">
import {
  ArrowLeft,
  Check,
  CreditCard,
  Dumbbell,
  Loader2,
  ReceiptText,
  Sparkles,
  Tag,
  X,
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
  MEMBER_VOUCHER_STATUS_LABELS,
  PAYMENT_METHOD_LABELS,
  SUBSCRIPTION_STATUS_LABELS,
  createVnPayOrder,
  getMySubscriptionsApi,
  listMemberInvoices,
  listMembershipPlansApi,
  listMyVouchersApi,
  listPtPackagesApi,
  previewPromotionApi,
  type InvoiceDto,
  type MemberSubscriptionsOverviewDto,
  type MemberVoucherDto,
  type MembershipPlanDto,
  type PromotionPreviewDto,
  type PtPackageDto,
} from '@/services/billingApi'
import { listPublicPtsApi, type PublicPtDto } from '@/services/profileApi'

type CheckoutTarget =
  | { kind: 'hv'; plan: MembershipPlanDto }
  | { kind: 'pt'; pkg: PtPackageDto }

const loading = ref(true)
const errorMessage = ref('')
const checkoutError = ref('')

const overview = ref<MemberSubscriptionsOverviewDto | null>(null)
const plans = ref<MembershipPlanDto[]>([])
const ptPackages = ref<PtPackageDto[]>([])
const pts = ref<PublicPtDto[]>([])
const myVouchers = ref<MemberVoucherDto[]>([])
const invoices = ref<InvoiceDto[]>([])

const availableVouchers = computed(() =>
  myVouchers.value.filter((v) => v.effectiveStatus === 'Available'),
)

const selectedTargetKey = ref('')
const selectedPtByPackage = ref<Record<string, string>>({})
const promoCode = ref('')
const previewLoading = ref(false)
const previewError = ref('')
const previewResult = ref<PromotionPreviewDto | null>(null)

// Checkout confirmation modal + inline voucher
const checkoutTarget = ref<CheckoutTarget | null>(null)
const isDevMode = import.meta.env.DEV
const checkoutGateway = ref<'Mock' | 'VnPay'>(isDevMode ? 'Mock' : 'VnPay')
const checkoutPromoCode = ref('')
const checkoutPromoLoading = ref(false)
const checkoutPromoError = ref('')
const checkoutPromoPreview = ref<PromotionPreviewDto | null>(null)
const checkoutSubmitting = ref(false)
const checkoutModalError = ref('')

const selectableTargets = computed(() => {
  const hvItems = plans.value.map((p) => ({
    key: `hv:${p.id}`,
    label: `[Gói HV] ${p.name} — ${formatVnd(p.priceVnd)}`,
    kind: 'hv' as const,
    id: p.id,
  }))
  const ptItems = ptPackages.value.map((p) => ({
    key: `pt:${p.id}`,
    label: `[Gói PT] ${p.name} (${p.totalSessions} buổi) — ${formatVnd(p.priceVnd)}`,
    kind: 'pt' as const,
    id: p.id,
  }))
  return [...hvItems, ...ptItems]
})

const checkoutTargetName = computed(() => {
  if (!checkoutTarget.value) return ''
  return checkoutTarget.value.kind === 'hv'
    ? checkoutTarget.value.plan.name
    : checkoutTarget.value.pkg.name
})

const checkoutTargetSubtitle = computed(() => {
  if (!checkoutTarget.value) return ''
  if (checkoutTarget.value.kind === 'hv') {
    const p = checkoutTarget.value.plan
    return p.durationMonths > 0
      ? `Thời hạn: ${p.durationDays} ngày (${p.durationMonths} tháng)`
      : `Thời hạn: ${p.durationDays} ngày`
  }
  const pkg = checkoutTarget.value.pkg
  return `${pkg.totalSessions} buổi tập PT · Hạn ${pkg.validityDays} ngày`
})

const checkoutOriginalPrice = computed(() => {
  if (!checkoutTarget.value) return 0
  return checkoutTarget.value.kind === 'hv'
    ? checkoutTarget.value.plan.priceVnd
    : checkoutTarget.value.pkg.priceVnd
})

const checkoutFinalPrice = computed(() =>
  checkoutPromoPreview.value
    ? checkoutPromoPreview.value.finalAmountVnd
    : checkoutOriginalPrice.value,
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

function invoiceStatusLabel(status: string): string {
  return INVOICE_STATUS_LABELS[status] ?? status
}

function invoiceStatusVariant(status: string): 'success' | 'warning' | 'destructive' | 'secondary' {
  if (status === 'Paid') return 'success'
  if (status === 'Pending') return 'warning'
  if (status === 'Failed' || status === 'Expired') return 'destructive'
  return 'secondary'
}

function paymentMethodLabel(method: string): string {
  return PAYMENT_METHOD_LABELS[method] ?? method
}

function formatVoucherValue(voucher: { discountType: string; discountValue: number }): string {
  return voucher.discountType === 'Percent'
    ? `-${voucher.discountValue}%`
    : `-${formatVnd(voucher.discountValue)}`
}

function voucherStatusLabel(status: string): string {
  return MEMBER_VOUCHER_STATUS_LABELS[status] ?? status
}

function voucherStatusVariant(
  status: string,
): 'success' | 'warning' | 'destructive' | 'secondary' {
  if (status === 'Available') return 'success'
  if (status === 'Upcoming') return 'warning'
  if (status === 'Expired') return 'destructive'
  return 'secondary'
}

async function loadData(): Promise<void> {
  loading.value = true
  errorMessage.value = ''
  try {
    const [subRes, plansRes, ptPkgRes, ptsRes, invoicesRes, vouchersRes] = await Promise.all([
      getMySubscriptionsApi(),
      listMembershipPlansApi(false),
      listPtPackagesApi(false),
      listPublicPtsApi(),
      listMemberInvoices(),
      listMyVouchersApi().catch(() => [] as MemberVoucherDto[]),
    ])
    overview.value = subRes
    plans.value = plansRes
    ptPackages.value = ptPkgRes
    pts.value = ptsRes.filter((pt) => pt.isActive)
    invoices.value = invoicesRes
    myVouchers.value = vouchersRes.filter((v) => !v.isUsed && v.effectiveStatus !== 'Used')

    if (!selectedTargetKey.value && selectableTargets.value.length > 0) {
      selectedTargetKey.value = selectableTargets.value[0].key
    }

    if (pts.value.length > 0) {
      const defaults: Record<string, string> = { ...selectedPtByPackage.value }
      for (const pkg of ptPackages.value) {
        if (!defaults[pkg.id]) {
          defaults[pkg.id] = pts.value[0].id
        }
      }
      selectedPtByPackage.value = defaults
    }
  } catch (err) {
    errorMessage.value =
      err instanceof ApiError ? err.message : 'Không thể tải thông tin gói tập. Vui lòng thử lại.'
  } finally {
    loading.value = false
  }
}

async function handlePreviewPromo(): Promise<void> {
  previewError.value = ''
  previewResult.value = null

  const code = promoCode.value.trim().toUpperCase()
  if (!code) {
    previewError.value = 'Vui lòng nhập mã khuyến mãi cần kiểm tra.'
    return
  }

  const target = selectableTargets.value.find((t) => t.key === selectedTargetKey.value)
  if (!target) {
    previewError.value = 'Vui lòng chọn một gói hội viên hoặc gói PT.'
    return
  }

  previewLoading.value = true
  try {
    previewResult.value = await previewPromotionApi({
      code,
      membershipPlanId: target.kind === 'hv' ? target.id : null,
      ptPackageId: target.kind === 'pt' ? target.id : null,
    })
  } catch (err) {
    previewError.value =
      err instanceof ApiError ? err.message : 'Không thể kiểm tra mã khuyến mãi.'
  } finally {
    previewLoading.value = false
  }
}

function selectForPreview(kind: 'hv' | 'pt', id: string): void {
  selectedTargetKey.value = `${kind}:${id}`
  previewError.value = ''
  if (promoCode.value.trim()) {
    void handlePreviewPromo()
  } else {
    previewResult.value = null
  }
}

function applyPromoChipInPreview(code: string): void {
  promoCode.value = code
  void handlePreviewPromo()
}

function clearTopPromo(): void {
  promoCode.value = ''
  previewResult.value = null
  previewError.value = ''
}

function openCheckoutModal(target: CheckoutTarget): void {
  checkoutError.value = ''
  checkoutModalError.value = ''
  checkoutPromoError.value = ''
  checkoutPromoPreview.value = null

  if (target.kind === 'pt') {
    const selectedPt = selectedPtByPackage.value[target.pkg.id]
    if (!selectedPt) {
      checkoutError.value = 'Vui lòng chọn huấn luyện viên trước khi thanh toán gói PT.'
      return
    }
  }

  checkoutTarget.value = target
  const targetKey = target.kind === 'hv' ? `hv:${target.plan.id}` : `pt:${target.pkg.id}`
  selectedTargetKey.value = targetKey

  const existingCode = promoCode.value.trim().toUpperCase()
  checkoutPromoCode.value = existingCode

  if (existingCode) {
    void applyCheckoutPromo(existingCode)
  }
}

function closeCheckoutModal(): void {
  if (checkoutSubmitting.value) {
    return
  }
  checkoutTarget.value = null
  checkoutModalError.value = ''
  checkoutPromoError.value = ''
  checkoutPromoPreview.value = null
}

function onCheckoutPromoInput(value: string): void {
  checkoutPromoCode.value = value
  checkoutPromoError.value = ''
  const normalized = value.trim().toUpperCase()
  if (checkoutPromoPreview.value && checkoutPromoPreview.value.code !== normalized) {
    checkoutPromoPreview.value = null
  }
}

function clearCheckoutPromo(): void {
  checkoutPromoCode.value = ''
  checkoutPromoPreview.value = null
  checkoutPromoError.value = ''
}

async function applyCheckoutPromo(explicitCode?: string): Promise<boolean> {
  if (!checkoutTarget.value) return false

  const code = (explicitCode ?? checkoutPromoCode.value).trim().toUpperCase()
  checkoutPromoCode.value = code
  checkoutPromoError.value = ''

  if (!code) {
    checkoutPromoPreview.value = null
    checkoutPromoError.value = 'Vui lòng nhập hoặc chọn một mã giảm giá.'
    return false
  }

  checkoutPromoLoading.value = true
  try {
    const preview = await previewPromotionApi({
      code,
      membershipPlanId: checkoutTarget.value.kind === 'hv' ? checkoutTarget.value.plan.id : null,
      ptPackageId: checkoutTarget.value.kind === 'pt' ? checkoutTarget.value.pkg.id : null,
    })
    checkoutPromoPreview.value = preview
    promoCode.value = code
    previewResult.value = preview
    return true
  } catch (err) {
    checkoutPromoPreview.value = null
    checkoutPromoError.value =
      err instanceof ApiError ? err.message : 'Mã giảm giá không hợp lệ hoặc đã hết hạn.'
    return false
  } finally {
    checkoutPromoLoading.value = false
  }
}

async function confirmCheckoutVnPay(): Promise<void> {
  if (!checkoutTarget.value || checkoutSubmitting.value) return
  checkoutModalError.value = ''
  checkoutPromoError.value = ''

  const target = checkoutTarget.value
  let assignedPtId: string | null = null
  if (target.kind === 'pt') {
    assignedPtId = selectedPtByPackage.value[target.pkg.id] ?? null
    if (!assignedPtId) {
      checkoutModalError.value = 'Vui lòng chọn huấn luyện viên trước khi thanh toán gói PT.'
      return
    }
  }

  const enteredCode = checkoutPromoCode.value.trim().toUpperCase()
  let promotionCodeToSend: string | null = null
  if (enteredCode) {
    if (!checkoutPromoPreview.value || checkoutPromoPreview.value.code !== enteredCode) {
      const ok = await applyCheckoutPromo(enteredCode)
      if (!ok) {
        return
      }
    }
    promotionCodeToSend = enteredCode
  }

  checkoutSubmitting.value = true
  try {
    const res =
      target.kind === 'hv'
        ? await createVnPayOrder({
            planKind: 'Hv',
            membershipPlanId: target.plan.id,
            promotionCode: promotionCodeToSend,
            gateway: checkoutGateway.value,
          })
        : await createVnPayOrder({
            planKind: 'Pt',
            ptPackageId: target.pkg.id,
            assignedPtId,
            promotionCode: promotionCodeToSend,
            gateway: checkoutGateway.value,
          })
    window.location.assign(res.paymentUrl)
  } catch (err) {
    checkoutModalError.value =
      err instanceof ApiError
        ? err.message
        : 'Không thể khởi tạo giao dịch VNPay. Vui lòng thử lại.'
    checkoutSubmitting.value = false
  }
}

function handleKeydown(event: KeyboardEvent): void {
  if (event.key === 'Escape' && checkoutTarget.value && !checkoutSubmitting.value) {
    closeCheckoutModal()
  }
}

onMounted(() => {
  void loadData()
  if (typeof window !== 'undefined') {
    window.addEventListener('keydown', handleKeydown)
  }
})

onBeforeUnmount(() => {
  if (typeof window !== 'undefined') {
    window.removeEventListener('keydown', handleKeydown)
  }
})
</script>

<template>
  <div class="space-y-5">
    <div class="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
      <div>
        <RouterLink
          to="/member/profile"
          class="mb-1 inline-flex items-center gap-1.5 text-xs font-medium text-emerald-700 hover:underline"
        >
          <ArrowLeft class="h-3.5 w-3.5" aria-hidden="true" />
          <span>Quay lại hồ sơ</span>
        </RouterLink>
        <h2 class="text-xl font-bold tracking-tight text-slate-900">Gói tập &amp; Khuyến mãi</h2>
        <p class="text-sm text-slate-600">
          Theo dõi gói hội viên/PT hiện tại, áp mã giảm giá và thanh toán qua VNPay.
        </p>
      </div>
      <UiBadge v-if="overview" :variant="statusVariant(overview.currentGateStatus)">
        {{ statusLabel(overview.currentGateStatus) }}
      </UiBadge>
    </div>

    <UiAlert v-if="errorMessage" variant="destructive">{{ errorMessage }}</UiAlert>
    <UiAlert v-if="checkoutError" variant="destructive">{{ checkoutError }}</UiAlert>

    <div v-if="loading" class="flex items-center justify-center gap-2 py-12 text-sm text-slate-500">
      <Loader2 class="h-5 w-5 animate-spin text-emerald-600" aria-hidden="true" />
      <span>Đang tải thông tin gói tập...</span>
    </div>

    <template v-else>
      <!-- Expired / None notice (BR-36) -->
      <UiAlert
        v-if="overview && overview.currentGateStatus !== 'Active'"
        variant="warning"
        title="Gói hội viên chưa ở trạng thái hoạt động"
      >
        Trạng thái hiện tại: <strong>{{ statusLabel(overview.currentGateStatus) }}</strong>. Bạn
        vẫn có thể xem lại toàn bộ lịch sử gói tập, hóa đơn và gia hạn trực tuyến qua VNPay hoặc
        tại quầy lễ tân.
      </UiAlert>

      <!-- Current HV Subscriptions -->
      <UiCard>
        <template #header>
          <div class="flex items-center gap-2">
            <CreditCard class="h-5 w-5 text-emerald-600" aria-hidden="true" />
            <h3 class="text-base font-bold text-slate-900">Gói hội viên của bạn</h3>
          </div>
        </template>

        <div v-if="overview && overview.hvSubscriptions.length > 0" class="space-y-3">
          <div
            v-for="sub in overview.hvSubscriptions"
            :key="sub.id"
            class="flex flex-col gap-2 rounded-xl border border-slate-200 bg-slate-50 p-4 sm:flex-row sm:items-center sm:justify-between"
          >
            <div class="space-y-1">
              <div class="flex flex-wrap items-center gap-2">
                <span class="font-semibold text-slate-900">
                  {{ sub.planName ?? 'Gói hội viên' }}
                </span>
                <UiBadge :variant="statusVariant(sub.effectiveStatus)">
                  {{ statusLabel(sub.effectiveStatus) }}
                </UiBadge>
                <UiBadge v-if="sub.freezeUsed" variant="outline">Đã dùng bảo lưu</UiBadge>
              </div>
              <p class="text-xs text-slate-600">
                Hiệu lực: {{ formatDateTimeVi(sub.startAt) }} → {{ formatDateTimeVi(sub.endAt) }}
              </p>
            </div>
          </div>
        </div>
        <p v-else class="text-sm text-slate-500">Bạn chưa có gói hội viên nào.</p>
      </UiCard>

      <!-- Current PT Subscriptions -->
      <UiCard>
        <template #header>
          <div class="flex items-center gap-2">
            <Dumbbell class="h-5 w-5 text-emerald-600" aria-hidden="true" />
            <h3 class="text-base font-bold text-slate-900">Gói PT của bạn</h3>
          </div>
        </template>

        <div v-if="overview && overview.ptSubscriptions.length > 0" class="space-y-3">
          <div
            v-for="sub in overview.ptSubscriptions"
            :key="sub.id"
            class="space-y-2 rounded-xl border border-slate-200 bg-slate-50 p-4"
          >
            <div class="flex flex-wrap items-center justify-between gap-2">
              <div class="flex flex-wrap items-center gap-2">
                <span class="font-semibold text-slate-900">
                  {{ sub.planName ?? 'Gói PT' }}
                </span>
                <UiBadge :variant="statusVariant(sub.effectiveStatus)">
                  {{ statusLabel(sub.effectiveStatus) }}
                </UiBadge>
              </div>
              <span v-if="sub.assignedPtName" class="text-xs font-medium text-slate-700">
                PT: {{ sub.assignedPtName }}
              </span>
            </div>
            <p class="text-xs text-slate-600">
              Hạn dùng: {{ formatDateTimeVi(sub.startAt) }} → {{ formatDateTimeVi(sub.endAt) }}
            </p>
            <div
              v-if="sub.totalSessions !== null"
              class="grid grid-cols-4 gap-2 pt-1 text-center text-xs"
            >
              <div class="rounded-lg bg-white p-2 ring-1 ring-slate-200">
                <div class="text-slate-500">Tổng</div>
                <div class="font-bold text-slate-900">{{ sub.totalSessions }}</div>
              </div>
              <div class="rounded-lg bg-white p-2 ring-1 ring-slate-200">
                <div class="text-slate-500">Đã tập</div>
                <div class="font-bold text-slate-900">{{ sub.usedSessions }}</div>
              </div>
              <div class="rounded-lg bg-white p-2 ring-1 ring-slate-200">
                <div class="text-slate-500">Đang giữ</div>
                <div class="font-bold text-amber-700">{{ sub.heldSessions }}</div>
              </div>
              <div class="rounded-lg bg-emerald-50 p-2 ring-1 ring-emerald-200">
                <div class="text-emerald-700">Còn lại</div>
                <div class="font-bold text-emerald-800">{{ sub.remainingSessions ?? 0 }}</div>
              </div>
            </div>
          </div>
        </div>
        <p v-else class="text-sm text-slate-500">Bạn chưa có gói PT nào.</p>
      </UiCard>

      <!-- Member Voucher Wallet & Preview Box -->
      <UiCard>
        <template #header>
          <div class="flex items-center justify-between gap-2">
            <div class="flex items-center gap-2">
              <Tag class="h-5 w-5 text-emerald-600" aria-hidden="true" />
              <h3 class="text-base font-bold text-slate-900">Ví vé giảm giá của bạn</h3>
            </div>
            <UiBadge v-if="availableVouchers.length > 0" variant="success">
              {{ availableVouchers.length }} vé khả dụng
            </UiBadge>
          </div>
        </template>

        <div class="space-y-4">
          <div v-if="myVouchers.length > 0" class="grid gap-2.5 sm:grid-cols-2">
            <button
              v-for="voucher in myVouchers"
              :key="voucher.voucherId"
              type="button"
              :disabled="voucher.effectiveStatus !== 'Available'"
              class="flex min-h-14 items-center justify-between gap-3 rounded-xl border p-3 text-left transition-colors"
              :class="
                voucher.effectiveStatus !== 'Available'
                  ? 'cursor-not-allowed border-slate-200 bg-slate-100/75 opacity-70'
                  : promoCode.trim().toUpperCase() === voucher.code
                    ? 'cursor-pointer border-emerald-500 bg-emerald-50 ring-1 ring-emerald-500'
                    : 'cursor-pointer border-slate-200 bg-slate-50 hover:border-emerald-300 hover:bg-emerald-50/40'
              "
              @click="
                voucher.effectiveStatus === 'Available' && applyPromoChipInPreview(voucher.code)
              "
            >
              <div class="min-w-0 space-y-1">
                <div class="flex flex-wrap items-center gap-1.5">
                  <span class="font-mono text-sm font-bold text-slate-900">{{ voucher.code }}</span>
                  <UiBadge variant="outline">{{ formatVoucherValue(voucher) }}</UiBadge>
                  <UiBadge :variant="voucherStatusVariant(voucher.effectiveStatus)">
                    {{ voucherStatusLabel(voucher.effectiveStatus) }}
                  </UiBadge>
                </div>
                <p class="truncate text-xs text-slate-700">{{ voucher.name }}</p>
                <p class="text-[11px] text-slate-500">
                  <span v-if="voucher.isUsed && voucher.usedAt">
                    Đã dùng lúc {{ formatDateTimeVi(voucher.usedAt) }}
                  </span>
                  <span v-else-if="voucher.effectiveStatus === 'Upcoming'">
                    Mở từ {{ formatDateTimeVi(voucher.validFrom) }}
                  </span>
                  <span v-else>
                    HSD: {{ formatDateTimeVi(voucher.validTo) }}
                  </span>
                </p>
              </div>
              <span
                v-if="voucher.effectiveStatus === 'Available'"
                class="shrink-0 text-xs font-semibold text-emerald-700"
              >
                {{ promoCode.trim().toUpperCase() === voucher.code ? 'Đang chọn' : 'Dùng vé' }}
              </span>
            </button>
          </div>
          <p v-else class="text-sm text-slate-500">
            Bạn hiện không còn vé giảm giá khả dụng nào. Khi Admin phát hành ưu đãi mới, vé sẽ tự
            động gửi vào ví này và thông báo cho bạn.
          </p>

          <form class="space-y-4" novalidate @submit.prevent="handlePreviewPromo">
            <div class="grid gap-3 sm:grid-cols-2">
              <div class="space-y-1.5">
                <label for="preview-target" class="block text-sm font-medium text-slate-800">
                  Chọn gói muốn áp thử
                </label>
                <select
                  id="preview-target"
                  v-model="selectedTargetKey"
                  class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-base text-slate-900 sm:text-sm focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
                  @change="promoCode.trim() ? handlePreviewPromo() : (previewResult = null)"
                >
                  <option v-if="selectableTargets.length === 0" value="">
                    Chưa có gói đang mở bán
                  </option>
                  <option v-for="t in selectableTargets" :key="t.key" :value="t.key">
                    {{ t.label }}
                  </option>
                </select>
              </div>
              <div class="space-y-1.5">
                <label for="preview-code" class="block text-sm font-medium text-slate-800">
                  Nhập mã vé giảm giá
                </label>
                <UiInput
                  id="preview-code"
                  v-model="promoCode"
                  :placeholder="
                    availableVouchers[0]?.code
                      ? `VD: ${availableVouchers[0].code}`
                      : 'VD: WELCOME10'
                  "
                  class="text-base uppercase sm:text-sm"
                />
              </div>
            </div>

            <div class="flex flex-wrap justify-end gap-2">
              <UiButton
                v-if="promoCode.trim() || previewResult"
                type="button"
                variant="outline"
                @click="clearTopPromo"
              >
                Bỏ chọn mã
              </UiButton>
              <UiButton type="submit" :disabled="previewLoading || selectableTargets.length === 0">
                <Loader2 v-if="previewLoading" class="h-4 w-4 animate-spin" aria-hidden="true" />
                <Sparkles v-else class="h-4 w-4" aria-hidden="true" />
                <span>Kiểm tra mã giảm giá</span>
              </UiButton>
            </div>

            <UiAlert v-if="previewError" variant="destructive">{{ previewError }}</UiAlert>

            <div
              v-if="previewResult"
              class="space-y-2 rounded-xl border border-emerald-200 bg-emerald-50 p-4 text-sm"
            >
              <p class="font-semibold text-emerald-900">
                {{ previewResult.code }} — {{ previewResult.name }}
              </p>
              <div class="flex justify-between text-slate-700">
                <span>Giá gốc:</span>
                <span>{{ formatVnd(previewResult.originalAmountVnd) }}</span>
              </div>
              <div class="flex justify-between text-emerald-700">
                <span>Giảm giá:</span>
                <span>-{{ formatVnd(previewResult.discountAmountVnd) }}</span>
              </div>
              <div
                class="flex justify-between border-t border-emerald-200 pt-2 text-base font-bold text-slate-900"
              >
                <span>Thành tiền dự kiến:</span>
                <span>{{ formatVnd(previewResult.finalAmountVnd) }}</span>
              </div>
              <p class="text-xs text-emerald-800/80">
                Bạn cũng có thể nhập hoặc đổi mã giảm giá trực tiếp trong bước xác nhận khi nhấn
                "Thanh toán VNPay" ở bất kỳ gói nào bên dưới.
              </p>
            </div>
          </form>
        </div>
      </UiCard>

      <!-- Available Membership Plans -->
      <UiCard>
        <template #header>
          <h3 class="text-base font-bold text-slate-900">Gói hội viên đang mở bán</h3>
        </template>
        <div v-if="plans.length > 0" class="grid gap-3 sm:grid-cols-2">
          <div
            v-for="plan in plans"
            :key="plan.id"
            class="flex flex-col justify-between gap-3 rounded-xl border border-slate-200 p-4"
          >
            <div class="space-y-1">
              <h4 class="font-bold text-slate-900">{{ plan.name }}</h4>
              <p class="text-xs text-slate-500">
                Thời hạn: {{ plan.durationDays }} ngày
                <span v-if="plan.durationMonths > 0">({{ plan.durationMonths }} tháng)</span>
              </p>
              <p v-if="plan.description" class="text-xs text-slate-600">{{ plan.description }}</p>
              <p
                v-if="previewResult && selectedTargetKey === `hv:${plan.id}`"
                class="text-xs font-semibold text-emerald-700"
              >
                Áp mã {{ previewResult.code }} → {{ formatVnd(previewResult.finalAmountVnd) }}
              </p>
            </div>
            <div class="flex flex-col gap-2 border-t border-slate-100 pt-3">
              <div class="flex items-center justify-between gap-2">
                <span class="text-lg font-bold text-emerald-700">
                  {{ formatVnd(plan.priceVnd) }}
                </span>
                <UiButton variant="outline" size="sm" @click="selectForPreview('hv', plan.id)">
                  Áp thử mã
                </UiButton>
              </div>
              <UiButton
                class="w-full min-h-12"
                :disabled="checkoutSubmitting"
                @click="openCheckoutModal({ kind: 'hv', plan })"
              >
                <CreditCard class="h-4 w-4" aria-hidden="true" />
                <span>Thanh toán VNPay</span>
              </UiButton>
            </div>
          </div>
        </div>
        <p v-else class="text-sm text-slate-500">Hiện chưa có gói hội viên nào đang mở bán.</p>
      </UiCard>

      <!-- Available PT Packages -->
      <UiCard>
        <template #header>
          <h3 class="text-base font-bold text-slate-900">Gói PT đang mở bán</h3>
        </template>
        <div v-if="ptPackages.length > 0" class="grid gap-3 sm:grid-cols-2">
          <div
            v-for="pkg in ptPackages"
            :key="pkg.id"
            class="flex flex-col justify-between gap-3 rounded-xl border border-slate-200 p-4"
          >
            <div class="space-y-2">
              <div class="space-y-1">
                <h4 class="font-bold text-slate-900">{{ pkg.name }}</h4>
                <p class="text-xs text-slate-500">
                  {{ pkg.totalSessions }} buổi · Hạn {{ pkg.validityDays }} ngày
                </p>
                <p v-if="pkg.description" class="text-xs text-slate-600">{{ pkg.description }}</p>
              </div>

              <div class="space-y-1">
                <label
                  :for="`pt-select-${pkg.id}`"
                  class="block text-xs font-medium text-slate-700"
                >
                  Chọn huấn luyện viên phụ trách
                </label>
                <select
                  :id="`pt-select-${pkg.id}`"
                  v-model="selectedPtByPackage[pkg.id]"
                  class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-base text-slate-900 sm:text-sm focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
                >
                  <option v-if="pts.length === 0" value="">
                    Hiện chưa có huấn luyện viên khả dụng
                  </option>
                  <option v-for="pt in pts" :key="pt.id" :value="pt.id">
                    {{ pt.fullName }} ({{ pt.tier }})
                  </option>
                </select>
              </div>

              <p
                v-if="previewResult && selectedTargetKey === `pt:${pkg.id}`"
                class="text-xs font-semibold text-emerald-700"
              >
                Áp mã {{ previewResult.code }} → {{ formatVnd(previewResult.finalAmountVnd) }}
              </p>
            </div>
            <div class="flex flex-col gap-2 border-t border-slate-100 pt-3">
              <div class="flex items-center justify-between gap-2">
                <span class="text-lg font-bold text-emerald-700">
                  {{ formatVnd(pkg.priceVnd) }}
                </span>
                <UiButton variant="outline" size="sm" @click="selectForPreview('pt', pkg.id)">
                  Áp thử mã
                </UiButton>
              </div>
              <UiButton
                class="w-full min-h-12"
                :disabled="checkoutSubmitting || pts.length === 0"
                @click="openCheckoutModal({ kind: 'pt', pkg })"
              >
                <CreditCard class="h-4 w-4" aria-hidden="true" />
                <span>Thanh toán VNPay</span>
              </UiButton>
            </div>
          </div>
        </div>
        <p v-else class="text-sm text-slate-500">Hiện chưa có gói PT nào đang mở bán.</p>
      </UiCard>

      <!-- Invoice History -->
      <UiCard>
        <template #header>
          <div class="flex items-center gap-2">
            <ReceiptText class="h-5 w-5 text-emerald-600" aria-hidden="true" />
            <h3 class="text-base font-bold text-slate-900">Lịch sử hóa đơn</h3>
          </div>
        </template>

        <div v-if="invoices.length > 0" class="space-y-3">
          <div
            v-for="inv in invoices"
            :key="inv.id"
            class="flex flex-col gap-2 rounded-xl border border-slate-200 bg-slate-50 p-4 sm:flex-row sm:items-center sm:justify-between"
          >
            <div class="space-y-1">
              <div class="flex flex-wrap items-center gap-2">
                <span class="font-semibold text-slate-900">
                  {{ inv.planName ?? (inv.planKind === 'Pt' ? 'Gói PT' : 'Gói hội viên') }}
                </span>
                <UiBadge :variant="invoiceStatusVariant(inv.status)">
                  {{ invoiceStatusLabel(inv.status) }}
                </UiBadge>
                <UiBadge variant="outline">{{ paymentMethodLabel(inv.paymentMethod) }}</UiBadge>
              </div>
              <p class="text-xs text-slate-600">
                Mã đơn: <span class="font-mono">{{ inv.vnpTxnRef }}</span>
                <span v-if="inv.assignedPtName"> · PT: {{ inv.assignedPtName }}</span>
                <span v-if="inv.promotionCode"> · Mã KM: {{ inv.promotionCode }}</span>
              </p>
              <p class="text-xs text-slate-500">
                Tạo lúc: {{ formatDateTimeVi(inv.createdAt) }}
                <span v-if="inv.paidAt"> · Thanh toán: {{ formatDateTimeVi(inv.paidAt) }}</span>
              </p>
            </div>
            <div class="text-left sm:text-right">
              <div class="text-base font-bold text-emerald-700">
                {{ formatVnd(inv.finalAmountVnd) }}
              </div>
              <div v-if="inv.discountAmountVnd > 0" class="text-xs text-slate-500 line-through">
                {{ formatVnd(inv.originalAmountVnd) }}
              </div>
            </div>
          </div>
        </div>
        <p v-else class="text-sm text-slate-500">Bạn chưa có hóa đơn nào.</p>
      </UiCard>
    </template>

    <!-- Checkout Confirmation Modal with Inline Voucher Application -->
    <div
      v-if="checkoutTarget"
      class="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 p-0 backdrop-blur-[2px] sm:items-center sm:p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="checkout-modal-title"
      @click.self="closeCheckoutModal"
    >
      <div
        class="max-h-[92dvh] w-full overflow-y-auto rounded-t-3xl bg-white p-5 pb-[max(1.25rem,env(safe-area-inset-bottom))] shadow-2xl sm:max-w-lg sm:rounded-2xl sm:p-6"
      >
        <div class="flex items-start justify-between gap-3 border-b border-slate-100 pb-3">
          <div>
            <p class="text-xs font-semibold uppercase tracking-wide text-emerald-700">
              Xác nhận đơn hàng VNPay
            </p>
            <h3 id="checkout-modal-title" class="mt-0.5 text-lg font-bold text-slate-900">
              {{ checkoutTargetName }}
            </h3>
            <p class="text-xs text-slate-600">{{ checkoutTargetSubtitle }}</p>
          </div>
          <button
            type="button"
            class="flex h-11 w-11 shrink-0 cursor-pointer items-center justify-center rounded-full text-slate-500 hover:bg-slate-100 hover:text-slate-900"
            aria-label="Đóng cửa sổ thanh toán"
            :disabled="checkoutSubmitting"
            @click="closeCheckoutModal"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <div class="mt-4 space-y-4">
          <!-- PT selector inside modal if PT package -->
          <div v-if="checkoutTarget.kind === 'pt'" class="space-y-1.5">
            <label for="checkout-pt-select" class="block text-sm font-medium text-slate-800">
              Huấn luyện viên phụ trách
            </label>
            <select
              id="checkout-pt-select"
              v-model="selectedPtByPackage[checkoutTarget.pkg.id]"
              class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-base text-slate-900 sm:text-sm focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
            >
              <option v-for="pt in pts" :key="pt.id" :value="pt.id">
                {{ pt.fullName }} ({{ pt.tier }})
              </option>
            </select>
          </div>

          <!-- Voucher Input & Quick-Pick -->
          <div class="space-y-2.5 rounded-xl border border-slate-200 bg-slate-50 p-3.5">
            <label
              for="checkout-promo-code"
              class="flex items-center gap-1.5 text-sm font-semibold text-slate-800"
            >
              <Tag class="h-4 w-4 text-emerald-600" aria-hidden="true" />
              <span>Mã giảm giá (voucher)</span>
            </label>

            <div class="flex gap-2">
              <UiInput
                id="checkout-promo-code"
                :model-value="checkoutPromoCode"
                :placeholder="
                  availableVouchers[0]?.code
                    ? `VD: ${availableVouchers[0].code}`
                    : 'Nhập mã vé giảm giá'
                "
                class="flex-1 text-base uppercase"
                @update:model-value="onCheckoutPromoInput"
                @keyup.enter.prevent="applyCheckoutPromo()"
              />
              <UiButton
                type="button"
                variant="outline"
                class="min-h-11 shrink-0"
                :disabled="checkoutPromoLoading || checkoutSubmitting"
                @click="applyCheckoutPromo()"
              >
                <Loader2
                  v-if="checkoutPromoLoading"
                  class="h-4 w-4 animate-spin"
                  aria-hidden="true"
                />
                <span v-else>Áp dụng</span>
              </UiButton>
            </div>

            <div v-if="availableVouchers.length > 0" class="flex flex-wrap gap-1.5">
              <button
                v-for="voucher in availableVouchers"
                :key="voucher.voucherId"
                type="button"
                class="inline-flex min-h-9 cursor-pointer items-center gap-1.5 rounded-full border px-3 py-1 text-xs font-semibold transition-colors"
                :class="
                  checkoutPromoPreview?.code === voucher.code
                    ? 'border-emerald-600 bg-emerald-600 text-white'
                    : 'border-emerald-200 bg-white text-emerald-800 hover:bg-emerald-50'
                "
                :disabled="checkoutPromoLoading || checkoutSubmitting"
                @click="applyCheckoutPromo(voucher.code)"
              >
                <Check
                  v-if="checkoutPromoPreview?.code === voucher.code"
                  class="h-3.5 w-3.5"
                  aria-hidden="true"
                />
                <span>{{ voucher.code }}</span>
                <span class="opacity-85">({{ formatVoucherValue(voucher) }})</span>
              </button>
            </div>
            <p v-else class="text-xs text-slate-500">
              Bạn hiện không có vé giảm giá khả dụng trong ví.
            </p>

            <UiAlert v-if="checkoutPromoError" variant="destructive">
              {{ checkoutPromoError }}
            </UiAlert>

            <div
              v-if="checkoutPromoPreview"
              class="flex items-center justify-between gap-2 rounded-lg border border-emerald-200 bg-emerald-50 px-3 py-2 text-xs text-emerald-900"
            >
              <span>
                Đã áp mã <strong>{{ checkoutPromoPreview.code }}</strong> (giảm
                <strong>{{ formatVnd(checkoutPromoPreview.discountAmountVnd) }}</strong
                >)
              </span>
              <button
                type="button"
                class="cursor-pointer font-semibold text-red-600 hover:underline"
                :disabled="checkoutSubmitting"
                @click="clearCheckoutPromo"
              >
                Bỏ mã
              </button>
            </div>
          </div>

          <!-- Gateway Selector (Dev Mock Gateway vs VNPay Sandbox) -->
          <div v-if="isDevMode" class="space-y-2 rounded-xl border border-slate-200 bg-slate-50 p-3.5">
            <p class="text-sm font-semibold text-slate-800">Cổng thanh toán</p>
            <div class="grid gap-2 sm:grid-cols-2">
              <button
                type="button"
                class="flex min-h-12 cursor-pointer flex-col items-start justify-center rounded-xl border p-3 text-left transition-colors"
                :class="
                  checkoutGateway === 'Mock'
                    ? 'border-emerald-600 bg-emerald-50 ring-1 ring-emerald-600'
                    : 'border-slate-200 bg-white hover:bg-slate-50'
                "
                :disabled="checkoutSubmitting"
                @click="checkoutGateway = 'Mock'"
              >
                <span class="text-xs font-bold text-slate-900">Cổng thanh toán giả lập</span>
                <span class="text-[11px] text-slate-500">Mock Gateway · IPN tức thì</span>
              </button>
              <button
                type="button"
                class="flex min-h-12 cursor-pointer flex-col items-start justify-center rounded-xl border p-3 text-left transition-colors"
                :class="
                  checkoutGateway === 'VnPay'
                    ? 'border-emerald-600 bg-emerald-50 ring-1 ring-emerald-600'
                    : 'border-slate-200 bg-white hover:bg-slate-50'
                "
                :disabled="checkoutSubmitting"
                @click="checkoutGateway = 'VnPay'"
              >
                <span class="text-xs font-bold text-slate-900">VNPay Sandbox</span>
                <span class="text-[11px] text-slate-500">Cổng thử nghiệm trực tuyến</span>
              </button>
            </div>
          </div>

          <!-- Order Summary -->
          <div class="space-y-2 rounded-xl border border-slate-200 bg-white p-4 text-sm">
            <div class="flex justify-between text-slate-600">
              <span>Giá gốc gói:</span>
              <span>{{ formatVnd(checkoutOriginalPrice) }}</span>
            </div>
            <div v-if="checkoutPromoPreview" class="flex justify-between text-emerald-700">
              <span>Giảm giá ({{ checkoutPromoPreview.code }}):</span>
              <span>-{{ formatVnd(checkoutPromoPreview.discountAmountVnd) }}</span>
            </div>
            <div
              class="flex items-baseline justify-between border-t border-slate-200 pt-2.5 text-base font-bold text-slate-900"
            >
              <span>Tổng thanh toán:</span>
              <span class="text-xl text-emerald-700">{{ formatVnd(checkoutFinalPrice) }}</span>
            </div>
          </div>

          <UiAlert v-if="checkoutModalError" variant="destructive">
            {{ checkoutModalError }}
          </UiAlert>

          <div class="flex flex-col-reverse gap-2 sm:flex-row">
            <UiButton
              type="button"
              variant="outline"
              class="min-h-12 flex-1"
              :disabled="checkoutSubmitting"
              @click="closeCheckoutModal"
            >
              Hủy
            </UiButton>
            <UiButton
              type="button"
              class="min-h-12 flex-1"
              :disabled="checkoutSubmitting || checkoutPromoLoading"
              @click="confirmCheckoutVnPay"
            >
              <Loader2 v-if="checkoutSubmitting" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <CreditCard v-else class="h-4 w-4" aria-hidden="true" />
              <span>Thanh toán {{ formatVnd(checkoutFinalPrice) }}</span>
            </UiButton>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>
