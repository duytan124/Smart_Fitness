<script setup lang="ts">
import {
  AlertTriangle,
  CalendarCheck,
  CalendarClock,
  CalendarDays,
  CheckCircle2,
  Clock,
  Info,
  Loader2,
  MessageSquare,
  RefreshCw,
  Search,
  UserCheck,
  UserX,
  X,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import { formatDateTimeVi, formatDateVi, formatVnd } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  getMySubscriptionsApi,
  type MemberSubscriptionsOverviewDto,
  type SubscriptionDto,
} from '@/services/billingApi'
import {
  FIXED_PT_SESSION_MINUTES,
  MAX_FREE_SLOT_RANGE_DAYS,
  canDisputeWithinDeadline,
  canEarlyCancelOrReschedule,
  canReportNoShow,
  cancelBookingApi,
  createBookingApi,
  disputeBookingApi,
  getBookingStatusLabelVi,
  getBookingStatusVariant,
  getPtFreeSlotsApi,
  getVietnamDateInputValue,
  listBookingsApi,
  memberConfirmBookingApi,
  reportPtNoShowApi,
  rescheduleBookingApi,
  type FreeSlotDto,
  type PtBookingDto,
  type PtFreeSlotsResponse,
} from '@/services/bookingApi'

const loading = ref(true)
const loadingSlots = ref(false)
const bookingSlotKey = ref('')
const actingBookingId = ref('')

const errorMessage = ref('')
const successMessage = ref('')

const overview = ref<MemberSubscriptionsOverviewDto | null>(null)
const selectedPtId = ref('')
const fromDate = ref(getVietnamDateInputValue(0))
const toDate = ref(getVietnamDateInputValue(6))
const freeSlotsResponse = ref<PtFreeSlotsResponse | null>(null)
const bookings = ref<PtBookingDto[]>([])

type MemberTextActionMode = 'cancel' | 'dispute' | 'pt-noshow'
const textModalMode = ref<MemberTextActionMode | null>(null)
const textModalBooking = ref<PtBookingDto | null>(null)
const textModalInput = ref('')
const textModalError = ref('')

const rescheduleBooking = ref<PtBookingDto | null>(null)
const rescheduleFromDate = ref(getVietnamDateInputValue(0))
const rescheduleToDate = ref(getVietnamDateInputValue(6))
const rescheduleSlots = ref<FreeSlotDto[]>([])
const loadingRescheduleSlots = ref(false)
const rescheduleError = ref('')

const activePtSubscriptions = computed<SubscriptionDto[]>(() => {
  if (!overview.value) return []
  const nowMs = Date.now()
  return overview.value.ptSubscriptions.filter(
    (s) =>
      s.effectiveStatus === 'Active' &&
      Boolean(s.assignedPtId) &&
      new Date(s.endAt).getTime() > nowMs,
  )
})

const selectedPtSummary = computed<SubscriptionDto | null>(() => {
  if (!selectedPtId.value) return activePtSubscriptions.value[0] ?? null
  return activePtSubscriptions.value.find((s) => s.assignedPtId === selectedPtId.value) ?? null
})

const uniqueAssignedPts = computed(() => {
  const seen = new Map<
    string,
    { ptId: string; ptName: string; remaining: number; held: number; used: number; total: number }
  >()
  for (const sub of activePtSubscriptions.value) {
    if (!sub.assignedPtId) continue
    const existing = seen.get(sub.assignedPtId)
    const remaining = sub.remainingSessions ?? Math.max(0, (sub.totalSessions ?? 0) - sub.usedSessions - sub.heldSessions)
    if (existing) {
      existing.remaining += remaining
      existing.held += sub.heldSessions
      existing.used += sub.usedSessions
      existing.total += sub.totalSessions ?? 0
    } else {
      seen.set(sub.assignedPtId, {
        ptId: sub.assignedPtId,
        ptName: sub.assignedPtName || 'Huấn luyện viên',
        remaining,
        held: sub.heldSessions,
        used: sub.usedSessions,
        total: sub.totalSessions ?? 0,
      })
    }
  }
  return Array.from(seen.values())
})

const groupedSlots = computed(() => {
  const map = new Map<string, FreeSlotDto[]>()
  for (const slot of freeSlotsResponse.value?.slots ?? []) {
    const list = map.get(slot.vietnamDate) ?? []
    list.push(slot)
    map.set(slot.vietnamDate, list)
  }
  return Array.from(map.entries()).map(([date, slots]) => ({
    date,
    label: formatDateVi(`${date}T00:00:00+07:00`),
    slots,
  }))
})

function extractError(error: unknown, fallback: string): string {
  if (error instanceof ApiError) {
    return error.message
  }
  return fallback
}

async function fetchFreeSlots(): Promise<void> {
  if (!selectedPtId.value) {
    freeSlotsResponse.value = null
    return
  }

  loadingSlots.value = true
  errorMessage.value = ''
  try {
    freeSlotsResponse.value = await getPtFreeSlotsApi(
      selectedPtId.value,
      fromDate.value,
      toDate.value,
    )
  } catch (error) {
    freeSlotsResponse.value = null
    errorMessage.value = extractError(
      error,
      'Không thể tải danh sách khung giờ trống của huấn luyện viên.',
    )
  } finally {
    loadingSlots.value = false
  }
}

async function loadAll(): Promise<void> {
  loading.value = true
  errorMessage.value = ''
  try {
    const [subRes, bookingRes] = await Promise.all([getMySubscriptionsApi(), listBookingsApi()])
    overview.value = subRes
    bookings.value = bookingRes

    if (!selectedPtId.value && uniqueAssignedPts.value.length > 0) {
      selectedPtId.value = uniqueAssignedPts.value[0].ptId
    }

    if (selectedPtId.value) {
      await fetchFreeSlots()
    }
  } catch (error) {
    errorMessage.value = extractError(error, 'Không thể tải dữ liệu đặt lịch tập PT.')
  } finally {
    loading.value = false
  }
}

async function refreshAfterMutation(): Promise<void> {
  await Promise.all([
    getMySubscriptionsApi().then((res) => {
      overview.value = res
    }),
    listBookingsApi().then((res) => {
      bookings.value = res
    }),
    selectedPtId.value ? fetchFreeSlots() : Promise.resolve(),
  ])
}

async function handleBookSlot(slot: FreeSlotDto): Promise<void> {
  if (!selectedPtId.value) return
  bookingSlotKey.value = slot.startAt
  errorMessage.value = ''
  successMessage.value = ''

  try {
    const created = await createBookingApi({
      ptId: selectedPtId.value,
      startAt: slot.startAt,
    })
    successMessage.value = `Đã gửi yêu cầu đặt lịch ${slot.localStartTime}–${slot.localEndTime} ngày ${formatDateVi(`${slot.vietnamDate}T00:00:00+07:00`)}. Đang chờ ${created.ptName} duyệt.`
    await refreshAfterMutation()
  } catch (error) {
    errorMessage.value = extractError(error, 'Không thể đặt khung giờ này. Vui lòng thử lại.')
  } finally {
    bookingSlotKey.value = ''
  }
}

function openTextModal(mode: MemberTextActionMode, booking: PtBookingDto): void {
  textModalMode.value = mode
  textModalBooking.value = booking
  textModalInput.value = ''
  textModalError.value = ''
}

function closeTextModal(): void {
  textModalMode.value = null
  textModalBooking.value = null
  textModalInput.value = ''
  textModalError.value = ''
}

async function confirmTextModal(): Promise<void> {
  const mode = textModalMode.value
  const target = textModalBooking.value
  if (!mode || !target) return

  const text = textModalInput.value.trim()
  if ((mode === 'dispute' || mode === 'pt-noshow') && !text) {
    textModalError.value =
      mode === 'dispute'
        ? 'Vui lòng nhập lý do khiếu nại.'
        : 'Vui lòng nhập lý do báo huấn luyện viên vắng mặt.'
    return
  }

  actingBookingId.value = target.id
  textModalError.value = ''
  errorMessage.value = ''
  successMessage.value = ''
  try {
    if (mode === 'cancel') {
      const updated = await cancelBookingApi(target.id, text || null)
      successMessage.value =
        updated.status === 'LateCancelled'
          ? 'Đã hủy muộn lịch tập (trong vòng 3 giờ). Hệ thống đã trừ 1 buổi.'
          : 'Đã hủy lịch tập thành công và không bị mất buổi.'
    } else if (mode === 'dispute') {
      await disputeBookingApi(target.id, text)
      successMessage.value = 'Đã gửi khiếu nại. Quản trị viên sẽ xem xét và phản hồi.'
    } else {
      await reportPtNoShowApi(target.id, text)
      successMessage.value =
        'Đã ghi nhận báo cáo huấn luyện viên vắng mặt. Quản trị viên sẽ kiểm tra và xử lý.'
    }
    closeTextModal()
    await refreshAfterMutation()
  } catch (error) {
    textModalError.value = extractError(error, 'Không thể thực hiện thao tác này.')
  } finally {
    actingBookingId.value = ''
  }
}

async function handleMemberConfirm(booking: PtBookingDto): Promise<void> {
  actingBookingId.value = booking.id
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await memberConfirmBookingApi(booking.id)
    successMessage.value = `Đã xác nhận hoàn thành buổi tập cùng ${booking.ptName}.`
    await refreshAfterMutation()
  } catch (error) {
    errorMessage.value = extractError(error, 'Không thể xác nhận hoàn thành buổi tập.')
  } finally {
    actingBookingId.value = ''
  }
}

const groupedRescheduleSlots = computed(() => {
  const map = new Map<string, FreeSlotDto[]>()
  for (const slot of rescheduleSlots.value) {
    const list = map.get(slot.vietnamDate) ?? []
    list.push(slot)
    map.set(slot.vietnamDate, list)
  }
  return Array.from(map.entries()).map(([date, slots]) => ({
    date,
    label: formatDateVi(`${date}T00:00:00+07:00`),
    slots,
  }))
})

async function fetchRescheduleSlots(): Promise<void> {
  const target = rescheduleBooking.value
  if (!target) return

  loadingRescheduleSlots.value = true
  rescheduleError.value = ''
  try {
    const res = await getPtFreeSlotsApi(
      target.ptId,
      rescheduleFromDate.value,
      rescheduleToDate.value,
    )
    rescheduleSlots.value = res.slots
  } catch (error) {
    rescheduleSlots.value = []
    rescheduleError.value = extractError(error, 'Không thể tải khung giờ trống để đổi lịch.')
  } finally {
    loadingRescheduleSlots.value = false
  }
}

function openRescheduleModal(booking: PtBookingDto): void {
  rescheduleBooking.value = booking
  rescheduleFromDate.value = getVietnamDateInputValue(0)
  rescheduleToDate.value = getVietnamDateInputValue(6)
  rescheduleSlots.value = []
  rescheduleError.value = ''
  void fetchRescheduleSlots()
}

function closeRescheduleModal(): void {
  rescheduleBooking.value = null
  rescheduleSlots.value = []
  rescheduleError.value = ''
}

async function confirmReschedule(slot: FreeSlotDto): Promise<void> {
  const target = rescheduleBooking.value
  if (!target) return

  actingBookingId.value = target.id
  rescheduleError.value = ''
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await rescheduleBookingApi(target.id, slot.startAt)
    successMessage.value = `Đã đổi lịch sang ${slot.localStartTime}–${slot.localEndTime} ngày ${formatDateVi(`${slot.vietnamDate}T00:00:00+07:00`)}. Đang chờ huấn luyện viên duyệt lại.`
    closeRescheduleModal()
    await refreshAfterMutation()
  } catch (error) {
    rescheduleError.value = extractError(error, 'Không thể đổi sang khung giờ này.')
  } finally {
    actingBookingId.value = ''
  }
}

function isLateCancelWarning(booking: PtBookingDto): boolean {
  return booking.status === 'Approved' && !canEarlyCancelOrReschedule(booking.startAt)
}

onMounted(() => {
  void loadAll()
})
</script>

<template>
  <div class="space-y-5">
    <!-- Top Info -->
    <div class="flex flex-wrap items-center justify-between gap-2">
      <div>
        <h2 class="text-xl font-bold text-slate-900">Đặt lịch tập PT 120 phút</h2>
        <p class="mt-0.5 text-xs text-slate-600">
          Chọn huấn luyện viên phụ trách và khung giờ trống phù hợp (múi giờ Asia/Ho_Chi_Minh).
        </p>
      </div>
      <div class="flex flex-wrap items-center gap-2">
        <UiButton as-child variant="outline" size="sm">
          <RouterLink to="/member/chat">
            <MessageSquare class="h-4 w-4" aria-hidden="true" />
            <span>Chat với PT</span>
          </RouterLink>
        </UiButton>
        <UiButton variant="outline" size="sm" :disabled="loading" @click="loadAll">
          <RefreshCw :class="['h-4 w-4', loading && 'animate-spin']" aria-hidden="true" />
          <span>Làm mới</span>
        </UiButton>
      </div>
    </div>

    <UiAlert variant="info" title="Quy định thời lượng buổi tập">
      <template #icon>
        <Info class="mt-0.5 h-5 w-5 shrink-0" aria-hidden="true" />
      </template>
      Mỗi buổi tập cùng huấn luyện viên (PT) cố định <strong>{{ FIXED_PT_SESSION_MINUTES }} phút</strong>
      và cần đặt trước tối thiểu 1 giờ để PT duyệt. <strong>Buổi tự tập của hội viên không bị giới hạn 120 phút.</strong>
    </UiAlert>

    <UiAlert variant="warning" title="Lưu ý quy tắc hủy &amp; đổi lịch">
      <template #icon>
        <AlertTriangle class="mt-0.5 h-5 w-5 shrink-0" aria-hidden="true" />
      </template>
      <strong>Hủy trước 3 giờ không mất buổi; hủy trong vòng 3 giờ sẽ trừ 1 buổi</strong>
      (chỉ được đổi lịch trước giờ bắt đầu tối thiểu 3 giờ).
    </UiAlert>

    <UiAlert v-if="errorMessage" variant="destructive" title="Chưa thể thực hiện">
      {{ errorMessage }}
    </UiAlert>
    <UiAlert v-if="successMessage" variant="success" title="Đặt lịch thành công">
      {{ successMessage }}
    </UiAlert>

    <div v-if="loading" class="flex items-center justify-center gap-2 py-12 text-slate-500">
      <Loader2 class="h-5 w-5 animate-spin" aria-hidden="true" />
      <span class="text-sm">Đang tải gói PT và lịch trống...</span>
    </div>

    <template v-else>
      <!-- No active PT package -->
      <UiCard v-if="uniqueAssignedPts.length === 0" class="space-y-3 text-center">
        <p class="text-sm text-slate-700">
          Bạn chưa có gói PT đang hoạt động với huấn luyện viên phụ trách.
        </p>
        <div>
          <UiButton as-child size="mobile">
            <RouterLink to="/member/plans">Xem &amp; mua gói PT</RouterLink>
          </UiButton>
        </div>
      </UiCard>

      <template v-else>
        <!-- Assigned PT + Session balance -->
        <UiCard class="space-y-4">
          <div class="flex items-center gap-2">
            <UserCheck class="h-5 w-5 text-emerald-600" aria-hidden="true" />
            <h3 class="text-base font-bold text-slate-900">Huấn luyện viên &amp; số buổi PT</h3>
          </div>

          <div class="grid gap-3 sm:grid-cols-2">
            <button
              v-for="pt in uniqueAssignedPts"
              :key="pt.ptId"
              type="button"
              :class="[
                'rounded-xl border p-3.5 text-left transition-colors',
                selectedPtId === pt.ptId
                  ? 'border-emerald-500 bg-emerald-50/70'
                  : 'border-slate-200 bg-white hover:border-slate-300',
              ]"
              @click="
                selectedPtId = pt.ptId;
                void fetchFreeSlots()
              "
            >
              <p class="font-bold text-slate-900">{{ pt.ptName }}</p>
              <p class="mt-1 text-xs text-slate-600">
                Còn khả dụng:
                <strong class="text-emerald-700">{{ pt.remaining }} buổi</strong> · Đang giữ:
                <strong class="text-amber-700">{{ pt.held }}</strong> · Đã dùng:
                <strong>{{ pt.used }}/{{ pt.total }}</strong>
              </p>
            </button>
          </div>

          <p v-if="selectedPtSummary" class="text-xs text-slate-500">
            Hạn sử dụng gói hiện tại: <strong>{{ formatDateVi(selectedPtSummary.endAt) }}</strong>
            <span v-if="freeSlotsResponse">
              · Đơn giá buổi hiện tại:
              <strong>{{ formatVnd(freeSlotsResponse.sessionRateVnd) }}</strong>
            </span>
          </p>
        </UiCard>

        <!-- Date Range & Free Slots -->
        <UiCard class="space-y-4">
          <div class="flex items-center gap-2">
            <CalendarDays class="h-5 w-5 text-emerald-600" aria-hidden="true" />
            <h3 class="text-base font-bold text-slate-900">Chọn khung giờ trống 120 phút</h3>
          </div>

          <form
            class="grid gap-3 sm:grid-cols-3"
            @submit.prevent="fetchFreeSlots"
          >
            <label class="space-y-1 text-xs font-medium text-slate-700">
              <span>Từ ngày</span>
              <input
                v-model="fromDate"
                type="date"
                required
                class="h-10 w-full rounded-lg border border-slate-300 bg-white px-2.5 text-sm focus:border-emerald-600 focus:outline-none"
              />
            </label>
            <label class="space-y-1 text-xs font-medium text-slate-700">
              <span>Đến ngày (tối đa {{ MAX_FREE_SLOT_RANGE_DAYS }} ngày)</span>
              <input
                v-model="toDate"
                type="date"
                required
                class="h-10 w-full rounded-lg border border-slate-300 bg-white px-2.5 text-sm focus:border-emerald-600 focus:outline-none"
              />
            </label>
            <div class="flex items-end">
              <UiButton type="submit" class="w-full" :disabled="loadingSlots">
                <Loader2 v-if="loadingSlots" class="h-4 w-4 animate-spin" aria-hidden="true" />
                <Search v-else class="h-4 w-4" aria-hidden="true" />
                <span>Tìm khung giờ</span>
              </UiButton>
            </div>
          </form>

          <div
            v-if="loadingSlots"
            class="flex items-center justify-center gap-2 py-8 text-slate-500"
          >
            <Loader2 class="h-4 w-4 animate-spin" aria-hidden="true" />
            <span class="text-sm">Đang tìm khung giờ trống...</span>
          </div>

          <p
            v-else-if="groupedSlots.length === 0"
            class="rounded-xl border border-dashed border-slate-200 py-8 text-center text-sm text-slate-500"
          >
            Không có khung giờ trống nào trong khoảng ngày đã chọn. Hãy thử chọn ngày khác.
          </p>

          <div v-else class="space-y-4">
            <div v-for="group in groupedSlots" :key="group.date" class="space-y-2">
              <h4 class="text-sm font-bold text-slate-800">Ngày {{ group.label }}</h4>
              <div class="grid grid-cols-2 gap-2 sm:grid-cols-3">
                <button
                  v-for="slot in group.slots"
                  :key="slot.startAt"
                  type="button"
                  :disabled="bookingSlotKey === slot.startAt"
                  class="flex min-h-12 flex-col items-center justify-center rounded-xl border border-emerald-200 bg-emerald-50/60 px-3 py-2 text-center transition-colors hover:border-emerald-500 hover:bg-emerald-100 disabled:opacity-60"
                  @click="handleBookSlot(slot)"
                >
                  <span class="flex items-center gap-1 text-sm font-bold text-emerald-900">
                    <Loader2
                      v-if="bookingSlotKey === slot.startAt"
                      class="h-3.5 w-3.5 animate-spin"
                      aria-hidden="true"
                    />
                    <Clock v-else class="h-3.5 w-3.5" aria-hidden="true" />
                    <span>{{ slot.localStartTime }}–{{ slot.localEndTime }}</span>
                  </span>
                  <span class="text-[11px] text-emerald-700">Đặt ngay · 120 phút</span>
                </button>
              </div>
            </div>
          </div>
        </UiCard>
      </template>

      <!-- Member's Bookings -->
      <UiCard class="space-y-4">
        <div class="flex items-center gap-2">
          <CalendarCheck class="h-5 w-5 text-slate-700" aria-hidden="true" />
          <h3 class="text-base font-bold text-slate-900">Lịch tập PT của bạn</h3>
          <UiBadge variant="secondary">{{ bookings.length }}</UiBadge>
        </div>

        <p
          v-if="bookings.length === 0"
          class="rounded-xl border border-dashed border-slate-200 py-8 text-center text-sm text-slate-500"
        >
          Bạn chưa có lịch tập PT nào.
        </p>

        <div v-else class="space-y-2.5">
          <div
            v-for="booking in bookings"
            :key="booking.id"
            class="space-y-2.5 rounded-xl border border-slate-200 bg-white p-3.5"
          >
            <div class="flex flex-col gap-2 sm:flex-row sm:items-start sm:justify-between">
              <div class="space-y-0.5">
                <p class="text-sm font-bold text-slate-900">{{ booking.ptName }}</p>
                <p class="text-xs text-slate-600">
                  {{ formatDateTimeVi(booking.startAt) }} – {{ formatDateTimeVi(booking.endAt) }}
                  ({{ booking.durationMinutes }} phút)
                </p>
                <p v-if="booking.cancelReason" class="text-xs text-red-600">
                  Lý do hủy: {{ booking.cancelReason }}
                </p>
                <p v-if="booking.disputeReason" class="text-xs text-amber-700">
                  Nội dung khiếu nại/báo cáo: {{ booking.disputeReason }}
                </p>
                <p v-if="booking.adminResolutionNote" class="text-xs text-emerald-700">
                  Kết quả xử lý: {{ booking.adminResolutionNote }}
                </p>
                <p
                  v-if="
                    booking.status === 'PtCompletedPendingMember' &&
                    booking.memberConfirmDeadlineAt
                  "
                  class="text-xs font-medium text-amber-700"
                >
                  Hạn xác nhận / khiếu nại: {{ formatDateTimeVi(booking.memberConfirmDeadlineAt) }}
                </p>
                <p
                  v-if="booking.status === 'MemberNoShow' && booking.disputeDeadlineAt"
                  class="text-xs font-medium text-amber-700"
                >
                  Hạn khiếu nại: {{ formatDateTimeVi(booking.disputeDeadlineAt) }}
                </p>
                <p class="text-[11px] text-slate-500">
                  Đơn giá snapshot: {{ formatVnd(booking.sessionRateSnapshotVnd) }}
                  <span v-if="booking.holdSessionActive"> · Đang tạm giữ 1 buổi</span>
                </p>
              </div>
              <UiBadge
                :variant="getBookingStatusVariant(booking.status)"
                class="self-start sm:self-center"
              >
                {{ booking.statusLabel || getBookingStatusLabelVi(booking.status) }}
              </UiBadge>
            </div>

            <!-- Action buttons per status -->
            <div
              v-if="
                booking.status === 'Pending' ||
                booking.status === 'Approved' ||
                booking.status === 'PtCompletedPendingMember' ||
                booking.status === 'MemberNoShow'
              "
              class="flex flex-wrap items-center gap-2 border-t border-slate-100 pt-2.5"
            >
              <template v-if="booking.status === 'Pending' || booking.status === 'Approved'">
                <UiButton
                  v-if="canEarlyCancelOrReschedule(booking.startAt)"
                  variant="outline"
                  size="sm"
                  :disabled="actingBookingId === booking.id"
                  @click="openRescheduleModal(booking)"
                >
                  <CalendarClock class="h-4 w-4" aria-hidden="true" />
                  <span>Đổi lịch ≥3h</span>
                </UiButton>
                <UiButton
                  variant="outline"
                  size="sm"
                  :disabled="actingBookingId === booking.id"
                  @click="openTextModal('cancel', booking)"
                >
                  <X class="h-4 w-4 text-red-600" aria-hidden="true" />
                  <span class="text-red-700">
                    {{ isLateCancelWarning(booking) ? 'Hủy (trừ 1 buổi)' : 'Hủy' }}
                  </span>
                </UiButton>
                <UiButton
                  v-if="booking.status === 'Approved' && canReportNoShow(booking.startAt)"
                  variant="outline"
                  size="sm"
                  :disabled="actingBookingId === booking.id"
                  @click="openTextModal('pt-noshow', booking)"
                >
                  <UserX class="h-4 w-4 text-amber-700" aria-hidden="true" />
                  <span class="text-amber-800">Báo PT vắng mặt</span>
                </UiButton>
              </template>

              <template v-else-if="booking.status === 'PtCompletedPendingMember'">
                <UiButton
                  size="sm"
                  :disabled="actingBookingId === booking.id"
                  @click="handleMemberConfirm(booking)"
                >
                  <Loader2
                    v-if="actingBookingId === booking.id"
                    class="h-4 w-4 animate-spin"
                    aria-hidden="true"
                  />
                  <CheckCircle2 v-else class="h-4 w-4" aria-hidden="true" />
                  <span>Xác nhận hoàn thành</span>
                </UiButton>
                <UiButton
                  variant="outline"
                  size="sm"
                  :disabled="
                    actingBookingId === booking.id ||
                    !canDisputeWithinDeadline(booking.memberConfirmDeadlineAt)
                  "
                  @click="openTextModal('dispute', booking)"
                >
                  <AlertTriangle class="h-4 w-4 text-amber-700" aria-hidden="true" />
                  <span class="text-amber-800">Khiếu nại</span>
                </UiButton>
              </template>

              <template v-else-if="booking.status === 'MemberNoShow'">
                <UiButton
                  variant="outline"
                  size="sm"
                  :disabled="
                    actingBookingId === booking.id ||
                    !canDisputeWithinDeadline(booking.disputeDeadlineAt)
                  "
                  @click="openTextModal('dispute', booking)"
                >
                  <AlertTriangle class="h-4 w-4 text-amber-700" aria-hidden="true" />
                  <span class="text-amber-800">Khiếu nại</span>
                </UiButton>
              </template>
            </div>
          </div>
        </div>
      </UiCard>
    </template>

    <!-- Cancel / Dispute / Report PT No-Show Modal -->
    <div
      v-if="textModalBooking && textModalMode"
      class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/50 p-4"
      role="dialog"
      aria-modal="true"
      aria-label="Thao tác lịch tập PT"
    >
      <UiCard class="w-full max-w-md space-y-4">
        <div>
          <h3 class="text-lg font-bold text-slate-900">
            {{
              textModalMode === 'cancel'
                ? 'Hủy lịch tập PT'
                : textModalMode === 'dispute'
                  ? 'Khiếu nại buổi tập PT'
                  : 'Báo huấn luyện viên vắng mặt'
            }}
          </h3>
          <p class="mt-1 text-sm text-slate-600">
            PT <strong>{{ textModalBooking.ptName }}</strong> ·
            {{ formatDateTimeVi(textModalBooking.startAt) }} –
            {{ formatDateTimeVi(textModalBooking.endAt) }}.
          </p>
        </div>

        <UiAlert v-if="textModalMode === 'cancel' && isLateCancelWarning(textModalBooking)" variant="destructive">
          Lịch tập còn dưới <strong>3 giờ</strong> trước giờ bắt đầu. Hủy muộn sẽ
          <strong>bị trừ 1 buổi</strong> trong gói PT của bạn.
        </UiAlert>
        <UiAlert v-else-if="textModalMode === 'cancel'" variant="info">
          Hủy lịch trước 3 giờ (hoặc lịch đang chờ duyệt) sẽ <strong>không mất buổi</strong>.
        </UiAlert>
        <UiAlert v-else-if="textModalMode === 'pt-noshow'" variant="warning">
          Buổi tập sẽ tạm giữ cho đến khi Quản trị viên xác minh và hoàn buổi hoặc ghi nhận vi
          phạm PT.
        </UiAlert>
        <UiAlert v-else variant="warning">
          Khiếu nại của bạn sẽ được chuyển đến Quản trị viên để đối chiếu và phân xử công bằng.
        </UiAlert>

        <label class="block space-y-1.5 text-sm font-medium text-slate-700">
          <span>
            {{
              textModalMode === 'cancel'
                ? 'Lý do hủy (tùy chọn)'
                : textModalMode === 'dispute'
                  ? 'Lý do khiếu nại (bắt buộc)'
                  : 'Lý do báo PT vắng mặt (bắt buộc)'
            }}
          </span>
          <textarea
            v-model="textModalInput"
            rows="3"
            maxlength="500"
            :required="textModalMode !== 'cancel'"
            class="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm focus:border-slate-900 focus:outline-none"
            :placeholder="
              textModalMode === 'cancel'
                ? 'Ví dụ: Có việc bận đột xuất...'
                : textModalMode === 'dispute'
                  ? 'Mô tả chi tiết lý do bạn khiếu nại buổi tập này...'
                  : 'Ví dụ: Đã chờ 20 phút tại phòng tập nhưng PT chưa xuất hiện...'
            "
          />
        </label>

        <UiAlert v-if="textModalError" variant="destructive">
          {{ textModalError }}
        </UiAlert>

        <div class="flex justify-end gap-2">
          <UiButton variant="outline" @click="closeTextModal">Đóng</UiButton>
          <UiButton
            :variant="textModalMode === 'cancel' ? 'destructive' : 'default'"
            :disabled="actingBookingId === textModalBooking.id"
            @click="confirmTextModal"
          >
            <Loader2
              v-if="actingBookingId === textModalBooking.id"
              class="h-4 w-4 animate-spin"
              aria-hidden="true"
            />
            <span>
              {{
                textModalMode === 'cancel'
                  ? 'Xác nhận hủy'
                  : textModalMode === 'dispute'
                    ? 'Gửi khiếu nại'
                    : 'Gửi báo cáo'
              }}
            </span>
          </UiButton>
        </div>
      </UiCard>
    </div>

    <!-- Reschedule Modal -->
    <div
      v-if="rescheduleBooking"
      class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/50 p-4"
      role="dialog"
      aria-modal="true"
      aria-label="Đổi lịch tập PT"
    >
      <UiCard class="max-h-[90vh] w-full max-w-lg space-y-4 overflow-y-auto">
        <div class="flex items-start justify-between gap-2">
          <div>
            <h3 class="text-lg font-bold text-slate-900">Đổi lịch tập PT</h3>
            <p class="mt-0.5 text-sm text-slate-600">
              Lịch hiện tại: <strong>{{ formatDateTimeVi(rescheduleBooking.startAt) }}</strong> cùng
              {{ rescheduleBooking.ptName }}. Sau khi đổi, lịch sẽ cần PT duyệt lại.
            </p>
          </div>
          <button
            type="button"
            class="rounded-lg p-1 text-slate-400 hover:bg-slate-100 hover:text-slate-700"
            aria-label="Đóng cửa sổ đổi lịch"
            @click="closeRescheduleModal"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <form class="grid gap-2 sm:grid-cols-3" @submit.prevent="fetchRescheduleSlots">
          <label class="space-y-1 text-xs font-medium text-slate-700">
            <span>Từ ngày</span>
            <input
              v-model="rescheduleFromDate"
              type="date"
              required
              class="h-10 w-full rounded-lg border border-slate-300 bg-white px-2 text-sm"
            />
          </label>
          <label class="space-y-1 text-xs font-medium text-slate-700">
            <span>Đến ngày</span>
            <input
              v-model="rescheduleToDate"
              type="date"
              required
              class="h-10 w-full rounded-lg border border-slate-300 bg-white px-2 text-sm"
            />
          </label>
          <div class="flex items-end">
            <UiButton type="submit" class="w-full" :disabled="loadingRescheduleSlots">
              <Loader2 v-if="loadingRescheduleSlots" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <Search v-else class="h-4 w-4" aria-hidden="true" />
              <span>Tìm giờ mới</span>
            </UiButton>
          </div>
        </form>

        <UiAlert v-if="rescheduleError" variant="destructive">
          {{ rescheduleError }}
        </UiAlert>

        <div
          v-if="loadingRescheduleSlots"
          class="flex items-center justify-center gap-2 py-6 text-slate-500"
        >
          <Loader2 class="h-4 w-4 animate-spin" aria-hidden="true" />
          <span class="text-sm">Đang tải khung giờ trống...</span>
        </div>

        <p
          v-else-if="groupedRescheduleSlots.length === 0"
          class="rounded-xl border border-dashed border-slate-200 py-6 text-center text-sm text-slate-500"
        >
          Không có khung giờ trống nào trong khoảng ngày đã chọn.
        </p>

        <div v-else class="space-y-3">
          <div v-for="group in groupedRescheduleSlots" :key="group.date" class="space-y-1.5">
            <p class="text-xs font-bold text-slate-700">Ngày {{ group.label }}</p>
            <div class="grid grid-cols-2 gap-2">
              <button
                v-for="slot in group.slots"
                :key="slot.startAt"
                type="button"
                :disabled="actingBookingId === rescheduleBooking.id"
                class="flex min-h-11 items-center justify-center gap-1 rounded-lg border border-emerald-200 bg-emerald-50/70 px-2.5 py-2 text-xs font-bold text-emerald-900 transition-colors hover:border-emerald-500 hover:bg-emerald-100 disabled:opacity-60"
                @click="confirmReschedule(slot)"
              >
                <Clock class="h-3.5 w-3.5" aria-hidden="true" />
                <span>{{ slot.localStartTime }}–{{ slot.localEndTime }}</span>
              </button>
            </div>
          </div>
        </div>

        <div class="flex justify-end">
          <UiButton variant="outline" @click="closeRescheduleModal">Đóng</UiButton>
        </div>
      </UiCard>
    </div>
  </div>
</template>
