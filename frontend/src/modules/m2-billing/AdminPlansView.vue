<script setup lang="ts">
import {
  Ban,
  CreditCard,
  Dumbbell,
  Edit3,
  Loader2,
  Plus,
  Tag,
  X,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import UiInput from '@/components/ui/UiInput.vue'
import { formatDateTimeVi, formatVnd } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  DISCOUNT_TYPES,
  DISCOUNT_TYPE_LABELS,
  MAX_PT_COMMISSION_PERCENT,
  createMembershipPlanApi,
  createPromotionApi,
  createPtPackageApi,
  discontinueMembershipPlanApi,
  discontinuePtPackageApi,
  listMembershipPlansApi,
  listPromotionsApi,
  listPtPackagesApi,
  updateMembershipPlanApi,
  updatePromotionApi,
  updatePtPackageApi,
  type DiscountType,
  type MembershipPlanDto,
  type PromotionDto,
  type PtPackageDto,
} from '@/services/billingApi'

type ActiveTab = 'plans' | 'pt-packages' | 'promotions'

const activeTab = ref<ActiveTab>('plans')
const loading = ref(false)
const errorMessage = ref('')
const successMessage = ref('')

const plans = ref<MembershipPlanDto[]>([])
const ptPackages = ref<PtPackageDto[]>([])
const promotions = ref<PromotionDto[]>([])
const actionItemId = ref<string | null>(null)

// Membership Plan Modal
const planModalOpen = ref(false)
const editingPlan = ref<MembershipPlanDto | null>(null)
const planSubmitting = ref(false)
const planModalError = ref('')
const planForm = ref({
  name: '',
  description: '',
  durationDays: '30',
  durationMonths: '1',
  priceVnd: '500000',
})

// PT Package Modal
const ptModalOpen = ref(false)
const editingPtPackage = ref<PtPackageDto | null>(null)
const ptSubmitting = ref(false)
const ptModalError = ref('')
const ptForm = ref({
  name: '',
  description: '',
  totalSessions: '12',
  validityDays: '60',
  priceVnd: '4800000',
  commissionPercentOverride: '',
})

// Promotion Modal
const promoModalOpen = ref(false)
const editingPromo = ref<PromotionDto | null>(null)
const promoSubmitting = ref(false)
const promoModalError = ref('')
const promoForm = ref({
  code: '',
  name: '',
  discountType: 'Percent' as DiscountType,
  discountValue: '10',
  maxUses: '',
  validFrom: '',
  validTo: '',
  isActive: true,
})

const totalLabel = computed(() => {
  if (activeTab.value === 'plans') {
    return `Tổng cộng: ${plans.value.length} gói hội viên`
  }
  if (activeTab.value === 'pt-packages') {
    return `Tổng cộng: ${ptPackages.value.length} gói PT`
  }
  return `Tổng cộng: ${promotions.value.length} mã khuyến mãi`
})

function toLocalDateTimeInput(isoOrDate: string | Date): string {
  const date = isoOrDate instanceof Date ? isoOrDate : new Date(isoOrDate)
  if (Number.isNaN(date.getTime())) {
    return ''
  }
  const formatter = new Intl.DateTimeFormat('sv-SE', {
    timeZone: 'Asia/Ho_Chi_Minh',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    hourCycle: 'h23',
  })
  return formatter.format(date).replace(' ', 'T')
}

function localVietnamInputToIso(value: string): string {
  if (!value) {
    return ''
  }
  return `${value}:00+07:00`
}

function formatDiscountSummary(promo: PromotionDto): string {
  if (promo.discountType === 'Percent') {
    return `${promo.discountValue}%`
  }
  return formatVnd(promo.discountValue)
}

function promoStatusLabel(promo: PromotionDto): string {
  if (!promo.isActive) return 'Tạm ngưng'
  const now = Date.now()
  if (now > new Date(promo.validTo).getTime()) return 'Đã hết hạn'
  if (now < new Date(promo.validFrom).getTime()) return 'Sắp diễn ra'
  return 'Đang áp dụng'
}

function promoStatusVariant(
  promo: PromotionDto,
): 'success' | 'warning' | 'destructive' | 'secondary' {
  if (!promo.isActive) return 'secondary'
  const now = Date.now()
  if (now > new Date(promo.validTo).getTime()) return 'destructive'
  if (now < new Date(promo.validFrom).getTime()) return 'warning'
  return 'success'
}

async function loadPlans(): Promise<void> {
  loading.value = true
  errorMessage.value = ''
  try {
    plans.value = await listMembershipPlansApi(true)
  } catch (err) {
    errorMessage.value =
      err instanceof ApiError ? err.message : 'Không thể tải danh sách gói hội viên.'
  } finally {
    loading.value = false
  }
}

async function loadPtPackages(): Promise<void> {
  loading.value = true
  errorMessage.value = ''
  try {
    ptPackages.value = await listPtPackagesApi(true)
  } catch (err) {
    errorMessage.value = err instanceof ApiError ? err.message : 'Không thể tải danh sách gói PT.'
  } finally {
    loading.value = false
  }
}

async function loadPromotions(): Promise<void> {
  loading.value = true
  errorMessage.value = ''
  try {
    promotions.value = await listPromotionsApi()
  } catch (err) {
    errorMessage.value =
      err instanceof ApiError ? err.message : 'Không thể tải danh sách mã khuyến mãi.'
  } finally {
    loading.value = false
  }
}

async function loadActiveTab(): Promise<void> {
  if (activeTab.value === 'plans') {
    await loadPlans()
  } else if (activeTab.value === 'pt-packages') {
    await loadPtPackages()
  } else {
    await loadPromotions()
  }
}

function switchTab(tab: ActiveTab): void {
  if (activeTab.value === tab) {
    return
  }
  activeTab.value = tab
  errorMessage.value = ''
  successMessage.value = ''
  void loadActiveTab()
}

// Membership Plan CRUD
function openCreatePlanModal(): void {
  editingPlan.value = null
  planModalError.value = ''
  planForm.value = {
    name: '',
    description: '',
    durationDays: '30',
    durationMonths: '1',
    priceVnd: '500000',
  }
  planModalOpen.value = true
}

function openEditPlanModal(plan: MembershipPlanDto): void {
  editingPlan.value = plan
  planModalError.value = ''
  planForm.value = {
    name: plan.name,
    description: plan.description ?? '',
    durationDays: String(plan.durationDays),
    durationMonths: String(plan.durationMonths),
    priceVnd: String(plan.priceVnd),
  }
  planModalOpen.value = true
}

async function submitPlanForm(): Promise<void> {
  planModalError.value = ''
  const name = planForm.value.name.trim()
  const durationDays = Number(planForm.value.durationDays)
  const durationMonths = Number(planForm.value.durationMonths)
  const priceVnd = Number(planForm.value.priceVnd)

  if (!name) {
    planModalError.value = 'Vui lòng nhập tên gói hội viên.'
    return
  }
  if (!Number.isInteger(durationDays) || durationDays <= 0) {
    planModalError.value = 'Số ngày hiệu lực phải là số nguyên lớn hơn 0.'
    return
  }
  if (!Number.isInteger(durationMonths) || durationMonths < 0) {
    planModalError.value = 'Số tháng gói phải là số nguyên không âm.'
    return
  }
  if (!Number.isFinite(priceVnd) || priceVnd < 0) {
    planModalError.value = 'Giá bán không được nhỏ hơn 0 VNĐ.'
    return
  }

  planSubmitting.value = true
  try {
    if (editingPlan.value) {
      await updateMembershipPlanApi(editingPlan.value.id, {
        name,
        description: planForm.value.description.trim(),
        durationDays,
        durationMonths,
        priceVnd,
      })
      successMessage.value = `Đã cập nhật gói hội viên "${name}".`
    } else {
      await createMembershipPlanApi({
        name,
        description: planForm.value.description.trim() || null,
        durationDays,
        durationMonths,
        priceVnd,
      })
      successMessage.value = `Đã tạo gói hội viên "${name}".`
    }
    planModalOpen.value = false
    await loadPlans()
  } catch (err) {
    planModalError.value =
      err instanceof ApiError ? err.message : 'Không thể lưu gói hội viên.'
  } finally {
    planSubmitting.value = false
  }
}

async function handleDiscontinuePlan(plan: MembershipPlanDto): Promise<void> {
  if (plan.isDiscontinued) {
    return
  }
  actionItemId.value = plan.id
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await discontinueMembershipPlanApi(plan.id)
    successMessage.value = `Đã ngừng bán gói "${plan.name}". Các hội viên đang sở hữu gói này vẫn tiếp tục sử dụng bình thường.`
    await loadPlans()
  } catch (err) {
    errorMessage.value =
      err instanceof ApiError ? err.message : 'Không thể ngừng bán gói hội viên.'
  } finally {
    actionItemId.value = null
  }
}

// PT Package CRUD
function openCreatePtModal(): void {
  editingPtPackage.value = null
  ptModalError.value = ''
  ptForm.value = {
    name: '',
    description: '',
    totalSessions: '12',
    validityDays: '60',
    priceVnd: '4800000',
    commissionPercentOverride: '',
  }
  ptModalOpen.value = true
}

function openEditPtModal(pkg: PtPackageDto): void {
  editingPtPackage.value = pkg
  ptModalError.value = ''
  ptForm.value = {
    name: pkg.name,
    description: pkg.description ?? '',
    totalSessions: String(pkg.totalSessions),
    validityDays: String(pkg.validityDays),
    priceVnd: String(pkg.priceVnd),
    commissionPercentOverride:
      pkg.commissionPercentOverride !== null ? String(pkg.commissionPercentOverride) : '',
  }
  ptModalOpen.value = true
}

async function submitPtForm(): Promise<void> {
  ptModalError.value = ''
  const name = ptForm.value.name.trim()
  const totalSessions = Number(ptForm.value.totalSessions)
  const validityDays = Number(ptForm.value.validityDays)
  const priceVnd = Number(ptForm.value.priceVnd)
  const rawOverride = ptForm.value.commissionPercentOverride.trim()
  const commissionPercentOverride = rawOverride === '' ? null : Number(rawOverride)

  if (!name) {
    ptModalError.value = 'Vui lòng nhập tên gói PT.'
    return
  }
  if (!Number.isInteger(totalSessions) || totalSessions <= 0) {
    ptModalError.value = 'Số buổi tập phải là số nguyên lớn hơn 0.'
    return
  }
  if (!Number.isInteger(validityDays) || validityDays <= 0) {
    ptModalError.value = 'Thời hạn sử dụng phải là số nguyên lớn hơn 0 ngày.'
    return
  }
  if (!Number.isFinite(priceVnd) || priceVnd < 0) {
    ptModalError.value = 'Giá bán không được nhỏ hơn 0 VNĐ.'
    return
  }
  if (
    commissionPercentOverride !== null &&
    (!Number.isFinite(commissionPercentOverride) ||
      commissionPercentOverride < 0 ||
      commissionPercentOverride > MAX_PT_COMMISSION_PERCENT)
  ) {
    ptModalError.value = `Hoa hồng ghi đè phải nằm trong khoảng 0% đến ${MAX_PT_COMMISSION_PERCENT}%.`
    return
  }

  ptSubmitting.value = true
  try {
    if (editingPtPackage.value) {
      await updatePtPackageApi(editingPtPackage.value.id, {
        name,
        description: ptForm.value.description.trim(),
        totalSessions,
        validityDays,
        priceVnd,
        commissionPercentOverride,
        clearCommissionOverride: commissionPercentOverride === null,
      })
      successMessage.value = `Đã cập nhật gói PT "${name}".`
    } else {
      await createPtPackageApi({
        name,
        description: ptForm.value.description.trim() || null,
        totalSessions,
        validityDays,
        priceVnd,
        commissionPercentOverride,
      })
      successMessage.value = `Đã tạo gói PT "${name}".`
    }
    ptModalOpen.value = false
    await loadPtPackages()
  } catch (err) {
    ptModalError.value = err instanceof ApiError ? err.message : 'Không thể lưu gói PT.'
  } finally {
    ptSubmitting.value = false
  }
}

async function handleDiscontinuePtPackage(pkg: PtPackageDto): Promise<void> {
  if (pkg.isDiscontinued) {
    return
  }
  actionItemId.value = pkg.id
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await discontinuePtPackageApi(pkg.id)
    successMessage.value = `Đã ngừng bán gói PT "${pkg.name}". Các gói đã bán vẫn còn nguyên hiệu lực.`
    await loadPtPackages()
  } catch (err) {
    errorMessage.value = err instanceof ApiError ? err.message : 'Không thể ngừng bán gói PT.'
  } finally {
    actionItemId.value = null
  }
}

// Promotion CRUD
function openCreatePromoModal(): void {
  editingPromo.value = null
  promoModalError.value = ''
  const now = new Date()
  const nextMonth = new Date(now.getTime() + 30 * 24 * 60 * 60 * 1000)
  promoForm.value = {
    code: '',
    name: '',
    discountType: 'Percent',
    discountValue: '10',
    maxUses: '',
    validFrom: toLocalDateTimeInput(now),
    validTo: toLocalDateTimeInput(nextMonth),
    isActive: true,
  }
  promoModalOpen.value = true
}

function openEditPromoModal(promo: PromotionDto): void {
  editingPromo.value = promo
  promoModalError.value = ''
  promoForm.value = {
    code: promo.code,
    name: promo.name,
    discountType: promo.discountType === 'FixedAmount' ? 'FixedAmount' : 'Percent',
    discountValue: String(promo.discountValue),
    maxUses: promo.maxUses != null ? String(promo.maxUses) : '',
    validFrom: toLocalDateTimeInput(promo.validFrom),
    validTo: toLocalDateTimeInput(promo.validTo),
    isActive: promo.isActive,
  }
  promoModalOpen.value = true
}

async function submitPromoForm(): Promise<void> {
  promoModalError.value = ''
  const code = promoForm.value.code.trim().toUpperCase()
  const name = promoForm.value.name.trim()
  const discountValue = Number(promoForm.value.discountValue)

  if (!code) {
    promoModalError.value = 'Vui lòng nhập mã khuyến mãi.'
    return
  }
  if (!name) {
    promoModalError.value = 'Vui lòng nhập tên chương trình khuyến mãi.'
    return
  }
  if (!Number.isFinite(discountValue) || discountValue <= 0) {
    promoModalError.value = 'Giá trị giảm giá phải lớn hơn 0.'
    return
  }
  if (promoForm.value.discountType === 'Percent' && discountValue > 100) {
    promoModalError.value = 'Phần trăm giảm giá không được vượt quá 100%.'
    return
  }
  if (!promoForm.value.validFrom || !promoForm.value.validTo) {
    promoModalError.value = 'Vui lòng chọn thời gian bắt đầu và kết thúc khuyến mãi.'
    return
  }

  const validFromIso = localVietnamInputToIso(promoForm.value.validFrom)
  const validToIso = localVietnamInputToIso(promoForm.value.validTo)
  if (new Date(validToIso).getTime() <= new Date(validFromIso).getTime()) {
    promoModalError.value = 'Thời điểm kết thúc phải lớn hơn thời điểm bắt đầu.'
    return
  }

  const rawMaxUses = String(promoForm.value.maxUses ?? '').trim()
  let parsedMaxUses: number | null = null
  if (rawMaxUses !== '') {
    const numMax = Number(rawMaxUses)
    if (!Number.isInteger(numMax) || numMax < 1) {
      promoModalError.value = 'Giới hạn tổng lượt áp mã phải là số nguyên dương (hoặc để trống).'
      return
    }
    parsedMaxUses = numMax
  }

  promoSubmitting.value = true
  try {
    if (editingPromo.value) {
      const updated = await updatePromotionApi(editingPromo.value.id, {
        code,
        name,
        discountType: promoForm.value.discountType,
        discountValue,
        maxUses: parsedMaxUses,
        clearMaxUses: parsedMaxUses === null,
        validFrom: validFromIso,
        validTo: validToIso,
        isActive: promoForm.value.isActive,
      })
      successMessage.value = `Đã cập nhật vé giảm giá "${code}" (${updated.issuedVoucherCount ?? 0} hội viên đang sở hữu vé).`
    } else {
      const created = await createPromotionApi({
        code,
        name,
        discountType: promoForm.value.discountType,
        discountValue,
        maxUses: parsedMaxUses,
        validFrom: validFromIso,
        validTo: validToIso,
        isActive: promoForm.value.isActive,
      })
      successMessage.value = `Đã tạo vé giảm giá "${code}" và gửi đến ${created.issuedVoucherCount ?? 0} tài khoản hội viên.`
    }
    promoModalOpen.value = false
    await loadPromotions()
  } catch (err) {
    promoModalError.value =
      err instanceof ApiError ? err.message : 'Không thể lưu mã khuyến mãi.'
  } finally {
    promoSubmitting.value = false
  }
}

function handleCreateClick(): void {
  if (activeTab.value === 'plans') {
    openCreatePlanModal()
  } else if (activeTab.value === 'pt-packages') {
    openCreatePtModal()
  } else {
    openCreatePromoModal()
  }
}

const createButtonLabel = computed(() => {
  if (activeTab.value === 'plans') return 'Thêm gói hội viên'
  if (activeTab.value === 'pt-packages') return 'Thêm gói PT'
  return 'Thêm mã khuyến mãi'
})

onMounted(() => {
  void loadPlans()
})
</script>

<template>
  <div class="space-y-5">
    <!-- Header -->
    <div class="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
      <div>
        <h2 class="text-xl font-bold tracking-tight text-slate-900">
          Quản lý gói tập &amp; khuyến mãi
        </h2>
        <p class="text-sm text-slate-600">
          Cấu hình gói hội viên, gói PT và mã khuyến mãi. Ngừng bán không ảnh hưởng gói đã mua.
        </p>
      </div>
      <UiButton @click="handleCreateClick">
        <Plus class="h-4 w-4" aria-hidden="true" />
        <span>{{ createButtonLabel }}</span>
      </UiButton>
    </div>

    <!-- Tabs -->
    <div class="flex flex-wrap gap-2 border-b border-slate-200 pb-3" role="tablist">
      <button
        type="button"
        role="tab"
        :aria-selected="activeTab === 'plans'"
        :class="[
          'inline-flex min-h-10 cursor-pointer items-center gap-2 rounded-xl px-4 text-sm font-medium transition-colors',
          activeTab === 'plans'
            ? 'bg-emerald-600 text-white shadow-xs'
            : 'bg-white text-slate-700 ring-1 ring-slate-200 hover:bg-slate-50',
        ]"
        @click="switchTab('plans')"
      >
        <CreditCard class="h-4 w-4" aria-hidden="true" />
        <span>Gói hội viên</span>
      </button>
      <button
        type="button"
        role="tab"
        :aria-selected="activeTab === 'pt-packages'"
        :class="[
          'inline-flex min-h-10 cursor-pointer items-center gap-2 rounded-xl px-4 text-sm font-medium transition-colors',
          activeTab === 'pt-packages'
            ? 'bg-emerald-600 text-white shadow-xs'
            : 'bg-white text-slate-700 ring-1 ring-slate-200 hover:bg-slate-50',
        ]"
        @click="switchTab('pt-packages')"
      >
        <Dumbbell class="h-4 w-4" aria-hidden="true" />
        <span>Gói PT</span>
      </button>
      <button
        type="button"
        role="tab"
        :aria-selected="activeTab === 'promotions'"
        :class="[
          'inline-flex min-h-10 cursor-pointer items-center gap-2 rounded-xl px-4 text-sm font-medium transition-colors',
          activeTab === 'promotions'
            ? 'bg-emerald-600 text-white shadow-xs'
            : 'bg-white text-slate-700 ring-1 ring-slate-200 hover:bg-slate-50',
        ]"
        @click="switchTab('promotions')"
      >
        <Tag class="h-4 w-4" aria-hidden="true" />
        <span>Mã khuyến mãi</span>
      </button>
    </div>

    <UiAlert v-if="successMessage" variant="success">{{ successMessage }}</UiAlert>
    <UiAlert v-if="errorMessage" variant="destructive">{{ errorMessage }}</UiAlert>

    <UiCard>
      <template #header>
        <div class="flex items-center justify-between gap-2">
          <p class="text-sm font-medium text-slate-700">{{ totalLabel }}</p>
        </div>
      </template>

      <div v-if="loading" class="flex items-center justify-center gap-2 py-12 text-sm text-slate-500">
        <Loader2 class="h-5 w-5 animate-spin text-emerald-600" aria-hidden="true" />
        <span>Đang tải dữ liệu...</span>
      </div>

      <!-- Tab: Membership Plans -->
      <div v-else-if="activeTab === 'plans'">
        <p v-if="plans.length === 0" class="py-10 text-center text-sm text-slate-500">
          Chưa có gói hội viên nào. Hãy nhấn &ldquo;Thêm gói hội viên&rdquo; để khởi tạo.
        </p>
        <div v-else class="overflow-x-auto">
          <table class="w-full text-left text-sm">
            <thead
              class="border-b border-slate-200 bg-slate-50 text-xs font-semibold uppercase tracking-wide text-slate-500"
            >
              <tr>
                <th class="px-4 py-3">Tên gói</th>
                <th class="px-4 py-3">Thời hạn</th>
                <th class="px-4 py-3">Giá bán</th>
                <th class="px-4 py-3">Trạng thái</th>
                <th class="px-4 py-3 text-right">Thao tác</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-slate-100">
              <tr v-for="plan in plans" :key="plan.id">
                <td class="px-4 py-3">
                  <p class="font-semibold text-slate-900">{{ plan.name }}</p>
                  <p v-if="plan.description" class="mt-0.5 text-xs text-slate-500">
                    {{ plan.description }}
                  </p>
                </td>
                <td class="px-4 py-3 whitespace-nowrap text-slate-700">
                  {{ plan.durationDays }} ngày
                  <span v-if="plan.durationMonths > 0" class="text-xs text-slate-500">
                    ({{ plan.durationMonths }} tháng)
                  </span>
                </td>
                <td class="px-4 py-3 whitespace-nowrap font-semibold text-emerald-700">
                  {{ formatVnd(plan.priceVnd) }}
                </td>
                <td class="px-4 py-3 whitespace-nowrap">
                  <UiBadge :variant="plan.isDiscontinued ? 'secondary' : 'success'">
                    {{ plan.isDiscontinued ? 'Ngừng bán' : 'Đang bán' }}
                  </UiBadge>
                  <p v-if="plan.discontinuedAt" class="mt-1 text-[11px] text-slate-400">
                    {{ formatDateTimeVi(plan.discontinuedAt) }}
                  </p>
                </td>
                <td class="px-4 py-3 text-right whitespace-nowrap">
                  <div class="inline-flex items-center gap-2">
                    <UiButton variant="outline" size="sm" @click="openEditPlanModal(plan)">
                      <Edit3 class="h-3.5 w-3.5" aria-hidden="true" />
                      <span>Sửa</span>
                    </UiButton>
                    <UiButton
                      v-if="!plan.isDiscontinued"
                      variant="destructive"
                      size="sm"
                      :disabled="actionItemId === plan.id"
                      @click="handleDiscontinuePlan(plan)"
                    >
                      <Loader2
                        v-if="actionItemId === plan.id"
                        class="h-3.5 w-3.5 animate-spin"
                        aria-hidden="true"
                      />
                      <Ban v-else class="h-3.5 w-3.5" aria-hidden="true" />
                      <span>Ngừng bán</span>
                    </UiButton>
                  </div>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <!-- Tab: PT Packages -->
      <div v-else-if="activeTab === 'pt-packages'">
        <p v-if="ptPackages.length === 0" class="py-10 text-center text-sm text-slate-500">
          Chưa có gói PT nào. Hãy nhấn &ldquo;Thêm gói PT&rdquo; để khởi tạo.
        </p>
        <div v-else class="overflow-x-auto">
          <table class="w-full text-left text-sm">
            <thead
              class="border-b border-slate-200 bg-slate-50 text-xs font-semibold uppercase tracking-wide text-slate-500"
            >
              <tr>
                <th class="px-4 py-3">Tên gói PT</th>
                <th class="px-4 py-3">Số buổi / Hạn dùng</th>
                <th class="px-4 py-3">Giá bán</th>
                <th class="px-4 py-3">Hoa hồng ghi đè</th>
                <th class="px-4 py-3">Trạng thái</th>
                <th class="px-4 py-3 text-right">Thao tác</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-slate-100">
              <tr v-for="pkg in ptPackages" :key="pkg.id">
                <td class="px-4 py-3">
                  <p class="font-semibold text-slate-900">{{ pkg.name }}</p>
                  <p v-if="pkg.description" class="mt-0.5 text-xs text-slate-500">
                    {{ pkg.description }}
                  </p>
                </td>
                <td class="px-4 py-3 whitespace-nowrap text-slate-700">
                  {{ pkg.totalSessions }} buổi · {{ pkg.validityDays }} ngày
                </td>
                <td class="px-4 py-3 whitespace-nowrap font-semibold text-emerald-700">
                  {{ formatVnd(pkg.priceVnd) }}
                </td>
                <td class="px-4 py-3 whitespace-nowrap text-slate-700">
                  {{
                    pkg.commissionPercentOverride !== null
                      ? `${pkg.commissionPercentOverride}%`
                      : 'Theo hạng PT'
                  }}
                </td>
                <td class="px-4 py-3 whitespace-nowrap">
                  <UiBadge :variant="pkg.isDiscontinued ? 'secondary' : 'success'">
                    {{ pkg.isDiscontinued ? 'Ngừng bán' : 'Đang bán' }}
                  </UiBadge>
                  <p v-if="pkg.discontinuedAt" class="mt-1 text-[11px] text-slate-400">
                    {{ formatDateTimeVi(pkg.discontinuedAt) }}
                  </p>
                </td>
                <td class="px-4 py-3 text-right whitespace-nowrap">
                  <div class="inline-flex items-center gap-2">
                    <UiButton variant="outline" size="sm" @click="openEditPtModal(pkg)">
                      <Edit3 class="h-3.5 w-3.5" aria-hidden="true" />
                      <span>Sửa</span>
                    </UiButton>
                    <UiButton
                      v-if="!pkg.isDiscontinued"
                      variant="destructive"
                      size="sm"
                      :disabled="actionItemId === pkg.id"
                      @click="handleDiscontinuePtPackage(pkg)"
                    >
                      <Loader2
                        v-if="actionItemId === pkg.id"
                        class="h-3.5 w-3.5 animate-spin"
                        aria-hidden="true"
                      />
                      <Ban v-else class="h-3.5 w-3.5" aria-hidden="true" />
                      <span>Ngừng bán</span>
                    </UiButton>
                  </div>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <!-- Tab: Promotions -->
      <div v-else>
        <p v-if="promotions.length === 0" class="py-10 text-center text-sm text-slate-500">
          Chưa có mã khuyến mãi nào. Hãy nhấn &ldquo;Thêm mã khuyến mãi&rdquo; để khởi tạo.
        </p>
        <div v-else class="overflow-x-auto">
          <table class="w-full text-left text-sm">
            <thead
              class="border-b border-slate-200 bg-slate-50 text-xs font-semibold uppercase tracking-wide text-slate-500"
            >
              <tr>
                <th class="px-4 py-3">Mã / Tên</th>
                <th class="px-4 py-3">Mức giảm</th>
                <th class="px-4 py-3">Phát hành / Đã dùng</th>
                <th class="px-4 py-3">Hiệu lực (VN)</th>
                <th class="px-4 py-3">Trạng thái</th>
                <th class="px-4 py-3 text-right">Thao tác</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-slate-100">
              <tr v-for="promo in promotions" :key="promo.id">
                <td class="px-4 py-3">
                  <p class="font-mono font-bold text-slate-900">{{ promo.code }}</p>
                  <p class="mt-0.5 text-xs text-slate-500">{{ promo.name }}</p>
                </td>
                <td class="px-4 py-3 whitespace-nowrap font-semibold text-emerald-700">
                  {{ formatDiscountSummary(promo) }}
                </td>
                <td class="px-4 py-3 whitespace-nowrap text-slate-700">
                  <div>{{ promo.issuedVoucherCount ?? 0 }} vé đã gửi</div>
                  <div class="text-xs text-slate-500">Đã dùng: {{ promo.usedCount }}</div>
                </td>
                <td class="px-4 py-3 whitespace-nowrap text-xs text-slate-600">
                  <div>{{ formatDateTimeVi(promo.validFrom) }}</div>
                  <div class="text-slate-400">đến {{ formatDateTimeVi(promo.validTo) }}</div>
                </td>
                <td class="px-4 py-3 whitespace-nowrap">
                  <UiBadge :variant="promoStatusVariant(promo)">
                    {{ promoStatusLabel(promo) }}
                  </UiBadge>
                </td>
                <td class="px-4 py-3 text-right whitespace-nowrap">
                  <UiButton variant="outline" size="sm" @click="openEditPromoModal(promo)">
                    <Edit3 class="h-3.5 w-3.5" aria-hidden="true" />
                    <span>Sửa</span>
                  </UiButton>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </UiCard>

    <!-- Membership Plan Modal -->
    <div
      v-if="planModalOpen"
      class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/60 p-4"
      role="dialog"
      aria-modal="true"
    >
      <div class="w-full max-w-lg rounded-2xl bg-white p-6 shadow-xl">
        <div class="flex items-center justify-between border-b border-slate-100 pb-3">
          <h3 class="text-lg font-bold text-slate-900">
            {{ editingPlan ? 'Chỉnh sửa gói hội viên' : 'Thêm gói hội viên mới' }}
          </h3>
          <button
            type="button"
            class="flex h-9 w-9 cursor-pointer items-center justify-center rounded-lg text-slate-500 hover:bg-slate-100"
            aria-label="Đóng"
            @click="planModalOpen = false"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <form class="mt-4 space-y-4" novalidate @submit.prevent="submitPlanForm">
          <UiAlert v-if="planModalError" variant="destructive">{{ planModalError }}</UiAlert>

          <div class="space-y-1.5">
            <label class="block text-sm font-medium text-slate-800" for="plan-name">Tên gói</label>
            <UiInput id="plan-name" v-model="planForm.name" placeholder="VD: Gói 3 tháng toàn thời gian" />
          </div>

          <div class="grid gap-4 sm:grid-cols-3">
            <div class="space-y-1.5">
              <label class="block text-sm font-medium text-slate-800" for="plan-days">Số ngày</label>
              <UiInput id="plan-days" v-model="planForm.durationDays" type="number" min="1" />
            </div>
            <div class="space-y-1.5">
              <label class="block text-sm font-medium text-slate-800" for="plan-months">Số tháng</label>
              <UiInput id="plan-months" v-model="planForm.durationMonths" type="number" min="0" />
            </div>
            <div class="space-y-1.5">
              <label class="block text-sm font-medium text-slate-800" for="plan-price">Giá (VNĐ)</label>
              <UiInput id="plan-price" v-model="planForm.priceVnd" type="number" min="0" step="1000" />
            </div>
          </div>

          <div class="space-y-1.5">
            <label class="block text-sm font-medium text-slate-800" for="plan-desc">Mô tả</label>
            <textarea
              id="plan-desc"
              v-model="planForm.description"
              rows="2"
              maxlength="1000"
              class="flex w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm text-slate-900 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
            />
          </div>

          <div class="flex justify-end gap-2 pt-2">
            <UiButton variant="outline" @click="planModalOpen = false">Hủy</UiButton>
            <UiButton type="submit" :disabled="planSubmitting">
              <Loader2 v-if="planSubmitting" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <span>{{ editingPlan ? 'Lưu thay đổi' : 'Tạo gói' }}</span>
            </UiButton>
          </div>
        </form>
      </div>
    </div>

    <!-- PT Package Modal -->
    <div
      v-if="ptModalOpen"
      class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/60 p-4"
      role="dialog"
      aria-modal="true"
    >
      <div class="w-full max-w-lg rounded-2xl bg-white p-6 shadow-xl">
        <div class="flex items-center justify-between border-b border-slate-100 pb-3">
          <h3 class="text-lg font-bold text-slate-900">
            {{ editingPtPackage ? 'Chỉnh sửa gói PT' : 'Thêm gói PT mới' }}
          </h3>
          <button
            type="button"
            class="flex h-9 w-9 cursor-pointer items-center justify-center rounded-lg text-slate-500 hover:bg-slate-100"
            aria-label="Đóng"
            @click="ptModalOpen = false"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <form class="mt-4 space-y-4" novalidate @submit.prevent="submitPtForm">
          <UiAlert v-if="ptModalError" variant="destructive">{{ ptModalError }}</UiAlert>

          <div class="space-y-1.5">
            <label class="block text-sm font-medium text-slate-800" for="pt-name">Tên gói PT</label>
            <UiInput id="pt-name" v-model="ptForm.name" placeholder="VD: Gói PT 12 buổi" />
          </div>

          <div class="grid gap-4 sm:grid-cols-2">
            <div class="space-y-1.5">
              <label class="block text-sm font-medium text-slate-800" for="pt-sessions">Số buổi</label>
              <UiInput id="pt-sessions" v-model="ptForm.totalSessions" type="number" min="1" />
            </div>
            <div class="space-y-1.5">
              <label class="block text-sm font-medium text-slate-800" for="pt-validity">Hạn sử dụng (ngày)</label>
              <UiInput id="pt-validity" v-model="ptForm.validityDays" type="number" min="1" />
            </div>
            <div class="space-y-1.5">
              <label class="block text-sm font-medium text-slate-800" for="pt-price">Giá bán (VNĐ)</label>
              <UiInput id="pt-price" v-model="ptForm.priceVnd" type="number" min="0" step="1000" />
            </div>
            <div class="space-y-1.5">
              <label class="block text-sm font-medium text-slate-800" for="pt-commission">
                Hoa hồng ghi đè (%)
              </label>
              <UiInput
                id="pt-commission"
                v-model="ptForm.commissionPercentOverride"
                type="number"
                min="0"
                :max="MAX_PT_COMMISSION_PERCENT"
                step="0.5"
                placeholder="Để trống = theo hạng PT"
              />
            </div>
          </div>

          <div class="space-y-1.5">
            <label class="block text-sm font-medium text-slate-800" for="pt-desc">Mô tả</label>
            <textarea
              id="pt-desc"
              v-model="ptForm.description"
              rows="2"
              maxlength="1000"
              class="flex w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm text-slate-900 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
            />
          </div>

          <div class="flex justify-end gap-2 pt-2">
            <UiButton variant="outline" @click="ptModalOpen = false">Hủy</UiButton>
            <UiButton type="submit" :disabled="ptSubmitting">
              <Loader2 v-if="ptSubmitting" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <span>{{ editingPtPackage ? 'Lưu thay đổi' : 'Tạo gói PT' }}</span>
            </UiButton>
          </div>
        </form>
      </div>
    </div>

    <!-- Promotion Modal -->
    <div
      v-if="promoModalOpen"
      class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/60 p-4"
      role="dialog"
      aria-modal="true"
    >
      <div class="w-full max-w-lg rounded-2xl bg-white p-6 shadow-xl">
        <div class="flex items-center justify-between border-b border-slate-100 pb-3">
          <h3 class="text-lg font-bold text-slate-900">
            {{ editingPromo ? 'Chỉnh sửa mã khuyến mãi' : 'Thêm mã khuyến mãi mới' }}
          </h3>
          <button
            type="button"
            class="flex h-9 w-9 cursor-pointer items-center justify-center rounded-lg text-slate-500 hover:bg-slate-100"
            aria-label="Đóng"
            @click="promoModalOpen = false"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <form class="mt-4 space-y-4" novalidate @submit.prevent="submitPromoForm">
          <UiAlert v-if="promoModalError" variant="destructive">{{ promoModalError }}</UiAlert>

          <div class="grid gap-4 sm:grid-cols-2">
            <div class="space-y-1.5">
              <label class="block text-sm font-medium text-slate-800" for="promo-code">Mã (IN HOA)</label>
              <UiInput id="promo-code" v-model="promoForm.code" placeholder="VD: CHAOHE2026" />
            </div>
            <div class="space-y-1.5">
              <label class="block text-sm font-medium text-slate-800" for="promo-name">Tên chương trình</label>
              <UiInput id="promo-name" v-model="promoForm.name" placeholder="VD: Ưu đãi hè 2026" />
            </div>
            <div class="space-y-1.5">
              <label class="block text-sm font-medium text-slate-800" for="promo-type">Loại giảm</label>
              <select
                id="promo-type"
                v-model="promoForm.discountType"
                class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm text-slate-900 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
              >
                <option v-for="t in DISCOUNT_TYPES" :key="t" :value="t">
                  {{ DISCOUNT_TYPE_LABELS[t] }}
                </option>
              </select>
            </div>
            <div class="space-y-1.5">
              <label class="block text-sm font-medium text-slate-800" for="promo-value">
                Giá trị giảm
              </label>
              <UiInput id="promo-value" v-model="promoForm.discountValue" type="number" min="1" />
            </div>
            <div class="space-y-1.5">
              <label class="block text-sm font-medium text-slate-800" for="promo-from">
                Bắt đầu (Giờ VN)
              </label>
              <UiInput id="promo-from" v-model="promoForm.validFrom" type="datetime-local" />
            </div>
            <div class="space-y-1.5">
              <label class="block text-sm font-medium text-slate-800" for="promo-to">
                Kết thúc (Giờ VN)
              </label>
              <UiInput id="promo-to" v-model="promoForm.validTo" type="datetime-local" />
            </div>
            <div class="space-y-1.5 sm:col-span-2">
              <label class="block text-sm font-medium text-slate-800" for="promo-max-uses">
                Giới hạn tổng lượt áp mã (tùy chọn)
              </label>
              <UiInput
                id="promo-max-uses"
                v-model="promoForm.maxUses"
                type="number"
                min="1"
                placeholder="Để trống = không giới hạn tổng số lượt áp mã"
              />
            </div>
            <div class="rounded-xl border border-emerald-200 bg-emerald-50 p-3 text-xs leading-relaxed text-emerald-900 sm:col-span-2">
              Mỗi vé giảm giá sau khi tạo sẽ tự động gửi đến <strong>từng tài khoản hội viên</strong> (kèm thông báo);
              nếu không điền giới hạn lượt áp, mã chỉ kết thúc theo thời hạn bên trên.
            </div>
            <label class="flex min-h-11 cursor-pointer items-center gap-2.5 text-sm text-slate-700 sm:col-span-2">
              <input v-model="promoForm.isActive" type="checkbox" class="h-4 w-4 accent-emerald-600" />
              <span>Đang kích hoạt</span>
            </label>
          </div>

          <div class="flex justify-end gap-2 pt-2">
            <UiButton variant="outline" @click="promoModalOpen = false">Hủy</UiButton>
            <UiButton type="submit" :disabled="promoSubmitting">
              <Loader2 v-if="promoSubmitting" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <span>{{ editingPromo ? 'Lưu thay đổi' : 'Tạo mã' }}</span>
            </UiButton>
          </div>
        </form>
      </div>
    </div>
  </div>
</template>
