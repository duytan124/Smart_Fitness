<script setup lang="ts">
import {
  Banknote,
  CheckCircle2,
  Loader2,
  Search,
  Sparkles,
  Tag,
  UserCheck,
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
  listActivePromotionsApi,
  listMemberVouchersForStaffApi,
  listMembershipPlansApi,
  listPtPackagesApi,
  previewPromotionApi,
  recordCashPayment,
  searchMembersForStaff,
  type CashPaymentResponse,
  type MemberVoucherDto,
  type MembershipPlanDto,
  type PromotionDto,
  type PromotionPreviewDto,
  type PtPackageDto,
  type StaffMemberLookupDto,
  type SubscriptionKind,
} from '@/services/billingApi'
import { listPublicPtsApi, type PublicPtDto } from '@/services/profileApi'

const loadingCatalog = ref(true)
const catalogError = ref('')

const plans = ref<MembershipPlanDto[]>([])
const ptPackages = ref<PtPackageDto[]>([])
const pts = ref<PublicPtDto[]>([])
const activePromotions = ref<PromotionDto[]>([])
const selectedMemberVouchers = ref<MemberVoucherDto[]>([])

// Member search
const searchQuery = ref('')
const searchingMembers = ref(false)
const memberSearchError = ref('')
const members = ref<StaffMemberLookupDto[]>([])
const selectedMember = ref<StaffMemberLookupDto | null>(null)

// Payment form
const planKind = ref<SubscriptionKind>('Hv')
const selectedPlanId = ref('')
const selectedPtPackageId = ref('')
const selectedPtId = ref('')
const promoCode = ref('')
const previewLoading = ref(false)
const previewError = ref('')
const previewResult = ref<PromotionPreviewDto | null>(null)

const submitting = ref(false)
const submitError = ref('')
const receiptResult = ref<CashPaymentResponse | null>(null)

const selectedHvPlan = computed(() => plans.value.find((p) => p.id === selectedPlanId.value) ?? null)
const selectedPtPackage = computed(
  () => ptPackages.value.find((p) => p.id === selectedPtPackageId.value) ?? null,
)

const originalAmountVnd = computed(() =>
  planKind.value === 'Hv'
    ? (selectedHvPlan.value?.priceVnd ?? 0)
    : (selectedPtPackage.value?.priceVnd ?? 0),
)

const finalDisplayAmountVnd = computed(() =>
  previewResult.value ? previewResult.value.finalAmountVnd : originalAmountVnd.value,
)

const canSubmit = computed(() => {
  if (!selectedMember.value || selectedMember.value.isLocked || submitting.value) {
    return false
  }
  if (planKind.value === 'Hv') {
    return Boolean(selectedPlanId.value)
  }
  return Boolean(selectedPtPackageId.value && selectedPtId.value)
})

async function loadCatalog(): Promise<void> {
  loadingCatalog.value = true
  catalogError.value = ''
  try {
    const [plansRes, ptPkgRes, ptsRes, promosRes] = await Promise.all([
      listMembershipPlansApi(false),
      listPtPackagesApi(false),
      listPublicPtsApi(),
      listActivePromotionsApi().catch(() => [] as PromotionDto[]),
    ])
    plans.value = plansRes
    ptPackages.value = ptPkgRes
    pts.value = ptsRes.filter((pt) => pt.isActive)
    activePromotions.value = promosRes

    if (plans.value.length > 0 && !selectedPlanId.value) {
      selectedPlanId.value = plans.value[0].id
    }
    if (ptPackages.value.length > 0 && !selectedPtPackageId.value) {
      selectedPtPackageId.value = ptPackages.value[0].id
    }
    if (pts.value.length > 0 && !selectedPtId.value) {
      selectedPtId.value = pts.value[0].id
    }
  } catch (err) {
    catalogError.value =
      err instanceof ApiError ? err.message : 'Không thể tải danh mục gói tập và huấn luyện viên.'
  } finally {
    loadingCatalog.value = false
  }
}

async function handleSearchMembers(): Promise<void> {
  searchingMembers.value = true
  memberSearchError.value = ''
  try {
    const result = await searchMembersForStaff(searchQuery.value, 1, 20)
    members.value = result.items
  } catch (err) {
    memberSearchError.value =
      err instanceof ApiError ? err.message : 'Không thể tìm kiếm hội viên. Vui lòng thử lại.'
  } finally {
    searchingMembers.value = false
  }
}

async function loadSelectedMemberVouchers(memberId: string): Promise<void> {
  try {
    selectedMemberVouchers.value = await listMemberVouchersForStaffApi(memberId)
  } catch {
    selectedMemberVouchers.value = []
  }
}

function selectMember(member: StaffMemberLookupDto): void {
  selectedMember.value = member
  submitError.value = ''
  receiptResult.value = null
  clearPromoPreview()
  void loadSelectedMemberVouchers(member.id)
}

const cashierQuickPromos = computed(() => {
  if (selectedMember.value && selectedMemberVouchers.value.length > 0) {
    return selectedMemberVouchers.value
      .filter((v) => v.effectiveStatus === 'Available')
      .map((v) => ({
        id: v.voucherId,
        code: v.code,
        discountType: v.discountType,
        discountValue: v.discountValue,
      }))
  }
  return activePromotions.value.map((p) => ({
    id: p.id,
    code: p.code,
    discountType: p.discountType,
    discountValue: p.discountValue,
  }))
})

function switchKind(kind: SubscriptionKind): void {
  if (planKind.value === kind) {
    return
  }
  planKind.value = kind
  previewResult.value = null
  previewError.value = ''
  submitError.value = ''
}

function clearPromoPreview(): void {
  previewResult.value = null
  previewError.value = ''
}

function selectActivePromo(code: string): void {
  promoCode.value = code
  void handlePreviewPromo()
}

async function handlePreviewPromo(): Promise<void> {
  previewError.value = ''
  previewResult.value = null

  const code = promoCode.value.trim().toUpperCase()
  if (!code) {
    previewError.value = 'Vui lòng nhập mã khuyến mãi cần kiểm tra.'
    return
  }

  if (planKind.value === 'Hv' && !selectedPlanId.value) {
    previewError.value = 'Vui lòng chọn gói hội viên trước khi kiểm tra mã.'
    return
  }
  if (planKind.value === 'Pt' && !selectedPtPackageId.value) {
    previewError.value = 'Vui lòng chọn gói PT trước khi kiểm tra mã.'
    return
  }

  previewLoading.value = true
  try {
    previewResult.value = await previewPromotionApi({
      code,
      membershipPlanId: planKind.value === 'Hv' ? selectedPlanId.value : null,
      ptPackageId: planKind.value === 'Pt' ? selectedPtPackageId.value : null,
      memberId: selectedMember.value?.id ?? null,
    })
  } catch (err) {
    previewError.value =
      err instanceof ApiError ? err.message : 'Không thể kiểm tra mã khuyến mãi.'
  } finally {
    previewLoading.value = false
  }
}

async function handleSubmitReceipt(): Promise<void> {
  if (!selectedMember.value) {
    submitError.value = 'Vui lòng tìm và chọn hội viên trước khi lập phiếu thu.'
    return
  }
  if (selectedMember.value.isLocked) {
    submitError.value = 'Tài khoản hội viên đang bị khóa, không thể lập phiếu thu mới.'
    return
  }

  submitting.value = true
  submitError.value = ''
  receiptResult.value = null

  try {
    const res = await recordCashPayment({
      memberId: selectedMember.value.id,
      planKind: planKind.value,
      membershipPlanId: planKind.value === 'Hv' ? selectedPlanId.value : null,
      ptPackageId: planKind.value === 'Pt' ? selectedPtPackageId.value : null,
      assignedPtId: planKind.value === 'Pt' ? selectedPtId.value : null,
      promotionCode: promoCode.value.trim() || null,
    })
    receiptResult.value = res
    promoCode.value = ''
    previewResult.value = null
    if (selectedMember.value) {
      void loadSelectedMemberVouchers(selectedMember.value.id)
    }
  } catch (err) {
    submitError.value =
      err instanceof ApiError ? err.message : 'Không thể lập phiếu thu tiền mặt. Vui lòng thử lại.'
  } finally {
    submitting.value = false
  }
}

onMounted(() => {
  void loadCatalog()
  void handleSearchMembers()
})
</script>

<template>
  <div class="space-y-6">
    <div class="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
      <div>
        <h2 class="text-xl font-bold tracking-tight text-slate-900">Quầy thu tiền mặt</h2>
        <p class="text-sm text-slate-600">
          Ghi nhận phiếu thu tiền mặt gắn với tài khoản lễ tân và kích hoạt gói tập ngay lập tức.
        </p>
      </div>
      <RouterLink
        to="/staff/reconciliation"
        class="inline-flex min-h-10 items-center justify-center rounded-lg border border-sky-200 bg-sky-50 px-3.5 text-sm font-medium text-sky-800 transition-colors hover:bg-sky-100"
      >
        Xem đối soát hôm nay
      </RouterLink>
    </div>

    <UiAlert v-if="catalogError" variant="destructive">{{ catalogError }}</UiAlert>

    <div
      v-if="loadingCatalog"
      class="flex items-center justify-center gap-2 py-12 text-sm text-slate-500"
    >
      <Loader2 class="h-5 w-5 animate-spin text-sky-600" aria-hidden="true" />
      <span>Đang tải danh mục gói tập...</span>
    </div>

    <div v-else class="grid gap-6 lg:grid-cols-12">
      <!-- Column 1: Member Search -->
      <UiCard class="lg:col-span-5">
        <template #header>
          <div class="flex items-center gap-2">
            <Search class="h-5 w-5 text-sky-600" aria-hidden="true" />
            <h3 class="text-base font-bold text-slate-900">1. Chọn hội viên</h3>
          </div>
        </template>

        <form class="flex gap-2" @submit.prevent="handleSearchMembers">
          <UiInput
            v-model="searchQuery"
            placeholder="Tìm theo tên, email hoặc SĐT..."
            class="flex-1"
          />
          <UiButton type="submit" variant="secondary" :disabled="searchingMembers">
            <Loader2 v-if="searchingMembers" class="h-4 w-4 animate-spin" aria-hidden="true" />
            <Search v-else class="h-4 w-4" aria-hidden="true" />
            <span class="hidden sm:inline">Tìm</span>
          </UiButton>
        </form>

        <UiAlert v-if="memberSearchError" variant="destructive" class="mt-3">
          {{ memberSearchError }}
        </UiAlert>

        <div class="mt-4 max-h-80 space-y-2 overflow-y-auto pr-1">
          <button
            v-for="member in members"
            :key="member.id"
            type="button"
            class="flex w-full cursor-pointer items-start justify-between gap-2 rounded-xl border p-3 text-left transition-colors"
            :class="
              selectedMember?.id === member.id
                ? 'border-sky-500 bg-sky-50 ring-1 ring-sky-500'
                : 'border-slate-200 bg-white hover:bg-slate-50'
            "
            @click="selectMember(member)"
          >
            <div class="min-w-0">
              <p class="truncate text-sm font-semibold text-slate-900">{{ member.fullName }}</p>
              <p class="truncate text-xs text-slate-500">
                {{ member.phone ?? member.email ?? 'Chưa cập nhật liên hệ' }}
              </p>
              <p v-if="member.email && member.phone" class="truncate text-xs text-slate-400">
                {{ member.email }}
              </p>
            </div>
            <UiBadge v-if="member.isLocked" variant="destructive">Bị khóa</UiBadge>
            <UserCheck
              v-else-if="selectedMember?.id === member.id"
              class="h-4 w-4 shrink-0 text-sky-600"
              aria-hidden="true"
            />
          </button>

          <p
            v-if="!searchingMembers && members.length === 0"
            class="py-6 text-center text-sm text-slate-500"
          >
            Không tìm thấy hội viên phù hợp.
          </p>
        </div>
      </UiCard>

      <!-- Column 2: Package, Promo & Submit -->
      <UiCard class="lg:col-span-7">
        <template #header>
          <div class="flex items-center gap-2">
            <Banknote class="h-5 w-5 text-emerald-600" aria-hidden="true" />
            <h3 class="text-base font-bold text-slate-900">2. Thông tin phiếu thu</h3>
          </div>
        </template>

        <div class="space-y-5">
          <!-- Selected Member Summary -->
          <div
            class="rounded-xl border p-3.5 text-sm"
            :class="
              selectedMember
                ? selectedMember.isLocked
                  ? 'border-red-200 bg-red-50 text-red-800'
                  : 'border-emerald-200 bg-emerald-50 text-emerald-900'
                : 'border-dashed border-slate-300 bg-slate-50 text-slate-500'
            "
          >
            <template v-if="selectedMember">
              <div class="flex flex-wrap items-center justify-between gap-2">
                <div>
                  <span class="font-semibold">{{ selectedMember.fullName }}</span>
                  <span class="ml-2 text-xs opacity-80">
                    {{ selectedMember.phone ?? selectedMember.email ?? '' }}
                  </span>
                </div>
                <UiBadge v-if="selectedMember.isLocked" variant="destructive">
                  Tài khoản bị khóa
                </UiBadge>
                <UiBadge v-else variant="success">Đã chọn</UiBadge>
              </div>
              <p v-if="selectedMember.isLocked" class="mt-1 text-xs text-red-700">
                Vui lòng liên hệ quản trị viên mở khóa tài khoản trước khi thu tiền mặt.
              </p>
            </template>
            <template v-else>Vui lòng chọn một hội viên ở cột bên trái.</template>
          </div>

          <!-- Plan Kind Toggle -->
          <div class="grid grid-cols-2 gap-2">
            <button
              type="button"
              class="min-h-11 cursor-pointer rounded-xl border text-sm font-semibold transition-colors"
              :class="
                planKind === 'Hv'
                  ? 'border-sky-600 bg-sky-600 text-white'
                  : 'border-slate-200 bg-white text-slate-700 hover:bg-slate-50'
              "
              @click="switchKind('Hv')"
            >
              Gói hội viên (HV)
            </button>
            <button
              type="button"
              class="min-h-11 cursor-pointer rounded-xl border text-sm font-semibold transition-colors"
              :class="
                planKind === 'Pt'
                  ? 'border-sky-600 bg-sky-600 text-white'
                  : 'border-slate-200 bg-white text-slate-700 hover:bg-slate-50'
              "
              @click="switchKind('Pt')"
            >
              Gói PT cá nhân
            </button>
          </div>

          <!-- HV Plan Picker -->
          <div v-if="planKind === 'Hv'" class="space-y-1.5">
            <label for="cashier-hv-plan" class="block text-sm font-medium text-slate-800">
              Chọn gói hội viên
            </label>
            <select
              id="cashier-hv-plan"
              v-model="selectedPlanId"
              class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm text-slate-900 focus-visible:border-sky-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-sky-600/25"
              @change="clearPromoPreview"
            >
              <option v-if="plans.length === 0" value="">Không có gói HV đang mở bán</option>
              <option v-for="plan in plans" :key="plan.id" :value="plan.id">
                {{ plan.name }} ({{ plan.durationDays }} ngày) — {{ formatVnd(plan.priceVnd) }}
              </option>
            </select>
          </div>

          <!-- PT Package + PT Picker -->
          <div v-else class="grid gap-4 sm:grid-cols-2">
            <div class="space-y-1.5">
              <label for="cashier-pt-package" class="block text-sm font-medium text-slate-800">
                Chọn gói PT
              </label>
              <select
                id="cashier-pt-package"
                v-model="selectedPtPackageId"
                class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm text-slate-900 focus-visible:border-sky-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-sky-600/25"
                @change="clearPromoPreview"
              >
                <option v-if="ptPackages.length === 0" value="">Không có gói PT đang mở bán</option>
                <option v-for="pkg in ptPackages" :key="pkg.id" :value="pkg.id">
                  {{ pkg.name }} ({{ pkg.totalSessions }} buổi) — {{ formatVnd(pkg.priceVnd) }}
                </option>
              </select>
            </div>
            <div class="space-y-1.5">
              <label for="cashier-pt-user" class="block text-sm font-medium text-slate-800">
                Huấn luyện viên phụ trách
              </label>
              <select
                id="cashier-pt-user"
                v-model="selectedPtId"
                class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm text-slate-900 focus-visible:border-sky-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-sky-600/25"
              >
                <option v-if="pts.length === 0" value="">Chưa có HLV khả dụng</option>
                <option v-for="pt in pts" :key="pt.id" :value="pt.id">
                  {{ pt.fullName }} ({{ pt.tier }})
                </option>
              </select>
            </div>
          </div>

          <!-- Optional Promotion Code -->
          <div class="space-y-2">
            <label for="cashier-promo" class="flex items-center gap-1.5 text-sm font-medium text-slate-800">
              <Tag class="h-4 w-4 text-slate-500" aria-hidden="true" />
              <span>Mã khuyến mãi (không bắt buộc)</span>
            </label>
            <div class="flex gap-2">
              <UiInput
                id="cashier-promo"
                v-model="promoCode"
                :placeholder="activePromotions[0]?.code ? `VD: ${activePromotions[0].code}` : 'VD: WELCOME10'"
                class="flex-1 text-base uppercase sm:text-sm"
                @update:model-value="clearPromoPreview"
              />
              <UiButton
                type="button"
                variant="outline"
                :disabled="previewLoading || !promoCode.trim()"
                @click="handlePreviewPromo"
              >
                <Loader2 v-if="previewLoading" class="h-4 w-4 animate-spin" aria-hidden="true" />
                <Sparkles v-else class="h-4 w-4" aria-hidden="true" />
                <span>Áp thử</span>
              </UiButton>
            </div>
            <div v-if="cashierQuickPromos.length > 0" class="flex flex-wrap gap-1.5 pt-1">
              <button
                v-for="promo in cashierQuickPromos"
                :key="promo.id"
                type="button"
                class="cursor-pointer rounded-full border px-2.5 py-1 text-xs font-medium transition-colors"
                :class="
                  promoCode.trim().toUpperCase() === promo.code
                    ? 'border-emerald-500 bg-emerald-50 text-emerald-800'
                    : 'border-slate-200 bg-slate-50 text-slate-700 hover:bg-slate-100'
                "
                @click="selectActivePromo(promo.code)"
              >
                {{ promo.code }}
                ({{ promo.discountType === 'Percent' ? `-${promo.discountValue}%` : `-${formatVnd(promo.discountValue)}` }})
              </button>
            </div>
            <UiAlert v-if="previewError" variant="destructive">{{ previewError }}</UiAlert>
          </div>

          <!-- Summary -->
          <div class="space-y-2 rounded-xl border border-slate-200 bg-slate-50 p-4 text-sm">
            <div class="flex justify-between text-slate-600">
              <span>Giá niêm yết</span>
              <span>{{ formatVnd(originalAmountVnd) }}</span>
            </div>
            <div v-if="previewResult" class="flex justify-between text-emerald-700">
              <span>Giảm giá ({{ previewResult.code }})</span>
              <span>-{{ formatVnd(previewResult.discountAmountVnd) }}</span>
            </div>
            <div
              class="flex items-baseline justify-between border-t border-slate-200 pt-2.5 text-base font-bold text-slate-900"
            >
              <span>Thực thu tiền mặt</span>
              <span class="text-lg text-emerald-700">{{ formatVnd(finalDisplayAmountVnd) }}</span>
            </div>
          </div>

          <UiAlert v-if="submitError" variant="destructive">{{ submitError }}</UiAlert>

          <UiButton
            type="button"
            class="w-full"
            size="lg"
            :disabled="!canSubmit"
            @click="handleSubmitReceipt"
          >
            <Loader2 v-if="submitting" class="h-4 w-4 animate-spin" aria-hidden="true" />
            <Banknote v-else class="h-4 w-4" aria-hidden="true" />
            <span>Xác nhận thu tiền mặt &amp; Kích hoạt gói</span>
          </UiButton>
        </div>
      </UiCard>
    </div>

    <!-- Confirmation Summary -->
    <UiCard v-if="receiptResult" class="border-emerald-300 bg-emerald-50/40">
      <template #header>
        <div class="flex items-center gap-2 text-emerald-800">
          <CheckCircle2 class="h-5 w-5" aria-hidden="true" />
          <h3 class="text-base font-bold">Đã lập phiếu thu thành công</h3>
        </div>
      </template>

      <div class="grid gap-4 text-sm sm:grid-cols-2 lg:grid-cols-4">
        <div class="rounded-lg bg-white p-3 ring-1 ring-emerald-200">
          <p class="text-xs text-slate-500">Mã phiếu thu</p>
          <p class="mt-0.5 font-mono font-semibold text-slate-900">
            {{ receiptResult.invoice.vnpTxnRef }}
          </p>
        </div>
        <div class="rounded-lg bg-white p-3 ring-1 ring-emerald-200">
          <p class="text-xs text-slate-500">Gói đã kích hoạt</p>
          <p class="mt-0.5 font-semibold text-slate-900">
            {{ receiptResult.subscription.planName ?? receiptResult.invoice.planKind }}
          </p>
        </div>
        <div class="rounded-lg bg-white p-3 ring-1 ring-emerald-200">
          <p class="text-xs text-slate-500">Thực thu</p>
          <p class="mt-0.5 text-base font-bold text-emerald-700">
            {{ formatVnd(receiptResult.invoice.finalAmountVnd) }}
          </p>
        </div>
        <div class="rounded-lg bg-white p-3 ring-1 ring-emerald-200">
          <p class="text-xs text-slate-500">Hạn sử dụng</p>
          <p class="mt-0.5 font-semibold text-slate-900">
            {{ formatDateTimeVi(receiptResult.subscription.endAt) }}
          </p>
        </div>
      </div>

      <p
        v-if="receiptResult.invoice.planKind === 'Pt'"
        class="mt-3 text-xs text-emerald-800"
      >
        PT phụ trách &amp; bán gói:
        <strong>{{ receiptResult.subscription.assignedPtName ?? '—' }}</strong> · Tỷ lệ hoa hồng
        lưu chụp: <strong>{{ receiptResult.subscription.commissionRateSnapshot }}%</strong> · Hoa
        hồng dự kiến trên thực thu:
        <strong>{{ formatVnd(receiptResult.commissionAmountVnd) }}</strong>.
      </p>
    </UiCard>
  </div>
</template>
