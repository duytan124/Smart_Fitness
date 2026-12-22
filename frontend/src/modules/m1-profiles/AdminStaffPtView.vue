<script setup lang="ts">
import {
  Dumbbell,
  Edit3,
  Loader2,
  Plus,
  Search,
  UserCheck,
  X,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import UiInput from '@/components/ui/UiInput.vue'
import { formatVnd } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  DEFAULT_PT_COMMISSION,
  MAX_PT_COMMISSION_PERCENT,
  PT_TIERS,
  PT_TIER_LABELS,
  createPtApi,
  createStaffApi,
  listPtsApi,
  listStaffApi,
  updatePtApi,
  updateStaffApi,
  type PtSummaryDto,
  type PtTier,
  type StaffSummaryDto,
} from '@/services/profileApi'

type ActiveTab = 'staff' | 'pt'

function formatDateOnlyVi(isoDate: string): string {
  const parts = isoDate.split('-')
  if (parts.length !== 3) {
    return isoDate
  }
  return `${parts[2]}/${parts[1]}/${parts[0]}`
}

function getPtTierLabel(tier: string): string {
  if (tier === 'Junior' || tier === 'Senior' || tier === 'Master') {
    return PT_TIER_LABELS[tier]
  }
  return tier
}

const activeTab = ref<ActiveTab>('staff')
const searchInput = ref('')
const appliedSearch = ref('')

const loading = ref(false)
const errorMessage = ref('')
const successMessage = ref('')

const staffList = ref<StaffSummaryDto[]>([])
const staffTotal = ref(0)

const ptList = ref<PtSummaryDto[]>([])
const ptTotal = ref(0)

// Staff Modal State
const staffModalOpen = ref(false)
const editingStaff = ref<StaffSummaryDto | null>(null)
const staffSubmitting = ref(false)
const staffModalError = ref('')
const staffForm = ref({
  fullName: '',
  email: '',
  phone: '',
  password: '',
  employeeCode: '',
  hiredAt: '',
  isActive: true,
})

// PT Modal State
const ptModalOpen = ref(false)
const editingPt = ref<PtSummaryDto | null>(null)
const ptSubmitting = ref(false)
const ptModalError = ref('')
const ptForm = ref({
  fullName: '',
  email: '',
  phone: '',
  password: '',
  tier: 'Junior' as PtTier,
  baseSalaryVnd: '7000000',
  sessionRateVnd: '200000',
  commissionPercent: String(DEFAULT_PT_COMMISSION.Junior),
  bio: '',
  isActive: true,
})

const currentTotalLabel = computed(() =>
  activeTab.value === 'staff'
    ? `Tổng cộng: ${staffTotal.value} lễ tân`
    : `Tổng cộng: ${ptTotal.value} huấn luyện viên`,
)

async function loadStaff(): Promise<void> {
  loading.value = true
  errorMessage.value = ''
  try {
    const result = await listStaffApi({
      search: appliedSearch.value,
      page: 1,
      pageSize: 50,
    })
    staffList.value = result.items
    staffTotal.value = result.totalCount
  } catch (err) {
    errorMessage.value =
      err instanceof ApiError ? err.message : 'Không thể tải danh sách nhân viên lễ tân.'
  } finally {
    loading.value = false
  }
}

async function loadPts(): Promise<void> {
  loading.value = true
  errorMessage.value = ''
  try {
    const result = await listPtsApi({
      search: appliedSearch.value,
      page: 1,
      pageSize: 50,
    })
    ptList.value = result.items
    ptTotal.value = result.totalCount
  } catch (err) {
    errorMessage.value =
      err instanceof ApiError ? err.message : 'Không thể tải danh sách huấn luyện viên PT.'
  } finally {
    loading.value = false
  }
}

async function loadActiveTab(): Promise<void> {
  if (activeTab.value === 'staff') {
    await loadStaff()
  } else {
    await loadPts()
  }
}

function switchTab(tab: ActiveTab): void {
  if (activeTab.value === tab) {
    return
  }
  activeTab.value = tab
  searchInput.value = ''
  appliedSearch.value = ''
  errorMessage.value = ''
  successMessage.value = ''
  void loadActiveTab()
}

function handleSearch(): void {
  appliedSearch.value = searchInput.value.trim()
  void loadActiveTab()
}

function clearSearch(): void {
  searchInput.value = ''
  appliedSearch.value = ''
  void loadActiveTab()
}

// Staff modal actions
function openCreateStaffModal(): void {
  editingStaff.value = null
  staffModalError.value = ''
  staffForm.value = {
    fullName: '',
    email: '',
    phone: '',
    password: '',
    employeeCode: '',
    hiredAt: '',
    isActive: true,
  }
  staffModalOpen.value = true
}

function openEditStaffModal(staff: StaffSummaryDto): void {
  editingStaff.value = staff
  staffModalError.value = ''
  staffForm.value = {
    fullName: staff.fullName,
    email: staff.email ?? '',
    phone: staff.phone ?? '',
    password: '',
    employeeCode: staff.employeeCode,
    hiredAt: staff.hiredAt,
    isActive: staff.isActive,
  }
  staffModalOpen.value = true
}

function closeStaffModal(): void {
  if (staffSubmitting.value) {
    return
  }
  staffModalOpen.value = false
}

async function submitStaffForm(): Promise<void> {
  staffModalError.value = ''
  const fullName = staffForm.value.fullName.trim()
  if (!fullName) {
    staffModalError.value = 'Vui lòng nhập họ và tên lễ tân.'
    return
  }

  staffSubmitting.value = true
  try {
    if (editingStaff.value) {
      await updateStaffApi(editingStaff.value.userId, {
        fullName,
        hiredAt: staffForm.value.hiredAt || null,
        isActive: staffForm.value.isActive,
      })
      successMessage.value = `Đã cập nhật hồ sơ lễ tân ${fullName}.`
    } else {
      if (!staffForm.value.email.trim() && !staffForm.value.phone.trim()) {
        staffModalError.value = 'Vui lòng cung cấp ít nhất email hoặc số điện thoại.'
        staffSubmitting.value = false
        return
      }
      if (staffForm.value.password.length < 8) {
        staffModalError.value = 'Mật khẩu khởi tạo phải có ít nhất 8 ký tự.'
        staffSubmitting.value = false
        return
      }
      await createStaffApi({
        fullName,
        email: staffForm.value.email.trim() || null,
        phone: staffForm.value.phone.trim() || null,
        password: staffForm.value.password,
        employeeCode: staffForm.value.employeeCode.trim() || null,
        hiredAt: staffForm.value.hiredAt || null,
      })
      successMessage.value = `Đã tạo tài khoản lễ tân ${fullName}.`
    }
    staffModalOpen.value = false
    await loadStaff()
  } catch (err) {
    staffModalError.value =
      err instanceof ApiError ? err.message : 'Không thể lưu thông tin lễ tân.'
  } finally {
    staffSubmitting.value = false
  }
}

// PT modal actions
function openCreatePtModal(): void {
  editingPt.value = null
  ptModalError.value = ''
  ptForm.value = {
    fullName: '',
    email: '',
    phone: '',
    password: '',
    tier: 'Junior',
    baseSalaryVnd: '7000000',
    sessionRateVnd: '200000',
    commissionPercent: String(DEFAULT_PT_COMMISSION.Junior),
    bio: '',
    isActive: true,
  }
  ptModalOpen.value = true
}

function openEditPtModal(pt: PtSummaryDto): void {
  editingPt.value = pt
  ptModalError.value = ''
  const tier: PtTier =
    pt.tier === 'Senior' || pt.tier === 'Master' ? pt.tier : 'Junior'
  ptForm.value = {
    fullName: pt.fullName,
    email: pt.email ?? '',
    phone: pt.phone ?? '',
    password: '',
    tier,
    baseSalaryVnd: String(pt.baseSalaryVnd),
    sessionRateVnd: String(pt.sessionRateVnd),
    commissionPercent: String(pt.commissionPercent),
    bio: pt.bio ?? '',
    isActive: pt.isActive,
  }
  ptModalOpen.value = true
}

function closePtModal(): void {
  if (ptSubmitting.value) {
    return
  }
  ptModalOpen.value = false
}

function onCreatePtTierChange(event: Event): void {
  const select = event.target as HTMLSelectElement
  const nextTier = select.value as PtTier
  ptForm.value.tier = nextTier
  if (!editingPt.value) {
    ptForm.value.commissionPercent = String(DEFAULT_PT_COMMISSION[nextTier])
  }
}

async function submitPtForm(): Promise<void> {
  ptModalError.value = ''
  const fullName = ptForm.value.fullName.trim()
  if (!fullName) {
    ptModalError.value = 'Vui lòng nhập họ và tên huấn luyện viên.'
    return
  }

  const baseSalaryVnd = Number(ptForm.value.baseSalaryVnd)
  const sessionRateVnd = Number(ptForm.value.sessionRateVnd)
  const commissionRaw = ptForm.value.commissionPercent.trim()
  const commissionPercent = commissionRaw === '' ? null : Number(commissionRaw)

  if (!Number.isFinite(baseSalaryVnd) || baseSalaryVnd < 0) {
    ptModalError.value = 'Lương cơ bản phải là số không âm.'
    return
  }
  if (!Number.isFinite(sessionRateVnd) || sessionRateVnd < 0) {
    ptModalError.value = 'Đơn giá ca dạy phải là số không âm.'
    return
  }
  if (
    commissionPercent !== null &&
    (!Number.isFinite(commissionPercent) ||
      commissionPercent < 0 ||
      commissionPercent > MAX_PT_COMMISSION_PERCENT)
  ) {
    ptModalError.value = `Tỷ lệ hoa hồng phải nằm trong khoảng từ 0% đến ${MAX_PT_COMMISSION_PERCENT}%.`
    return
  }

  ptSubmitting.value = true
  try {
    if (editingPt.value) {
      await updatePtApi(editingPt.value.userId, {
        fullName,
        tier: ptForm.value.tier,
        baseSalaryVnd,
        sessionRateVnd,
        commissionPercent,
        bio: ptForm.value.bio.trim(),
        isActive: ptForm.value.isActive,
      })
      successMessage.value = `Đã cập nhật hồ sơ huấn luyện viên ${fullName}.`
    } else {
      if (!ptForm.value.email.trim() && !ptForm.value.phone.trim()) {
        ptModalError.value = 'Vui lòng cung cấp ít nhất email hoặc số điện thoại.'
        ptSubmitting.value = false
        return
      }
      if (ptForm.value.password.length < 8) {
        ptModalError.value = 'Mật khẩu khởi tạo phải có ít nhất 8 ký tự.'
        ptSubmitting.value = false
        return
      }
      await createPtApi({
        fullName,
        email: ptForm.value.email.trim() || null,
        phone: ptForm.value.phone.trim() || null,
        password: ptForm.value.password,
        tier: ptForm.value.tier,
        baseSalaryVnd,
        sessionRateVnd,
        commissionPercent,
        bio: ptForm.value.bio.trim() || null,
      })
      successMessage.value = `Đã tạo tài khoản huấn luyện viên ${fullName}.`
    }
    ptModalOpen.value = false
    await loadPts()
  } catch (err) {
    ptModalError.value =
      err instanceof ApiError ? err.message : 'Không thể lưu thông tin huấn luyện viên.'
  } finally {
    ptSubmitting.value = false
  }
}

onMounted(() => {
  void loadStaff()
})
</script>

<template>
  <div class="space-y-5">
    <div class="flex flex-col gap-3 sm:flex-row sm:items-end sm:justify-between">
      <div>
        <h2 class="text-xl font-bold tracking-tight text-slate-900">Quản lý nhân sự &amp; PT</h2>
        <p class="text-sm text-slate-600">
          Quản lý tài khoản lễ tân (không giới hạn số lượng) và cấu hình lương/hoa hồng PT.
        </p>
      </div>
      <div class="flex items-center gap-2">
        <UiBadge variant="secondary">{{ currentTotalLabel }}</UiBadge>
        <UiButton
          v-if="activeTab === 'staff'"
          @click="openCreateStaffModal"
        >
          <Plus class="h-4 w-4" aria-hidden="true" />
          <span>Thêm lễ tân</span>
        </UiButton>
        <UiButton
          v-else
          @click="openCreatePtModal"
        >
          <Plus class="h-4 w-4" aria-hidden="true" />
          <span>Thêm PT</span>
        </UiButton>
      </div>
    </div>

    <!-- Tabs -->
    <div class="flex gap-2 border-b border-slate-200" role="tablist" aria-label="Loại nhân sự">
      <button
        type="button"
        role="tab"
        :aria-selected="activeTab === 'staff'"
        class="inline-flex cursor-pointer items-center gap-2 border-b-2 px-4 py-2.5 text-sm font-semibold transition-colors"
        :class="
          activeTab === 'staff'
            ? 'border-emerald-600 text-emerald-700'
            : 'border-transparent text-slate-500 hover:text-slate-800'
        "
        @click="switchTab('staff')"
      >
        <UserCheck class="h-4 w-4" aria-hidden="true" />
        <span>Lễ tân</span>
      </button>
      <button
        type="button"
        role="tab"
        :aria-selected="activeTab === 'pt'"
        class="inline-flex cursor-pointer items-center gap-2 border-b-2 px-4 py-2.5 text-sm font-semibold transition-colors"
        :class="
          activeTab === 'pt'
            ? 'border-emerald-600 text-emerald-700'
            : 'border-transparent text-slate-500 hover:text-slate-800'
        "
        @click="switchTab('pt')"
      >
        <Dumbbell class="h-4 w-4" aria-hidden="true" />
        <span>Huấn luyện viên PT</span>
      </button>
    </div>

    <UiAlert v-if="successMessage" variant="success">
      {{ successMessage }}
    </UiAlert>
    <UiAlert v-if="errorMessage" variant="destructive" title="Đã xảy ra lỗi">
      {{ errorMessage }}
    </UiAlert>

    <!-- Search Bar -->
    <UiCard>
      <form class="flex flex-col gap-2 sm:flex-row sm:items-center" @submit.prevent="handleSearch">
        <div class="relative flex-1">
          <Search
            class="pointer-events-none absolute top-1/2 left-3 h-4 w-4 -translate-y-1/2 text-slate-400"
            aria-hidden="true"
          />
          <UiInput
            v-model="searchInput"
            type="text"
            :placeholder="
              activeTab === 'staff'
                ? 'Tìm theo mã nhân viên, họ tên, email hoặc số điện thoại...'
                : 'Tìm theo họ tên, email hoặc số điện thoại PT...'
            "
            class="pl-9 pr-9"
          />
          <button
            v-if="searchInput"
            type="button"
            class="absolute top-1/2 right-2 flex h-7 w-7 -translate-y-1/2 items-center justify-center rounded-md text-slate-400 hover:bg-slate-100 hover:text-slate-700"
            aria-label="Xóa từ khóa tìm kiếm"
            @click="clearSearch"
          >
            <X class="h-4 w-4" aria-hidden="true" />
          </button>
        </div>
        <UiButton type="submit" :disabled="loading">Tìm kiếm</UiButton>
      </form>
    </UiCard>

    <!-- Table Card -->
    <UiCard class="overflow-hidden">
      <div v-if="loading" class="flex items-center justify-center gap-2 py-12 text-sm text-slate-500">
        <Loader2 class="h-5 w-5 animate-spin text-emerald-600" aria-hidden="true" />
        <span>Đang tải dữ liệu...</span>
      </div>

      <!-- Staff Tab -->
      <template v-else-if="activeTab === 'staff'">
        <div
          v-if="staffList.length === 0"
          class="flex flex-col items-center justify-center gap-2 py-10 text-center"
        >
          <UserCheck class="h-8 w-8 text-slate-300" aria-hidden="true" />
          <p class="text-sm font-semibold text-slate-800">Chưa có nhân viên lễ tân nào</p>
          <p class="text-xs text-slate-500">Nhấn "Thêm lễ tân" để tạo tài khoản nhân viên mới.</p>
        </div>
        <div v-else class="overflow-x-auto">
          <table class="w-full text-left text-sm">
            <thead class="border-b border-slate-200 bg-slate-50 text-xs font-semibold uppercase tracking-wide text-slate-500">
              <tr>
                <th class="px-4 py-3">Mã NV</th>
                <th class="px-4 py-3">Họ và tên</th>
                <th class="px-4 py-3">Liên hệ</th>
                <th class="px-4 py-3">Ngày vào làm</th>
                <th class="px-4 py-3">Trạng thái</th>
                <th class="px-4 py-3 text-right">Thao tác</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-slate-100">
              <tr v-for="staff in staffList" :key="staff.userId" class="hover:bg-slate-50/70">
                <td class="px-4 py-3.5 font-mono text-xs font-semibold text-slate-700">
                  {{ staff.employeeCode }}
                </td>
                <td class="px-4 py-3.5 font-semibold text-slate-900">{{ staff.fullName }}</td>
                <td class="px-4 py-3.5 text-slate-600">
                  <p v-if="staff.email">{{ staff.email }}</p>
                  <p v-if="staff.phone" class="text-xs text-slate-500">{{ staff.phone }}</p>
                </td>
                <td class="px-4 py-3.5 whitespace-nowrap text-slate-600">
                  {{ formatDateOnlyVi(staff.hiredAt) }}
                </td>
                <td class="px-4 py-3.5">
                  <UiBadge :variant="staff.isActive ? 'success' : 'secondary'">
                    {{ staff.isActive ? 'Đang làm việc' : 'Ngưng hoạt động' }}
                  </UiBadge>
                </td>
                <td class="px-4 py-3.5 text-right">
                  <UiButton variant="outline" size="sm" @click="openEditStaffModal(staff)">
                    <Edit3 class="h-3.5 w-3.5" aria-hidden="true" />
                    <span>Chỉnh sửa</span>
                  </UiButton>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </template>

      <!-- PT Tab -->
      <template v-else>
        <div
          v-if="ptList.length === 0"
          class="flex flex-col items-center justify-center gap-2 py-10 text-center"
        >
          <Dumbbell class="h-8 w-8 text-slate-300" aria-hidden="true" />
          <p class="text-sm font-semibold text-slate-800">Chưa có huấn luyện viên PT nào</p>
          <p class="text-xs text-slate-500">Nhấn "Thêm PT" để thêm huấn luyện viên mới.</p>
        </div>
        <div v-else class="overflow-x-auto">
          <table class="w-full text-left text-sm">
            <thead class="border-b border-slate-200 bg-slate-50 text-xs font-semibold uppercase tracking-wide text-slate-500">
              <tr>
                <th class="px-4 py-3">Huấn luyện viên</th>
                <th class="px-4 py-3">Cấp bậc</th>
                <th class="px-4 py-3">Lương cơ bản</th>
                <th class="px-4 py-3">Đơn giá ca</th>
                <th class="px-4 py-3">Hoa hồng</th>
                <th class="px-4 py-3">Trạng thái</th>
                <th class="px-4 py-3 text-right">Thao tác</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-slate-100">
              <tr v-for="pt in ptList" :key="pt.userId" class="hover:bg-slate-50/70">
                <td class="px-4 py-3.5">
                  <p class="font-semibold text-slate-900">{{ pt.fullName }}</p>
                  <p v-if="pt.email" class="text-xs text-slate-500">{{ pt.email }}</p>
                  <p v-if="pt.phone" class="text-xs text-slate-500">{{ pt.phone }}</p>
                </td>
                <td class="px-4 py-3.5">
                  <UiBadge variant="outline">{{ getPtTierLabel(pt.tier) }}</UiBadge>
                </td>
                <td class="px-4 py-3.5 whitespace-nowrap text-slate-700">
                  {{ formatVnd(pt.baseSalaryVnd) }}
                </td>
                <td class="px-4 py-3.5 whitespace-nowrap text-slate-700">
                  {{ formatVnd(pt.sessionRateVnd) }}
                </td>
                <td class="px-4 py-3.5 font-semibold text-emerald-700">
                  {{ pt.commissionPercent }}%
                </td>
                <td class="px-4 py-3.5">
                  <UiBadge :variant="pt.isActive ? 'success' : 'secondary'">
                    {{ pt.isActive ? 'Đang hoạt động' : 'Tạm ngưng' }}
                  </UiBadge>
                </td>
                <td class="px-4 py-3.5 text-right">
                  <UiButton variant="outline" size="sm" @click="openEditPtModal(pt)">
                    <Edit3 class="h-3.5 w-3.5" aria-hidden="true" />
                    <span>Chỉnh sửa</span>
                  </UiButton>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </template>
    </UiCard>

    <!-- Staff Create/Edit Modal -->
    <div
      v-if="staffModalOpen"
      class="fixed inset-0 z-50 flex items-center justify-center p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="staff-modal-title"
    >
      <button
        type="button"
        class="fixed inset-0 bg-slate-950/60"
        aria-label="Đóng hộp thoại"
        @click="closeStaffModal"
      />
      <div class="relative max-h-[90vh] w-full max-w-lg overflow-y-auto rounded-2xl border border-slate-200 bg-white p-6 shadow-xl">
        <div class="flex items-start justify-between gap-3">
          <div>
            <h3 id="staff-modal-title" class="text-lg font-bold text-slate-900">
              {{ editingStaff ? 'Cập nhật nhân viên lễ tân' : 'Thêm nhân viên lễ tân' }}
            </h3>
            <p class="mt-0.5 text-xs text-slate-500">
              {{ editingStaff ? `Mã NV: ${editingStaff.employeeCode}` : 'Để trống mã nhân viên để hệ thống tự sinh.' }}
            </p>
          </div>
          <button
            type="button"
            class="flex h-9 w-9 items-center justify-center rounded-lg text-slate-400 hover:bg-slate-100 hover:text-slate-700"
            aria-label="Đóng"
            @click="closeStaffModal"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <form class="mt-4 space-y-4" novalidate @submit.prevent="submitStaffForm">
          <UiAlert v-if="staffModalError" variant="destructive">
            {{ staffModalError }}
          </UiAlert>

          <div class="space-y-1.5">
            <label for="staff-fullname" class="block text-sm font-medium text-slate-800">
              Họ và tên <span class="text-red-600">*</span>
            </label>
            <UiInput id="staff-fullname" v-model="staffForm.fullName" placeholder="VD: Trần Thị Lan" />
          </div>

          <template v-if="!editingStaff">
            <div class="grid gap-4 sm:grid-cols-2">
              <div class="space-y-1.5">
                <label for="staff-email" class="block text-sm font-medium text-slate-800">Email</label>
                <UiInput id="staff-email" v-model="staffForm.email" type="email" placeholder="letan@smartfitness.vn" />
              </div>
              <div class="space-y-1.5">
                <label for="staff-phone" class="block text-sm font-medium text-slate-800">Số điện thoại</label>
                <UiInput id="staff-phone" v-model="staffForm.phone" placeholder="0901234567" />
              </div>
            </div>

            <div class="grid gap-4 sm:grid-cols-2">
              <div class="space-y-1.5">
                <label for="staff-password" class="block text-sm font-medium text-slate-800">
                  Mật khẩu <span class="text-red-600">*</span>
                </label>
                <UiInput id="staff-password" v-model="staffForm.password" type="password" placeholder="Tối thiểu 8 ký tự" />
              </div>
              <div class="space-y-1.5">
                <label for="staff-code" class="block text-sm font-medium text-slate-800">Mã nhân viên</label>
                <UiInput id="staff-code" v-model="staffForm.employeeCode" placeholder="Tự sinh nếu để trống" />
              </div>
            </div>
          </template>

          <div class="space-y-1.5">
            <label for="staff-hired-at" class="block text-sm font-medium text-slate-800">Ngày vào làm</label>
            <UiInput id="staff-hired-at" v-model="staffForm.hiredAt" type="date" />
          </div>

          <label v-if="editingStaff" class="flex items-center gap-2.5 text-sm text-slate-800">
            <input
              v-model="staffForm.isActive"
              type="checkbox"
              class="h-4 w-4 rounded border-slate-300 text-emerald-600 focus:ring-emerald-600"
            />
            <span>Đang làm việc (bỏ chọn để tạm ngưng hoạt động)</span>
          </label>

          <div class="flex flex-col-reverse gap-2 pt-2 sm:flex-row sm:justify-end">
            <UiButton type="button" variant="outline" :disabled="staffSubmitting" @click="closeStaffModal">
              Hủy
            </UiButton>
            <UiButton type="submit" :disabled="staffSubmitting">
              <Loader2 v-if="staffSubmitting" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <span>{{ editingStaff ? 'Lưu thay đổi' : 'Tạo tài khoản' }}</span>
            </UiButton>
          </div>
        </form>
      </div>
    </div>

    <!-- PT Create/Edit Modal -->
    <div
      v-if="ptModalOpen"
      class="fixed inset-0 z-50 flex items-center justify-center p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="pt-modal-title"
    >
      <button
        type="button"
        class="fixed inset-0 bg-slate-950/60"
        aria-label="Đóng hộp thoại"
        @click="closePtModal"
      />
      <div class="relative max-h-[90vh] w-full max-w-lg overflow-y-auto rounded-2xl border border-slate-200 bg-white p-6 shadow-xl">
        <div class="flex items-start justify-between gap-3">
          <div>
            <h3 id="pt-modal-title" class="text-lg font-bold text-slate-900">
              {{ editingPt ? 'Cập nhật huấn luyện viên PT' : 'Thêm huấn luyện viên PT' }}
            </h3>
            <p class="mt-0.5 text-xs text-slate-500">
              Hoa hồng mặc định theo hạng: Junior 5%, Senior 8%, Master 10% (tối đa {{ MAX_PT_COMMISSION_PERCENT }}%).
            </p>
          </div>
          <button
            type="button"
            class="flex h-9 w-9 items-center justify-center rounded-lg text-slate-400 hover:bg-slate-100 hover:text-slate-700"
            aria-label="Đóng"
            @click="closePtModal"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <form class="mt-4 space-y-4" novalidate @submit.prevent="submitPtForm">
          <UiAlert v-if="ptModalError" variant="destructive">
            {{ ptModalError }}
          </UiAlert>

          <div class="space-y-1.5">
            <label for="pt-fullname" class="block text-sm font-medium text-slate-800">
              Họ và tên <span class="text-red-600">*</span>
            </label>
            <UiInput id="pt-fullname" v-model="ptForm.fullName" placeholder="VD: Nguyễn Minh Quân" />
          </div>

          <template v-if="!editingPt">
            <div class="grid gap-4 sm:grid-cols-2">
              <div class="space-y-1.5">
                <label for="pt-email" class="block text-sm font-medium text-slate-800">Email</label>
                <UiInput id="pt-email" v-model="ptForm.email" type="email" placeholder="pt@smartfitness.vn" />
              </div>
              <div class="space-y-1.5">
                <label for="pt-phone" class="block text-sm font-medium text-slate-800">Số điện thoại</label>
                <UiInput id="pt-phone" v-model="ptForm.phone" placeholder="0901234567" />
              </div>
            </div>

            <div class="space-y-1.5">
              <label for="pt-password" class="block text-sm font-medium text-slate-800">
                Mật khẩu <span class="text-red-600">*</span>
              </label>
              <UiInput id="pt-password" v-model="ptForm.password" type="password" placeholder="Tối thiểu 8 ký tự" />
            </div>
          </template>

          <div class="grid gap-4 sm:grid-cols-2">
            <div class="space-y-1.5">
              <label for="pt-tier" class="block text-sm font-medium text-slate-800">Cấp bậc</label>
              <select
                id="pt-tier"
                :value="ptForm.tier"
                class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm text-slate-900 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
                @change="onCreatePtTierChange"
              >
                <option v-for="tier in PT_TIERS" :key="tier" :value="tier">
                  {{ PT_TIER_LABELS[tier] }}
                </option>
              </select>
            </div>
            <div class="space-y-1.5">
              <label for="pt-commission" class="block text-sm font-medium text-slate-800">
                Hoa hồng (0% – {{ MAX_PT_COMMISSION_PERCENT }}%)
              </label>
              <UiInput
                id="pt-commission"
                v-model="ptForm.commissionPercent"
                type="number"
                min="0"
                max="30"
                step="0.5"
                placeholder="Mặc định theo hạng"
              />
            </div>
          </div>

          <div class="grid gap-4 sm:grid-cols-2">
            <div class="space-y-1.5">
              <label for="pt-salary" class="block text-sm font-medium text-slate-800">
                Lương cơ bản (VNĐ)
              </label>
              <UiInput
                id="pt-salary"
                v-model="ptForm.baseSalaryVnd"
                type="number"
                min="0"
                step="100000"
              />
            </div>
            <div class="space-y-1.5">
              <label for="pt-rate" class="block text-sm font-medium text-slate-800">
                Đơn giá mỗi ca dạy (VNĐ)
              </label>
              <UiInput
                id="pt-rate"
                v-model="ptForm.sessionRateVnd"
                type="number"
                min="0"
                step="10000"
              />
            </div>
          </div>

          <div class="space-y-1.5">
            <label for="pt-bio" class="block text-sm font-medium text-slate-800">
              Giới thiệu chuyên môn
            </label>
            <textarea
              id="pt-bio"
              v-model="ptForm.bio"
              rows="3"
              maxlength="1000"
              placeholder="Chứng chỉ, chuyên môn tăng cơ giảm mỡ, phục hồi chấn thương..."
              class="flex w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2.5 text-sm text-slate-900 placeholder:text-slate-400 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
            />
          </div>

          <label v-if="editingPt" class="flex items-center gap-2.5 text-sm text-slate-800">
            <input
              v-model="ptForm.isActive"
              type="checkbox"
              class="h-4 w-4 rounded border-slate-300 text-emerald-600 focus:ring-emerald-600"
            />
            <span>Đang hoạt động (hiển thị trong danh sách chọn PT)</span>
          </label>

          <div class="flex flex-col-reverse gap-2 pt-2 sm:flex-row sm:justify-end">
            <UiButton type="button" variant="outline" :disabled="ptSubmitting" @click="closePtModal">
              Hủy
            </UiButton>
            <UiButton type="submit" :disabled="ptSubmitting">
              <Loader2 v-if="ptSubmitting" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <span>{{ editingPt ? 'Lưu thay đổi' : 'Tạo tài khoản PT' }}</span>
            </UiButton>
          </div>
        </form>
      </div>
    </div>
  </div>
</template>
