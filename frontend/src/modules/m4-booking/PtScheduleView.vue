<script setup lang="ts">
import {
  Ban,
  CalendarClock,
  CalendarDays,
  Check,
  Clock,
  Loader2,
  Plus,
  RefreshCw,
  Save,
  Trash2,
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
  WEEKDAY_ORDER,
  addPtBlockedSlotApi,
  approveBookingApi,
  deletePtBlockedSlotApi,
  getBookingStatusLabelVi,
  getBookingStatusVariant,
  getPtAvailabilityApi,
  getVietnamDateInputValue,
  listBookingsApi,
  listPtBlockedSlotsApi,
  rejectBookingApi,
  replacePtAvailabilityApi,
  vietnamLocalDateTimeToIso,
  type PtBlockedSlotDto,
  type PtBookingDto,
  type PtWeeklyAvailabilityItem,
} from '@/services/bookingApi'

interface EditableWindow {
  key: string
  dayOfWeek: number
  startTime: string
  endTime: string
  isActive: boolean
}

const loading = ref(true)
const savingAvailability = ref(false)
const addingBlocked = ref(false)
const deletingBlockedId = ref('')
const actingBookingId = ref('')

const errorMessage = ref('')
const successMessage = ref('')

const dayEnabled = ref<Record<number, boolean>>({
  0: false,
  1: true,
  2: true,
  3: true,
  4: true,
  5: true,
  6: false,
})
const windows = ref<EditableWindow[]>([])
const blockedSlots = ref<PtBlockedSlotDto[]>([])
const bookings = ref<PtBookingDto[]>([])

const newBlockedStart = ref(`${getVietnamDateInputValue(1)}T12:00`)
const newBlockedEnd = ref(`${getVietnamDateInputValue(1)}T14:00`)
const newBlockedReason = ref('')

const rejectModalBooking = ref<PtBookingDto | null>(null)
const rejectReason = ref('')
const rejectError = ref('')

let windowKeySeq = 1
function nextWindowKey(): string {
  windowKeySeq += 1
  return `w-${windowKeySeq}`
}

function normalizeTimeInput(raw: string): string {
  if (!raw) return '08:00'
  return raw.slice(0, 5)
}

function toApiTime(raw: string): string {
  const hhmm = normalizeTimeInput(raw)
  return `${hhmm}:00`
}

function windowsForDay(dayOfWeek: number): EditableWindow[] {
  return windows.value.filter((w) => w.dayOfWeek === dayOfWeek)
}

function addWindow(dayOfWeek: number): void {
  dayEnabled.value[dayOfWeek] = true
  windows.value.push({
    key: nextWindowKey(),
    dayOfWeek,
    startTime: '08:00',
    endTime: '18:00',
    isActive: true,
  })
}

function removeWindow(key: string): void {
  windows.value = windows.value.filter((w) => w.key !== key)
}

function onToggleDay(dayOfWeek: number, checked: boolean): void {
  dayEnabled.value[dayOfWeek] = checked
  if (checked && windowsForDay(dayOfWeek).length === 0) {
    windows.value.push({
      key: nextWindowKey(),
      dayOfWeek,
      startTime: '08:00',
      endTime: '18:00',
      isActive: true,
    })
  }
}

const pendingBookings = computed(() =>
  bookings.value
    .filter((b) => b.status === 'Pending')
    .sort((a, b) => new Date(a.startAt).getTime() - new Date(b.startAt).getTime()),
)

const upcomingApprovedBookings = computed(() => {
  const nowMs = Date.now()
  return bookings.value
    .filter((b) => b.status === 'Approved' && new Date(b.endAt).getTime() >= nowMs)
    .sort((a, b) => new Date(a.startAt).getTime() - new Date(b.startAt).getTime())
})

const otherBookings = computed(() =>
  bookings.value
    .filter(
      (b) =>
        b.status !== 'Pending' &&
        !(b.status === 'Approved' && new Date(b.endAt).getTime() >= Date.now()),
    )
    .slice(0, 15),
)

function extractError(error: unknown, fallback: string): string {
  if (error instanceof ApiError) {
    return error.message
  }
  return fallback
}

async function loadAll(): Promise<void> {
  loading.value = true
  errorMessage.value = ''
  try {
    const [availRes, blockedRes, bookingRes] = await Promise.all([
      getPtAvailabilityApi(),
      listPtBlockedSlotsApi(),
      listBookingsApi(),
    ])

    const enabledMap: Record<number, boolean> = {
      0: false,
      1: false,
      2: false,
      3: false,
      4: false,
      5: false,
      6: false,
    }
    const mappedWindows: EditableWindow[] = availRes.map((a) => {
      if (a.isActive) {
        enabledMap[a.dayOfWeek] = true
      }
      return {
        key: a.id || nextWindowKey(),
        dayOfWeek: a.dayOfWeek,
        startTime: normalizeTimeInput(a.startTime),
        endTime: normalizeTimeInput(a.endTime),
        isActive: a.isActive,
      }
    })
    dayEnabled.value = enabledMap
    windows.value = mappedWindows
    blockedSlots.value = blockedRes
    bookings.value = bookingRes
  } catch (error) {
    errorMessage.value = extractError(
      error,
      'Không thể tải lịch dạy và khung giờ rảnh. Vui lòng thử lại.',
    )
  } finally {
    loading.value = false
  }
}

async function saveAvailability(): Promise<void> {
  savingAvailability.value = true
  errorMessage.value = ''
  successMessage.value = ''
  try {
    const payload: PtWeeklyAvailabilityItem[] = []
    for (const day of WEEKDAY_ORDER) {
      if (!dayEnabled.value[day.dayOfWeek]) {
        continue
      }
      const dayWindows = windowsForDay(day.dayOfWeek)
      for (const w of dayWindows) {
        payload.push({
          dayOfWeek: day.dayOfWeek,
          startTime: toApiTime(w.startTime),
          endTime: toApiTime(w.endTime),
          isActive: true,
        })
      }
    }

    const updated = await replacePtAvailabilityApi(payload)
    windows.value = updated.map((a) => ({
      key: a.id || nextWindowKey(),
      dayOfWeek: a.dayOfWeek,
      startTime: normalizeTimeInput(a.startTime),
      endTime: normalizeTimeInput(a.endTime),
      isActive: a.isActive,
    }))
    successMessage.value = 'Đã lưu lịch rảnh hàng tuần thành công.'
  } catch (error) {
    errorMessage.value = extractError(
      error,
      'Không thể lưu lịch rảnh. Vui lòng kiểm tra các khung giờ không bị chồng lấp.',
    )
  } finally {
    savingAvailability.value = false
  }
}

async function handleAddBlockedSlot(): Promise<void> {
  errorMessage.value = ''
  successMessage.value = ''

  const startIso = vietnamLocalDateTimeToIso(newBlockedStart.value)
  const endIso = vietnamLocalDateTimeToIso(newBlockedEnd.value)
  if (!startIso || !endIso) {
    errorMessage.value = 'Vui lòng chọn đầy đủ thời gian bắt đầu và kết thúc khung bận.'
    return
  }

  addingBlocked.value = true
  try {
    const created = await addPtBlockedSlotApi({
      startAt: startIso,
      endAt: endIso,
      reason: newBlockedReason.value.trim() || null,
    })
    blockedSlots.value = [...blockedSlots.value, created].sort(
      (a, b) => new Date(a.startAt).getTime() - new Date(b.startAt).getTime(),
    )
    newBlockedReason.value = ''
    successMessage.value = 'Đã thêm khung giờ bận đột xuất.'
  } catch (error) {
    errorMessage.value = extractError(error, 'Không thể thêm khung giờ bận. Vui lòng thử lại.')
  } finally {
    addingBlocked.value = false
  }
}

async function handleDeleteBlockedSlot(slotId: string): Promise<void> {
  deletingBlockedId.value = slotId
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await deletePtBlockedSlotApi(slotId)
    blockedSlots.value = blockedSlots.value.filter((s) => s.id !== slotId)
    successMessage.value = 'Đã xóa khung giờ bận.'
  } catch (error) {
    errorMessage.value = extractError(error, 'Không thể xóa khung giờ bận.')
  } finally {
    deletingBlockedId.value = ''
  }
}

async function handleApprove(booking: PtBookingDto): Promise<void> {
  actingBookingId.value = booking.id
  errorMessage.value = ''
  successMessage.value = ''
  try {
    const updated = await approveBookingApi(booking.id)
    bookings.value = bookings.value.map((b) => (b.id === updated.id ? updated : b))
    successMessage.value = `Đã duyệt lịch tập của hội viên ${updated.memberName}.`
  } catch (error) {
    errorMessage.value = extractError(error, 'Không thể duyệt lịch tập.')
  } finally {
    actingBookingId.value = ''
  }
}

function openRejectModal(booking: PtBookingDto): void {
  rejectModalBooking.value = booking
  rejectReason.value = ''
  rejectError.value = ''
}

function closeRejectModal(): void {
  rejectModalBooking.value = null
  rejectReason.value = ''
  rejectError.value = ''
}

async function confirmReject(): Promise<void> {
  const target = rejectModalBooking.value
  if (!target) return

  actingBookingId.value = target.id
  rejectError.value = ''
  errorMessage.value = ''
  successMessage.value = ''
  try {
    const updated = await rejectBookingApi(target.id, rejectReason.value.trim() || null)
    bookings.value = bookings.value.map((b) => (b.id === updated.id ? updated : b))
    successMessage.value = `Đã từ chối lịch tập của hội viên ${updated.memberName} và hoàn lại buổi tạm giữ.`
    closeRejectModal()
  } catch (error) {
    rejectError.value = extractError(error, 'Không thể từ chối lịch tập.')
  } finally {
    actingBookingId.value = ''
  }
}

onMounted(() => {
  void loadAll()
})
</script>

<template>
  <div class="space-y-6">
    <!-- Header Banner -->
    <div class="flex flex-wrap items-center justify-between gap-3">
      <div>
        <h2 class="text-xl font-bold text-slate-900">Quản lý lịch dạy &amp; ca PT 120 phút</h2>
        <p class="mt-0.5 text-sm text-slate-600">
          Mỗi buổi tập PT cố định <strong>120 phút</strong> theo múi giờ
          <strong>Asia/Ho_Chi_Minh</strong>. Các ca liền kề (ví dụ 08:00–10:00 và 10:00–12:00)
          được phép đặt liên tiếp.
        </p>
      </div>
      <UiButton variant="outline" size="sm" :disabled="loading" @click="loadAll">
        <RefreshCw :class="['h-4 w-4', loading && 'animate-spin']" aria-hidden="true" />
        <span>Làm mới</span>
      </UiButton>
    </div>

    <UiAlert v-if="errorMessage" variant="destructive" title="Có lỗi xảy ra">
      {{ errorMessage }}
    </UiAlert>
    <UiAlert v-if="successMessage" variant="success" title="Thành công">
      {{ successMessage }}
    </UiAlert>

    <div v-if="loading" class="flex items-center justify-center gap-2 py-12 text-slate-500">
      <Loader2 class="h-5 w-5 animate-spin" aria-hidden="true" />
      <span class="text-sm">Đang tải lịch dạy của bạn...</span>
    </div>

    <template v-else>
      <!-- Pending Queue -->
      <UiCard>
        <div class="flex flex-wrap items-center justify-between gap-2 pb-4">
          <div class="flex items-center gap-2">
            <CalendarClock class="h-5 w-5 text-amber-600" aria-hidden="true" />
            <h3 class="text-base font-bold text-slate-900">Hàng đợi chờ duyệt</h3>
            <UiBadge variant="warning">{{ pendingBookings.length }}</UiBadge>
          </div>
          <p class="text-xs text-slate-500">
            Lịch chờ duyệt tự động hết hạn trước giờ tập 1 giờ hoặc sau 24 giờ kể từ lúc tạo.
          </p>
        </div>

        <p
          v-if="pendingBookings.length === 0"
          class="rounded-xl border border-dashed border-slate-200 py-8 text-center text-sm text-slate-500"
        >
          Hiện không có lịch đặt nào đang chờ duyệt.
        </p>

        <div v-else class="space-y-3">
          <div
            v-for="booking in pendingBookings"
            :key="booking.id"
            class="flex flex-col gap-3 rounded-xl border border-amber-200 bg-amber-50/50 p-4 sm:flex-row sm:items-center sm:justify-between"
          >
            <div class="space-y-1">
              <div class="flex flex-wrap items-center gap-2">
                <span class="text-sm font-bold text-slate-900">{{ booking.memberName }}</span>
                <UiBadge :variant="getBookingStatusVariant(booking.status)">
                  {{ booking.statusLabel || getBookingStatusLabelVi(booking.status) }}
                </UiBadge>
              </div>
              <p class="flex items-center gap-1.5 text-sm text-slate-700">
                <Clock class="h-4 w-4 text-slate-500" aria-hidden="true" />
                <span>
                  {{ formatDateTimeVi(booking.startAt) }} –
                  {{ formatDateTimeVi(booking.endAt) }} ({{ booking.durationMinutes }} phút)
                </span>
              </p>
              <p class="text-xs text-slate-500">
                Đơn giá snapshot: <strong>{{ formatVnd(booking.sessionRateSnapshotVnd) }}</strong>
              </p>
            </div>

            <div class="flex shrink-0 items-center gap-2">
              <UiButton
                size="sm"
                :disabled="actingBookingId === booking.id"
                @click="handleApprove(booking)"
              >
                <Loader2
                  v-if="actingBookingId === booking.id"
                  class="h-4 w-4 animate-spin"
                  aria-hidden="true"
                />
                <Check v-else class="h-4 w-4" aria-hidden="true" />
                <span>Duyệt</span>
              </UiButton>
              <UiButton
                variant="outline"
                size="sm"
                :disabled="actingBookingId === booking.id"
                @click="openRejectModal(booking)"
              >
                <X class="h-4 w-4 text-red-600" aria-hidden="true" />
                <span class="text-red-700">Từ chối</span>
              </UiButton>
            </div>
          </div>
        </div>
      </UiCard>

      <!-- Upcoming Approved Bookings -->
      <UiCard>
        <div class="flex items-center gap-2 pb-4">
          <CalendarDays class="h-5 w-5 text-emerald-600" aria-hidden="true" />
          <h3 class="text-base font-bold text-slate-900">Lịch dạy đã duyệt sắp tới</h3>
          <UiBadge variant="success">{{ upcomingApprovedBookings.length }}</UiBadge>
        </div>

        <p
          v-if="upcomingApprovedBookings.length === 0"
          class="rounded-xl border border-dashed border-slate-200 py-8 text-center text-sm text-slate-500"
        >
          Chưa có buổi tập đã duyệt nào sắp diễn ra.
        </p>

        <div v-else class="grid gap-3 md:grid-cols-2">
          <div
            v-for="booking in upcomingApprovedBookings"
            :key="booking.id"
            class="rounded-xl border border-emerald-200 bg-emerald-50/40 p-4"
          >
            <div class="flex items-center justify-between gap-2">
              <p class="font-semibold text-slate-900">{{ booking.memberName }}</p>
              <UiBadge variant="success">
                {{ booking.statusLabel || getBookingStatusLabelVi(booking.status) }}
              </UiBadge>
            </div>
            <p class="mt-1.5 text-sm text-slate-700">
              {{ formatDateTimeVi(booking.startAt) }} – {{ formatDateTimeVi(booking.endAt) }}
            </p>
            <p class="mt-1 text-xs text-slate-500">
              {{ booking.durationMinutes }} phút · Đơn giá
              {{ formatVnd(booking.sessionRateSnapshotVnd) }}
            </p>
          </div>
        </div>
      </UiCard>

      <!-- Weekly Availability Editor -->
      <UiCard>
        <div class="flex flex-wrap items-center justify-between gap-3 pb-4">
          <div>
            <h3 class="text-base font-bold text-slate-900">Lịch rảnh hàng tuần</h3>
            <p class="text-xs text-slate-500">
              Bật ngày làm việc và thiết lập một hoặc nhiều khung giờ không chồng lấp.
            </p>
          </div>
          <UiButton :disabled="savingAvailability" @click="saveAvailability">
            <Loader2 v-if="savingAvailability" class="h-4 w-4 animate-spin" aria-hidden="true" />
            <Save v-else class="h-4 w-4" aria-hidden="true" />
            <span>Lưu lịch rảnh</span>
          </UiButton>
        </div>

        <div class="divide-y divide-slate-100">
          <div
            v-for="day in WEEKDAY_ORDER"
            :key="day.dayOfWeek"
            class="flex flex-col gap-3 py-3 sm:flex-row sm:items-start"
          >
            <label class="flex w-36 shrink-0 cursor-pointer items-center gap-2.5 pt-1.5">
              <input
                type="checkbox"
                class="h-4.5 w-4.5 rounded border-slate-300 text-amber-600 focus:ring-amber-500"
                :checked="dayEnabled[day.dayOfWeek]"
                @change="
                  onToggleDay(day.dayOfWeek, ($event.target as HTMLInputElement).checked)
                "
              />
              <span class="text-sm font-semibold text-slate-800">{{ day.label }}</span>
            </label>

            <div class="flex-1 space-y-2">
              <template v-if="dayEnabled[day.dayOfWeek]">
                <div
                  v-for="w in windowsForDay(day.dayOfWeek)"
                  :key="w.key"
                  class="flex flex-wrap items-center gap-2"
                >
                  <input
                    v-model="w.startTime"
                    type="time"
                    class="h-10 rounded-lg border border-slate-300 bg-white px-2.5 text-sm focus:border-amber-500 focus:outline-none"
                    :aria-label="`Giờ bắt đầu ${day.label}`"
                  />
                  <span class="text-xs font-medium text-slate-500">đến</span>
                  <input
                    v-model="w.endTime"
                    type="time"
                    class="h-10 rounded-lg border border-slate-300 bg-white px-2.5 text-sm focus:border-amber-500 focus:outline-none"
                    :aria-label="`Giờ kết thúc ${day.label}`"
                  />
                  <button
                    type="button"
                    class="flex h-10 w-10 items-center justify-center rounded-lg text-slate-400 transition-colors hover:bg-red-50 hover:text-red-600"
                    :aria-label="`Xóa khung giờ ${day.label}`"
                    @click="removeWindow(w.key)"
                  >
                    <Trash2 class="h-4 w-4" aria-hidden="true" />
                  </button>
                </div>

                <button
                  type="button"
                  class="inline-flex items-center gap-1 rounded-lg px-2 py-1 text-xs font-medium text-amber-700 hover:bg-amber-50"
                  @click="addWindow(day.dayOfWeek)"
                >
                  <Plus class="h-3.5 w-3.5" aria-hidden="true" />
                  <span>Thêm khung giờ</span>
                </button>
              </template>
              <p v-else class="pt-1.5 text-xs italic text-slate-400">Nghỉ</p>
            </div>
          </div>
        </div>
      </UiCard>

      <!-- Blocked Slots Manager -->
      <UiCard>
        <div class="flex items-center gap-2 pb-4">
          <Ban class="h-5 w-5 text-red-600" aria-hidden="true" />
          <h3 class="text-base font-bold text-slate-900">Khung giờ bận đột xuất</h3>
        </div>

        <form class="grid gap-3 pb-5 sm:grid-cols-2 lg:grid-cols-4" @submit.prevent="handleAddBlockedSlot">
          <label class="space-y-1 text-xs font-medium text-slate-700">
            <span>Từ thời điểm (VN)</span>
            <input
              v-model="newBlockedStart"
              type="datetime-local"
              required
              class="h-10 w-full rounded-lg border border-slate-300 bg-white px-2.5 text-sm focus:border-slate-900 focus:outline-none"
            />
          </label>
          <label class="space-y-1 text-xs font-medium text-slate-700">
            <span>Đến thời điểm (VN)</span>
            <input
              v-model="newBlockedEnd"
              type="datetime-local"
              required
              class="h-10 w-full rounded-lg border border-slate-300 bg-white px-2.5 text-sm focus:border-slate-900 focus:outline-none"
            />
          </label>
          <label class="space-y-1 text-xs font-medium text-slate-700">
            <span>Lý do (tùy chọn)</span>
            <UiInput v-model="newBlockedReason" placeholder="Ví dụ: Họp đội ngũ, nghỉ phép" />
          </label>
          <div class="flex items-end">
            <UiButton type="submit" class="w-full" :disabled="addingBlocked">
              <Loader2 v-if="addingBlocked" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <Plus v-else class="h-4 w-4" aria-hidden="true" />
              <span>Chặn khung giờ</span>
            </UiButton>
          </div>
        </form>

        <p
          v-if="blockedSlots.length === 0"
          class="rounded-xl border border-dashed border-slate-200 py-6 text-center text-sm text-slate-500"
        >
          Chưa có khung giờ bận đột xuất nào.
        </p>

        <ul v-else class="space-y-2">
          <li
            v-for="slot in blockedSlots"
            :key="slot.id"
            class="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-slate-200 bg-slate-50 px-4 py-3"
          >
            <div>
              <p class="text-sm font-medium text-slate-900">
                {{ formatDateTimeVi(slot.startAt) }} – {{ formatDateTimeVi(slot.endAt) }}
              </p>
              <p v-if="slot.reason" class="text-xs text-slate-500">{{ slot.reason }}</p>
            </div>
            <UiButton
              variant="ghost"
              size="sm"
              :disabled="deletingBlockedId === slot.id"
              @click="handleDeleteBlockedSlot(slot.id)"
            >
              <Trash2 class="h-4 w-4 text-red-600" aria-hidden="true" />
              <span class="text-red-600">Xóa</span>
            </UiButton>
          </li>
        </ul>
      </UiCard>

      <!-- Recent History -->
      <UiCard v-if="otherBookings.length > 0">
        <h3 class="pb-3 text-base font-bold text-slate-900">Lịch sử đặt lịch gần đây</h3>
        <div class="space-y-2">
          <div
            v-for="booking in otherBookings"
            :key="booking.id"
            class="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-slate-100 bg-slate-50/70 px-4 py-2.5 text-sm"
          >
            <div>
              <p class="font-medium text-slate-900">{{ booking.memberName }}</p>
              <p class="text-xs text-slate-500">
                {{ formatDateTimeVi(booking.startAt) }} – {{ formatDateTimeVi(booking.endAt) }}
                <span v-if="booking.cancelReason"> · {{ booking.cancelReason }}</span>
              </p>
            </div>
            <UiBadge :variant="getBookingStatusVariant(booking.status)">
              {{ booking.statusLabel || getBookingStatusLabelVi(booking.status) }}
            </UiBadge>
          </div>
        </div>
      </UiCard>
    </template>

    <!-- Reject Modal -->
    <div
      v-if="rejectModalBooking"
      class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/50 p-4"
      role="dialog"
      aria-modal="true"
      aria-label="Từ chối lịch tập PT"
    >
      <UiCard class="w-full max-w-md space-y-4">
        <div>
          <h3 class="text-lg font-bold text-slate-900">Từ chối lịch tập PT</h3>
          <p class="mt-1 text-sm text-slate-600">
            Hội viên <strong>{{ rejectModalBooking.memberName }}</strong> ·
            {{ formatDateTimeVi(rejectModalBooking.startAt) }}. Buổi tập đang tạm giữ sẽ được hoàn
            lại vào gói PT của hội viên.
          </p>
        </div>

        <label class="block space-y-1.5 text-sm font-medium text-slate-700">
          <span>Lý do từ chối (tùy chọn)</span>
          <textarea
            v-model="rejectReason"
            rows="3"
            maxlength="500"
            class="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm focus:border-slate-900 focus:outline-none"
            placeholder="Ví dụ: Đang bận dạy ca đột xuất, vui lòng chọn khung giờ khác..."
          />
        </label>

        <UiAlert v-if="rejectError" variant="destructive">
          {{ rejectError }}
        </UiAlert>

        <div class="flex justify-end gap-2">
          <UiButton variant="outline" @click="closeRejectModal">Hủy</UiButton>
          <UiButton
            variant="destructive"
            :disabled="actingBookingId === rejectModalBooking.id"
            @click="confirmReject"
          >
            <Loader2
              v-if="actingBookingId === rejectModalBooking.id"
              class="h-4 w-4 animate-spin"
              aria-hidden="true"
            />
            <span>Xác nhận từ chối</span>
          </UiButton>
        </div>
      </UiCard>
    </div>
  </div>
</template>
