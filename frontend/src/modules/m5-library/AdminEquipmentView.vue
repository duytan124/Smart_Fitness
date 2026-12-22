<script setup lang="ts">
import {
  ArrowRight,
  Clock,
  Dumbbell,
  Edit3,
  History,
  Plus,
  Printer,
  QrCode,
  RefreshCw,
  Search,
  Wrench,
  X,
} from 'lucide-vue-next'
import QRCode from 'qrcode'
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import UiInput from '@/components/ui/UiInput.vue'
import { formatDateTimeVi } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  createEquipmentApi,
  EQUIPMENT_STATUS_LABELS,
  EQUIPMENT_STATUS_OPTIONS,
  getEquipmentStatusLabel,
  getEquipmentStatusVariant,
  listEquipmentApi,
  listEquipmentMaintenanceLogsApi,
  recordEquipmentMaintenanceApi,
  updateEquipmentApi,
  type EquipmentDto,
  type EquipmentMaintenanceLogDto,
  type EquipmentStatus,
} from '@/services/equipmentApi'

const EQUIPMENT_CODE_PATTERN = /^[A-Z0-9_-]{1,32}$/
const QR_PRINT_BODY_CLASS = 'equipment-qr-print-mode'

const allEquipment = ref<EquipmentDto[]>([])
const equipmentList = ref<EquipmentDto[]>([])
const isLoading = ref(false)
const pageError = ref('')
const pageSuccess = ref('')

const filterStatus = ref<EquipmentStatus | ''>('')
const filterZone = ref('')
const filterSearch = ref('')

// Create / Edit modal state
const isFormModalOpen = ref(false)
const formMode = ref<'create' | 'edit'>('create')
const editingEquipment = ref<EquipmentDto | null>(null)
const formCode = ref('')
const formName = ref('')
const formZone = ref('')
const formDescription = ref('')
const formError = ref('')
const isSavingForm = ref(false)

// Maintenance & Status modal state
const isMaintenanceModalOpen = ref(false)
const maintenanceEquipment = ref<EquipmentDto | null>(null)
const maintenanceStatusAfter = ref<EquipmentStatus>('Maintenance')
const maintenanceNote = ref('')
const maintenanceError = ref('')
const maintenanceSuccess = ref('')
const isSavingMaintenance = ref(false)
const maintenanceLogs = ref<EquipmentMaintenanceLogDto[]>([])
const isLoadingLogs = ref(false)
const logsError = ref('')

// Static QR print modal state
const isQrModalOpen = ref(false)
const qrEquipment = ref<EquipmentDto | null>(null)
const qrDataUrl = ref('')
const isGeneratingQr = ref(false)
const qrError = ref('')

const availableZones = computed(() => {
  const unique = new Set<string>()
  for (const item of allEquipment.value) {
    if (item.zone.trim()) {
      unique.add(item.zone.trim())
    }
  }
  return Array.from(unique).sort((a, b) => a.localeCompare(b, 'vi'))
})

const statusCounts = computed(() => {
  const counts = {
    total: allEquipment.value.length,
    Available: 0,
    Maintenance: 0,
    Broken: 0,
    Decommissioned: 0,
  }
  for (const item of allEquipment.value) {
    if (item.status === 'Available') counts.Available += 1
    else if (item.status === 'Maintenance') counts.Maintenance += 1
    else if (item.status === 'Broken') counts.Broken += 1
    else if (item.status === 'Decommissioned') counts.Decommissioned += 1
  }
  return counts
})

const hasActiveFilters = computed(() =>
  Boolean(filterStatus.value || filterZone.value.trim() || filterSearch.value.trim()),
)

const normalizedFormCode = computed(() => formCode.value.trim().toUpperCase())

function extractErrorMessage(error: unknown, fallback: string): string {
  if (error instanceof ApiError) {
    return error.message
  }
  return fallback
}

async function refreshSummaryCatalog(): Promise<void> {
  try {
    allEquipment.value = await listEquipmentApi()
  } catch {
    // Giữ lại dữ liệu tổng quan hiện tại nếu không làm mới được.
  }
}

async function loadEquipment(): Promise<void> {
  isLoading.value = true
  pageError.value = ''
  try {
    const [filtered, snapshot] = await Promise.all([
      listEquipmentApi({
        status: filterStatus.value,
        zone: filterZone.value,
        search: filterSearch.value,
      }),
      hasActiveFilters.value ? listEquipmentApi() : Promise.resolve(null),
    ])
    equipmentList.value = filtered
    allEquipment.value = snapshot ?? filtered
  } catch (error: unknown) {
    pageError.value = extractErrorMessage(error, 'Không thể tải danh sách thiết bị.')
  } finally {
    isLoading.value = false
  }
}

async function applyFilters(): Promise<void> {
  pageSuccess.value = ''
  await loadEquipment()
}

async function clearFilters(): Promise<void> {
  filterStatus.value = ''
  filterZone.value = ''
  filterSearch.value = ''
  pageSuccess.value = ''
  await loadEquipment()
}

function openCreateModal(): void {
  formMode.value = 'create'
  editingEquipment.value = null
  formCode.value = ''
  formName.value = ''
  formZone.value = ''
  formDescription.value = ''
  formError.value = ''
  pageSuccess.value = ''
  isFormModalOpen.value = true
}

function openEditModal(item: EquipmentDto): void {
  formMode.value = 'edit'
  editingEquipment.value = item
  formCode.value = item.code
  formName.value = item.name
  formZone.value = item.zone
  formDescription.value = item.description ?? ''
  formError.value = ''
  pageSuccess.value = ''
  isFormModalOpen.value = true
}

function closeFormModal(): void {
  if (isSavingForm.value) return
  isFormModalOpen.value = false
}

async function submitForm(): Promise<void> {
  formError.value = ''
  const name = formName.value.trim()
  const zone = formZone.value.trim()
  const description = formDescription.value.trim()

  if (formMode.value === 'create') {
    const code = normalizedFormCode.value
    if (!code) {
      formError.value = 'Vui lòng nhập mã thiết bị.'
      return
    }
    if (!EQUIPMENT_CODE_PATTERN.test(code)) {
      formError.value =
        'Mã thiết bị chỉ được gồm chữ cái không dấu, chữ số, dấu gạch ngang (-) hoặc gạch dưới (_), tối đa 32 ký tự và không có khoảng trắng.'
      return
    }
  }

  if (!name) {
    formError.value = 'Vui lòng nhập tên thiết bị.'
    return
  }
  if (!zone) {
    formError.value = 'Vui lòng nhập khu vực đặt thiết bị.'
    return
  }

  isSavingForm.value = true
  try {
    if (formMode.value === 'create') {
      const created = await createEquipmentApi({
        code: normalizedFormCode.value,
        name,
        zone,
        description: description || null,
      })
      pageSuccess.value = `Đã thêm thiết bị ${created.code} — ${created.name}.`
    } else if (editingEquipment.value) {
      const updated = await updateEquipmentApi(editingEquipment.value.id, {
        name,
        zone,
        description,
      })
      pageSuccess.value = `Đã cập nhật thông tin thiết bị ${updated.code}.`
    }
    isFormModalOpen.value = false
    await loadEquipment()
  } catch (error: unknown) {
    formError.value = extractErrorMessage(error, 'Không thể lưu thông tin thiết bị.')
  } finally {
    isSavingForm.value = false
  }
}

async function loadMaintenanceLogs(equipmentId: string): Promise<void> {
  isLoadingLogs.value = true
  logsError.value = ''
  try {
    maintenanceLogs.value = await listEquipmentMaintenanceLogsApi(equipmentId)
  } catch (error: unknown) {
    logsError.value = extractErrorMessage(error, 'Không thể tải lịch sử bảo trì.')
    maintenanceLogs.value = []
  } finally {
    isLoadingLogs.value = false
  }
}

async function openMaintenanceModal(item: EquipmentDto): Promise<void> {
  maintenanceEquipment.value = item
  maintenanceStatusAfter.value =
    item.status === 'Available'
      ? 'Maintenance'
      : (item.status as EquipmentStatus)
  maintenanceNote.value = ''
  maintenanceError.value = ''
  maintenanceSuccess.value = ''
  maintenanceLogs.value = []
  pageSuccess.value = ''
  isMaintenanceModalOpen.value = true
  await loadMaintenanceLogs(item.id)
}

function closeMaintenanceModal(): void {
  if (isSavingMaintenance.value) return
  isMaintenanceModalOpen.value = false
}

async function submitMaintenance(): Promise<void> {
  if (!maintenanceEquipment.value) return
  maintenanceError.value = ''
  maintenanceSuccess.value = ''

  const note = maintenanceNote.value.trim()
  if (!note) {
    maintenanceError.value = 'Vui lòng nhập ghi chú bảo trì trước khi lưu.'
    return
  }

  isSavingMaintenance.value = true
  try {
    const equipmentId = maintenanceEquipment.value.id
    const newLog = await recordEquipmentMaintenanceApi(equipmentId, {
      statusAfter: maintenanceStatusAfter.value,
      note,
    })

    maintenanceLogs.value = [newLog, ...maintenanceLogs.value]
    maintenanceEquipment.value = {
      ...maintenanceEquipment.value,
      status: newLog.statusAfter,
      statusLabel: newLog.statusAfterLabel,
      updatedAt: newLog.createdAt,
    }
    maintenanceNote.value = ''
    maintenanceSuccess.value = `Đã ghi nhận bảo trì và chuyển trạng thái sang "${newLog.statusAfterLabel}".`

    await Promise.all([loadEquipment(), refreshSummaryCatalog()])
  } catch (error: unknown) {
    maintenanceError.value = extractErrorMessage(error, 'Không thể ghi nhận bảo trì.')
  } finally {
    isSavingMaintenance.value = false
  }
}

async function openQrModal(item: EquipmentDto): Promise<void> {
  qrEquipment.value = item
  qrDataUrl.value = ''
  qrError.value = ''
  isGeneratingQr.value = true
  isQrModalOpen.value = true

  try {
    // BR-04: Mã QR tĩnh CHỈ mã hóa duy nhất equipment.code, tuyệt đối không chứa PII.
    const dataUrl = await QRCode.toDataURL(item.code, {
      width: 320,
      margin: 2,
      errorCorrectionLevel: 'H',
      color: {
        dark: '#0f172a',
        light: '#ffffff',
      },
    })
    qrDataUrl.value = dataUrl
  } catch {
    qrError.value = 'Không thể tạo hình ảnh mã QR. Vui lòng thử lại.'
  } finally {
    isGeneratingQr.value = false
  }
}

function closeQrModal(): void {
  isQrModalOpen.value = false
}

function handlePrintQr(): void {
  if (!qrDataUrl.value || typeof window === 'undefined') return
  window.print()
}

function handleKeydown(event: KeyboardEvent): void {
  if (event.key !== 'Escape') return
  if (isQrModalOpen.value) {
    closeQrModal()
  } else if (isMaintenanceModalOpen.value) {
    closeMaintenanceModal()
  } else if (isFormModalOpen.value) {
    closeFormModal()
  }
}

watch(isQrModalOpen, (open) => {
  if (typeof document === 'undefined') return
  if (open) {
    document.body.classList.add(QR_PRINT_BODY_CLASS)
  } else {
    document.body.classList.remove(QR_PRINT_BODY_CLASS)
  }
})

onMounted(() => {
  window.addEventListener('keydown', handleKeydown)
  void loadEquipment()
})

onBeforeUnmount(() => {
  window.removeEventListener('keydown', handleKeydown)
  if (typeof document !== 'undefined') {
    document.body.classList.remove(QR_PRINT_BODY_CLASS)
  }
})
</script>

<template>
  <div class="space-y-6">
    <!-- Header banner -->
    <div class="flex flex-col gap-4 sm:flex-row sm:items-center sm:justify-between">
      <div class="space-y-1">
        <div class="flex items-center gap-2">
          <Dumbbell class="h-5 w-5 text-emerald-600" aria-hidden="true" />
          <h2 class="text-xl font-bold tracking-tight text-slate-900">
            Danh mục thiết bị &amp; Mã QR tĩnh
          </h2>
        </div>
        <p class="text-sm text-slate-600">
          Quản lý 4 trạng thái thiết bị cố định (BR-02), nhật ký bảo trì và in mã QR tĩnh chỉ chứa
          mã thiết bị (BR-04). Không hỗ trợ trạng thái “bận” hoặc đặt chỗ máy tập.
        </p>
      </div>

      <div class="flex shrink-0 flex-wrap items-center gap-2">
        <UiButton variant="outline" :disabled="isLoading" @click="loadEquipment">
          <RefreshCw class="h-4 w-4" :class="isLoading ? 'animate-spin' : ''" aria-hidden="true" />
          <span>Làm mới</span>
        </UiButton>
        <UiButton @click="openCreateModal">
          <Plus class="h-4 w-4" aria-hidden="true" />
          <span>Thêm thiết bị</span>
        </UiButton>
      </div>
    </div>

    <!-- Status summary KPIs -->
    <div class="grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-5">
      <UiCard>
        <p class="text-xs font-medium text-slate-500">Tổng thiết bị</p>
        <p class="mt-1 text-2xl font-bold text-slate-900">{{ statusCounts.total }}</p>
      </UiCard>
      <UiCard>
        <p class="text-xs font-medium text-emerald-700">{{ EQUIPMENT_STATUS_LABELS.Available }}</p>
        <p class="mt-1 text-2xl font-bold text-emerald-700">{{ statusCounts.Available }}</p>
      </UiCard>
      <UiCard>
        <p class="text-xs font-medium text-amber-700">{{ EQUIPMENT_STATUS_LABELS.Maintenance }}</p>
        <p class="mt-1 text-2xl font-bold text-amber-700">{{ statusCounts.Maintenance }}</p>
      </UiCard>
      <UiCard>
        <p class="text-xs font-medium text-red-700">{{ EQUIPMENT_STATUS_LABELS.Broken }}</p>
        <p class="mt-1 text-2xl font-bold text-red-700">{{ statusCounts.Broken }}</p>
      </UiCard>
      <UiCard class="col-span-2 sm:col-span-1">
        <p class="text-xs font-medium text-slate-600">
          {{ EQUIPMENT_STATUS_LABELS.Decommissioned }}
        </p>
        <p class="mt-1 text-2xl font-bold text-slate-600">{{ statusCounts.Decommissioned }}</p>
      </UiCard>
    </div>

    <UiAlert v-if="pageError" variant="destructive" title="Không thể tải dữ liệu">
      {{ pageError }}
    </UiAlert>
    <UiAlert v-if="pageSuccess" variant="success">
      {{ pageSuccess }}
    </UiAlert>

    <!-- Filters -->
    <UiCard>
      <form class="grid grid-cols-1 gap-3 md:grid-cols-12 md:items-end" @submit.prevent="applyFilters">
        <div class="space-y-1.5 md:col-span-5">
          <label for="equipment-search" class="block text-xs font-semibold text-slate-700">
            Tìm kiếm
          </label>
          <div class="relative">
            <Search
              class="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400"
              aria-hidden="true"
            />
            <UiInput
              id="equipment-search"
              v-model="filterSearch"
              placeholder="Nhập mã máy, tên thiết bị, khu vực..."
              class="pl-9"
            />
          </div>
        </div>

        <div class="space-y-1.5 md:col-span-2">
          <label for="equipment-status" class="block text-xs font-semibold text-slate-700">
            Trạng thái
          </label>
          <select
            id="equipment-status"
            v-model="filterStatus"
            class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 transition-colors focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
            @change="applyFilters"
          >
            <option value="">Tất cả</option>
            <option
              v-for="opt in EQUIPMENT_STATUS_OPTIONS"
              :key="opt.value"
              :value="opt.value"
            >
              {{ opt.label }}
            </option>
          </select>
        </div>

        <div class="space-y-1.5 md:col-span-3">
          <label for="equipment-zone" class="block text-xs font-semibold text-slate-700">
            Khu vực
          </label>
          <select
            id="equipment-zone"
            v-model="filterZone"
            class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 transition-colors focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25"
            @change="applyFilters"
          >
            <option value="">Tất cả khu vực</option>
            <option v-for="zone in availableZones" :key="zone" :value="zone">
              {{ zone }}
            </option>
          </select>
        </div>

        <div class="flex gap-2 md:col-span-2">
          <UiButton type="submit" class="flex-1" :disabled="isLoading">
            Lọc
          </UiButton>
          <UiButton
            v-if="hasActiveFilters"
            type="button"
            variant="outline"
            :disabled="isLoading"
            @click="clearFilters"
          >
            Xóa
          </UiButton>
        </div>
      </form>
    </UiCard>

    <!-- Equipment table -->
    <UiCard class="overflow-hidden p-0">
      <template #header>
        <div class="flex items-center justify-between gap-2">
          <p class="text-sm font-semibold text-slate-900">
            Danh sách thiết bị ({{ equipmentList.length }})
          </p>
          <p v-if="hasActiveFilters" class="text-xs text-slate-500">Đang áp dụng bộ lọc</p>
        </div>
      </template>

      <div v-if="isLoading && equipmentList.length === 0" class="py-12 text-center text-sm text-slate-500">
        Đang tải danh mục thiết bị...
      </div>

      <div v-else-if="equipmentList.length === 0" class="py-12 text-center">
        <Dumbbell class="mx-auto h-10 w-10 text-slate-300" aria-hidden="true" />
        <p class="mt-3 text-sm font-semibold text-slate-700">Chưa có thiết bị phù hợp</p>
        <p class="mt-1 text-sm text-slate-500">
          {{
            hasActiveFilters
              ? 'Thử thay đổi bộ lọc hoặc xóa bộ lọc để xem toàn bộ danh mục.'
              : 'Nhấn "Thêm thiết bị" để tạo máy tập và sinh mã QR tĩnh đầu tiên.'
          }}
        </p>
        <UiButton v-if="!hasActiveFilters" class="mt-4" @click="openCreateModal">
          <Plus class="h-4 w-4" aria-hidden="true" />
          <span>Thêm thiết bị</span>
        </UiButton>
      </div>

      <div v-else class="-mx-5 -my-5 overflow-x-auto">
        <table class="min-w-full divide-y divide-slate-200 text-left text-sm">
          <thead class="bg-slate-50 text-xs font-semibold uppercase tracking-wide text-slate-600">
            <tr>
              <th scope="col" class="px-5 py-3.5 whitespace-nowrap">Mã thiết bị</th>
              <th scope="col" class="px-5 py-3.5">Tên thiết bị</th>
              <th scope="col" class="px-5 py-3.5 whitespace-nowrap">Khu vực</th>
              <th scope="col" class="px-5 py-3.5 whitespace-nowrap">Trạng thái</th>
              <th scope="col" class="px-5 py-3.5 whitespace-nowrap">Cập nhật</th>
              <th scope="col" class="px-5 py-3.5 text-right whitespace-nowrap">Thao tác</th>
            </tr>
          </thead>
          <tbody class="divide-y divide-slate-100 bg-white">
            <tr
              v-for="item in equipmentList"
              :key="item.id"
              class="transition-colors hover:bg-slate-50/70"
            >
              <td class="px-5 py-4 align-top whitespace-nowrap">
                <span
                  class="inline-flex rounded-md border border-slate-200 bg-slate-100 px-2.5 py-1 font-mono text-xs font-bold tracking-wide text-slate-900"
                >
                  {{ item.code }}
                </span>
              </td>
              <td class="px-5 py-4 align-top">
                <p class="font-semibold text-slate-900">{{ item.name }}</p>
                <p v-if="item.description" class="mt-0.5 line-clamp-2 max-w-md text-xs text-slate-500">
                  {{ item.description }}
                </p>
              </td>
              <td class="px-5 py-4 align-top whitespace-nowrap text-slate-700">
                {{ item.zone }}
              </td>
              <td class="px-5 py-4 align-top whitespace-nowrap">
                <UiBadge :variant="getEquipmentStatusVariant(item.status)">
                  {{ item.statusLabel || getEquipmentStatusLabel(item.status) }}
                </UiBadge>
              </td>
              <td class="px-5 py-4 align-top whitespace-nowrap text-xs text-slate-500">
                {{ formatDateTimeVi(item.updatedAt) }}
              </td>
              <td class="px-5 py-4 align-top text-right whitespace-nowrap">
                <div class="inline-flex items-center justify-end gap-1.5">
                  <UiButton
                    size="sm"
                    variant="outline"
                    :title="`Sửa ${item.code}`"
                    @click="openEditModal(item)"
                  >
                    <Edit3 class="h-3.5 w-3.5" aria-hidden="true" />
                    <span>Sửa</span>
                  </UiButton>
                  <UiButton
                    size="sm"
                    variant="outline"
                    :title="`Bảo trì ${item.code}`"
                    @click="openMaintenanceModal(item)"
                  >
                    <Wrench class="h-3.5 w-3.5" aria-hidden="true" />
                    <span>Bảo trì</span>
                  </UiButton>
                  <UiButton
                    size="sm"
                    variant="secondary"
                    :title="`In mã QR ${item.code}`"
                    @click="openQrModal(item)"
                  >
                    <QrCode class="h-3.5 w-3.5" aria-hidden="true" />
                    <span>In QR</span>
                  </UiButton>
                </div>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </UiCard>

    <!-- Create / Edit Modal -->
    <div
      v-if="isFormModalOpen"
      class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/60 p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="equipment-form-title"
      @click.self="closeFormModal"
    >
      <div class="w-full max-w-lg rounded-2xl border border-slate-200 bg-white shadow-2xl">
        <div class="flex items-center justify-between border-b border-slate-100 px-5 py-4">
          <h3 id="equipment-form-title" class="text-base font-bold text-slate-900">
            {{ formMode === 'create' ? 'Thêm thiết bị mới' : `Cập nhật thiết bị ${formCode}` }}
          </h3>
          <button
            type="button"
            class="flex h-9 w-9 cursor-pointer items-center justify-center rounded-lg text-slate-500 hover:bg-slate-100"
            aria-label="Đóng hộp thoại"
            @click="closeFormModal"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <form class="space-y-4 p-5" @submit.prevent="submitForm">
          <UiAlert v-if="formError" variant="destructive">
            {{ formError }}
          </UiAlert>

          <div class="space-y-1.5">
            <label for="eq-code" class="block text-sm font-medium text-slate-800">
              Mã thiết bị <span class="text-red-600">*</span>
            </label>
            <UiInput
              id="eq-code"
              v-model="formCode"
              :disabled="formMode === 'edit' || isSavingForm"
              placeholder="Ví dụ: TM-01, SQ-RACK-02"
              class="font-mono uppercase"
            />
            <p class="text-xs text-slate-500">
              {{
                formMode === 'create'
                  ? `Tự động chuẩn hóa in hoa (${normalizedFormCode || '—'}). Chỉ gồm A-Z, 0-9, '-' hoặc '_', tối đa 32 ký tự.`
                  : 'Mã thiết bị là duy nhất và gắn với mã QR tĩnh nên không thể chỉnh sửa.'
              }}
            </p>
          </div>

          <div class="space-y-1.5">
            <label for="eq-name" class="block text-sm font-medium text-slate-800">
              Tên thiết bị <span class="text-red-600">*</span>
            </label>
            <UiInput
              id="eq-name"
              v-model="formName"
              :disabled="isSavingForm"
              placeholder="Ví dụ: Máy chạy bộ Technogym Skillrun"
            />
          </div>

          <div class="space-y-1.5">
            <label for="eq-zone" class="block text-sm font-medium text-slate-800">
              Khu vực <span class="text-red-600">*</span>
            </label>
            <UiInput
              id="eq-zone"
              v-model="formZone"
              :disabled="isSavingForm"
              list="equipment-zone-suggestions"
              placeholder="Ví dụ: Khu Cardio, Khu Tạ nặng"
            />
            <datalist id="equipment-zone-suggestions">
              <option v-for="zone in availableZones" :key="zone" :value="zone" />
            </datalist>
          </div>

          <div class="space-y-1.5">
            <label for="eq-desc" class="block text-sm font-medium text-slate-800">
              Mô tả / vị trí chi tiết
            </label>
            <textarea
              id="eq-desc"
              v-model="formDescription"
              :disabled="isSavingForm"
              rows="3"
              maxlength="1000"
              placeholder="Ghi chú kỹ thuật, hướng dẫn an toàn hoặc vị trí cụ thể trong phòng tập..."
              class="flex w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2.5 text-sm text-slate-900 placeholder:text-slate-400 transition-colors focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25 disabled:cursor-not-allowed disabled:bg-slate-100 disabled:opacity-60"
            />
          </div>

          <p v-if="formMode === 'edit'" class="rounded-lg bg-slate-50 px-3 py-2 text-xs text-slate-600">
            Để thay đổi trạng thái thiết bị, vui lòng sử dụng nút <strong>Bảo trì</strong> để bắt
            buộc ghi nhận nhật ký chuyển trạng thái.
          </p>

          <div class="flex justify-end gap-2 border-t border-slate-100 pt-4">
            <UiButton variant="outline" :disabled="isSavingForm" @click="closeFormModal">
              Hủy
            </UiButton>
            <UiButton type="submit" :disabled="isSavingForm">
              {{ isSavingForm ? 'Đang lưu...' : formMode === 'create' ? 'Tạo thiết bị' : 'Lưu thay đổi' }}
            </UiButton>
          </div>
        </form>
      </div>
    </div>

    <!-- Maintenance & Status Change Modal -->
    <div
      v-if="isMaintenanceModalOpen && maintenanceEquipment"
      class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/60 p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="equipment-maint-title"
      @click.self="closeMaintenanceModal"
    >
      <div
        class="flex max-h-[90vh] w-full max-w-2xl flex-col overflow-hidden rounded-2xl border border-slate-200 bg-white shadow-2xl"
      >
        <div class="flex items-start justify-between gap-3 border-b border-slate-100 px-5 py-4">
          <div class="min-w-0 space-y-1">
            <h3 id="equipment-maint-title" class="text-base font-bold text-slate-900">
              Bảo trì &amp; Chuyển trạng thái — {{ maintenanceEquipment.code }}
            </h3>
            <div class="flex flex-wrap items-center gap-2 text-xs text-slate-600">
              <span class="font-medium text-slate-800">{{ maintenanceEquipment.name }}</span>
              <span>•</span>
              <span>{{ maintenanceEquipment.zone }}</span>
              <UiBadge :variant="getEquipmentStatusVariant(maintenanceEquipment.status)">
                {{ maintenanceEquipment.statusLabel || getEquipmentStatusLabel(maintenanceEquipment.status) }}
              </UiBadge>
            </div>
          </div>
          <button
            type="button"
            class="flex h-9 w-9 shrink-0 cursor-pointer items-center justify-center rounded-lg text-slate-500 hover:bg-slate-100"
            aria-label="Đóng hộp thoại bảo trì"
            @click="closeMaintenanceModal"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <div class="flex-1 space-y-6 overflow-y-auto p-5">
          <form class="space-y-4" @submit.prevent="submitMaintenance">
            <UiAlert v-if="maintenanceError" variant="destructive">
              {{ maintenanceError }}
            </UiAlert>
            <UiAlert v-if="maintenanceSuccess" variant="success">
              {{ maintenanceSuccess }}
            </UiAlert>

            <div class="space-y-1.5">
              <label for="maint-status" class="block text-sm font-medium text-slate-800">
                Trạng thái sau xử lý <span class="text-red-600">*</span>
              </label>
              <select
                id="maint-status"
                v-model="maintenanceStatusAfter"
                :disabled="isSavingMaintenance"
                class="flex min-h-11 w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2 text-sm text-slate-900 transition-colors focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25 disabled:cursor-not-allowed disabled:bg-slate-100"
              >
                <option
                  v-for="opt in EQUIPMENT_STATUS_OPTIONS"
                  :key="opt.value"
                  :value="opt.value"
                >
                  {{ opt.label }}
                </option>
              </select>
            </div>

            <UiAlert
              v-if="maintenanceStatusAfter === 'Decommissioned'"
              variant="warning"
              title="Lưu ý ngừng sử dụng thiết bị (BR-04)"
            >
              Khi chuyển sang <strong>Ngừng sử dụng</strong>, tra cứu mã QR thông thường sẽ hiển
              thị thông báo thiết bị đã ngừng sử dụng. Toàn bộ lịch sử bảo trì vẫn được giữ nguyên.
            </UiAlert>

            <div class="space-y-1.5">
              <div class="flex items-center justify-between gap-2">
                <label for="maint-note" class="block text-sm font-medium text-slate-800">
                  Ghi chú bảo trì <span class="text-red-600">*</span>
                </label>
                <span class="text-xs text-slate-400">{{ maintenanceNote.length }}/1000</span>
              </div>
              <textarea
                id="maint-note"
                v-model="maintenanceNote"
                :disabled="isSavingMaintenance"
                rows="3"
                maxlength="1000"
                placeholder="Mô tả hạng mục đã kiểm tra, linh kiện thay thế hoặc lý do hỏng/ngừng sử dụng..."
                class="flex w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2.5 text-sm text-slate-900 placeholder:text-slate-400 transition-colors focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-emerald-600/25 disabled:cursor-not-allowed disabled:bg-slate-100 disabled:opacity-60"
              />
            </div>

            <div class="flex justify-end gap-2">
              <UiButton variant="outline" :disabled="isSavingMaintenance" @click="closeMaintenanceModal">
                Đóng
              </UiButton>
              <UiButton type="submit" :disabled="isSavingMaintenance">
                <Wrench class="h-4 w-4" aria-hidden="true" />
                <span>{{ isSavingMaintenance ? 'Đang lưu...' : 'Ghi nhận bảo trì' }}</span>
              </UiButton>
            </div>
          </form>

          <!-- Maintenance history timeline -->
          <div class="space-y-3 border-t border-slate-200 pt-5">
            <div class="flex items-center gap-2">
              <History class="h-4 w-4 text-slate-600" aria-hidden="true" />
              <h4 class="text-sm font-bold text-slate-900">
                Lịch sử bảo trì ({{ maintenanceLogs.length }})
              </h4>
            </div>

            <UiAlert v-if="logsError" variant="destructive">
              {{ logsError }}
            </UiAlert>

            <div v-else-if="isLoadingLogs" class="py-6 text-center text-sm text-slate-500">
              Đang tải lịch sử bảo trì...
            </div>

            <p v-else-if="maintenanceLogs.length === 0" class="rounded-xl bg-slate-50 p-4 text-sm text-slate-500">
              Chưa có bản ghi bảo trì nào cho thiết bị này.
            </p>

            <ol v-else class="relative space-y-3 border-l-2 border-slate-200 pl-4">
              <li
                v-for="log in maintenanceLogs"
                :key="log.id"
                class="relative rounded-xl border border-slate-200 bg-slate-50/70 p-3.5"
              >
                <span
                  class="absolute -left-[1.35rem] top-4 h-3 w-3 rounded-full border-2 border-white bg-emerald-600"
                  aria-hidden="true"
                />
                <div class="flex flex-wrap items-center justify-between gap-2">
                  <div class="flex flex-wrap items-center gap-1.5">
                    <UiBadge :variant="getEquipmentStatusVariant(log.statusBefore)">
                      {{ log.statusBeforeLabel || getEquipmentStatusLabel(log.statusBefore) }}
                    </UiBadge>
                    <ArrowRight class="h-3.5 w-3.5 text-slate-400" aria-hidden="true" />
                    <UiBadge :variant="getEquipmentStatusVariant(log.statusAfter)">
                      {{ log.statusAfterLabel || getEquipmentStatusLabel(log.statusAfter) }}
                    </UiBadge>
                  </div>
                  <span class="inline-flex items-center gap-1 text-xs text-slate-500">
                    <Clock class="h-3.5 w-3.5" aria-hidden="true" />
                    {{ formatDateTimeVi(log.createdAt) }}
                  </span>
                </div>
                <p class="mt-2 whitespace-pre-wrap text-sm text-slate-800">{{ log.note }}</p>
                <p class="mt-1.5 text-xs text-slate-500">
                  Người thực hiện: <span class="font-medium text-slate-700">{{ log.actorName || 'Quản trị viên' }}</span>
                </p>
              </li>
            </ol>
          </div>
        </div>
      </div>
    </div>

    <!-- Static QR Print Modal -->
    <div
      v-if="isQrModalOpen && qrEquipment"
      class="equipment-qr-modal fixed inset-0 z-50 flex items-center justify-center bg-slate-950/60 p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="equipment-qr-title"
      @click.self="closeQrModal"
    >
      <div class="w-full max-w-md rounded-2xl border border-slate-200 bg-white shadow-2xl">
        <div class="equipment-qr-no-print flex items-center justify-between border-b border-slate-100 px-5 py-4">
          <h3 id="equipment-qr-title" class="text-base font-bold text-slate-900">
            Mã QR tĩnh thiết bị
          </h3>
          <button
            type="button"
            class="flex h-9 w-9 cursor-pointer items-center justify-center rounded-lg text-slate-500 hover:bg-slate-100"
            aria-label="Đóng hộp thoại mã QR"
            @click="closeQrModal"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <div class="space-y-4 p-5">
          <UiAlert
            v-if="qrEquipment.status === 'Decommissioned'"
            variant="warning"
            class="equipment-qr-no-print"
            title="Thiết bị đã ngừng sử dụng"
          >
            Khi quét mã QR này, hệ thống sẽ báo thiết bị đã ngừng sử dụng. Lịch sử bảo trì vẫn được
            lưu giữ đầy đủ.
          </UiAlert>

          <UiAlert v-if="qrError" variant="destructive" class="equipment-qr-no-print">
            {{ qrError }}
          </UiAlert>

          <!-- Printable Static QR Card -->
          <div
            class="equipment-qr-print-area flex flex-col items-center rounded-2xl border-2 border-slate-900 bg-white p-6 text-center"
          >
            <p class="text-xs font-bold tracking-[0.2em] text-emerald-700 uppercase">
              Smart Fitness
            </p>
            <p class="mt-0.5 text-[11px] font-medium text-slate-500">
              TEM NHÃN THIẾT BỊ PHÒNG TẬP
            </p>

            <div class="mt-4 flex h-64 w-64 items-center justify-center rounded-xl border border-slate-200 bg-white p-2">
              <span v-if="isGeneratingQr" class="text-xs text-slate-500">Đang tạo mã QR...</span>
              <img
                v-else-if="qrDataUrl"
                :src="qrDataUrl"
                :alt="`Mã QR tĩnh thiết bị ${qrEquipment.code}`"
                class="h-full w-full object-contain"
              />
            </div>

            <p class="mt-4 font-mono text-2xl font-extrabold tracking-widest text-slate-950">
              {{ qrEquipment.code }}
            </p>
            <p class="mt-1 text-base font-bold text-slate-900">{{ qrEquipment.name }}</p>
            <p class="mt-0.5 text-sm font-medium text-slate-600">{{ qrEquipment.zone }}</p>
            <p class="mt-3 border-t border-dashed border-slate-300 pt-2.5 text-xs text-slate-500">
              Quét mã để kiểm tra thông tin thiết bị
            </p>
          </div>

          <p class="equipment-qr-no-print text-center text-xs text-slate-500">
            Theo BR-04: Mã QR tĩnh chỉ mã hóa duy nhất chuỗi
            <span class="font-mono font-semibold text-slate-800">{{ qrEquipment.code }}</span>,
            không chứa thông tin cá nhân (PII).
          </p>

          <div class="equipment-qr-no-print flex justify-end gap-2 border-t border-slate-100 pt-4">
            <UiButton variant="outline" @click="closeQrModal">Đóng</UiButton>
            <UiButton :disabled="isGeneratingQr || !qrDataUrl" @click="handlePrintQr">
              <Printer class="h-4 w-4" aria-hidden="true" />
              <span>In mã QR</span>
            </UiButton>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>

<style>
@media print {
  @page {
    size: auto;
    margin: 12mm;
  }

  body.equipment-qr-print-mode * {
    visibility: hidden !important;
  }

  body.equipment-qr-print-mode .equipment-qr-print-area,
  body.equipment-qr-print-mode .equipment-qr-print-area * {
    visibility: visible !important;
  }

  body.equipment-qr-print-mode .equipment-qr-print-area {
    position: fixed !important;
    top: 50% !important;
    left: 50% !important;
    transform: translate(-50%, -50%) !important;
    width: 90mm !important;
    max-width: 100% !important;
    margin: 0 !important;
    padding: 8mm !important;
    border: 2px solid #0f172a !important;
    border-radius: 4mm !important;
    background: #ffffff !important;
    box-shadow: none !important;
    break-inside: avoid !important;
  }

  body.equipment-qr-print-mode .equipment-qr-no-print {
    display: none !important;
  }
}
</style>
