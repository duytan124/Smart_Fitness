<script setup lang="ts">
import {
  ArrowLeft,
  CreditCard,
  Dumbbell,
  Loader2,
  ReceiptText,
  Sparkles,
  Tag,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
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
  PAYMENT_METHOD_LABELS,
  SUBSCRIPTION_STATUS_LABELS,
  createVnPayOrder,
  getMySubscriptionsApi,
  listMemberInvoices,
  listMembershipPlansApi,
  listPtPackagesApi,
  previewPromotionApi,
  type InvoiceDto,
  type MemberSubscriptionsOverviewDto,
  type MembershipPlanDto,
  type PromotionPreviewDto,
  type PtPackageDto,
} from '@/services/billingApi'
import { listPublicPtsApi, type PublicPtDto } from '@/services/profileApi'

const loading = ref(true)
const errorMessage = ref('')
const checkoutError = ref('')
const checkingOutKey = ref('')

const overview = ref<MemberSubscriptionsOverviewDto | null>(null)
const plans = ref<MembershipPlanDto[]>([])
const ptPackages = ref<PtPackageDto[]>([])
const pts = ref<PublicPtDto[]>([])
const invoices = ref<InvoiceDto[]>([])

const selectedTargetKey = ref('')
const selectedPtByPackage = ref<Record<string, string>>({})
const promoCode = ref('')
const previewLoading = ref(false)
const previewError = ref('')
const previewResult = ref<PromotionPreviewDto | null>(null)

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

async function loadData(): Promise<void> {
  loading.value = true
  errorMessage.value = ''
  try {
    const [subRes, plansRes, ptPkgRes, ptsRes, invoicesRes] = await Promise.all([
      getMySubscriptionsApi(),
      listMembershipPlansApi(false),
      listPtPackagesApi(false),
      listPublicPtsApi(),
      listMemberInvoices(),
    ])
    overview.value = subRes
    plans.value = plansRes
    ptPackages.value = ptPkgRes
    pts.value = ptsRes.filter((pt) => pt.isActive)
    invoices.value = invoicesRes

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
  previewResult.value = null
  previewError.value = ''
}

function resolvePromoForOrder(kind: 'hv' | 'pt', id: string): string | null {
  const code = promoCode.value.trim().toUpperCase()
  if (!code) {
    return null
  }
  return selectedTargetKey.value === `${kind}:${id}` ? code : null
}

async function handleCheckoutHv(plan: MembershipPlanDto): Promise<void> {
  checkoutError.value = ''
  const key = `hv:${plan.id}`
  checkingOutKey.value = key
  try {
    const res = await createVnPayOrder({
      planKind: 'Hv',
      membershipPlanId: plan.id,
      promotionCode: resolvePromoForOrder('hv', plan.id),
    })
    window.location.assign(res.paymentUrl)
  } catch (err) {
    checkoutError.value =
      err instanceof ApiError
        ? err.message
        : 'Không thể khởi tạo giao dịch VNPay. Vui lòng thử lại.'
    checkingOutKey.value = ''
  }
}

async function handleCheckoutPt(pkg: PtPackageDto): Promise<void> {
  checkoutError.value = ''
  const assignedPtId = selectedPtByPackage.value[pkg.id]
  if (!assignedPtId) {
    checkoutError.value = 'Vui lòng chọn huấn luyện viên trước khi thanh toán gói PT.'
    return
  }

  const key = `pt:${pkg.id}`
  checkingOutKey.value = key
  try {
    const res = await createVnPayOrder({
      planKind: 'Pt',
      ptPackageId: pkg.id,
      assignedPtId,
      promotionCode: resolvePromoForOrder('pt', pkg.id),
    })
    window.location.assign(res.paymentUrl)
  } catch (err) {
    checkoutError.value =
      err instanceof ApiError
        ? err.message
        : 'Không thể khởi tạo giao dịch VNPay cho gói PT. Vui lòng thử lại.'
    checkingOutKey.value = ''
  }
}

onMounted(() => {
  void loadData()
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
          Theo dõi gói hội viên/PT hiện tại, thanh toán VNPay và xem lịch sử hóa đơn.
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

      <!-- Promo Code Preview Box -->
      <UiCard>
        <template #header>
          <div class="flex items-center gap-2">
            <Tag class="h-5 w-5 text-emerald-600" aria-hidden="true" />
            <h3 class="text-base font-bold text-slate-900">Áp thử mã khuyến mãi</h3>
          </div>
        </template>

        <form class="space-y-4" novalidate @submit.prevent="handlePreviewPromo">
          <div class="grid gap-3 sm:grid-cols-2">
            <div class="space-y-1.5">
              <label for="preview-target" class="block text-sm font-medium text-slate-800">
                Chọn gói muốn áp mã
              </label>
              <select
                id="preview-target"
                v-model="selectedTargetKey"
                class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm text-slate-900 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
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
                Mã khuyến mãi
              </label>
              <UiInput id="preview-code" v-model="promoCode" placeholder="VD: CHAOHE2026" />
            </div>
          </div>

          <div class="flex justify-end">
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
              Mã sẽ được áp dụng khi bạn nhấn "Thanh toán VNPay" cho đúng gói đã chọn ở trên (chỉ
              trừ lượt sau khi thanh toán thành công).
            </p>
          </div>
        </form>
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
                v-if="promoCode.trim() && selectedTargetKey === `hv:${plan.id}`"
                class="text-xs font-medium text-emerald-700"
              >
                Sẽ áp mã: {{ promoCode.trim().toUpperCase() }}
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
                class="w-full"
                :disabled="checkingOutKey.length > 0"
                @click="handleCheckoutHv(plan)"
              >
                <Loader2
                  v-if="checkingOutKey === `hv:${plan.id}`"
                  class="h-4 w-4 animate-spin"
                  aria-hidden="true"
                />
                <CreditCard v-else class="h-4 w-4" aria-hidden="true" />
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
                  class="flex min-h-10 w-full rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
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
                v-if="promoCode.trim() && selectedTargetKey === `pt:${pkg.id}`"
                class="text-xs font-medium text-emerald-700"
              >
                Sẽ áp mã: {{ promoCode.trim().toUpperCase() }}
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
                class="w-full"
                :disabled="checkingOutKey.length > 0 || pts.length === 0"
                @click="handleCheckoutPt(pkg)"
              >
                <Loader2
                  v-if="checkingOutKey === `pt:${pkg.id}`"
                  class="h-4 w-4 animate-spin"
                  aria-hidden="true"
                />
                <CreditCard v-else class="h-4 w-4" aria-hidden="true" />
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
  </div>
</template>
