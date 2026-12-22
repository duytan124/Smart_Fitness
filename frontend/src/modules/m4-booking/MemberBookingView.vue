<script setup lang="ts">
import {
  CalendarCheck,
  CalendarDays,
  Clock,
  Info,
  Loader2,
  RefreshCw,
  Search,
  UserCheck,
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
  createBookingApi,
  getBookingStatusLabelVi,
  getBookingStatusVariant,
  getPtFreeSlotsApi,
  getVietnamDateInputValue,
  listBookingsApi,
  type FreeSlotDto,
  type PtBookingDto,
  type PtFreeSlotsResponse,
} from '@/services/bookingApi'

const loading = ref(true)
const loadingSlots = ref(false)
const bookingSlotKey = ref('')

const errorMessage = ref('')
const successMessage = ref('')

const overview = ref<MemberSubscriptionsOverviewDto | null>(null)
const selectedPtId = ref('')
const fromDate = ref(getVietnamDateInputValue(0))
const toDate = ref(getVietnamDateInputValue(6))
const freeSlotsResponse = ref<PtFreeSlotsResponse | null>(null)
const bookings = ref<PtBookingDto[]>([])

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
    await Promise.all([
      getMySubscriptionsApi().then((res) => {
        overview.value = res
      }),
      listBookingsApi().then((res) => {
        bookings.value = res
      }),
      fetchFreeSlots(),
    ])
  } catch (error) {
    errorMessage.value = extractError(error, 'Không thể đặt khung giờ này. Vui lòng thử lại.')
  } finally {
    bookingSlotKey.value = ''
  }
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
      <UiButton variant="outline" size="sm" :disabled="loading" @click="loadAll">
        <RefreshCw :class="['h-4 w-4', loading && 'animate-spin']" aria-hidden="true" />
        <span>Làm mới</span>
      </UiButton>
    </div>

    <UiAlert variant="info" title="Quy định thời lượng buổi tập">
      <template #icon>
        <Info class="mt-0.5 h-5 w-5 shrink-0" aria-hidden="true" />
      </template>
      Mỗi buổi tập cùng huấn luyện viên (PT) cố định <strong>{{ FIXED_PT_SESSION_MINUTES }} phút</strong>
      và cần đặt trước tối thiểu 1 giờ để PT duyệt. <strong>Buổi tự tập của hội viên không bị giới hạn 120 phút.</strong>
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
            class="flex flex-col gap-2 rounded-xl border border-slate-200 bg-white p-3.5 sm:flex-row sm:items-center sm:justify-between"
          >
            <div class="space-y-0.5">
              <p class="text-sm font-bold text-slate-900">{{ booking.ptName }}</p>
              <p class="text-xs text-slate-600">
                {{ formatDateTimeVi(booking.startAt) }} – {{ formatDateTimeVi(booking.endAt) }}
                ({{ booking.durationMinutes }} phút)
              </p>
              <p v-if="booking.cancelReason" class="text-xs text-red-600">
                Lý do: {{ booking.cancelReason }}
              </p>
              <p class="text-[11px] text-slate-500">
                Đơn giá snapshot: {{ formatVnd(booking.sessionRateSnapshotVnd) }}
                <span v-if="booking.holdSessionActive"> · Đang tạm giữ 1 buổi</span>
              </p>
            </div>
            <UiBadge :variant="getBookingStatusVariant(booking.status)" class="self-start sm:self-center">
              {{ booking.statusLabel || getBookingStatusLabelVi(booking.status) }}
            </UiBadge>
          </div>
        </div>
      </UiCard>
    </template>
  </div>
</template>
