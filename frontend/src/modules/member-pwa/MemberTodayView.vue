<script setup lang="ts">
import {
  ArrowLeftRight,
  Check,
  ChevronRight,
  Flame,
  Info,
  Leaf,
  Play,
  QrCode,
  ShieldAlert,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import { unlockAudioContext } from '@/platform/audio'
import { getMySubscriptionsApi, type MemberSubscriptionsOverviewDto } from '@/services/billingApi'
import {
  getDailySummaryApi,
  type DailyNutritionSummaryDto,
} from '@/services/nutritionApi'
import { useAuthStore } from '@/stores/auth'
import ActiveWorkoutDrawer from './components/ActiveWorkoutDrawer.vue'
import DifficultySignalBadge from './components/DifficultySignalBadge.vue'
import ExerciseVideoPlayer from './components/ExerciseVideoPlayer.vue'
import MemberBottomSheet from './components/MemberBottomSheet.vue'
import MemberNotificationButton from './components/MemberNotificationButton.vue'
import MuscleFigureSvg from './components/MuscleFigureSvg.vue'
import SegmentedRingGauge from './components/SegmentedRingGauge.vue'
import {
  formatVietnameseTodayHeader,
  useMemberWeeklyWorkout,
  type WeeklyDayExerciseItem,
} from './useMemberWeeklyWorkout'

const authStore = useAuthStore()
const {
  activePlan,
  catalog,
  progress,
  weekSchedule,
  todaySchedule,
  loadWeeklyBundle,
  swapSingleExercise,
  rotateWholeDayWorkout,
} = useMemberWeeklyWorkout()

const todayHeaderDate = formatVietnameseTodayHeader()
const selectedDayIdx = ref<number>(-1)

const nutritionSummary = ref<DailyNutritionSummaryDto | null>(null)
const subOverview = ref<MemberSubscriptionsOverviewDto | null>(null)

const workoutDrawerOpen = ref(false)
const sourcesSheetOpen = ref(false)
const stretchSheetOpen = ref(false)
const selectedStretchZone = ref<'LowerBack' | 'Shoulders' | 'Legs'>('LowerBack')
const selectedExerciseDetail = ref<WeeklyDayExerciseItem | null>(null)

const activePreviewDay = computed(() => {
  if (selectedDayIdx.value >= 0) {
    return weekSchedule.value[selectedDayIdx.value] ?? todaySchedule.value
  }
  return todaySchedule.value
})

const previewDateHeading = computed(() => {
  const day = activePreviewDay.value
  const [, monthStr, dayStr] = day.isoDate.split('-')
  const weekdayMap: Record<string, string> = {
    T2: 'Thứ Hai',
    T3: 'Thứ Ba',
    T4: 'Thứ Tư',
    T5: 'Thứ Năm',
    T6: 'Thứ Sáu',
    T7: 'Thứ Bảy',
    CN: 'Chủ Nhật',
  }
  return `${weekdayMap[day.shortDay] ?? day.shortDay}, ${Number(dayStr)}/${Number(monthStr)}`
})

const streakDays = computed(() => progress.value?.streak.currentStreak ?? 0)

const isUnder18 = computed(() => Boolean(nutritionSummary.value?.target?.isUnder18))
const hasAdultTarget = computed(
  () => !isUnder18.value && (nutritionSummary.value?.target?.targetKcal ?? 0) > 0,
)
const kcalActual = computed(() => Math.round(nutritionSummary.value?.totals.totalKcal ?? 0))
const kcalTarget = computed(() => Math.round(nutritionSummary.value?.target?.targetKcal ?? 0))
const proteinActual = computed(() => Math.round(nutritionSummary.value?.totals.totalProteinG ?? 0))
const proteinTarget = computed(() => Math.round(nutritionSummary.value?.target?.proteinG ?? 0))
const carbActual = computed(() => Math.round(nutritionSummary.value?.totals.totalCarbG ?? 0))
const carbTarget = computed(() => Math.round(nutritionSummary.value?.target?.carbG ?? 0))
const fatActual = computed(() => Math.round(nutritionSummary.value?.totals.totalFatG ?? 0))
const fatTarget = computed(() => Math.round(nutritionSummary.value?.target?.fatG ?? 0))

const gateWarning = computed(() => {
  const gate = subOverview.value?.currentGateStatus
  if (!gate || gate === 'Active') return null
  if (gate === 'Frozen') {
    return 'Gói hội viên đang trong thời gian bảo lưu. Một số dịch vụ trực tuyến đang tạm khóa.'
  }
  if (gate === 'Expired') {
    return 'Gói hội viên đã hết hạn. Gia hạn ngay để mở đầy đủ quyền lợi AI và đặt lịch PT.'
  }
  return 'Bạn chưa kích hoạt gói hội viên. Bạn vẫn có thể xem lịch tập mẫu và đăng ký gói bất cứ lúc nào.'
})

const stretchRoutines: Record<
  'LowerBack' | 'Shoulders' | 'Legs',
  { label: string; steps: string[] }
> = {
  LowerBack: {
    label: 'Thắt lưng & Hông (4 phút)',
    steps: [
      'Cat-Cow võng lưng con mèo – con bò: 60 giây nhịp thở sâu',
      'Child’s Pose tư thế em bé vươn dài tay: 60 giây',
      'Supine Spinal Twist xoay cột sống nằm ngửa mỗi bên: 45 giây × 2',
    ],
  },
  Shoulders: {
    label: 'Cổ vai gáy & Ngực (4 phút)',
    steps: [
      'Mở ngực tỳ khung cửa (Doorway Chest Stretch): 60 giây',
      'Kéo giãn cơ vai sau chéo tay trước ngực: 45 giây × 2 bên',
      'Xoay khớp bả vai chậm có kiểm soát: 60 giây',
    ],
  },
  Legs: {
    label: 'Đùi sau, Mông & Bắp chân (5 phút)',
    steps: [
      'Giãn gập hông Hip Flexor Lunge: 45 giây × 2 bên',
      'Giãn đùi sau ngồi vươn mũi chân: 60 giây',
      'Giãn cơ bắp chân đứng tỳ tường: 45 giây × 2 bên',
    ],
  },
}

function barPercent(actual: number, target: number): string {
  if (target <= 0) return '0%'
  return `${Math.min(100, Math.round((actual / target) * 100))}%`
}

function formatNumberVi(num: number): string {
  return new Intl.NumberFormat('vi-VN').format(num)
}

async function handleStartWorkout(): Promise<void> {
  await unlockAudioContext()
  workoutDrawerOpen.value = true
}

async function refreshAll(): Promise<void> {
  const uid = authStore.user?.id ?? ''
  await Promise.all([
    uid ? loadWeeklyBundle(uid) : Promise.resolve(),
    getDailySummaryApi()
      .then((res) => {
        nutritionSummary.value = res
      })
      .catch(() => null),
    getMySubscriptionsApi()
      .then((res) => {
        subOverview.value = res
      })
      .catch(() => null),
  ])
}

onMounted(() => {
  void refreshAll()
})
</script>

<template>
  <div class="space-y-6">
    <!-- Top Header (Image #1) -->
    <div class="flex items-start justify-between gap-3 pt-1">
      <div>
        <h1 class="text-3xl font-extrabold tracking-tight text-white">Hôm nay</h1>
        <p class="mt-1 text-xs font-semibold tracking-[0.14em] text-white/55 uppercase">
          {{ todayHeaderDate }}
        </p>
        <p class="mt-1 text-sm text-white/75">
          {{
            todaySchedule.isRestDay
              ? 'Hôm nay là ngày phục hồi chủ động & giãn cơ.'
              : `Sẵn sàng cho buổi tập ${todaySchedule.focusTitle}?`
          }}
        </p>
      </div>

      <div class="flex shrink-0 items-center gap-2">
        <RouterLink
          to="/member/check-in"
          class="flex h-12 w-12 items-center justify-center rounded-full border border-white/12 bg-[#151a21] text-[#c8f135] transition hover:border-[#c8f135]/50 hover:bg-[#1b222c]"
          title="QR Check-in vào phòng tập"
          aria-label="QR Check-in vào phòng tập"
        >
          <QrCode class="h-5 w-5" />
        </RouterLink>
        <MemberNotificationButton />
      </div>
    </div>

    <!-- Cảnh báo Service Gating (nếu chưa có gói / bảo lưu / hết hạn) -->
    <div
      v-if="gateWarning"
      class="flex items-center justify-between gap-3 rounded-2xl border border-amber-400/30 bg-amber-400/10 px-4 py-3 text-xs text-amber-200"
    >
      <div class="flex items-start gap-2.5">
        <ShieldAlert class="mt-0.5 h-4 w-4 shrink-0 text-amber-300" />
        <span class="leading-relaxed">{{ gateWarning }}</span>
      </div>
      <RouterLink
        to="/member/plans"
        class="inline-flex min-h-10 shrink-0 items-center rounded-full bg-[#c8f135] px-3.5 text-xs font-bold text-[#0b0e11]"
      >
        Gói tập
      </RouterLink>
    </div>

    <!-- Hero Card: BUỔI TẬP HÔM NAY (Image #1) -->
    <section
      class="relative overflow-hidden rounded-[1.85rem] border border-[#c8f135]/20 bg-gradient-to-br from-[#1b2316] via-[#151a20] to-[#12161c] p-5 shadow-[0_16px_40px_rgba(0,0,0,0.45)]"
    >
      <div class="flex items-center justify-between gap-4">
        <div class="min-w-0 flex-1">
          <p class="text-xs font-bold tracking-[0.14em] text-white/65 uppercase">
            BUỔI TẬP HÔM NAY
          </p>
          <h2 class="mt-1.5 text-4xl font-black tracking-tight text-white">
            {{ activePreviewDay.focusTitle }}
          </h2>
          <p class="mt-1.5 text-sm font-medium text-white/85">
            {{ activePreviewDay.muscleSubtitle }}
          </p>
          <p class="mt-1.5 text-sm text-white/55">
            {{ activePreviewDay.exercises.length }} bài · ~{{ activePreviewDay.estimatedMinutes }} phút
          </p>

          <button
            type="button"
            class="mt-4 inline-flex min-h-13 cursor-pointer items-center justify-center rounded-full bg-[#c8f135] px-7 py-3 text-base font-extrabold text-[#0b0e11] shadow-[0_0_28px_rgba(200,241,53,0.35)] transition hover:bg-[#d7f956] active:scale-[0.98]"
            @click="handleStartWorkout"
          >
            Bắt đầu tập
          </button>
        </div>

        <div class="h-36 w-31 shrink-0 sm:h-40 sm:w-35">
          <MuscleFigureSvg :muscle="activePreviewDay.primaryMuscle" />
        </div>
      </div>

      <!-- Miễn trừ trách nhiệm y khoa cố định ngay trong thẻ buổi tập -->
      <p class="mt-4 border-t border-white/8 pt-3 text-xs leading-relaxed text-white/50">
        Bài tập không phải tư vấn y khoa. Dừng nếu đau, chóng mặt hoặc khó chịu bất thường, và hỏi
        bác sĩ khi cần.
      </p>
    </section>

    <!-- LỊCH TUẦN (Image #1) -->
    <section class="space-y-2.5">
      <h2 class="text-xs font-bold tracking-[0.16em] text-white/70 uppercase">LỊCH TUẦN</h2>

      <div
        class="grid grid-cols-7 gap-1 rounded-[1.6rem] border border-white/8 bg-[#14181e] p-1.5"
      >
        <button
          v-for="day in weekSchedule"
          :key="day.isoDate"
          type="button"
          class="flex min-h-23 cursor-pointer flex-col items-center justify-between rounded-[1.15rem] px-0.5 py-2 text-center transition"
          :class="
            day.weekdayIndex === activePreviewDay.weekdayIndex
              ? 'bg-[#c8f135] text-[#0b0e11] shadow-[0_0_20px_rgba(200,241,53,0.32)]'
              : 'text-white/75 hover:bg-white/[0.05]'
          "
          @click="selectedDayIdx = day.weekdayIndex"
        >
          <span
            class="text-[11px] font-semibold"
            :class="
              day.weekdayIndex === activePreviewDay.weekdayIndex
                ? 'text-[#0b0e11]/75'
                : 'text-white/45'
            "
          >
            {{ day.shortDay }}
          </span>
          <span class="w-full truncate px-0.5 text-xs font-extrabold">{{ day.focusTitle }}</span>

          <span
            v-if="day.isToday"
            class="inline-flex h-4.5 items-center justify-center rounded-full px-1 text-[7.5px] leading-none font-extrabold tracking-tight whitespace-nowrap uppercase"
            :class="
              day.weekdayIndex === activePreviewDay.weekdayIndex
                ? 'bg-[#0b0e11] text-[#c8f135]'
                : 'border border-[#c8f135]/40 bg-[#c8f135]/15 text-[#c8f135]'
            "
          >
            HÔM NAY
          </span>
          <span
            v-else
            class="flex h-5 w-5 items-center justify-center rounded-full border"
            :class="
              day.completed
                ? 'border-[#c8f135] bg-[#c8f135]/20 text-[#c8f135]'
                : day.weekdayIndex === activePreviewDay.weekdayIndex
                  ? 'border-[#0b0e11]/35'
                  : 'border-white/25'
            "
          >
            <Check v-if="day.completed" class="h-3 w-3" />
          </span>

          <span class="text-xs font-bold tabular-nums">{{ day.dateNumber }}</span>
        </button>
      </div>
    </section>

    <!-- Chi tiết các bài tập trong buổi (Image #1 & #2) -->
    <section class="space-y-3">
      <div class="flex items-baseline justify-between gap-2">
        <h2 class="text-lg font-extrabold text-white">{{ previewDateHeading }}</h2>
        <span class="text-xs text-white/55">
          {{ activePreviewDay.focusTitle }} · {{ activePreviewDay.exercises.length }} bài · ~{{
            activePreviewDay.estimatedMinutes
          }}
          phút
        </span>
      </div>

      <div class="overflow-hidden rounded-[1.75rem] border border-white/8 bg-[#14181e]">
        <div class="flex items-center justify-between border-b border-white/7 px-4 py-3.5">
          <span class="text-sm font-medium text-white/65">
            {{ activePreviewDay.exercises.length }} bài
          </span>
          <button
            type="button"
            class="inline-flex min-h-11 cursor-pointer items-center gap-1.5 rounded-full border border-white/12 bg-white/[0.06] px-4 py-2 text-xs font-bold text-white transition hover:border-[#c8f135]/40 hover:bg-white/[0.1]"
            @click="rotateWholeDayWorkout(activePreviewDay.weekdayIndex)"
          >
            <ArrowLeftRight class="h-3.5 w-3.5" />
            <span>Đổi cả buổi</span>
          </button>
        </div>

        <!-- Khởi động -->
        <button
          type="button"
          class="flex w-full cursor-pointer items-center justify-between gap-3 border-b border-white/7 px-4 py-3.5 text-left transition hover:bg-white/[0.03]"
          @click="stretchSheetOpen = true"
        >
          <div class="flex items-center gap-3.5">
            <div
              class="flex h-12 w-12 shrink-0 items-center justify-center rounded-2xl bg-[#221b16] text-[#ff7b3a]"
            >
              <Flame class="h-5 w-5" />
            </div>
            <div>
              <p class="text-sm font-bold text-white">Khởi động</p>
              <p class="text-xs text-white/55">5 động tác · 4 phút</p>
            </div>
          </div>
          <ChevronRight class="h-5 w-5 text-white/40" />
        </button>

        <!-- Danh sách bài tập -->
        <div v-if="activePreviewDay.exercises.length > 0" class="divide-y divide-white/7">
          <button
            v-for="ex in activePreviewDay.exercises"
            :key="ex.key"
            type="button"
            class="flex w-full cursor-pointer items-center justify-between gap-3.5 px-4 py-3.5 text-left transition hover:bg-white/[0.03]"
            @click="selectedExerciseDetail = ex"
          >
            <div class="flex min-w-0 items-center gap-3.5">
              <div
                v-if="ex.thumbnailUrl"
                class="relative h-14 w-16 shrink-0 overflow-hidden rounded-xl border border-white/10 bg-[#0b0e11]"
              >
                <img
                  :src="ex.thumbnailUrl"
                  :alt="ex.name"
                  loading="lazy"
                  decoding="async"
                  class="h-full w-full object-cover"
                />
                <span
                  class="absolute right-1 bottom-1 flex h-5 w-5 items-center justify-center rounded-full bg-[#0b0e11]/80 text-[#c8f135]"
                  aria-hidden="true"
                >
                  <Play class="h-2.5 w-2.5 fill-current" />
                </span>
              </div>
              <MuscleFigureSvg v-else :muscle="ex.primaryMuscle" compact />
              <div class="min-w-0">
                <p class="truncate text-sm font-bold text-white">{{ ex.name }}</p>
                <p class="truncate text-xs text-white/55">{{ ex.subtitleVi }}</p>
                <div class="mt-1.5 flex items-center gap-2.5 text-xs text-white/75">
                  <span class="font-medium tabular-nums">{{ ex.sets }} × {{ ex.reps }}</span>
                  <DifficultySignalBadge :level="ex.difficultyBadge" />
                </div>
              </div>
            </div>
            <ChevronRight class="h-5 w-5 shrink-0 text-white/40" />
          </button>
        </div>
        <div v-else class="px-4 py-6 text-center text-sm text-white/60">
          Ngày nghỉ phục hồi — hãy đi bộ nhẹ và thực hiện bài giãn cơ bên dưới.
        </div>

        <!-- Giãn cơ kết buổi -->
        <button
          type="button"
          class="flex w-full cursor-pointer items-center justify-between gap-3 border-t border-white/7 px-4 py-3.5 text-left transition hover:bg-white/[0.03]"
          @click="stretchSheetOpen = true"
        >
          <div class="flex items-center gap-3.5">
            <div
              class="flex h-12 w-12 shrink-0 items-center justify-center rounded-2xl bg-[#192416] text-[#c8f135]"
            >
              <Leaf class="h-5 w-5" />
            </div>
            <div>
              <p class="text-sm font-bold text-white">Giãn cơ</p>
              <p class="text-xs text-white/55">6 động tác · 7 phút</p>
            </div>
          </div>
          <ChevronRight class="h-5 w-5 text-white/40" />
        </button>
      </div>
    </section>

    <!-- Bento Dinh dưỡng Hôm nay (Image #2) -->
    <section class="grid grid-cols-12 gap-3">
      <!-- Thẻ Vòng Calo -->
      <div
        class="col-span-5 flex flex-col items-center justify-between rounded-[1.75rem] border border-white/8 bg-[#14181e] p-4"
      >
        <template v-if="hasAdultTarget">
          <SegmentedRingGauge :value="kcalActual" :max="kcalTarget" :size="126" tone="lime">
            <span class="text-xl font-black text-white tabular-nums">
              {{ formatNumberVi(kcalActual) }}<span class="text-sm font-semibold text-white/60"> /</span>
            </span>
            <span class="mt-0.5 text-[11px] font-medium text-white/60 tabular-nums">
              {{ formatNumberVi(kcalTarget) }} kcal
            </span>
          </SegmentedRingGauge>
        </template>
        <div v-else-if="isUnder18" class="py-5 text-center text-xs leading-relaxed text-white/70">
          Chế độ an toàn &lt; 18 tuổi (không áp đặt mục tiêu Calo)
        </div>
        <div v-else class="space-y-2 py-3 text-center text-xs leading-relaxed text-white/70">
          <p>Chưa đủ chỉ số (tuổi, giới tính, cao, nặng) để tính định mức Calo.</p>
          <RouterLink
            to="/member/account"
            class="inline-flex min-h-8 items-center rounded-full border border-[#c8f135]/40 bg-[#c8f135]/12 px-3 text-[11px] font-bold text-[#c8f135]"
          >
            Cập nhật hồ sơ
          </RouterLink>
        </div>

        <button
          type="button"
          class="mt-2 inline-flex min-h-9 cursor-pointer items-center gap-1 text-xs font-medium text-white/55 transition hover:text-white"
          @click="sourcesSheetOpen = true"
        >
          <Info class="h-3.5 w-3.5" />
          <span>Nguồn</span>
        </button>
      </div>

      <!-- Thẻ Đạm / Tinh bột / Béo -->
      <RouterLink
        to="/member/nutrition"
        class="col-span-7 flex flex-col justify-center space-y-4 rounded-[1.75rem] border border-white/8 bg-[#14181e] p-4 transition hover:border-white/16"
      >
        <div>
          <div class="flex items-baseline justify-between text-xs">
            <span class="font-bold tracking-wider text-white/60 uppercase">ĐẠM</span>
            <span class="font-extrabold text-white tabular-nums">
              {{ hasAdultTarget ? `${proteinActual} / ${proteinTarget}g` : isUnder18 ? 'Không áp đặt' : `${proteinActual}g` }}
            </span>
          </div>
          <div class="mt-1.5 h-2 overflow-hidden rounded-full bg-white/8">
            <div
              class="h-full rounded-full bg-[#ff5c77] transition-all"
              :style="{ width: hasAdultTarget ? barPercent(proteinActual, proteinTarget) : '0%' }"
            />
          </div>
        </div>

        <div>
          <div class="flex items-baseline justify-between text-xs">
            <span class="font-bold tracking-wider text-white/60 uppercase">TINH BỘT</span>
            <span class="font-extrabold text-white tabular-nums">
              {{ hasAdultTarget ? `${carbActual} / ${carbTarget}g` : isUnder18 ? 'Không áp đặt' : `${carbActual}g` }}
            </span>
          </div>
          <div class="mt-1.5 h-2 overflow-hidden rounded-full bg-white/8">
            <div
              class="h-full rounded-full bg-[#ffc233] transition-all"
              :style="{ width: hasAdultTarget ? barPercent(carbActual, carbTarget) : '0%' }"
            />
          </div>
        </div>

        <div>
          <div class="flex items-baseline justify-between text-xs">
            <span class="font-bold tracking-wider text-white/60 uppercase">BÉO</span>
            <span class="font-extrabold text-white tabular-nums">
              {{ hasAdultTarget ? `${fatActual} / ${fatTarget}g` : isUnder18 ? 'Không áp đặt' : `${fatActual}g` }}
            </span>
          </div>
          <div class="mt-1.5 h-2 overflow-hidden rounded-full bg-white/8">
            <div
              class="h-full rounded-full bg-[#2bc4ff] transition-all"
              :style="{ width: hasAdultTarget ? barPercent(fatActual, fatTarget) : '0%' }"
            />
          </div>
        </div>
      </RouterLink>
    </section>

    <!-- Thẻ CHUỖI TẬP (Image #2) -->
    <section
      class="flex items-center gap-4 rounded-[1.75rem] border border-white/8 bg-[#14181e] px-5 py-4"
    >
      <div
        class="flex h-12 w-12 shrink-0 items-center justify-center rounded-2xl bg-[#c8f135]/12 text-[#c8f135]"
      >
        <Flame class="h-7 w-7" />
      </div>
      <div>
        <p class="text-xs font-bold tracking-[0.14em] text-white/55 uppercase">CHUỖI TẬP</p>
        <p class="mt-0.5 text-3xl font-black text-white tabular-nums">{{ streakDays }} ngày</p>
        <p class="mt-0.5 text-[11px] text-white/50">
          Hoàn thành đủ bài &amp; hiệp đề ra hôm nay (hoặc check-in QR) để tính +1 ngày
        </p>
      </div>
    </section>

    <!-- Thẻ Giãn cơ theo vị trí (Image #2) -->
    <button
      type="button"
      class="flex w-full cursor-pointer items-center justify-between gap-4 rounded-[1.75rem] border border-white/8 bg-[#14181e] p-3.5 text-left transition hover:border-[#c8f135]/35"
      @click="stretchSheetOpen = true"
    >
      <div class="flex items-center gap-3.5">
        <div class="h-16 w-16 shrink-0">
          <MuscleFigureSvg muscle="LowerBack" view="back" />
        </div>
        <div>
          <p class="text-base font-extrabold text-white">Giãn cơ theo vị trí</p>
          <p class="mt-0.5 text-xs text-white/55">Chọn vùng để giãn 3–5 phút</p>
        </div>
      </div>
      <ChevronRight class="mr-1 h-5 w-5 shrink-0 text-white/45" />
    </button>

    <!-- Trình tập tương tác (Wake Lock + Real-clock Rest Timer + Offline IndexedDB) -->
    <ActiveWorkoutDrawer
      :open="workoutDrawerOpen"
      :day="activePreviewDay"
      :plan-id="activePlan?.id ?? null"
      :catalog="catalog"
      @close="workoutDrawerOpen = false"
      @finished="refreshAll"
      @swap="swapSingleExercise"
    />

    <!-- Bảng trượt Chi tiết bài tập -->
    <MemberBottomSheet
      :open="selectedExerciseDetail !== null"
      :title="selectedExerciseDetail?.name ?? ''"
      :subtitle="selectedExerciseDetail?.subtitleVi ?? ''"
      @close="selectedExerciseDetail = null"
    >
      <div v-if="selectedExerciseDetail" class="space-y-4 pb-2">
        <ExerciseVideoPlayer
          :code="selectedExerciseDetail.code"
          :video-url="selectedExerciseDetail.videoUrl"
          :thumbnail-url="selectedExerciseDetail.thumbnailUrl"
          :primary-muscle="selectedExerciseDetail.primaryMuscle"
          :title="selectedExerciseDetail.name"
        />
        <div class="flex flex-wrap items-center gap-2 text-xs text-white/80">
          <span class="rounded-full bg-white/8 px-3 py-1 font-semibold">
            {{ selectedExerciseDetail.sets }} hiệp × {{ selectedExerciseDetail.reps }}
          </span>
          <span class="rounded-full bg-white/8 px-3 py-1 font-semibold">
            Nghỉ {{ selectedExerciseDetail.restSeconds }}s
          </span>
          <DifficultySignalBadge :level="selectedExerciseDetail.difficultyBadge" />
          <span class="rounded-full bg-white/8 px-3 py-1">
            {{ selectedExerciseDetail.equipmentName ?? 'Tay không' }}
          </span>
        </div>
        <p class="rounded-2xl bg-white/[0.04] p-4 text-sm leading-relaxed text-white/80">
          {{ selectedExerciseDetail.setupGuide }}
        </p>
        <button
          type="button"
          class="flex min-h-12 w-full cursor-pointer items-center justify-center rounded-full bg-[#c8f135] px-5 py-3 text-sm font-extrabold text-[#0b0e11]"
          @click="
            selectedExerciseDetail = null;
            handleStartWorkout()
          "
        >
          Bắt đầu tập buổi này
        </button>
      </div>
    </MemberBottomSheet>

    <!-- Bảng trượt Giãn cơ theo vị trí -->
    <MemberBottomSheet
      :open="stretchSheetOpen"
      title="Giãn cơ theo vị trí"
      subtitle="Chọn vùng cơ đang căng mỏi để thư giãn 3–5 phút"
      @close="stretchSheetOpen = false"
    >
      <div class="space-y-4 pb-2">
        <div class="grid grid-cols-3 gap-2">
          <button
            v-for="zone in (['LowerBack', 'Shoulders', 'Legs'] as const)"
            :key="zone"
            type="button"
            class="min-h-12 cursor-pointer rounded-2xl border px-3 py-2 text-xs font-bold transition"
            :class="
              selectedStretchZone === zone
                ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                : 'border-white/12 bg-white/[0.04] text-white/80'
            "
            @click="selectedStretchZone = zone"
          >
            {{
              zone === 'LowerBack'
                ? 'Thắt lưng'
                : zone === 'Shoulders'
                  ? 'Cổ vai gáy'
                  : 'Đùi & Bắp chân'
            }}
          </button>
        </div>

        <div class="rounded-2xl border border-white/10 bg-white/[0.04] p-4">
          <p class="text-sm font-bold text-[#c8f135]">
            {{ stretchRoutines[selectedStretchZone].label }}
          </p>
          <ol class="mt-3 space-y-2.5 text-sm text-white/85">
            <li
              v-for="(step, idx) in stretchRoutines[selectedStretchZone].steps"
              :key="idx"
              class="flex items-start gap-2.5"
            >
              <span
                class="mt-0.5 flex h-5 w-5 shrink-0 items-center justify-center rounded-full bg-white/12 text-xs font-bold text-[#c8f135]"
              >
                {{ idx + 1 }}
              </span>
              <span class="leading-relaxed">{{ step }}</span>
            </li>
          </ol>
        </div>
      </div>
    </MemberBottomSheet>

    <!-- Bảng trượt Nguồn tính dinh dưỡng (9 nguồn khoa học TBD-06) -->
    <MemberBottomSheet
      :open="sourcesSheetOpen"
      title="Nguồn công thức dinh dưỡng"
      subtitle="Tính toán tất định theo 9 tài liệu chuẩn khoa học quốc tế"
      @close="sourcesSheetOpen = false"
    >
      <div class="space-y-2.5 pb-2 text-xs text-white/80">
        <div
          v-for="src in nutritionSummary?.target?.sources ?? [
            {
              order: 1,
              code: 'MIFFLIN_1990',
              title: 'Mifflin-St Jeor REE',
              reference: 'AJCN 1990 — Năng lượng nghỉ cơ bản theo cân nặng, chiều cao, tuổi, giới tính.',
            },
            {
              order: 2,
              code: 'FAO_WHO_2004',
              title: 'Hệ số vận động PAL',
              reference: 'FAO/WHO/UNU 2004 — Phân tầng mức độ vận động hằng ngày.',
            },
            {
              order: 3,
              code: 'ISSN_2017',
              title: 'Phân bổ Đạm / Tinh bột / Béo',
              reference: 'ISSN Position Stand 2017 & EFSA/ACSM — Định mức đạm và nước cho người tập.',
            },
          ]"
          :key="src.code"
          class="rounded-2xl border border-white/10 bg-white/[0.04] p-3.5"
        >
          <p class="font-bold text-[#c8f135]">{{ src.order }}. {{ src.title }}</p>
          <p class="mt-1 leading-relaxed text-white/65">{{ src.reference }}</p>
        </div>
      </div>
    </MemberBottomSheet>
  </div>
</template>
