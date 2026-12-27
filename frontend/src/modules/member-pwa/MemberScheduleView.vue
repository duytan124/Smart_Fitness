<script setup lang="ts">
import {
  ArrowLeftRight,
  CalendarClock,
  Check,
  ChevronRight,
  Flame,
  Leaf,
  Play,
  SlidersHorizontal,
  Sparkles,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import { unlockAudioContext } from '@/platform/audio'
import { generateAiRoadmapApi } from '@/services/nutritionApi'
import {
  getSafeExerciseAlternativesApi,
  type SafeAlternativeExerciseDto,
} from '@/services/workoutApi'
import { TOAST_KINDS, useAppStore } from '@/stores/app'
import { useAuthStore } from '@/stores/auth'
import ActiveWorkoutDrawer from './components/ActiveWorkoutDrawer.vue'
import DifficultySignalBadge from './components/DifficultySignalBadge.vue'
import ExerciseVideoPlayer from './components/ExerciseVideoPlayer.vue'
import MemberBottomSheet from './components/MemberBottomSheet.vue'
import MemberNotificationButton from './components/MemberNotificationButton.vue'
import MuscleFigureSvg from './components/MuscleFigureSvg.vue'
import {
  mapDifficultyShortVi,
  useMemberWeeklyWorkout,
  type WeeklyDayExerciseItem,
  type WeeklyDaySchedule,
} from './useMemberWeeklyWorkout'

const appStore = useAppStore()
const authStore = useAuthStore()
const {
  activePlan,
  catalog,
  activeInjuryCodes,
  weekSchedule,
  todaySchedule,
  loadWeeklyBundle,
  swapSingleExercise,
  rotateWholeDayWorkout,
} = useMemberWeeklyWorkout()

const expandedWeekday = ref<number>(-1)
const workoutDrawerDay = ref<WeeklyDaySchedule | null>(null)
const optionsSheetOpen = ref(false)
const generatingAi = ref(false)

// Safe single-exercise swap sheet
const swapTarget = ref<WeeklyDayExerciseItem | null>(null)
const swapLoading = ref(false)
const swapList = ref<SafeAlternativeExerciseDto[]>([])

const detailTarget = ref<WeeklyDayExerciseItem | null>(null)

const activeExpandedIndex = computed(() =>
  expandedWeekday.value >= 0 ? expandedWeekday.value : todaySchedule.value.weekdayIndex,
)

const weekRangeLabel = computed(() => {
  const first = weekSchedule.value[0]
  const last = weekSchedule.value[6]
  if (!first || !last) return ''
  const [, m1, d1] = first.isoDate.split('-')
  const [, m2, d2] = last.isoDate.split('-')
  if (m1 === m2) {
    return `${Number(d1)} — ${Number(d2)} THÁNG ${Number(m2)}`
  }
  return `${Number(d1)}/${Number(m1)} — ${Number(d2)}/${Number(m2)}`
})

async function openSwapForItem(item: WeeklyDayExerciseItem): Promise<void> {
  swapTarget.value = item
  swapList.value = []

  if (!item.exerciseId || !navigator.onLine) {
    swapList.value = catalog.value
      .filter(
        (c) =>
          c.isActive &&
          c.primaryMuscle === item.primaryMuscle &&
          c.id !== item.exerciseId &&
          c.equipmentStatus !== 'Broken' &&
          c.equipmentStatus !== 'Maintenance' &&
          c.equipmentStatus !== 'Decommissioned' &&
          !c.contraindications.some((x) => activeInjuryCodes.value.has(x.code.trim().toUpperCase())),
      )
      .slice(0, 6)
      .map((c) => ({
        id: c.id,
        code: c.code,
        name: c.name,
        primaryMuscle: c.primaryMuscle,
        primaryMuscleLabel: c.primaryMuscleLabel,
        difficulty: c.difficulty,
        difficultyLabel: mapDifficultyShortVi(c.difficulty),
        setupGuide: c.setupGuide,
        videoUrl: c.videoUrl,
        thumbnailUrl: c.thumbnailUrl,
        equipmentId: c.equipmentId,
        equipmentCode: c.equipmentCode,
        equipmentName: c.equipmentName,
        equipmentStatus: c.equipmentStatus,
        equipmentStatusLabel: c.equipmentStatusLabel,
      }))
    return
  }

  swapLoading.value = true
  try {
    const res = await getSafeExerciseAlternativesApi(item.exerciseId)
    swapList.value = res.alternatives
  } catch {
    swapList.value = []
  } finally {
    swapLoading.value = false
  }
}

function confirmSwap(alt: SafeAlternativeExerciseDto): void {
  if (!swapTarget.value) return
  const found = catalog.value.find((c) => c.id === alt.id)
  if (found) {
    swapSingleExercise(swapTarget.value.key, found)
    appStore.pushToast({
      kind: TOAST_KINDS.Success,
      message: `Đã đổi tạm sang "${alt.name}" cho buổi này.`,
    })
  }
  swapTarget.value = null
}

async function startDaySession(day: WeeklyDaySchedule): Promise<void> {
  await unlockAudioContext()
  workoutDrawerDay.value = day
}

async function handleGenerateAiRoadmap(): Promise<void> {
  generatingAi.value = true
  try {
    await generateAiRoadmapApi(4)
    if (authStore.user?.id) {
      await loadWeeklyBundle(authStore.user.id)
    }
    optionsSheetOpen.value = false
    appStore.pushToast({
      kind: TOAST_KINDS.Success,
      title: 'Đã cập nhật lộ trình tham khảo AI',
      message: 'Giáo án PT (nếu có) vẫn được ưu tiên mặc định theo quy định BR-05.',
    })
  } catch {
    appStore.pushToast({
      kind: TOAST_KINDS.Warning,
      message: 'Cần gói hội viên đang hoạt động để sinh lộ trình AI mới.',
    })
  } finally {
    generatingAi.value = false
  }
}

onMounted(() => {
  if (authStore.user?.id) {
    void loadWeeklyBundle(authStore.user.id)
  }
})
</script>

<template>
  <div class="space-y-5">
    <!-- Top Header (Image #3) -->
    <div class="flex items-start justify-between gap-3 pt-1">
      <div>
        <h1 class="text-3xl font-extrabold tracking-tight text-white">Lịch tập</h1>
        <p class="mt-1 text-xs font-bold tracking-[0.14em] text-white/55 uppercase">TUẦN NÀY</p>
        <p class="mt-0.5 text-xs font-semibold tracking-[0.12em] text-white/55 uppercase">
          {{ weekRangeLabel }}
        </p>
      </div>

      <div class="flex shrink-0 items-center gap-2">
        <MemberNotificationButton />
        <button
          type="button"
          class="flex h-12 w-12 shrink-0 cursor-pointer items-center justify-center rounded-full border border-white/12 bg-[#161b22] text-white transition hover:border-[#c8f135]/50"
          aria-label="Tùy chọn lịch tập & lịch hẹn PT"
          @click="optionsSheetOpen = true"
        >
          <SlidersHorizontal class="h-5 w-5" />
        </button>
      </div>
    </div>

    <!-- Thanh 7 ngày T2..CN (Image #3) -->
    <div class="grid grid-cols-7 gap-1 rounded-[1.6rem] border border-white/8 bg-[#14181e] p-2">
      <button
        v-for="day in weekSchedule"
        :key="day.isoDate"
        type="button"
        class="flex min-h-24 cursor-pointer flex-col items-center justify-between rounded-[1.2rem] px-1 py-2.5 text-center transition"
        :class="
          day.weekdayIndex === activeExpandedIndex
            ? 'border border-[#c8f135] bg-[#1e2814] text-white shadow-[0_0_16px_rgba(200,241,53,0.18)]'
            : 'text-white/75 hover:bg-white/[0.04]'
        "
        @click="expandedWeekday = day.weekdayIndex"
      >
        <span class="text-[11px] font-semibold text-white/50">{{ day.shortDay }}</span>
        <span class="truncate text-xs font-extrabold">{{ day.focusTitle }}</span>
        <span
          v-if="day.isToday"
          class="rounded-full bg-[#c8f135] px-1.5 py-0.5 text-[9px] font-black text-[#0b0e11] uppercase"
        >
          HÔM NAY
        </span>
        <span
          v-else
          class="flex h-5 w-5 items-center justify-center rounded-full border border-white/25"
        >
          <Check v-if="day.completed" class="h-3 w-3 text-[#c8f135]" />
        </span>
        <span class="text-xs font-bold tabular-nums">{{ day.dateNumber }}</span>
      </button>
    </div>

    <!-- Danh sách Accordion các ngày trong tuần (Image #3) -->
    <div class="space-y-3">
      <div
        v-for="day in weekSchedule"
        :key="day.isoDate"
        class="overflow-hidden rounded-[1.75rem] transition-all"
        :class="
          day.weekdayIndex === activeExpandedIndex
            ? 'border-2 border-[#c8f135] bg-[#14181e] shadow-[0_0_28px_rgba(200,241,53,0.14)]'
            : 'border border-white/8 bg-[#14181e]'
        "
      >
        <!-- Thanh tiêu đề mỗi ngày -->
        <button
          type="button"
          class="flex min-h-16 w-full cursor-pointer items-center justify-between gap-3 px-4 py-3.5 text-left"
          @click="expandedWeekday = day.weekdayIndex"
        >
          <div class="flex items-center gap-3.5">
            <span class="w-8 border-r border-white/12 pr-2 text-base font-extrabold text-white">
              {{ day.shortDay }}
            </span>
            <span class="text-lg font-extrabold text-white">{{ day.focusTitle }}</span>
            <span
              v-if="day.isToday"
              class="rounded-full bg-[#c8f135] px-2.5 py-0.5 text-xs font-black text-[#0b0e11] uppercase"
            >
              HÔM NAY
            </span>
          </div>

          <div class="flex items-center gap-2.5">
            <span class="text-sm font-semibold text-white/60 tabular-nums">{{
              day.dateNumber
            }}</span>
            <span
              class="flex h-6 w-6 items-center justify-center rounded-full border"
              :class="
                day.completed
                  ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                  : 'border-white/30'
              "
            >
              <Check v-if="day.completed" class="h-3.5 w-3.5" />
            </span>
          </div>
        </button>

        <!-- Phần bung chi tiết của ngày đang mở (Image #3) -->
        <div
          v-if="day.weekdayIndex === activeExpandedIndex"
          class="border-t border-white/8"
        >
          <div class="flex flex-wrap items-center justify-between gap-2 px-4 py-3">
            <span class="text-sm text-white/60">{{ day.exercises.length }} bài</span>
            <div class="flex items-center gap-2">
              <button
                v-if="!day.isRestDay"
                type="button"
                class="inline-flex min-h-11 cursor-pointer items-center gap-1.5 rounded-full border border-white/12 bg-white/[0.06] px-4 py-2 text-xs font-bold text-white transition hover:border-[#c8f135]/40"
                @click="rotateWholeDayWorkout(day.weekdayIndex)"
              >
                <ArrowLeftRight class="h-3.5 w-3.5" />
                <span>Đổi cả buổi</span>
              </button>
              <button
                v-if="!day.isRestDay"
                type="button"
                class="inline-flex min-h-11 cursor-pointer items-center gap-1.5 rounded-full bg-[#c8f135] px-4 py-2 text-xs font-extrabold text-[#0b0e11]"
                @click="startDaySession(day)"
              >
                <Play class="h-3.5 w-3.5 fill-current" />
                <span>Bắt đầu</span>
              </button>
            </div>
          </div>

          <template v-if="!day.isRestDay">
            <!-- Khởi động -->
            <div
              class="flex items-center justify-between gap-3 border-t border-white/7 px-4 py-3.5"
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
              <ChevronRight class="h-5 w-5 text-white/35" />
            </div>

            <!-- Danh sách từng bài kèm nút Đổi bài an toàn ⇄ -->
            <div class="divide-y divide-white/7 border-t border-white/7">
              <div
                v-for="ex in day.exercises"
                :key="ex.key"
                class="flex items-center justify-between gap-2.5 px-4 py-3.5"
              >
                <button
                  type="button"
                  class="flex min-w-0 flex-1 cursor-pointer items-center gap-3.5 text-left"
                  @click="detailTarget = ex"
                >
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
                </button>

                <div class="flex shrink-0 items-center gap-1.5">
                  <button
                    type="button"
                    class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/12 bg-white/[0.06] text-white/80 transition hover:border-[#c8f135]/50 hover:text-[#c8f135]"
                    aria-label="Đổi bài tập tương đương"
                    title="Đổi bài tập tương đương"
                    @click="openSwapForItem(ex)"
                  >
                    <ArrowLeftRight class="h-4 w-4" />
                  </button>
                  <button
                    type="button"
                    class="flex h-11 w-8 cursor-pointer items-center justify-center text-white/45 hover:text-white"
                    aria-label="Xem hướng dẫn bài tập"
                    @click="detailTarget = ex"
                  >
                    <ChevronRight class="h-5 w-5" />
                  </button>
                </div>
              </div>
            </div>

            <!-- Giãn cơ -->
            <div
              class="flex items-center justify-between gap-3 border-t border-white/7 px-4 py-3.5"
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
              <ChevronRight class="h-5 w-5 text-white/35" />
            </div>
          </template>

          <div v-else class="border-t border-white/7 px-4 py-5 text-sm text-white/65">
            Ngày nghỉ ngơi giúp cơ bắp phục hồi và siêu bù năng lượng.
          </div>
        </div>
      </div>
    </div>

    <!-- Lối tắt nhanh Đặt lịch PT 120 phút -->
    <RouterLink
      to="/member/bookings"
      class="flex items-center justify-between gap-3 rounded-[1.6rem] border border-white/10 bg-[#14181e] p-4 transition hover:border-[#c8f135]/40"
    >
      <div class="flex items-center gap-3.5">
        <div
          class="flex h-12 w-12 shrink-0 items-center justify-center rounded-2xl bg-[#c8f135]/14 text-[#c8f135]"
        >
          <CalendarClock class="h-5 w-5" />
        </div>
        <div>
          <p class="text-sm font-extrabold text-white">Lịch hẹn Huấn luyện viên (PT 120 phút)</p>
          <p class="text-xs text-white/55">Đặt ca tập 1-1, xác nhận hoàn thành hoặc đổi giờ</p>
        </div>
      </div>
      <ChevronRight class="h-5 w-5 shrink-0 text-white/45" />
    </RouterLink>

    <!-- Trình tập tương tác -->
    <ActiveWorkoutDrawer
      v-if="workoutDrawerDay"
      :open="workoutDrawerDay !== null"
      :day="workoutDrawerDay"
      :plan-id="activePlan?.id ?? null"
      :catalog="catalog"
      @close="workoutDrawerDay = null"
      @finished="authStore.user?.id && loadWeeklyBundle(authStore.user.id)"
      @swap="swapSingleExercise"
    />

    <!-- Bảng trượt Đổi bài tập an toàn (X-05) -->
    <MemberBottomSheet
      :open="swapTarget !== null"
      :title="`Đổi bài · ${swapTarget?.name ?? ''}`"
      subtitle="Tự động lọc bỏ bài chống chỉ định chấn thương và máy đang bảo trì"
      @close="swapTarget = null"
    >
      <div class="space-y-2.5 pb-2">
        <p v-if="swapLoading" class="py-4 text-center text-sm text-white/60">
          Đang tìm bài tập thay thế an toàn...
        </p>
        <p v-else-if="swapList.length === 0" class="py-4 text-center text-sm text-white/60">
          Không có bài tập thay thế cùng nhóm cơ lúc này.
        </p>
        <button
          v-for="alt in swapList"
          :key="alt.id"
          type="button"
          class="flex min-h-14 w-full cursor-pointer items-center justify-between gap-3 rounded-2xl border border-white/10 bg-white/[0.04] px-4 py-3 text-left transition hover:border-[#c8f135]/50"
          @click="confirmSwap(alt)"
        >
          <div>
            <p class="text-sm font-bold text-white">{{ alt.name }}</p>
            <p class="text-xs text-white/55">
              {{ alt.primaryMuscleLabel }} · {{ alt.equipmentName ?? 'Tay không' }}
            </p>
          </div>
          <span class="rounded-full bg-[#c8f135]/15 px-3 py-1 text-xs font-bold text-[#c8f135]">
            Chọn
          </span>
        </button>
      </div>
    </MemberBottomSheet>

    <!-- Bảng trượt Chi tiết hướng dẫn bài tập -->
    <MemberBottomSheet
      :open="detailTarget !== null"
      :title="detailTarget?.name ?? ''"
      :subtitle="detailTarget?.subtitleVi ?? ''"
      @close="detailTarget = null"
    >
      <div v-if="detailTarget" class="space-y-4 pb-2">
        <ExerciseVideoPlayer
          :code="detailTarget.code"
          :video-url="detailTarget.videoUrl"
          :thumbnail-url="detailTarget.thumbnailUrl"
          :primary-muscle="detailTarget.primaryMuscle"
          :title="detailTarget.name"
        />
        <p class="rounded-2xl bg-white/[0.04] p-4 text-sm leading-relaxed text-white/80">
          {{ detailTarget.setupGuide }}
        </p>
      </div>
    </MemberBottomSheet>

    <!-- Bảng trượt Tùy chọn Lịch tập & AI -->
    <MemberBottomSheet
      :open="optionsSheetOpen"
      title="Tùy chọn lịch tập"
      subtitle="Quản lý giáo án PT, lộ trình AI và đặt lịch 1-1"
      @close="optionsSheetOpen = false"
    >
      <div class="space-y-3 pb-2">
        <RouterLink
          to="/member/bookings"
          class="flex min-h-14 items-center justify-between rounded-2xl border border-white/10 bg-white/[0.04] px-4 py-3 text-sm font-bold text-white hover:border-[#c8f135]/40"
          @click="optionsSheetOpen = false"
        >
          <span>Đặt & quản lý lịch PT (120 phút)</span>
          <ChevronRight class="h-5 w-5 text-white/45" />
        </RouterLink>

        <RouterLink
          to="/member/workout-player"
          class="flex min-h-14 items-center justify-between rounded-2xl border border-white/10 bg-white/[0.04] px-4 py-3 text-sm font-bold text-white hover:border-[#c8f135]/40"
          @click="optionsSheetOpen = false"
        >
          <span>Mở trình tập chi tiết & xử lý xung đột đồng bộ</span>
          <ChevronRight class="h-5 w-5 text-white/45" />
        </RouterLink>

        <button
          type="button"
          class="flex min-h-14 w-full cursor-pointer items-center justify-between rounded-2xl border border-[#c8f135]/35 bg-[#c8f135]/12 px-4 py-3 text-left text-sm font-bold text-[#c8f135]"
          :disabled="generatingAi"
          @click="handleGenerateAiRoadmap"
        >
          <span class="inline-flex items-center gap-2">
            <Sparkles class="h-4 w-4" />
            <span>{{
              generatingAi ? 'Đang tạo lộ trình AI...' : 'Tạo mới lộ trình gợi ý bằng AI'
            }}</span>
          </span>
          <ChevronRight class="h-5 w-5" />
        </button>
      </div>
    </MemberBottomSheet>
  </div>
</template>
