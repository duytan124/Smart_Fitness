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
import MemberBottomSheet from '@/modules/member-pwa/components/MemberBottomSheet.vue'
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

type BookingTab = 'book' | 'mine'

const activeTab = ref<BookingTab>('book')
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
    const remaining =
      sub.remainingSessions ?? Math.max(0, (sub.totalSessions ?? 0) - sub.usedSessions - sub.heldSessions)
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

function statusBadgeClass(status: string): string {
  switch (status) {
    case 'Approved':
    case 'Completed':
      return 'border-[#c8f135]/40 bg-[#c8f135]/15 text-[#c8f135]'
    case 'Pending':
    case 'PtCompletedPendingMember':
      return 'border-amber-400/35 bg-amber-400/15 text-amber-200'
    case 'PtNoShowPendingResolution':
    case 'DisputedPendingResolution':
      return 'border-orange-400/40 bg-orange-500/18 text-orange-200'
    case 'Rejected':
    case 'Cancelled':
    case 'LateCancelled':
    case 'MemberNoShow':
    case 'PtNoShow':
    case 'Disputed':
      return 'border-rose-400/35 bg-rose-500/16 text-rose-200'
    case 'ExpiredApproval':
    default:
      return 'border-white/14 bg-white/[0.07] text-white/75'
  }
}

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
      const firstPt = uniqueAssignedPts.value[0]
      if (firstPt) {
        selectedPtId.value = firstPt.ptId
      }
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
    activeTab.value = 'mine'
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
  <div class="space-y-4 pt-3">
    <!-- Quick Actions Bar -->
    <div class="flex items-center justify-between gap-2">
      <RouterLink
        to="/member/chat"
        class="inline-flex min-h-11 items-center gap-2 rounded-full border border-white/12 bg-[#14181e] px-4 text-xs font-bold text-white transition hover:border-[#2bc4ff]/45"
      >
        <MessageSquare class="h-4 w-4 text-[#2bc4ff]" aria-hidden="true" />
        <span>Chat với PT</span>
      </RouterLink>
      <button
        type="button"
        class="inline-flex min-h-11 cursor-pointer items-center gap-1.5 rounded-full border border-white/12 bg-[#14181e] px-4 text-xs font-bold text-white/85 transition hover:text-white disabled:opacity-50"
        :disabled="loading"
        @click="loadAll"
      >
        <RefreshCw :class="['h-3.5 w-3.5', loading && 'animate-spin']" aria-hidden="true" />
        <span>Làm mới</span>
      </button>
    </div>

    <!-- Compact Rules Notice -->
    <div class="space-y-2 rounded-[1.5rem] border border-white/8 bg-[#14181e] p-3.5 text-xs leading-relaxed">
      <p class="flex items-start gap-2 text-white/75">
        <Info class="mt-0.5 h-3.5 w-3.5 shrink-0 text-[#2bc4ff]" aria-hidden="true" />
        <span>
          Mỗi buổi PT cố định <strong class="text-white">{{ FIXED_PT_SESSION_MINUTES }} phút</strong>
          (đặt trước ≥ 1 giờ). <strong class="text-white">Tự tập không giới hạn 120 phút.</strong>
        </span>
      </p>
      <p class="flex items-start gap-2 text-amber-100/90">
        <AlertTriangle class="mt-0.5 h-3.5 w-3.5 shrink-0 text-amber-300" aria-hidden="true" />
        <span>
          <strong>Hủy trước 3 giờ không mất buổi; hủy trong vòng 3 giờ sẽ trừ 1 buổi</strong>
          (đổi lịch trước giờ bắt đầu ≥ 3 giờ).
        </span>
      </p>
    </div>

    <!-- Feedback Banners -->
    <div
      v-if="errorMessage"
      role="alert"
      class="flex items-start gap-2 rounded-2xl border border-rose-400/35 bg-rose-500/14 px-4 py-3 text-xs font-semibold text-rose-200"
    >
      <AlertTriangle class="mt-0.5 h-4 w-4 shrink-0 text-rose-300" aria-hidden="true" />
      <span>{{ errorMessage }}</span>
    </div>
    <div
      v-if="successMessage"
      role="status"
      class="flex items-start gap-2 rounded-2xl border border-[#c8f135]/35 bg-[#c8f135]/12 px-4 py-3 text-xs font-semibold text-[#d7fa5a]"
    >
      <CheckCircle2 class="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
      <span>{{ successMessage }}</span>
    </div>

    <!-- Loading Skeleton -->
    <div v-if="loading" class="space-y-3" aria-label="Đang tải gói PT và lịch trống">
      <div class="h-12 animate-pulse rounded-full bg-[#14181e]" />
      <div class="h-28 animate-pulse rounded-[1.6rem] bg-[#14181e]" />
      <div class="h-44 animate-pulse rounded-[1.6rem] bg-[#14181e]" />
    </div>

    <template v-else>
      <!-- Tab Switcher -->
      <div
        role="tablist"
        aria-label="Phân mục đặt lịch PT"
        class="grid grid-cols-2 gap-1 rounded-full border border-white/10 bg-[#14181e] p-1"
      >
        <button
          type="button"
          role="tab"
          :aria-selected="activeTab === 'book'"
          class="flex min-h-11 cursor-pointer items-center justify-center rounded-full text-xs font-extrabold whitespace-nowrap transition"
          :class="
            activeTab === 'book'
              ? 'bg-[#c8f135] text-[#0b0e11] shadow-[0_0_16px_rgba(200,241,53,0.28)]'
              : 'text-white/65 hover:text-white'
          "
          @click="activeTab = 'book'"
        >
          Đặt lịch mới
        </button>
        <button
          type="button"
          role="tab"
          :aria-selected="activeTab === 'mine'"
          class="flex min-h-11 cursor-pointer items-center justify-center gap-1.5 rounded-full text-xs font-extrabold whitespace-nowrap transition"
          :class="
            activeTab === 'mine'
              ? 'bg-[#c8f135] text-[#0b0e11] shadow-[0_0_16px_rgba(200,241,53,0.28)]'
              : 'text-white/65 hover:text-white'
          "
          @click="activeTab = 'mine'"
        >
          <span>Lịch của tôi</span>
          <span
            v-if="bookings.length > 0"
            class="flex h-4.5 min-w-4.5 items-center justify-center rounded-full px-1 text-[10px] font-black tabular-nums"
            :class="
              activeTab === 'mine' ? 'bg-[#0b0e11] text-[#c8f135]' : 'bg-white/12 text-white'
            "
          >
            {{ bookings.length }}
          </span>
        </button>
      </div>

      <!-- TAB 1: BOOK NEW SLOT -->
      <div v-if="activeTab === 'book'" class="space-y-4">
        <section
          v-if="uniqueAssignedPts.length === 0"
          class="space-y-3 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-6 text-center"
        >
          <p class="text-sm font-semibold text-white/80">
            Bạn chưa có gói PT đang hoạt động với huấn luyện viên phụ trách.
          </p>
          <RouterLink
            to="/member/plans"
            class="inline-flex min-h-12 items-center justify-center rounded-full bg-[#c8f135] px-6 text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e]"
          >
            Xem &amp; mua gói PT
          </RouterLink>
        </section>

        <template v-else>
          <!-- PT Selector -->
          <section class="space-y-3 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-4">
            <div class="flex items-center gap-2">
              <UserCheck class="h-4.5 w-4.5 text-[#c8f135]" aria-hidden="true" />
              <h2 class="text-sm font-extrabold text-white">Huấn luyện viên &amp; số buổi PT</h2>
            </div>

            <div class="space-y-2">
              <button
                v-for="pt in uniqueAssignedPts"
                :key="pt.ptId"
                type="button"
                class="w-full cursor-pointer rounded-2xl border p-3.5 text-left transition"
                :class="
                  selectedPtId === pt.ptId
                    ? 'border-[#c8f135] bg-[#182217]'
                    : 'border-white/10 bg-white/[0.03] hover:border-white/20'
                "
                @click="
                  selectedPtId = pt.ptId;
                  void fetchFreeSlots()
                "
              >
                <div class="flex items-center justify-between gap-2">
                  <p class="text-sm font-extrabold text-white">{{ pt.ptName }}</p>
                  <span
                    class="rounded-full bg-[#c8f135]/15 px-2.5 py-0.5 text-[11px] font-black text-[#c8f135] tabular-nums"
                  >
                    Còn {{ pt.remaining }} buổi
                  </span>
                </div>
                <p class="mt-1 text-xs text-white/55 tabular-nums">
                  Đang giữ: <strong class="text-amber-200">{{ pt.held }}</strong> · Đã dùng:
                  <strong class="text-white/80">{{ pt.used }}/{{ pt.total }}</strong>
                </p>
              </button>
            </div>

            <p v-if="selectedPtSummary" class="text-[11px] text-white/50 tabular-nums">
              Hạn gói hiện tại: <strong class="text-white/80">{{ formatDateVi(selectedPtSummary.endAt) }}</strong>
              <span v-if="freeSlotsResponse">
                · Đơn giá:
                <strong class="text-white/80">{{ formatVnd(freeSlotsResponse.sessionRateVnd) }}</strong>
              </span>
            </p>
          </section>

          <!-- Free Slot Finder -->
          <section class="space-y-4 rounded-[1.8rem] border border-white/8 bg-[#14181e] p-4">
            <div class="flex items-center gap-2">
              <CalendarDays class="h-4.5 w-4.5 text-[#2bc4ff]" aria-hidden="true" />
              <h2 class="text-sm font-extrabold text-white">Chọn khung giờ trống 120 phút</h2>
            </div>

            <form class="space-y-2.5" @submit.prevent="fetchFreeSlots">
              <div class="grid grid-cols-2 gap-2.5">
                <label class="space-y-1 text-[11px] font-bold text-white/65">
                  <span>Từ ngày</span>
                  <input
                    v-model="fromDate"
                    type="date"
                    required
                    class="flex min-h-11 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-3 text-base font-semibold text-white [color-scheme:dark] focus:border-[#c8f135] focus:outline-none"
                  />
                </label>
                <label class="space-y-1 text-[11px] font-bold text-white/65">
                  <span>Đến ngày (≤ {{ MAX_FREE_SLOT_RANGE_DAYS }} ngày)</span>
                  <input
                    v-model="toDate"
                    type="date"
                    required
                    class="flex min-h-11 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-3 text-base font-semibold text-white [color-scheme:dark] focus:border-[#c8f135] focus:outline-none"
                  />
                </label>
              </div>
              <button
                type="submit"
                :disabled="loadingSlots"
                class="flex min-h-12 w-full cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] text-sm font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e] disabled:opacity-55"
              >
                <Loader2 v-if="loadingSlots" class="h-4 w-4 animate-spin" aria-hidden="true" />
                <Search v-else class="h-4 w-4" aria-hidden="true" />
                <span>Tìm khung giờ</span>
              </button>
            </form>

            <div
              v-if="loadingSlots"
              class="flex items-center justify-center gap-2 py-8 text-xs text-white/55"
            >
              <Loader2 class="h-4 w-4 animate-spin text-[#c8f135]" aria-hidden="true" />
              <span>Đang tìm khung giờ trống...</span>
            </div>

            <p
              v-else-if="groupedSlots.length === 0"
              class="rounded-2xl border border-dashed border-white/12 py-8 text-center text-xs text-white/55"
            >
              Không có khung giờ trống trong khoảng ngày đã chọn. Hãy thử chọn ngày khác.
            </p>

            <div v-else class="space-y-4">
              <div v-for="group in groupedSlots" :key="group.date" class="space-y-2">
                <h3 class="text-xs font-bold tracking-[0.12em] text-white/60 uppercase">
                  Ngày {{ group.label }}
                </h3>
                <div class="grid grid-cols-2 gap-2">
                  <button
                    v-for="slot in group.slots"
                    :key="slot.startAt"
                    type="button"
                    :disabled="bookingSlotKey === slot.startAt"
                    class="flex min-h-13 cursor-pointer flex-col items-center justify-center rounded-2xl border border-[#c8f135]/28 bg-[#c8f135]/[0.08] px-3 py-2 text-center transition hover:border-[#c8f135] hover:bg-[#c8f135]/16 disabled:opacity-55"
                    @click="handleBookSlot(slot)"
                  >
                    <span class="flex items-center gap-1.5 text-sm font-black text-[#c8f135] tabular-nums">
                      <Loader2
                        v-if="bookingSlotKey === slot.startAt"
                        class="h-3.5 w-3.5 animate-spin"
                        aria-hidden="true"
                      />
                      <Clock v-else class="h-3.5 w-3.5" aria-hidden="true" />
                      <span>{{ slot.localStartTime }}–{{ slot.localEndTime }}</span>
                    </span>
                    <span class="text-[10px] font-semibold text-white/65">Đặt ngay · 120 phút</span>
                  </button>
                </div>
              </div>
            </div>
          </section>
        </template>
      </div>

      <!-- TAB 2: MY BOOKINGS -->
      <div v-else class="space-y-3">
        <div class="flex items-center gap-2 pt-1">
          <CalendarCheck class="h-4.5 w-4.5 text-[#c8f135]" aria-hidden="true" />
          <h2 class="text-base font-extrabold text-white">Lịch tập PT của bạn</h2>
        </div>

        <p
          v-if="bookings.length === 0"
          class="rounded-[1.6rem] border border-dashed border-white/14 bg-[#14181e]/70 py-8 text-center text-xs text-white/55"
        >
          Bạn chưa có lịch tập PT nào.
        </p>

        <article
          v-for="booking in bookings"
          :key="booking.id"
          class="space-y-3 rounded-[1.6rem] border border-white/8 bg-[#14181e] p-4"
        >
          <div class="flex items-start justify-between gap-2">
            <div class="min-w-0 space-y-1">
              <p class="text-sm font-extrabold text-white">{{ booking.ptName }}</p>
              <p class="text-xs text-white/65 tabular-nums">
                {{ formatDateTimeVi(booking.startAt) }} – {{ formatDateTimeVi(booking.endAt) }}
                ({{ booking.durationMinutes }} phút)
              </p>
            </div>
            <span
              class="shrink-0 rounded-full border px-2.5 py-0.5 text-[10px] font-bold whitespace-nowrap"
              :class="statusBadgeClass(booking.status)"
            >
              {{ booking.statusLabel || getBookingStatusLabelVi(booking.status) }}
            </span>
          </div>

          <div class="space-y-1 text-xs">
            <p v-if="booking.cancelReason" class="text-rose-300">
              Lý do hủy: {{ booking.cancelReason }}
            </p>
            <p v-if="booking.disputeReason" class="text-amber-200">
              Nội dung khiếu nại/báo cáo: {{ booking.disputeReason }}
            </p>
            <p v-if="booking.adminResolutionNote" class="text-[#c8f135]">
              Kết quả xử lý: {{ booking.adminResolutionNote }}
            </p>
            <p
              v-if="
                booking.status === 'PtCompletedPendingMember' && booking.memberConfirmDeadlineAt
              "
              class="font-semibold text-amber-200 tabular-nums"
            >
              Hạn xác nhận / khiếu nại: {{ formatDateTimeVi(booking.memberConfirmDeadlineAt) }}
            </p>
            <p
              v-if="booking.status === 'MemberNoShow' && booking.disputeDeadlineAt"
              class="font-semibold text-amber-200 tabular-nums"
            >
              Hạn khiếu nại: {{ formatDateTimeVi(booking.disputeDeadlineAt) }}
            </p>
            <p class="text-[11px] text-white/45 tabular-nums">
              Đơn giá snapshot: {{ formatVnd(booking.sessionRateSnapshotVnd) }}
              <span v-if="booking.holdSessionActive"> · Đang tạm giữ 1 buổi</span>
            </p>
          </div>

          <!-- Action buttons per status -->
          <div
            v-if="
              booking.status === 'Pending' ||
              booking.status === 'Approved' ||
              booking.status === 'PtCompletedPendingMember' ||
              booking.status === 'MemberNoShow'
            "
            class="flex flex-wrap items-center gap-2 border-t border-white/8 pt-3"
          >
            <template v-if="booking.status === 'Pending' || booking.status === 'Approved'">
              <button
                v-if="canEarlyCancelOrReschedule(booking.startAt)"
                type="button"
                class="inline-flex min-h-10 cursor-pointer items-center gap-1.5 rounded-full border border-white/14 bg-white/[0.06] px-3.5 text-xs font-bold text-white transition hover:border-[#c8f135]/45 disabled:opacity-50"
                :disabled="actingBookingId === booking.id"
                @click="openRescheduleModal(booking)"
              >
                <CalendarClock class="h-3.5 w-3.5 text-[#2bc4ff]" aria-hidden="true" />
                <span>Đổi lịch ≥3h</span>
              </button>
              <button
                type="button"
                class="inline-flex min-h-10 cursor-pointer items-center gap-1.5 rounded-full border border-rose-400/35 bg-rose-500/12 px-3.5 text-xs font-bold text-rose-200 transition hover:bg-rose-500/20 disabled:opacity-50"
                :disabled="actingBookingId === booking.id"
                @click="openTextModal('cancel', booking)"
              >
                <X class="h-3.5 w-3.5" aria-hidden="true" />
                <span>{{ isLateCancelWarning(booking) ? 'Hủy (trừ 1 buổi)' : 'Hủy' }}</span>
              </button>
              <button
                v-if="booking.status === 'Approved' && canReportNoShow(booking.startAt)"
                type="button"
                class="inline-flex min-h-10 cursor-pointer items-center gap-1.5 rounded-full border border-amber-400/35 bg-amber-400/12 px-3.5 text-xs font-bold text-amber-200 transition hover:bg-amber-400/20 disabled:opacity-50"
                :disabled="actingBookingId === booking.id"
                @click="openTextModal('pt-noshow', booking)"
              >
                <UserX class="h-3.5 w-3.5" aria-hidden="true" />
                <span>Báo PT vắng mặt</span>
              </button>
            </template>

            <template v-else-if="booking.status === 'PtCompletedPendingMember'">
              <button
                type="button"
                class="inline-flex min-h-11 flex-1 cursor-pointer items-center justify-center gap-1.5 rounded-full bg-[#c8f135] px-4 text-xs font-extrabold text-[#0b0e11] transition hover:bg-[#d5f94e] disabled:opacity-50"
                :disabled="actingBookingId === booking.id"
                @click="handleMemberConfirm(booking)"
              >
                <Loader2
                  v-if="actingBookingId === booking.id"
                  class="h-3.5 w-3.5 animate-spin"
                  aria-hidden="true"
                />
                <CheckCircle2 v-else class="h-4 w-4" aria-hidden="true" />
                <span>Xác nhận hoàn thành</span>
              </button>
              <button
                type="button"
                class="inline-flex min-h-11 cursor-pointer items-center gap-1.5 rounded-full border border-amber-400/35 bg-amber-400/12 px-4 text-xs font-bold text-amber-200 disabled:opacity-45"
                :disabled="
                  actingBookingId === booking.id ||
                  !canDisputeWithinDeadline(booking.memberConfirmDeadlineAt)
                "
                @click="openTextModal('dispute', booking)"
              >
                <AlertTriangle class="h-3.5 w-3.5" aria-hidden="true" />
                <span>Khiếu nại</span>
              </button>
            </template>

            <template v-else-if="booking.status === 'MemberNoShow'">
              <button
                type="button"
                class="inline-flex min-h-11 cursor-pointer items-center gap-1.5 rounded-full border border-amber-400/35 bg-amber-400/12 px-4 text-xs font-bold text-amber-200 disabled:opacity-45"
                :disabled="
                  actingBookingId === booking.id ||
                  !canDisputeWithinDeadline(booking.disputeDeadlineAt)
                "
                @click="openTextModal('dispute', booking)"
              >
                <AlertTriangle class="h-3.5 w-3.5" aria-hidden="true" />
                <span>Khiếu nại</span>
              </button>
            </template>
          </div>
        </article>
      </div>
    </template>

    <!-- Bottom Sheet: Cancel / Dispute / Report PT No-Show -->
    <MemberBottomSheet
      :open="Boolean(textModalBooking && textModalMode)"
      :title="
        textModalMode === 'cancel'
          ? 'Hủy lịch tập PT'
          : textModalMode === 'dispute'
            ? 'Khiếu nại buổi tập PT'
            : 'Báo huấn luyện viên vắng mặt'
      "
      :subtitle="
        textModalBooking
          ? `PT ${textModalBooking.ptName} · ${formatDateTimeVi(textModalBooking.startAt)} – ${formatDateTimeVi(textModalBooking.endAt)}`
          : ''
      "
      @close="closeTextModal"
    >
      <div v-if="textModalBooking && textModalMode" class="space-y-4 pb-2">
        <div
          v-if="textModalMode === 'cancel' && isLateCancelWarning(textModalBooking)"
          class="rounded-2xl border border-rose-400/35 bg-rose-500/14 p-3.5 text-xs leading-relaxed text-rose-100"
        >
          Lịch tập còn dưới <strong>3 giờ</strong> trước giờ bắt đầu. Hủy muộn sẽ
          <strong>bị trừ 1 buổi</strong> trong gói PT của bạn.
        </div>
        <div
          v-else-if="textModalMode === 'cancel'"
          class="rounded-2xl border border-[#2bc4ff]/30 bg-[#2bc4ff]/12 p-3.5 text-xs leading-relaxed text-[#cceeff]"
        >
          Hủy lịch trước 3 giờ (hoặc lịch đang chờ duyệt) sẽ <strong>không mất buổi</strong>.
        </div>
        <div
          v-else
          class="rounded-2xl border border-amber-400/35 bg-amber-400/12 p-3.5 text-xs leading-relaxed text-amber-100"
        >
          {{
            textModalMode === 'pt-noshow'
              ? 'Buổi tập sẽ tạm giữ cho đến khi Quản trị viên xác minh và hoàn buổi hoặc ghi nhận vi phạm PT.'
              : 'Khiếu nại của bạn sẽ được chuyển đến Quản trị viên để đối chiếu và phân xử công bằng.'
          }}
        </div>

        <label class="block space-y-1.5 text-xs font-bold text-white/75">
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
            class="w-full rounded-2xl border border-white/12 bg-[#0f1318] px-4 py-3 text-base text-white placeholder:text-white/35 focus:border-[#c8f135] focus:outline-none"
            :placeholder="
              textModalMode === 'cancel'
                ? 'Ví dụ: Có việc bận đột xuất...'
                : textModalMode === 'dispute'
                  ? 'Mô tả chi tiết lý do bạn khiếu nại buổi tập này...'
                  : 'Ví dụ: Đã chờ 20 phút tại phòng tập nhưng PT chưa xuất hiện...'
            "
          />
        </label>

        <div
          v-if="textModalError"
          role="alert"
          class="rounded-2xl border border-rose-400/35 bg-rose-500/14 px-3.5 py-2.5 text-xs font-semibold text-rose-200"
        >
          {{ textModalError }}
        </div>

        <div class="flex gap-2">
          <button
            type="button"
            class="min-h-12 cursor-pointer rounded-full border border-white/14 bg-white/[0.04] px-5 text-sm font-bold text-white/85"
            @click="closeTextModal"
          >
            Đóng
          </button>
          <button
            type="button"
            class="flex min-h-12 flex-1 cursor-pointer items-center justify-center gap-2 rounded-full px-4 text-sm font-extrabold transition disabled:opacity-55"
            :class="
              textModalMode === 'cancel'
                ? 'bg-rose-500 text-white hover:bg-rose-400'
                : 'bg-[#c8f135] text-[#0b0e11] hover:bg-[#d5f94e]'
            "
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
          </button>
        </div>
      </div>
    </MemberBottomSheet>

    <!-- Bottom Sheet: Reschedule -->
    <MemberBottomSheet
      :open="Boolean(rescheduleBooking)"
      title="Đổi lịch tập PT"
      :subtitle="
        rescheduleBooking
          ? `Lịch hiện tại: ${formatDateTimeVi(rescheduleBooking.startAt)} · ${rescheduleBooking.ptName}`
          : ''
      "
      @close="closeRescheduleModal"
    >
      <div v-if="rescheduleBooking" class="space-y-4 pb-2">
        <form class="space-y-2.5" @submit.prevent="fetchRescheduleSlots">
          <div class="grid grid-cols-2 gap-2">
            <label class="space-y-1 text-[11px] font-bold text-white/65">
              <span>Từ ngày</span>
              <input
                v-model="rescheduleFromDate"
                type="date"
                required
                class="min-h-11 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-3 text-base font-semibold text-white [color-scheme:dark]"
              />
            </label>
            <label class="space-y-1 text-[11px] font-bold text-white/65">
              <span>Đến ngày</span>
              <input
                v-model="rescheduleToDate"
                type="date"
                required
                class="min-h-11 w-full rounded-2xl border border-white/12 bg-[#0f1318] px-3 text-base font-semibold text-white [color-scheme:dark]"
              />
            </label>
          </div>
          <button
            type="submit"
            class="flex min-h-11 w-full cursor-pointer items-center justify-center gap-2 rounded-full bg-white/[0.08] text-xs font-extrabold text-white transition hover:bg-white/[0.12]"
            :disabled="loadingRescheduleSlots"
          >
            <Loader2 v-if="loadingRescheduleSlots" class="h-4 w-4 animate-spin" aria-hidden="true" />
            <Search v-else class="h-4 w-4" aria-hidden="true" />
            <span>Tìm giờ mới</span>
          </button>
        </form>

        <div
          v-if="rescheduleError"
          role="alert"
          class="rounded-2xl border border-rose-400/35 bg-rose-500/14 px-3.5 py-2.5 text-xs font-semibold text-rose-200"
        >
          {{ rescheduleError }}
        </div>

        <div
          v-if="loadingRescheduleSlots"
          class="flex items-center justify-center gap-2 py-6 text-xs text-white/55"
        >
          <Loader2 class="h-4 w-4 animate-spin text-[#c8f135]" aria-hidden="true" />
          <span>Đang tải khung giờ trống...</span>
        </div>

        <p
          v-else-if="groupedRescheduleSlots.length === 0"
          class="rounded-2xl border border-dashed border-white/12 py-6 text-center text-xs text-white/55"
        >
          Không có khung giờ trống trong khoảng ngày đã chọn.
        </p>

        <div v-else class="space-y-3">
          <div v-for="group in groupedRescheduleSlots" :key="group.date" class="space-y-1.5">
            <p class="text-xs font-bold text-white/60">Ngày {{ group.label }}</p>
            <div class="grid grid-cols-2 gap-2">
              <button
                v-for="slot in group.slots"
                :key="slot.startAt"
                type="button"
                :disabled="actingBookingId === rescheduleBooking.id"
                class="flex min-h-11 cursor-pointer items-center justify-center gap-1.5 rounded-2xl border border-[#c8f135]/30 bg-[#c8f135]/[0.08] px-2.5 text-xs font-extrabold text-[#c8f135] transition hover:border-[#c8f135] hover:bg-[#c8f135]/16 disabled:opacity-55 tabular-nums"
                @click="confirmReschedule(slot)"
              >
                <Clock class="h-3.5 w-3.5" aria-hidden="true" />
                <span>{{ slot.localStartTime }}–{{ slot.localEndTime }}</span>
              </button>
            </div>
          </div>
        </div>
      </div>
    </MemberBottomSheet>
  </div>
</template>
