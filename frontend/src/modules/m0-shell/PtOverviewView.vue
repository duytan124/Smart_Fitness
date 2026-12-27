<script setup lang="ts">
import {
  AlertTriangle,
  CalendarClock,
  CheckCircle2,
  ClipboardList,
  Loader2,
  MessageSquare,
  QrCode,
  Users,
  Wallet,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import { formatDateTimeVi, formatVnd } from '@/platform/format'
import { getBookingStatusLabelVi, listBookingsApi, type PtBookingDto } from '@/services/bookingApi'
import { getCurrentVietnamYearMonth, getPtEarningsApi, type PayrollPeriodDto } from '@/services/payrollApi'
import { listWorkoutMembersApi, type WorkoutMemberOptionDto } from '@/services/workoutApi'
import { useAuthStore } from '@/stores/auth'

const authStore = useAuthStore()
const loading = ref(true)
const errorMessage = ref('')
const bookings = ref<PtBookingDto[]>([])
const members = ref<WorkoutMemberOptionDto[]>([])
const earnings = ref<PayrollPeriodDto[]>([])

const pendingApprovalBookings = computed(() =>
  bookings.value.filter((b) => b.status === 'Pending'),
)

const upcomingApprovedBookings = computed(() => {
  const nowMs = Date.now()
  return bookings.value
    .filter((b) => b.status === 'Approved' && new Date(b.endAt).getTime() >= nowMs)
    .sort((a, b) => new Date(a.startAt).getTime() - new Date(b.startAt).getTime())
    .slice(0, 5)
})

const injuredMembersCount = computed(
  () => members.value.filter((m) => m.hasActiveInjuryAlert).length,
)

const currentMonthPayroll = computed(() => earnings.value[0] ?? null)

onMounted(async () => {
  loading.value = true
  try {
    const [bRes, mRes, eRes] = await Promise.allSettled([
      listBookingsApi(),
      listWorkoutMembersApi(),
      getPtEarningsApi(getCurrentVietnamYearMonth()),
    ])
    if (bRes.status === 'fulfilled') bookings.value = bRes.value
    if (mRes.status === 'fulfilled') members.value = mRes.value
    if (eRes.status === 'fulfilled') earnings.value = eRes.value
  } catch {
    errorMessage.value = 'Không thể tải dữ liệu tổng quan huấn luyện viên.'
  } finally {
    loading.value = false
  }
})
</script>

<template>
  <div class="space-y-6">
    <div class="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
      <div>
        <h1 class="text-2xl font-bold tracking-tight text-slate-900">
          Xin chào, {{ authStore.user?.fullName || 'Huấn luyện viên' }}
        </h1>
        <p class="mt-1 text-sm text-slate-600">
          Tổng quan lịch dạy 120 phút, hội viên được phân công, giáo án và thu nhập tháng hiện tại.
        </p>
      </div>
      <UiButton as-child variant="outline">
        <RouterLink to="/equipment/scan">
          <QrCode class="h-4 w-4 text-amber-600" aria-hidden="true" />
          <span>Quét QR thiết bị</span>
        </RouterLink>
      </UiButton>
    </div>

    <UiAlert v-if="errorMessage" variant="destructive">
      {{ errorMessage }}
    </UiAlert>

    <div class="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
      <UiCard>
        <div class="flex items-center gap-3">
          <div class="rounded-xl bg-amber-50 p-2.5 text-amber-700">
            <CalendarClock class="h-5 w-5" aria-hidden="true" />
          </div>
          <div>
            <p class="text-xs font-medium text-slate-500">Yêu cầu chờ duyệt</p>
            <p class="text-xl font-bold text-slate-900 tabular-nums">
              {{ pendingApprovalBookings.length }}
            </p>
          </div>
        </div>
      </UiCard>

      <UiCard>
        <div class="flex items-center gap-3">
          <div class="rounded-xl bg-emerald-50 p-2.5 text-emerald-700">
            <CheckCircle2 class="h-5 w-5" aria-hidden="true" />
          </div>
          <div>
            <p class="text-xs font-medium text-slate-500">Ca dạy sắp tới</p>
            <p class="text-xl font-bold text-emerald-700 tabular-nums">
              {{ upcomingApprovedBookings.length }}
            </p>
          </div>
        </div>
      </UiCard>

      <UiCard>
        <div class="flex items-center gap-3">
          <div class="rounded-xl bg-sky-50 p-2.5 text-sky-700">
            <Users class="h-5 w-5" aria-hidden="true" />
          </div>
          <div>
            <p class="text-xs font-medium text-slate-500">Hội viên phụ trách</p>
            <p class="text-xl font-bold text-slate-900 tabular-nums">
              {{ members.length }}
              <span v-if="injuredMembersCount > 0" class="text-xs font-semibold text-rose-600">
                ({{ injuredMembersCount }} chấn thương)
              </span>
            </p>
          </div>
        </div>
      </UiCard>

      <UiCard>
        <div class="flex items-center gap-3">
          <div class="rounded-xl bg-indigo-50 p-2.5 text-indigo-700">
            <Wallet class="h-5 w-5" aria-hidden="true" />
          </div>
          <div>
            <p class="text-xs font-medium text-slate-500">Thu nhập tháng {{ getCurrentVietnamYearMonth() }}</p>
            <p class="text-lg font-bold text-slate-900 tabular-nums">
              {{ currentMonthPayroll ? formatVnd(currentMonthPayroll.totalVnd) : 'Chưa tạo kỳ' }}
            </p>
          </div>
        </div>
      </UiCard>
    </div>

    <div class="grid grid-cols-1 gap-6 lg:grid-cols-2">
      <UiCard>
        <template #header>
          <div class="flex items-center justify-between gap-2">
            <h2 class="text-base font-bold text-slate-900">Ca dạy sắp tới</h2>
            <RouterLink to="/pt/schedule" class="text-xs font-semibold text-amber-700 hover:underline">
              Mở lịch dạy →
            </RouterLink>
          </div>
        </template>
        <div v-if="loading" class="flex items-center gap-2 py-6 text-sm text-slate-500">
          <Loader2 class="h-4 w-4 animate-spin" aria-hidden="true" />
          <span>Đang tải lịch dạy...</span>
        </div>
        <div v-else-if="upcomingApprovedBookings.length === 0" class="py-6 text-sm text-slate-500">
          Chưa có ca dạy đã duyệt sắp tới.
        </div>
        <ul v-else class="divide-y divide-slate-100 text-sm">
          <li
            v-for="b in upcomingApprovedBookings"
            :key="b.id"
            class="flex items-center justify-between gap-3 py-3 first:pt-0 last:pb-0"
          >
            <div>
              <p class="font-semibold text-slate-900">{{ b.memberName }}</p>
              <p class="text-xs text-slate-500">{{ formatDateTimeVi(b.startAt) }} (120 phút)</p>
            </div>
            <UiBadge variant="success">{{ getBookingStatusLabelVi(b.status) }}</UiBadge>
          </li>
        </ul>
      </UiCard>

      <UiCard>
        <template #header>
          <h2 class="text-base font-bold text-slate-900">Tác vụ nhanh</h2>
        </template>
        <div class="grid grid-cols-1 gap-2.5 sm:grid-cols-2">
          <UiButton as-child variant="outline" class="justify-start">
            <RouterLink to="/pt/schedule">
              <CalendarClock class="h-4 w-4 text-amber-600" aria-hidden="true" />
              <span>Duyệt lịch &amp; Ca rảnh</span>
            </RouterLink>
          </UiButton>
          <UiButton as-child variant="outline" class="justify-start">
            <RouterLink to="/pt/members">
              <AlertTriangle class="h-4 w-4 text-rose-600" aria-hidden="true" />
              <span>Hội viên &amp; Chấn thương</span>
            </RouterLink>
          </UiButton>
          <UiButton as-child variant="outline" class="justify-start">
            <RouterLink to="/pt/plans">
              <ClipboardList class="h-4 w-4 text-emerald-600" aria-hidden="true" />
              <span>Soạn &amp; Bóc tách Giáo án</span>
            </RouterLink>
          </UiButton>
          <UiButton as-child variant="outline" class="justify-start">
            <RouterLink to="/pt/chat">
              <MessageSquare class="h-4 w-4 text-sky-600" aria-hidden="true" />
              <span>Chat trực tiếp với Hội viên</span>
            </RouterLink>
          </UiButton>
        </div>
      </UiCard>
    </div>
  </div>
</template>
