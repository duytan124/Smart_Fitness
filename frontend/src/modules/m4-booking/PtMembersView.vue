<script setup lang="ts">
import {
  Activity,
  AlertTriangle,
  CalendarClock,
  ClipboardList,
  Dumbbell,
  Flame,
  Loader2,
  MessageSquare,
  RefreshCw,
  Search,
  ShieldAlert,
  UserCheck,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import UiInput from '@/components/ui/UiInput.vue'
import { formatDateTimeVi, formatDateVi } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  getMemberSubscriptionsByIdApi,
  type MemberSubscriptionsOverviewDto,
  type SubscriptionDto,
} from '@/services/billingApi'
import { listBookingsApi, type PtBookingDto } from '@/services/bookingApi'
import {
  FITNESS_GOAL_LABELS,
  INJURY_SEVERITY_LABELS,
  getMemberProfileByIdApi,
  type MemberProfileDto,
} from '@/services/profileApi'
import {
  getMemberProgressApi,
  listWorkoutMembersApi,
  listWorkoutPlansApi,
  type MemberProgressResponseDto,
  type WorkoutMemberOptionDto,
  type WorkoutPlanDto,
} from '@/services/workoutApi'

interface EnrichedPtMember {
  option: WorkoutMemberOptionDto
  profile: MemberProfileDto | null
  activePtSub: SubscriptionDto | null
  remainingSessions: number
  activePlan: WorkoutPlanDto | null
  nextBooking: PtBookingDto | null
  progress: MemberProgressResponseDto | null
}

const loading = ref(true)
const errorMessage = ref('')
const searchQuery = ref('')
const onlyInjuryAlert = ref(false)
const items = ref<EnrichedPtMember[]>([])

function goalLabelVi(goal: string | null | undefined): string {
  if (!goal) return 'Chưa thiết lập'
  return FITNESS_GOAL_LABELS[goal as keyof typeof FITNESS_GOAL_LABELS] ?? goal
}

function severityLabelVi(severity: string): string {
  return INJURY_SEVERITY_LABELS[severity as keyof typeof INJURY_SEVERITY_LABELS] ?? severity
}

const injuryAlertCount = computed(
  () => items.value.filter((m) => m.option.hasActiveInjuryAlert || m.profile?.hasActiveInjuryAlert).length,
)

const filteredMembers = computed(() => {
  const q = searchQuery.value.trim().toLowerCase()
  return items.value.filter((entry) => {
    const hasAlert = Boolean(entry.option.hasActiveInjuryAlert || entry.profile?.hasActiveInjuryAlert)
    if (onlyInjuryAlert.value && !hasAlert) {
      return false
    }
    if (q) {
      const labels = (entry.option.activeInjuryLabels ?? []).join(' ').toLowerCase()
      const planTitle = (entry.activePlan?.title ?? '').toLowerCase()
      const pkgName = (entry.activePtSub?.planName ?? '').toLowerCase()
      const hay = `${entry.option.fullName} ${labels} ${planTitle} ${pkgName}`.toLowerCase()
      if (!hay.includes(q)) return false
    }
    return true
  })
})

async function loadAssignedMembers(): Promise<void> {
  loading.value = true
  errorMessage.value = ''
  try {
    const [memberOptions, allPlans, allBookings] = await Promise.all([
      listWorkoutMembersApi(),
      listWorkoutPlansApi().catch(() => [] as WorkoutPlanDto[]),
      listBookingsApi().catch(() => [] as PtBookingDto[]),
    ])

    const nowMs = Date.now()
    const detailResults = await Promise.all(
      memberOptions.map(async (opt): Promise<EnrichedPtMember> => {
        const [profileRes, subRes, progressRes] = await Promise.allSettled([
          getMemberProfileByIdApi(opt.id),
          getMemberSubscriptionsByIdApi(opt.id),
          getMemberProgressApi(opt.id),
        ])

        const profile = profileRes.status === 'fulfilled' ? profileRes.value : null
        const subsOverview: MemberSubscriptionsOverviewDto | null =
          subRes.status === 'fulfilled' ? subRes.value : null
        const progress = progressRes.status === 'fulfilled' ? progressRes.value : null

        const activePtSub =
          subsOverview?.ptSubscriptions.find((s) => s.effectiveStatus === 'Active') ??
          subsOverview?.ptSubscriptions[0] ??
          null

        const remainingSessions = activePtSub
          ? (activePtSub.remainingSessions ??
            Math.max(
              0,
              (activePtSub.totalSessions ?? 0) -
                activePtSub.usedSessions -
                activePtSub.heldSessions,
            ))
          : 0

        const memberPlans = allPlans.filter((p) => p.memberId === opt.id)
        const activePlan =
          memberPlans.find((p) => p.isActive && p.status === 'Published') ?? memberPlans[0] ?? null

        const upcomingBookings = allBookings
          .filter(
            (b) =>
              b.memberId === opt.id &&
              (b.status === 'Approved' || b.status === 'Pending') &&
              new Date(b.endAt).getTime() >= nowMs,
          )
          .sort((a, b) => new Date(a.startAt).getTime() - new Date(b.startAt).getTime())

        return {
          option: opt,
          profile,
          activePtSub,
          remainingSessions,
          activePlan,
          nextBooking: upcomingBookings[0] ?? null,
          progress,
        }
      }),
    )

    items.value = detailResults
  } catch (err) {
    errorMessage.value =
      err instanceof ApiError
        ? err.message
        : 'Không thể tải danh sách hội viên được phân công.'
  } finally {
    loading.value = false
  }
}

onMounted(() => {
  void loadAssignedMembers()
})
</script>

<template>
  <div class="space-y-6">
    <!-- Header & KPI Summary -->
    <div class="flex flex-col gap-4 sm:flex-row sm:items-end sm:justify-between">
      <div>
        <h1 class="text-2xl font-bold tracking-tight text-slate-900">
          Hội viên đang phụ trách
        </h1>
        <p class="mt-1 text-sm text-slate-600">
          Theo dõi thể trạng, cảnh báo chấn thương (BR-25), số buổi PT còn lại và giáo án của từng hội viên.
        </p>
      </div>
      <UiButton variant="outline" :disabled="loading" @click="loadAssignedMembers">
        <Loader2 v-if="loading" class="h-4 w-4 animate-spin" aria-hidden="true" />
        <RefreshCw v-else class="h-4 w-4" aria-hidden="true" />
        <span>Làm mới</span>
      </UiButton>
    </div>

    <div class="grid grid-cols-1 gap-4 sm:grid-cols-3">
      <UiCard>
        <div class="flex items-center gap-3">
          <div class="rounded-xl bg-amber-50 p-2.5 text-amber-700">
            <UserCheck class="h-5 w-5" aria-hidden="true" />
          </div>
          <div>
            <p class="text-xs font-medium text-slate-500">Tổng hội viên được gán</p>
            <p class="text-xl font-bold text-slate-900 tabular-nums">{{ items.length }}</p>
          </div>
        </div>
      </UiCard>
      <UiCard>
        <div class="flex items-center gap-3">
          <div class="rounded-xl bg-rose-50 p-2.5 text-rose-700">
            <ShieldAlert class="h-5 w-5" aria-hidden="true" />
          </div>
          <div>
            <p class="text-xs font-medium text-slate-500">Có cảnh báo chấn thương</p>
            <p class="text-xl font-bold text-rose-700 tabular-nums">{{ injuryAlertCount }}</p>
          </div>
        </div>
      </UiCard>
      <UiCard>
        <div class="flex items-center gap-3">
          <div class="rounded-xl bg-emerald-50 p-2.5 text-emerald-700">
            <ClipboardList class="h-5 w-5" aria-hidden="true" />
          </div>
          <div>
            <p class="text-xs font-medium text-slate-500">Đã có giáo án đang áp dụng</p>
            <p class="text-xl font-bold text-emerald-700 tabular-nums">
              {{ items.filter((m) => m.activePlan?.isActive).length }}
            </p>
          </div>
        </div>
      </UiCard>
    </div>

    <UiAlert v-if="errorMessage" variant="destructive">
      {{ errorMessage }}
    </UiAlert>

    <!-- Search & Injury Filter -->
    <UiCard>
      <div class="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
        <div class="relative max-w-md flex-1">
          <Search
            class="pointer-events-none absolute top-1/2 left-3 h-4 w-4 -translate-y-1/2 text-slate-400"
            aria-hidden="true"
          />
          <UiInput
            v-model="searchQuery"
            placeholder="Tìm theo tên hội viên, gói PT, chấn thương..."
            class="pl-9"
          />
        </div>
        <label class="flex cursor-pointer items-center gap-2 text-sm font-medium text-slate-700">
          <input
            v-model="onlyInjuryAlert"
            type="checkbox"
            class="h-4 w-4 rounded border-slate-300 text-rose-600 focus:ring-rose-500"
          />
          <span>Chỉ hiện hội viên có chấn thương đang hoạt động</span>
        </label>
      </div>
    </UiCard>

    <!-- Loading / Empty -->
    <div v-if="loading" class="flex items-center justify-center gap-2 py-12 text-sm text-slate-500">
      <Loader2 class="h-5 w-5 animate-spin" aria-hidden="true" />
      <span>Đang tải hồ sơ hội viên...</span>
    </div>

    <UiCard v-else-if="filteredMembers.length === 0">
      <div class="py-10 text-center text-sm text-slate-500">
        Không tìm thấy hội viên nào phù hợp. Khi lễ tân gán gói PT hoặc hội viên đặt lịch với bạn, hồ sơ sẽ hiển thị tại đây.
      </div>
    </UiCard>

    <!-- Member Cards -->
    <div v-else class="grid grid-cols-1 gap-4 lg:grid-cols-2">
      <UiCard
        v-for="entry in filteredMembers"
        :key="entry.option.id"
        class="flex flex-col justify-between gap-4"
      >
        <div class="space-y-3">
          <!-- Title row -->
          <div class="flex flex-wrap items-start justify-between gap-2">
            <div>
              <div class="flex flex-wrap items-center gap-2">
                <h2 class="text-lg font-bold text-slate-900">{{ entry.option.fullName }}</h2>
                <UiBadge v-if="entry.profile?.isUnder18" variant="warning">
                  &lt; 18 tuổi
                </UiBadge>
                <UiBadge
                  v-if="entry.option.hasActiveInjuryAlert || entry.profile?.hasActiveInjuryAlert"
                  variant="destructive"
                >
                  <AlertTriangle class="h-3.5 w-3.5" aria-hidden="true" />
                  <span>Cảnh báo chấn thương</span>
                </UiBadge>
              </div>
              <p class="mt-0.5 text-xs text-slate-500">
                Mục tiêu: <strong>{{ goalLabelVi(entry.profile?.goal) }}</strong>
                <span v-if="entry.profile?.latestMeasurement">
                  · BMI <strong>{{ entry.profile.latestMeasurement.bmi }}</strong>
                  ({{ entry.profile.latestMeasurement.heightCm }} cm ·
                  {{ entry.profile.latestMeasurement.weightKg }} kg)
                </span>
              </p>
            </div>

            <div v-if="entry.progress" class="inline-flex items-center gap-1 rounded-full bg-amber-50 px-2.5 py-1 text-xs font-semibold text-amber-800">
              <Flame class="h-3.5 w-3.5" aria-hidden="true" />
              <span>Streak {{ entry.progress.streak.currentStreak }} ngày</span>
            </div>
          </div>

          <!-- Injury Details (BR-25) -->
          <div
            v-if="entry.profile?.activeInjuries?.length"
            class="space-y-1 rounded-xl border border-rose-200 bg-rose-50/70 p-3 text-xs text-rose-900"
          >
            <p class="font-semibold">Chấn thương đang hoạt động (tự động lọc bài chống chỉ định):</p>
            <ul class="space-y-1">
              <li v-for="inj in entry.profile.activeInjuries" :key="inj.id">
                • <strong>{{ inj.injuryLabelVi }}</strong> ({{ severityLabelVi(inj.severity) }})
                <span v-if="inj.note"> — {{ inj.note }}</span>
              </li>
            </ul>
          </div>
          <div
            v-else-if="entry.option.activeInjuryLabels?.length"
            class="rounded-xl border border-rose-200 bg-rose-50/70 p-3 text-xs text-rose-900"
          >
            Chấn thương: <strong>{{ entry.option.activeInjuryLabels.join(', ') }}</strong>
          </div>

          <!-- PT Package & Plan Grid -->
          <div class="grid grid-cols-1 gap-2.5 rounded-xl bg-slate-50 p-3 text-xs text-slate-700 sm:grid-cols-2">
            <div>
              <p class="font-semibold text-slate-500">Gói tập PT</p>
              <template v-if="entry.activePtSub">
                <p class="mt-0.5 font-bold text-slate-900">
                  {{ entry.activePtSub.planName || 'Gói PT 1-1' }}
                </p>
                <p class="tabular-nums">
                  Còn <strong class="text-emerald-700">{{ entry.remainingSessions }}</strong> /
                  {{ entry.activePtSub.totalSessions ?? 0 }} buổi
                  <span v-if="entry.activePtSub.heldSessions > 0">
                    (đang giữ {{ entry.activePtSub.heldSessions }})
                  </span>
                </p>
                <p class="text-slate-500">Hết hạn: {{ formatDateVi(entry.activePtSub.endAt) }}</p>
              </template>
              <p v-else class="mt-0.5 text-slate-500">Chưa có gói PT đang hoạt động</p>
            </div>

            <div>
              <p class="font-semibold text-slate-500">Giáo án &amp; Lịch sắp tới</p>
              <p class="mt-0.5 font-bold text-slate-900">
                {{ entry.activePlan ? entry.activePlan.title : 'Chưa có giáo án' }}
              </p>
              <p v-if="entry.nextBooking" class="text-amber-700">
                <CalendarClock class="mr-1 inline h-3.5 w-3.5" aria-hidden="true" />
                {{ formatDateTimeVi(entry.nextBooking.startAt) }}
              </p>
              <p v-else class="text-slate-500">Chưa có buổi hẹn sắp tới</p>
            </div>
          </div>
        </div>

        <!-- Actions -->
        <div class="flex flex-wrap gap-2 border-t border-slate-100 pt-3">
          <UiButton as-child size="sm">
            <RouterLink :to="{ path: '/pt/plans', query: { memberId: entry.option.id } }">
              <Dumbbell class="h-4 w-4" aria-hidden="true" />
              <span>{{ entry.activePlan ? 'Sửa giáo án' : 'Lập giáo án' }}</span>
            </RouterLink>
          </UiButton>
          <UiButton as-child variant="outline" size="sm">
            <RouterLink to="/pt/schedule">
              <CalendarClock class="h-4 w-4" aria-hidden="true" />
              <span>Lịch dạy</span>
            </RouterLink>
          </UiButton>
          <UiButton as-child variant="outline" size="sm">
            <RouterLink to="/pt/chat">
              <MessageSquare class="h-4 w-4" aria-hidden="true" />
              <span>Nhắn tin</span>
            </RouterLink>
          </UiButton>
          <span
            v-if="entry.progress"
            class="ml-auto inline-flex items-center gap-1 self-center text-xs text-slate-500"
          >
            <Activity class="h-3.5 w-3.5" aria-hidden="true" />
            <span>{{ entry.progress.streak.totalActiveDays }} ngày đã tập</span>
          </span>
        </div>
      </UiCard>
    </div>
  </div>
</template>
