<script setup lang="ts">
import {
  AlertTriangle,
  CalendarDays,
  Check,
  Copy,
  CreditCard,
  Dumbbell,
  Loader2,
  ReceiptText,
  RefreshCw,
  ShieldCheck,
  Tag,
  X,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import MemberBottomSheet from '@/modules/member-pwa/components/MemberBottomSheet.vue'
import { formatDateTimeVi, formatDateVi, formatVnd } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  INVOICE_STATUS_LABELS,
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
  type SubscriptionDto,
} from '@/services/billingApi'
import { listPublicPtsApi, type PublicPtDto } from '@/services/profileApi'
import { TOAST_KINDS, useAppStore } from '@/stores/app'

type PlansTab = 'mine' | 'store' | 'invoices'
type StoreKind = 'hv' | 'pt'

type CheckoutTarget =
  | { kind: 'hv'; plan: MembershipPlanDto }
  | { kind: 'pt'; pkg: PtPackageDto }

const appStore = useAppStore()

const activeTab = ref<PlansTab>('mine')
const storeKind = ref<StoreKind>('hv')
const copiedTxnRef = ref<string | null>(null)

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

const selectedPtByPackage = ref<Record<string, string>>({})

// Checkout confirmation bottom sheet + inline voucher
const checkoutTarget = ref<CheckoutTarget | null>(null)
const checkoutPromoCode = ref('')
const checkoutPromoLoading = ref(false)
const checkoutPromoError = ref('')
const checkoutPromoPreview = ref<PromotionPreviewDto | null>(null)
const checkoutSubmitting = ref(false)
const checkoutModalError = ref('')

const primaryHvSubscription = computed<SubscriptionDto | null>(() => {
  const subs = overview.value?.hvSubscriptions ?? []
  if (subs.length === 0) return null
  return (
    subs.find((s) => s.effectiveStatus === 'Active') ??
    subs.find((s) => s.effectiveStatus === 'Frozen') ??
    subs[0] ??
    null
  )
})

const totalRemainingPtSessions = computed(() =>
  (overview.value?.ptSubscriptions ?? [])
    .filter((s) => s.effectiveStatus === 'Active' || s.effectiveStatus === 'Frozen')
    .reduce((sum, s) => sum + Math.max(0, s.remainingSessions ?? 0), 0),
)

const paidInvoices = computed(() => invoices.value.filter((inv) => inv.status === 'Paid'))

const invoiceSummary = computed(() => {
  const totalPaidVnd = paidInvoices.value.reduce((sum, inv) => sum + inv.finalAmountVnd, 0)
  return {
    paidCount: paidInvoices.value.length,
    totalPaidVnd,
  }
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

function subscriptionProgress(sub: SubscriptionDto): {
  daysLeft: number
  pctRemaining: number
} | null {
  const start = new Date(sub.startAt).getTime()
  const end = new Date(sub.endAt).getTime()
  if (Number.isNaN(start) || Number.isNaN(end) || end <= start) return null
  const now = Date.now()
  const msPerDay = 86_400_000
  const daysLeft = Math.max(0, Math.ceil((end - now) / msPerDay))
  const totalMs = end - start
  const remainMs = Math.max(0, Math.min(totalMs, end - now))
  const pctRemaining = Math.round((remainMs / totalMs) * 100)
  return { daysLeft, pctRemaining }
}

function ptSessionProgressPct(sub: SubscriptionDto): number {
  if (!sub.totalSessions || sub.totalSessions <= 0) return 0
  const remain = Math.max(0, sub.remainingSessions ?? 0)
  return Math.min(100, Math.round((remain / sub.totalSessions) * 100))
}

function pricePerSessionLabel(pkg: PtPackageDto): string | null {
  if (!pkg.totalSessions || pkg.totalSessions <= 0) return null
  return `${formatVnd(Math.round(pkg.priceVnd / pkg.totalSessions))}/buổi`
}

function statusLabel(status: string): string {
  return SUBSCRIPTION_STATUS_LABELS[status] ?? status
}

function statusBadgeClass(status: string): string {
  if (status === 'Active') return 'border-[#c8f135]/40 bg-[#c8f135]/16 text-[#c8f135]'
  if (status === 'Frozen') return 'border-amber-400/40 bg-amber-400/16 text-amber-200'
  if (status === 'Expired') return 'border-rose-400/40 bg-rose-500/18 text-rose-200'
  return 'border-white/15 bg-white/[0.08] text-white/75'
}

function invoiceStatusLabel(status: string): string {
  return INVOICE_STATUS_LABELS[status] ?? status
}

function invoiceStatusBadgeClass(status: string): string {
  if (status === 'Paid') return 'border-[#c8f135]/35 bg-[#c8f135]/14 text-[#c8f135]'
  if (status === 'Pending') return 'border-amber-400/35 bg-amber-400/14 text-amber-200'
  if (status === 'Failed' || status === 'Expired') {
    return 'border-rose-400/35 bg-rose-500/16 text-rose-200'
  }
  return 'border-white/14 bg-white/[0.07] text-white/70'
}

function paymentMethodLabel(method: string): string {
  return PAYMENT_METHOD_LABELS[method] ?? method
}

function formatVoucherValue(voucher: { discountType: string; discountValue: number }): string {
  return voucher.discountType === 'Percent'
    ? `-${voucher.discountValue}%`
    : `-${formatVnd(voucher.discountValue)}`
}

function openStore(kind: StoreKind): void {
  storeKind.value = kind
  activeTab.value = 'store'
}

async function copyTxnRef(txnRef: string): Promise<void> {
  try {
    await navigator.clipboard.writeText(txnRef)
    copiedTxnRef.value = txnRef
    appStore.pushToast({
      kind: TOAST_KINDS.Success,
      message: `Đã sao chép mã đơn ${txnRef}.`,
    })
    setTimeout(() => {
      if (copiedTxnRef.value === txnRef) copiedTxnRef.value = null
    }, 2000)
  } catch {
    appStore.pushToast({
      kind: TOAST_KINDS.Info,
      message: `Mã đơn: ${txnRef}`,
    })
  }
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
    invoices.value = invoicesRes.filter((inv) => inv.status === 'Paid')
    myVouchers.value = vouchersRes.filter((v) => !v.isUsed && v.effectiveStatus !== 'Used')

    if (pts.value.length > 0) {
      const firstPt = pts.value[0]
      if (firstPt) {
        const defaults: Record<string, string> = { ...selectedPtByPackage.value }
        for (const pkg of ptPackages.value) {
          if (!defaults[pkg.id]) {
            defaults[pkg.id] = firstPt.id
          }
        }
        selectedPtByPackage.value = defaults
      }
    }
  } catch (err) {
    errorMessage.value =
      err instanceof ApiError ? err.message : 'Không thể tải thông tin gói tập. Vui lòng thử lại.'
  } finally {
    loading.value = false
  }
}

function openCheckoutModal(target: CheckoutTarget): void {
  checkoutError.value = ''
  checkoutModalError.value = ''
  checkoutPromoError.value = ''
  checkoutPromoPreview.value = null
  checkoutPromoCode.value = ''

  if (target.kind === 'pt') {
    const selectedPt = selectedPtByPackage.value[target.pkg.id]
    if (!selectedPt) {
      checkoutError.value = 'Vui lòng chọn huấn luyện viên trước khi thanh toán gói PT.'
      return
    }
  }

  checkoutTarget.value = target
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

function onCheckoutPromoInput(event: Event): void {
  const value = (event.target as HTMLInputElement).value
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
          })
        : await createVnPayOrder({
            planKind: 'Pt',
            ptPackageId: target.pkg.id,
            assignedPtId,
            promotionCode: promotionCodeToSend,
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

onMounted(() => {
  void loadData()
})
</script>

<template>
  <div class="space-y-4 pt-3">
    <!-- Loading Skeleton -->
    <div v-if="loading" class="space-y-4" aria-label="Đang tải thông tin gói tập">
      <div class="h-48 animate-pulse rounded-[1.85rem] border border-white/8 bg-[#14181e]" />
      <div class="h-12 animate-pulse rounded-full border border-white/8 bg-[#14181e]" />
      <div class="h-32 animate-pulse rounded-[1.6rem] border border-white/8 bg-[#14181e]" />
      <div class="h-28 animate-pulse rounded-[1.6rem] border border-white/8 bg-[#14181e]" />
    </div>

    <!-- Fatal Load Error -->
    <div
      v-else-if="errorMessage && !overview"
      role="alert"
      class="space-y-3 rounded-[1.8rem] border border-rose-400/30 bg-rose-500/12 p-5 text-center"
    >
      <AlertTriangle class="mx-auto h-7 w-7 text-rose-300" aria-hidden="true" />
      <p class="text-sm font-semibold text-rose-100">{{ errorMessage }}</p>
      <button
        type="button"
        class="inline-flex min-h-11 cursor-pointer items-center gap-2 rounded-full bg-white/10 px-5 text-sm font-bold text-white transition hover:bg-white/15"
        @click="loadData"
      >
        <RefreshCw class="h-4 w-4" aria-hidden="true" />
        <span>Thử tải lại</span>
      </button>
    </div>

    <template v-else>
      <div
        v-if="errorMessage"
        role="alert"
        class="flex items-center gap-2 rounded-2xl border border-rose-400/35 bg-rose-500/14 px-4 py-3 text-xs font-semibold text-rose-200"
      >
        <AlertTriangle class="h-4 w-4 shrink-0" aria-hidden="true" />
        <span>{{ errorMessage }}</span>
      </div>
      <div
        v-if="checkoutError"
        role="alert"
        class="flex items-center gap-2 rounded-2xl border border-rose-400/35 bg-rose-500/14 px-4 py-3 text-xs font-semibold text-rose-200"
      >
        <AlertTriangle class="h-4 w-4 shrink-0" aria-hidden="true" />
        <span>{{ checkoutError }}</span>
      </div>

      <!-- Hero Digital Membership Pass Card -->
      <section
        class="relative overflow-hidden rounded-[1.85rem] border p-5 shadow-[0_14px_40px_rgba(0,0,0,0.4)]"
        :class="
          overview?.currentGateStatus === 'Active'
            ? 'border-[#c8f135]/28 bg-gradient-to-br from-[#192317] via-[#14181e] to-[#111922]'
            : overview?.currentGateStatus === 'Frozen'
              ? 'border-amber-400/28 bg-gradient-to-br from-[#211d13] via-[#14181e] to-[#12161d]'
              : 'border-white/10 bg-gradient-to-br from-[#1c1619] via-[#14181e] to-[#12161d]'
        "
      >
        <div
          class="pointer-events-none absolute -top-12 -right-10 h-40 w-40 rounded-full blur-3xl"
          :class="
            overview?.currentGateStatus === 'Active'
              ? 'bg-[#c8f135]/16'
              : overview?.currentGateStatus === 'Frozen'
                ? 'bg-amber-400/14'
                : 'bg-rose-500/12'
          "
          aria-hidden="true"
        />

        <div class="relative space-y-4">
          <div class="space-y-1.5">
            <div class="flex items-center justify-between gap-2">
              <p class="text-[11px] font-bold tracking-[0.16em] text-white/50 uppercase whitespace-nowrap">
                Thẻ hội viên
              </p>

              <span
                v-if="overview"
                class="shrink-0 rounded-full border px-3 py-1 text-xs font-extrabold whitespace-nowrap"
                :class="statusBadgeClass(overview.currentGateStatus)"
              >
                {{ statusLabel(overview.currentGateStatus) }}
              </span>
            </div>

            <h2 class="text-xl font-black leading-snug text-white">
              {{ primaryHvSubscription?.planName ?? 'Chưa kích hoạt gói tập' }}
            </h2>
          </div>

          <!-- Progress bar for primary HV subscription -->
          <div
            v-if="primaryHvSubscription && subscriptionProgress(primaryHvSubscription)"
            class="space-y-1.5"
          >
            <div class="flex items-center justify-between text-xs">
              <span class="text-white/60 tabular-nums">
                Hạn dùng: {{ formatDateVi(primaryHvSubscription.endAt) }}
              </span>
              <span
                class="font-extrabold tabular-nums"
                :class="
                  primaryHvSubscription.effectiveStatus === 'Active'
                    ? 'text-[#c8f135]'
                    : primaryHvSubscription.effectiveStatus === 'Frozen'
                      ? 'text-amber-300'
                      : 'text-rose-300'
                "
              >
                {{
                  (subscriptionProgress(primaryHvSubscription)?.daysLeft ?? 0) > 0
                    ? `Còn ${subscriptionProgress(primaryHvSubscription)?.daysLeft} ngày`
                    : 'Đã hết hạn'
                }}
              </span>
            </div>
            <div class="h-2 w-full overflow-hidden rounded-full bg-white/[0.08]">
              <div
                class="h-full rounded-full transition-all duration-300"
                :class="
                  primaryHvSubscription.effectiveStatus === 'Active'
                    ? 'bg-gradient-to-r from-[#96c91e] to-[#c8f135]'
                    : primaryHvSubscription.effectiveStatus === 'Frozen'
                      ? 'bg-amber-400'
                      : 'bg-rose-400'
                "
                :style="{
                  width: `${subscriptionProgress(primaryHvSubscription)?.pctRemaining ?? 0}%`,
                }"
              />
            </div>
          </div>

          <!-- Quick 2-metric summary strip -->
          <div class="grid grid-cols-2 gap-2.5">
            <button
              type="button"
              class="flex cursor-pointer items-center justify-between rounded-2xl border border-white/8 bg-black/25 px-3.5 py-2.5 text-left transition hover:border-white/20"
              @click="activeTab = 'mine'"
            >
              <div>
                <p class="text-[11px] font-semibold text-white/50">Buổi PT còn lại</p>
                <p class="mt-0.5 text-lg font-black text-white tabular-nums">
                  {{ totalRemainingPtSessions }}
                  <span class="text-xs font-bold text-white/45">buổi</span>
                </p>
              </div>
              <Dumbbell class="h-5 w-5 shrink-0 text-[#2bc4ff]" aria-hidden="true" />
            </button>

            <button
              type="button"
              class="flex cursor-pointer items-center justify-between rounded-2xl border border-white/8 bg-black/25 px-3.5 py-2.5 text-left transition hover:border-[#c8f135]/40"
              @click="activeTab = 'invoices'"
            >
              <div>
                <p class="text-[11px] font-semibold text-white/50">Đơn đã thanh toán</p>
                <p class="mt-0.5 text-lg font-black text-[#c8f135] tabular-nums">
                  {{ invoiceSummary.paidCount }}
                  <span class="text-xs font-bold text-white/45">hóa đơn</span>
                </p>
              </div>
              <ReceiptText class="h-5 w-5 shrink-0 text-[#c8f135]" aria-hidden="true" />
            </button>
          </div>

          <button
            v-if="overview && overview.currentGateStatus !== 'Active'"
            type="button"
            class="flex min-h-12 w-full cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e]"
            @click="openStore('hv')"
          >
            <CreditCard class="h-4 w-4" aria-hidden="true" />
            <span>Gia hạn gói tập ngay</span>
          </button>
        </div>
      </section>

      <!-- BR-36 Expired / None Notice -->
      <div
        v-if="overview && overview.currentGateStatus !== 'Active'"
        role="note"
        class="flex items-start gap-3 rounded-[1.5rem] border border-amber-400/35 bg-amber-400/12 px-4 py-3 text-xs leading-relaxed text-amber-100"
      >
        <AlertTriangle class="mt-0.5 h-4 w-4 shrink-0 text-amber-300" aria-hidden="true" />
        <div>
          <p class="font-bold text-amber-200">Gói hội viên chưa ở trạng thái hoạt động</p>
          <p class="mt-0.5 text-amber-100/90">
            Trạng thái hiện tại: <strong>{{ statusLabel(overview.currentGateStatus) }}</strong>.
            Bạn vẫn xem được toàn bộ lịch sử gói tập, hóa đơn và gia hạn trực tuyến qua VNPay hoặc
            tại quầy lễ tân.
          </p>
        </div>
      </div>

      <!-- 3-Tab Pill Switcher -->
      <div
        role="tablist"
        aria-label="Phân mục gói tập và hóa đơn"
        class="grid grid-cols-3 gap-1 rounded-full border border-white/10 bg-[#14181e] p-1"
      >
        <button
          type="button"
          role="tab"
          :aria-selected="activeTab === 'mine'"
          class="flex min-h-11 cursor-pointer items-center justify-center rounded-full px-2 text-xs font-extrabold whitespace-nowrap transition"
          :class="
            activeTab === 'mine'
              ? 'bg-[#c8f135] text-[#0b0e11] shadow-[0_0_16px_rgba(200,241,53,0.28)]'
              : 'text-white/65 hover:text-white'
          "
          @click="activeTab = 'mine'"
        >
          Của tôi
        </button>

        <button
          type="button"
          role="tab"
          :aria-selected="activeTab === 'store'"
          class="flex min-h-11 cursor-pointer items-center justify-center rounded-full px-2 text-xs font-extrabold whitespace-nowrap transition"
          :class="
            activeTab === 'store'
              ? 'bg-[#c8f135] text-[#0b0e11] shadow-[0_0_16px_rgba(200,241,53,0.28)]'
              : 'text-white/65 hover:text-white'
          "
          @click="activeTab = 'store'"
        >
          Mua gói
        </button>

        <button
          type="button"
          role="tab"
          :aria-selected="activeTab === 'invoices'"
          class="flex min-h-11 cursor-pointer items-center justify-center rounded-full px-2 text-xs font-extrabold whitespace-nowrap transition"
          :class="
            activeTab === 'invoices'
              ? 'bg-[#c8f135] text-[#0b0e11] shadow-[0_0_16px_rgba(200,241,53,0.28)]'
              : 'text-white/65 hover:text-white'
          "
          @click="activeTab = 'invoices'"
        >
          Hóa đơn
        </button>
      </div>

      <!-- TAB 1: MY SUBSCRIPTIONS -->
      <div v-if="activeTab === 'mine'" class="space-y-5">
        <!-- HV Subscriptions -->
        <section class="space-y-2.5">
          <div class="flex items-center justify-between gap-2">
            <div class="flex items-center gap-2">
              <CreditCard class="h-4.5 w-4.5 text-[#c8f135]" aria-hidden="true" />
              <h3 class="text-base font-extrabold text-white">Gói hội viên của bạn</h3>
            </div>
            <button
              type="button"
              class="cursor-pointer text-xs font-bold text-[#c8f135] hover:underline"
              @click="openStore('hv')"
            >
              + Gia hạn
            </button>
          </div>

          <div v-if="overview && overview.hvSubscriptions.length > 0" class="space-y-2.5">
            <article
              v-for="sub in overview.hvSubscriptions"
              :key="sub.id"
              class="space-y-3 rounded-[1.6rem] border border-white/8 bg-[#14181e] p-4"
            >
              <div class="flex flex-wrap items-start justify-between gap-2">
                <div class="min-w-0 space-y-1">
                  <div class="flex flex-wrap items-center gap-1.5">
                    <span class="text-sm font-extrabold text-white">
                      {{ sub.planName ?? 'Gói hội viên' }}
                    </span>
                    <span
                      v-if="sub.freezeUsed"
                      class="rounded-full border border-white/14 bg-white/[0.06] px-2 py-0.5 text-[10px] font-bold text-white/70"
                    >
                      Đã dùng bảo lưu
                    </span>
                  </div>
                  <p class="flex items-center gap-1.5 text-xs text-white/55 tabular-nums">
                    <CalendarDays class="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
                    <span>
                      {{ formatDateTimeVi(sub.startAt) }} → {{ formatDateTimeVi(sub.endAt) }}
                    </span>
                  </p>
                </div>

                <span
                  class="shrink-0 rounded-full border px-2.5 py-0.5 text-[11px] font-bold"
                  :class="statusBadgeClass(sub.effectiveStatus)"
                >
                  {{ statusLabel(sub.effectiveStatus) }}
                </span>
              </div>

              <div
                v-if="
                  (sub.effectiveStatus === 'Active' || sub.effectiveStatus === 'Frozen') &&
                  subscriptionProgress(sub)
                "
                class="space-y-1"
              >
                <div class="flex justify-between text-[11px] text-white/55 tabular-nums">
                  <span>Thời gian còn lại</span>
                  <span class="font-bold text-[#c8f135]">
                    {{ subscriptionProgress(sub)?.daysLeft ?? 0 }} ngày
                  </span>
                </div>
                <div class="h-1.5 w-full overflow-hidden rounded-full bg-white/[0.08]">
                  <div
                    class="h-full rounded-full"
                    :class="
                      sub.effectiveStatus === 'Active' ? 'bg-[#c8f135]' : 'bg-amber-400'
                    "
                    :style="{ width: `${subscriptionProgress(sub)?.pctRemaining ?? 0}%` }"
                  />
                </div>
              </div>
            </article>
          </div>

          <div
            v-else
            class="space-y-3 rounded-[1.6rem] border border-dashed border-white/14 bg-[#14181e]/70 p-5 text-center"
          >
            <p class="text-sm text-white/60">Bạn chưa có gói hội viên nào.</p>
            <button
              type="button"
              class="inline-flex min-h-11 cursor-pointer items-center justify-center rounded-full bg-[#c8f135] px-5 text-xs font-extrabold text-[#0b0e11]"
              @click="openStore('hv')"
            >
              Xem gói hội viên
            </button>
          </div>
        </section>

        <!-- PT Subscriptions -->
        <section class="space-y-2.5">
          <div class="flex items-center justify-between gap-2">
            <div class="flex items-center gap-2">
              <Dumbbell class="h-4.5 w-4.5 text-[#2bc4ff]" aria-hidden="true" />
              <h3 class="text-base font-extrabold text-white">Gói PT của bạn</h3>
            </div>
            <button
              type="button"
              class="cursor-pointer text-xs font-bold text-[#2bc4ff] hover:underline"
              @click="openStore('pt')"
            >
              + Mua gói PT
            </button>
          </div>

          <div v-if="overview && overview.ptSubscriptions.length > 0" class="space-y-2.5">
            <article
              v-for="sub in overview.ptSubscriptions"
              :key="sub.id"
              class="space-y-3 rounded-[1.6rem] border border-white/8 bg-[#14181e] p-4"
            >
              <div class="flex flex-wrap items-start justify-between gap-2">
                <div class="min-w-0 space-y-1">
                  <span class="text-sm font-extrabold text-white">
                    {{ sub.planName ?? 'Gói PT' }}
                  </span>
                  <p v-if="sub.assignedPtName" class="text-xs font-semibold text-[#7bd9ff]">
                    PT phụ trách: {{ sub.assignedPtName }}
                  </p>
                  <p class="text-xs text-white/55 tabular-nums">
                    Hạn dùng: {{ formatDateTimeVi(sub.startAt) }} → {{ formatDateTimeVi(sub.endAt) }}
                  </p>
                </div>

                <span
                  class="shrink-0 rounded-full border px-2.5 py-0.5 text-[11px] font-bold"
                  :class="statusBadgeClass(sub.effectiveStatus)"
                >
                  {{ statusLabel(sub.effectiveStatus) }}
                </span>
              </div>

              <template v-if="sub.totalSessions !== null">
                <div class="h-1.5 w-full overflow-hidden rounded-full bg-white/[0.08]">
                  <div
                    class="h-full rounded-full bg-gradient-to-r from-[#2bc4ff] to-[#c8f135]"
                    :style="{ width: `${ptSessionProgressPct(sub)}%` }"
                  />
                </div>
                <div class="grid grid-cols-4 gap-2 text-center">
                  <div class="rounded-xl border border-white/8 bg-white/[0.04] px-2 py-2">
                    <div class="text-[10px] font-semibold text-white/50">Tổng</div>
                    <div class="mt-0.5 text-sm font-black text-white tabular-nums">
                      {{ sub.totalSessions }}
                    </div>
                  </div>
                  <div class="rounded-xl border border-white/8 bg-white/[0.04] px-2 py-2">
                    <div class="text-[10px] font-semibold text-white/50">Đã tập</div>
                    <div class="mt-0.5 text-sm font-black text-white tabular-nums">
                      {{ sub.usedSessions }}
                    </div>
                  </div>
                  <div class="rounded-xl border border-amber-400/20 bg-amber-400/10 px-2 py-2">
                    <div class="text-[10px] font-semibold text-amber-200/80">Đang giữ</div>
                    <div class="mt-0.5 text-sm font-black text-amber-200 tabular-nums">
                      {{ sub.heldSessions }}
                    </div>
                  </div>
                  <div class="rounded-xl border border-[#c8f135]/30 bg-[#c8f135]/12 px-2 py-2">
                    <div class="text-[10px] font-semibold text-[#c8f135]">Còn lại</div>
                    <div class="mt-0.5 text-sm font-black text-[#c8f135] tabular-nums">
                      {{ sub.remainingSessions ?? 0 }}
                    </div>
                  </div>
                </div>
              </template>
            </article>
          </div>

          <div
            v-else
            class="space-y-3 rounded-[1.6rem] border border-dashed border-white/14 bg-[#14181e]/70 p-5 text-center"
          >
            <p class="text-sm text-white/60">Bạn chưa có gói PT nào.</p>
            <button
              type="button"
              class="inline-flex min-h-11 cursor-pointer items-center justify-center rounded-full border border-[#2bc4ff]/40 bg-[#2bc4ff]/14 px-5 text-xs font-extrabold text-[#7bd9ff]"
              @click="openStore('pt')"
            >
              Khám phá gói PT
            </button>
          </div>
        </section>
      </div>

      <!-- TAB 2: STORE / RENEW -->
      <div v-else-if="activeTab === 'store'" class="space-y-4">
        <!-- HV / PT Sub-switcher -->
        <div class="grid grid-cols-2 gap-1 rounded-full border border-white/10 bg-[#14181e] p-1">
          <button
            type="button"
            class="flex min-h-11 cursor-pointer items-center justify-center gap-1.5 rounded-full text-xs font-extrabold transition"
            :class="
              storeKind === 'hv'
                ? 'bg-white text-[#0b0e11]'
                : 'text-white/65 hover:text-white'
            "
            @click="storeKind = 'hv'"
          >
            <CreditCard class="h-3.5 w-3.5" aria-hidden="true" />
            <span>Gói hội viên ({{ plans.length }})</span>
          </button>
          <button
            type="button"
            class="flex min-h-11 cursor-pointer items-center justify-center gap-1.5 rounded-full text-xs font-extrabold transition"
            :class="
              storeKind === 'pt'
                ? 'bg-white text-[#0b0e11]'
                : 'text-white/65 hover:text-white'
            "
            @click="storeKind = 'pt'"
          >
            <Dumbbell class="h-3.5 w-3.5" aria-hidden="true" />
            <span>Gói PT ({{ ptPackages.length }})</span>
          </button>
        </div>

        <!-- HV Plans List -->
        <div v-if="storeKind === 'hv'" class="space-y-3">
          <template v-if="plans.length > 0">
            <article
              v-for="plan in plans"
              :key="plan.id"
              class="space-y-4 rounded-[1.75rem] border border-white/8 bg-[#14181e] p-5 transition"
            >
              <div class="flex items-start justify-between gap-3">
                <div class="min-w-0 space-y-1">
                  <h4 class="text-base font-extrabold leading-snug text-white">{{ plan.name }}</h4>
                  <p class="inline-flex items-center gap-1.5 text-xs font-semibold text-white/60">
                    <CalendarDays class="h-3.5 w-3.5 shrink-0 text-[#c8f135]" aria-hidden="true" />
                    <span>
                      {{ plan.durationDays }} ngày
                      <span v-if="plan.durationMonths > 0">({{ plan.durationMonths }} tháng)</span>
                    </span>
                  </p>
                </div>
                <p class="shrink-0 text-base font-black text-[#c8f135] tabular-nums whitespace-nowrap">
                  {{ formatVnd(plan.priceVnd) }}
                </p>
              </div>

              <p v-if="plan.description" class="text-xs leading-relaxed text-white/65">
                {{ plan.description }}
              </p>

              <button
                type="button"
                class="flex min-h-12 w-full cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] px-4 text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e] disabled:cursor-not-allowed disabled:opacity-55"
                :disabled="checkoutSubmitting"
                @click="openCheckoutModal({ kind: 'hv', plan })"
              >
                <CreditCard class="h-4 w-4 shrink-0" aria-hidden="true" />
                <span>Thanh toán VNPay</span>
              </button>
            </article>
          </template>
          <p
            v-else
            class="rounded-[1.6rem] border border-dashed border-white/14 bg-[#14181e]/70 p-6 text-center text-sm text-white/60"
          >
            Hiện chưa có gói hội viên nào đang mở bán.
          </p>
        </div>

        <!-- PT Packages List -->
        <div v-else class="space-y-3">
          <template v-if="ptPackages.length > 0">
            <article
              v-for="pkg in ptPackages"
              :key="pkg.id"
              class="space-y-4 rounded-[1.75rem] border border-white/8 bg-[#14181e] p-5 transition"
            >
              <div class="flex items-start justify-between gap-3">
                <div class="min-w-0 space-y-1">
                  <h4 class="text-base font-extrabold leading-snug text-white">{{ pkg.name }}</h4>
                  <p class="text-xs font-semibold text-white/60">
                    {{ pkg.totalSessions }} buổi · Hạn {{ pkg.validityDays }} ngày
                  </p>
                  <span
                    v-if="pricePerSessionLabel(pkg)"
                    class="inline-block rounded-full border border-[#2bc4ff]/30 bg-[#2bc4ff]/12 px-2.5 py-0.5 text-[11px] font-bold text-[#7bd9ff] tabular-nums"
                  >
                    ~{{ pricePerSessionLabel(pkg) }}
                  </span>
                </div>
                <p class="shrink-0 text-base font-black text-[#c8f135] tabular-nums whitespace-nowrap">
                  {{ formatVnd(pkg.priceVnd) }}
                </p>
              </div>

              <p v-if="pkg.description" class="text-xs leading-relaxed text-white/65">
                {{ pkg.description }}
              </p>

              <div class="space-y-1.5">
                <label
                  :for="`pt-select-${pkg.id}`"
                  class="block text-xs font-bold text-white/75"
                >
                  Huấn luyện viên phụ trách
                </label>
                <select
                  :id="`pt-select-${pkg.id}`"
                  v-model="selectedPtByPackage[pkg.id]"
                  class="flex min-h-12 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-4 py-2 text-base font-semibold text-white focus:border-[#c8f135] focus:outline-none"
                >
                  <option v-if="pts.length === 0" value="">
                    Hiện chưa có huấn luyện viên khả dụng
                  </option>
                  <option v-for="pt in pts" :key="pt.id" :value="pt.id">
                    {{ pt.fullName }} ({{ pt.tier }})
                  </option>
                </select>
              </div>

              <button
                type="button"
                class="flex min-h-12 w-full cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] px-4 text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e] disabled:cursor-not-allowed disabled:opacity-55"
                :disabled="checkoutSubmitting || pts.length === 0"
                @click="openCheckoutModal({ kind: 'pt', pkg })"
              >
                <CreditCard class="h-4 w-4 shrink-0" aria-hidden="true" />
                <span>Thanh toán VNPay</span>
              </button>
            </article>
          </template>
          <p
            v-else
            class="rounded-[1.6rem] border border-dashed border-white/14 bg-[#14181e]/70 p-6 text-center text-sm text-white/60"
          >
            Hiện chưa có gói PT nào đang mở bán.
          </p>
        </div>
      </div>

      <!-- TAB 3: INVOICE HISTORY (PAID ONLY) -->
      <div v-else class="space-y-4">
        <div
          v-if="invoiceSummary.paidCount > 0"
          class="grid grid-cols-2 gap-2.5"
        >
          <div class="rounded-[1.5rem] border border-white/8 bg-[#14181e] p-4">
            <p class="text-[11px] font-bold tracking-[0.12em] text-white/50 uppercase">
              Đã thanh toán
            </p>
            <p class="mt-1 text-2xl font-black text-white tabular-nums">
              {{ invoiceSummary.paidCount }}
              <span class="text-xs font-semibold text-white/45">đơn</span>
            </p>
          </div>
          <div class="rounded-[1.5rem] border border-[#c8f135]/22 bg-[#161e16] p-4">
            <p class="text-[11px] font-bold tracking-[0.12em] text-[#c8f135]/75 uppercase">
              Tổng đã chi
            </p>
            <p class="mt-1 flex flex-wrap items-baseline gap-1 leading-tight">
              <span class="text-lg font-black text-[#c8f135] tabular-nums whitespace-nowrap">
                {{ new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 0 }).format(Math.round(invoiceSummary.totalPaidVnd)) }}
              </span>
              <span class="text-[10px] font-bold text-[#c8f135]/75">VNĐ</span>
            </p>
          </div>
        </div>

        <!-- Paid Invoice Cards -->
        <div v-if="paidInvoices.length > 0" class="space-y-2.5">
          <article
            v-for="inv in paidInvoices"
            :key="inv.id"
            class="space-y-3 rounded-[1.6rem] border border-white/8 bg-[#14181e] p-4"
          >
            <div class="flex items-start justify-between gap-3">
              <div class="min-w-0 space-y-1">
                <p class="truncate text-sm font-extrabold text-white">
                  {{ inv.planName ?? (inv.planKind === 'Pt' ? 'Gói PT' : 'Gói hội viên') }}
                </p>
                <div class="flex flex-wrap items-center gap-1.5">
                  <span
                    class="rounded-full border px-2 py-0.5 text-[10px] font-bold"
                    :class="invoiceStatusBadgeClass(inv.status)"
                  >
                    {{ invoiceStatusLabel(inv.status) }}
                  </span>
                  <span
                    class="rounded-full border border-white/12 bg-white/[0.06] px-2 py-0.5 text-[10px] font-bold text-white/75"
                  >
                    {{ paymentMethodLabel(inv.paymentMethod) }}
                  </span>
                </div>
              </div>

              <div class="shrink-0 text-right">
                <p class="text-base font-black text-[#c8f135] tabular-nums">
                  {{ formatVnd(inv.finalAmountVnd) }}
                </p>
                <p
                  v-if="inv.discountAmountVnd > 0"
                  class="text-[11px] text-white/40 line-through tabular-nums"
                >
                  {{ formatVnd(inv.originalAmountVnd) }}
                </p>
              </div>
            </div>

            <div class="flex flex-wrap items-center justify-between gap-2 border-t border-white/8 pt-2.5 text-[11px] text-white/55">
              <button
                type="button"
                class="inline-flex min-h-8 cursor-pointer items-center gap-1.5 rounded-lg bg-white/[0.05] px-2.5 font-mono text-white/80 transition hover:bg-white/[0.1]"
                :title="`Sao chép mã đơn ${inv.vnpTxnRef}`"
                @click="copyTxnRef(inv.vnpTxnRef)"
              >
                <span>{{ inv.vnpTxnRef }}</span>
                <Check
                  v-if="copiedTxnRef === inv.vnpTxnRef"
                  class="h-3.5 w-3.5 text-[#c8f135]"
                  aria-hidden="true"
                />
                <Copy v-else class="h-3.5 w-3.5 text-white/45" aria-hidden="true" />
              </button>

              <span class="tabular-nums">{{ formatDateTimeVi(inv.paidAt ?? inv.createdAt) }}</span>
            </div>

            <div
              v-if="inv.assignedPtName || inv.promotionCode"
              class="flex flex-wrap items-center gap-1.5 text-[11px]"
            >
              <span
                v-if="inv.assignedPtName"
                class="rounded-full bg-[#2bc4ff]/12 px-2.5 py-0.5 font-semibold text-[#7bd9ff]"
              >
                PT: {{ inv.assignedPtName }}
              </span>
              <span
                v-if="inv.promotionCode"
                class="rounded-full bg-[#c8f135]/12 px-2.5 py-0.5 font-semibold text-[#c8f135]"
              >
                Mã KM: {{ inv.promotionCode }}
              </span>
            </div>
          </article>
        </div>

        <div
          v-else
          class="space-y-2 rounded-[1.75rem] border border-white/8 bg-[#14181e] p-6 text-center"
        >
          <div
            class="mx-auto flex h-12 w-12 items-center justify-center rounded-2xl bg-white/[0.06] text-white/50"
          >
            <ReceiptText class="h-6 w-6" aria-hidden="true" />
          </div>
          <p class="text-sm font-extrabold text-white">Chưa có hóa đơn thanh toán thành công</p>
          <p class="text-xs text-white/55">
            Các đơn thanh toán VNPay và phiếu thu tiền mặt thành công sẽ hiển thị tại đây.
          </p>
        </div>
      </div>
    </template>

    <!-- Checkout Confirmation Bottom Sheet (Native Dark MemberBottomSheet) -->
    <MemberBottomSheet
      :open="checkoutTarget !== null"
      :title="checkoutTargetName"
      :subtitle="checkoutTargetSubtitle"
      @close="closeCheckoutModal"
    >
      <div v-if="checkoutTarget" class="space-y-4 pb-2">
        <div class="inline-flex items-center gap-1.5 rounded-full border border-[#c8f135]/30 bg-[#c8f135]/12 px-3 py-1 text-[11px] font-bold text-[#c8f135]">
          <ShieldCheck class="h-3.5 w-3.5" aria-hidden="true" />
          <span>Xác nhận đơn hàng VNPay</span>
        </div>

        <!-- PT selector inside sheet if PT package -->
        <div v-if="checkoutTarget.kind === 'pt'" class="space-y-1.5">
          <label for="checkout-pt-select" class="block text-xs font-bold text-white/75">
            Huấn luyện viên phụ trách
          </label>
          <select
            id="checkout-pt-select"
            v-model="selectedPtByPackage[checkoutTarget.pkg.id]"
            class="flex min-h-12 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-4 py-2 text-base font-semibold text-white focus:border-[#c8f135] focus:outline-none"
          >
            <option v-for="pt in pts" :key="pt.id" :value="pt.id">
              {{ pt.fullName }} ({{ pt.tier }})
            </option>
          </select>
        </div>

        <!-- Voucher Input & Quick-Pick -->
        <div class="space-y-3 rounded-2xl border border-white/10 bg-white/[0.04] p-3.5">
          <label
            for="checkout-promo-code"
            class="flex items-center gap-1.5 text-xs font-extrabold text-white"
          >
            <Tag class="h-4 w-4 text-[#c8f135]" aria-hidden="true" />
            <span>Mã giảm giá (voucher)</span>
          </label>

          <div class="flex gap-2">
            <input
              id="checkout-promo-code"
              :value="checkoutPromoCode"
              type="text"
              :placeholder="
                availableVouchers[0]?.code
                  ? `VD: ${availableVouchers[0].code}`
                  : 'Nhập mã vé giảm giá'
              "
              class="min-h-12 min-w-0 flex-1 rounded-2xl border border-white/12 bg-[#0f1318] px-3.5 text-base font-bold text-white uppercase placeholder:font-normal placeholder:normal-case placeholder:text-white/35 focus:border-[#c8f135] focus:outline-none"
              @input="onCheckoutPromoInput"
              @keyup.enter.prevent="applyCheckoutPromo()"
            />
            <button
              type="button"
              class="flex min-h-12 shrink-0 cursor-pointer items-center justify-center rounded-2xl border border-[#c8f135]/40 bg-[#c8f135]/14 px-4 text-xs font-extrabold text-[#c8f135] transition hover:bg-[#c8f135]/22 disabled:opacity-50"
              :disabled="checkoutPromoLoading || checkoutSubmitting"
              @click="applyCheckoutPromo()"
            >
              <Loader2
                v-if="checkoutPromoLoading"
                class="h-4 w-4 animate-spin"
                aria-hidden="true"
              />
              <span v-else>Áp dụng</span>
            </button>
          </div>

          <div v-if="availableVouchers.length > 0" class="flex flex-wrap gap-1.5">
            <button
              v-for="voucher in availableVouchers"
              :key="voucher.voucherId"
              type="button"
              class="inline-flex min-h-9 cursor-pointer items-center gap-1.5 rounded-full border px-3 py-1 text-xs font-bold transition"
              :class="
                checkoutPromoPreview?.code === voucher.code
                  ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                  : 'border-[#c8f135]/30 bg-black/25 text-[#c8f135] hover:bg-[#c8f135]/12'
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
              <span class="opacity-80">({{ formatVoucherValue(voucher) }})</span>
            </button>
          </div>
          <p v-else class="text-[11px] text-white/50">
            Bạn hiện không có vé giảm giá khả dụng trong ví.
          </p>

          <div
            v-if="checkoutPromoError"
            role="alert"
            class="flex items-center gap-2 rounded-xl border border-rose-400/35 bg-rose-500/14 px-3 py-2 text-xs font-semibold text-rose-200"
          >
            <AlertTriangle class="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
            <span>{{ checkoutPromoError }}</span>
          </div>

          <div
            v-if="checkoutPromoPreview"
            class="flex items-center justify-between gap-2 rounded-xl border border-[#c8f135]/30 bg-[#c8f135]/12 px-3 py-2 text-xs text-[#e3ff73]"
          >
            <span>
              Đã áp <strong>{{ checkoutPromoPreview.code }}</strong> (giảm
              <strong>{{ formatVnd(checkoutPromoPreview.discountAmountVnd) }}</strong
              >)
            </span>
            <button
              type="button"
              class="inline-flex shrink-0 cursor-pointer items-center gap-1 font-bold text-rose-300 hover:underline"
              :disabled="checkoutSubmitting"
              @click="clearCheckoutPromo"
            >
              <X class="h-3.5 w-3.5" aria-hidden="true" />
              <span>Bỏ mã</span>
            </button>
          </div>
        </div>

        <!-- Order Summary -->
        <div class="space-y-2 rounded-2xl border border-white/10 bg-[#0f1318] p-4 text-sm">
          <div class="flex justify-between text-xs text-white/65">
            <span>Giá gốc gói:</span>
            <span class="tabular-nums">{{ formatVnd(checkoutOriginalPrice) }}</span>
          </div>
          <div v-if="checkoutPromoPreview" class="flex justify-between text-xs text-[#c8f135]">
            <span>Giảm giá ({{ checkoutPromoPreview.code }}):</span>
            <span class="font-bold tabular-nums">
              −{{ formatVnd(checkoutPromoPreview.discountAmountVnd) }}
            </span>
          </div>
          <div
            class="flex items-baseline justify-between border-t border-white/10 pt-2.5 text-sm font-bold text-white"
          >
            <span>Tổng thanh toán VNPay:</span>
            <span class="text-xl font-black text-[#c8f135] tabular-nums">
              {{ formatVnd(checkoutFinalPrice) }}
            </span>
          </div>
        </div>

        <div
          v-if="checkoutModalError"
          role="alert"
          class="flex items-center gap-2 rounded-2xl border border-rose-400/35 bg-rose-500/14 px-3.5 py-2.5 text-xs font-semibold text-rose-200"
        >
          <AlertTriangle class="h-4 w-4 shrink-0" aria-hidden="true" />
          <span>{{ checkoutModalError }}</span>
        </div>

        <div class="flex gap-2">
          <button
            type="button"
            class="min-h-13 cursor-pointer rounded-full border border-white/14 bg-white/[0.04] px-5 text-sm font-bold text-white/85 transition hover:text-white disabled:opacity-50"
            :disabled="checkoutSubmitting"
            @click="closeCheckoutModal"
          >
            Hủy
          </button>
          <button
            type="button"
            class="flex min-h-13 flex-1 cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] px-4 text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e] disabled:cursor-not-allowed disabled:opacity-55"
            :disabled="checkoutSubmitting || checkoutPromoLoading"
            @click="confirmCheckoutVnPay"
          >
            <Loader2 v-if="checkoutSubmitting" class="h-4 w-4 animate-spin" aria-hidden="true" />
            <CreditCard v-else class="h-4 w-4 shrink-0" aria-hidden="true" />
            <span class="tabular-nums">Thanh toán {{ formatVnd(checkoutFinalPrice) }}</span>
          </button>
        </div>
      </div>
    </MemberBottomSheet>
  </div>
</template>
