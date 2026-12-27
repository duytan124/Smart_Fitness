<script setup lang="ts">
import {
  ArrowLeftRight,
  CalendarClock,
  Check,
  ChevronRight,
  Flame,
  Leaf,
  Pencil,
  Plus,
  SlidersHorizontal,
  Sparkles,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import { type ExerciseDto } from '@/services/exerciseApi'
import { generateAiRoadmapApi } from '@/services/nutritionApi'
import { TOAST_KINDS, useAppStore } from '@/stores/app'
import { useAuthStore } from '@/stores/auth'
import DifficultySignalBadge from './components/DifficultySignalBadge.vue'
import MemberBottomSheet from './components/MemberBottomSheet.vue'
import MemberNotificationButton from './components/MemberNotificationButton.vue'
import MuscleFigureSvg from './components/MuscleFigureSvg.vue'
import ScheduleDayChangeSheet from './components/schedule/ScheduleDayChangeSheet.vue'
import ScheduleExerciseDetailModal from './components/schedule/ScheduleExerciseDetailModal.vue'
import ScheduleExercisePickerModal from './components/schedule/ScheduleExercisePickerModal.vue'
import ScheduleExerciseSwapSheet from './components/schedule/ScheduleExerciseSwapSheet.vue'
import ScheduleSessionEditorModal from './components/schedule/ScheduleSessionEditorModal.vue'
import {
  splitExerciseDisplayNames,
  useMemberWeeklyWorkout,
  type WeeklyDayExerciseItem,
  type WeeklyDaySchedule,
} from './useMemberWeeklyWorkout'

const appStore = useAppStore()
const authStore = useAuthStore()
const {
  catalog,
  activeInjuryCodes,
  weekSchedule,
  todaySchedule,
  loadWeeklyBundle,
  replaceSingleDayExercise,
  replaceDayExercises,
  appendExerciseToDay,
} = useMemberWeeklyWorkout()

// Cho phép đóng/mở từng thứ khi click (mặc định mở ngày hôm nay)
const expandedWeekday = ref<number | null>(todaySchedule.value.weekdayIndex)

const optionsSheetOpen = ref(false)
const generatingAi = ref(false)

// 1. Sheet "Đổi cả buổi" (Image #2 & #3)
const changeDayWeekday = ref<number | null>(null)
const changeDayTarget = computed<WeeklyDaySchedule | null>(() => {
  if (changeDayWeekday.value === null) return null
  return weekSchedule.value[changeDayWeekday.value] ?? null
})

// 2. Sheet "Đổi 1 bài tập" (Image #5)
const swapContext = ref<{ weekdayIndex: number; item: WeeklyDayExerciseItem } | null>(null)

// 3. Màn "Chi tiết bài tập" từng bước (Image #6)
const detailTarget = ref<WeeklyDayExerciseItem | null>(null)

// 4. Màn "Chọn bài tập" + "Lọc & sắp xếp" (Image #7, #8, #9)
const pickerContext = ref<{
  mode: 'append' | 'replace'
  weekdayIndex: number
  targetItemKey?: string
  preferredMuscle?: string
} | null>(null)

// 5. Màn "Sửa buổi tập" (Image #10, #11, #12)
const editorWeekday = ref<number | null>(null)
const editorDayTarget = computed<WeeklyDaySchedule | null>(() => {
  if (editorWeekday.value === null) return null
  return weekSchedule.value[editorWeekday.value] ?? null
})

// Sheet xem nhanh Khởi động / Giãn cơ
const routineSheetType = ref<'warmup' | 'cooldown' | null>(null)

const WARMUP_STEPS = [
  'Xoay khớp cổ tay, cổ chân và khớp vai hai chiều (45 giây).',
  'Mở lồng ngực kết hợp xoay cột sống ngực nhẹ nhàng (45 giây).',
  'Nâng cao gối tại chỗ hoặc bước nhanh kích hoạt nhịp tim (60 giây).',
  'Squat không tạ chậm mở khớp hông và đầu gối (45 giây).',
  'Kích hoạt cơ trọng tâm và hít thở sâu chuẩn bị vào hiệp chính (45 giây).',
]

const COOLDOWN_STEPS = [
  'Đi bộ chậm hạ nhịp tim và điều hòa hơi thở sâu (60 giây).',
  'Kéo giãn nhóm cơ chính vừa tập giữ tĩnh không nhún (60 giây).',
  'Mở ngực và giãn cơ vai sau chéo tay trước ngực (60 giây).',
  'Giãn gập hông và cơ đùi trước mỗi bên (60 giây).',
  'Giãn đùi sau và bắp chân kết hợp thở ra chậm (60 giây).',
  'Thả lỏng cột sống tư thế em bé (Child’s Pose) phục hồi toàn thân (60 giây).',
]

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

const hasUnderlyingModalForPicker = computed(
  () => editorWeekday.value !== null || swapContext.value !== null,
)

function toggleWeekday(weekdayIndex: number): void {
  expandedWeekday.value = expandedWeekday.value === weekdayIndex ? null : weekdayIndex
}

function openChangeWholeDay(day: WeeklyDaySchedule): void {
  changeDayWeekday.value = day.weekdayIndex
}

function handleSaveWholeDay(items: WeeklyDayExerciseItem[]): void {
  if (changeDayWeekday.value === null) return
  const dayIdx = changeDayWeekday.value
  replaceDayExercises(dayIdx, items)
  changeDayWeekday.value = null
  appStore.pushToast({
    kind: TOAST_KINDS.Success,
    message: `Đã cập nhật buổi tập (${items.length} bài).`,
  })
}

function openSwapSingleExercise(weekdayIndex: number, item: WeeklyDayExerciseItem): void {
  swapContext.value = { weekdayIndex, item }
}

function handleConfirmSingleSwap(replacement: ExerciseDto): void {
  if (!swapContext.value) return
  const { weekdayIndex, item } = swapContext.value
  replaceSingleDayExercise(weekdayIndex, item.key, replacement)
  const { title } = splitExerciseDisplayNames(replacement.name, replacement.primaryMuscleLabel)
  swapContext.value = null
  appStore.pushToast({
    kind: TOAST_KINDS.Success,
    message: `Đã đổi sang bài "${title}".`,
  })
}

function openLibraryFromSwap(): void {
  if (!swapContext.value) return
  pickerContext.value = {
    mode: 'replace',
    weekdayIndex: swapContext.value.weekdayIndex,
    targetItemKey: swapContext.value.item.key,
    preferredMuscle: swapContext.value.item.primaryMuscle,
  }
}

function openAddExercisePicker(day: WeeklyDaySchedule): void {
  pickerContext.value = {
    mode: 'append',
    weekdayIndex: day.weekdayIndex,
    preferredMuscle: day.primaryMuscle,
  }
}

function handlePickerSelect(exercise: ExerciseDto): void {
  const ctx = pickerContext.value
  if (!ctx) return

  const { title } = splitExerciseDisplayNames(exercise.name, exercise.primaryMuscleLabel)
  if (ctx.mode === 'replace' && ctx.targetItemKey) {
    replaceSingleDayExercise(ctx.weekdayIndex, ctx.targetItemKey, exercise)
    pickerContext.value = null
    swapContext.value = null
    appStore.pushToast({
      kind: TOAST_KINDS.Success,
      message: `Đã đổi sang bài "${title}".`,
    })
    return
  }

  appendExerciseToDay(ctx.weekdayIndex, exercise)
  pickerContext.value = null
  appStore.pushToast({
    kind: TOAST_KINDS.Success,
    message: `Đã thêm "${title}" vào cuối buổi tập.`,
  })
}

function openSessionEditor(day: WeeklyDaySchedule): void {
  editorWeekday.value = day.weekdayIndex
}

function handleSessionEditorUpdate(payload: {
  focusTitle: string
  items: WeeklyDayExerciseItem[]
}): void {
  if (editorWeekday.value === null) return
  replaceDayExercises(editorWeekday.value, payload.items, {
    focusTitle: payload.focusTitle,
  })
}

function openAddFromSessionEditor(): void {
  if (!editorDayTarget.value) return
  openAddExercisePicker(editorDayTarget.value)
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
    <!-- Top Header -->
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

    <!-- Thanh 7 ngày T2..CN -->
    <div class="grid grid-cols-7 gap-1 rounded-[1.6rem] border border-white/8 bg-[#14181e] p-1.5">
      <button
        v-for="day in weekSchedule"
        :key="day.isoDate"
        type="button"
        class="flex min-h-23 cursor-pointer flex-col items-center justify-between rounded-[1.15rem] px-0.5 py-2 text-center transition"
        :class="
          day.weekdayIndex === expandedWeekday
            ? 'border border-[#c8f135] bg-[#1e2814] text-white shadow-[0_0_16px_rgba(200,241,53,0.18)]'
            : 'text-white/75 hover:bg-white/[0.04]'
        "
        @click="toggleWeekday(day.weekdayIndex)"
      >
        <span class="text-[11px] font-semibold text-white/50">{{ day.shortDay }}</span>
        <span class="w-full truncate px-0.5 text-xs font-extrabold">{{ day.focusTitle }}</span>
        <span
          v-if="day.isToday"
          class="inline-flex h-4.5 items-center justify-center rounded-full bg-[#c8f135] px-1 text-[7.5px] leading-none font-extrabold tracking-tight whitespace-nowrap text-[#0b0e11] uppercase"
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

    <!-- Danh sách Accordion các thứ trong tuần: Click để Đóng / Mở, KHÔNG có nút Bắt đầu (Image #1) -->
    <div class="space-y-3">
      <div
        v-for="day in weekSchedule"
        :key="day.isoDate"
        class="overflow-hidden rounded-[1.75rem] transition-all"
        :class="
          day.weekdayIndex === expandedWeekday
            ? 'border-2 border-[#c8f135] bg-[#14181e] shadow-[0_0_28px_rgba(200,241,53,0.14)]'
            : 'border border-white/8 bg-[#14181e]'
        "
      >
        <!-- Thanh tiêu đề mỗi thứ (click sẽ đóng/mở) -->
        <button
          type="button"
          :aria-expanded="day.weekdayIndex === expandedWeekday"
          class="flex min-h-16 w-full cursor-pointer items-center justify-between gap-3 px-4 py-3.5 text-left"
          @click="toggleWeekday(day.weekdayIndex)"
        >
          <div class="flex min-w-0 items-center gap-3.5">
            <span class="w-9 shrink-0 border-r border-white/12 pr-2.5 text-base font-extrabold text-white">
              {{ day.shortDay }}
            </span>
            <span class="truncate text-lg font-extrabold text-white">{{ day.focusTitle }}</span>
            <span
              v-if="day.isToday"
              class="shrink-0 rounded-full bg-[#c8f135] px-2 py-0.5 text-[10px] leading-tight font-extrabold tracking-wide whitespace-nowrap text-[#0b0e11] uppercase"
            >
              HÔM NAY
            </span>
          </div>

          <div class="flex shrink-0 items-center gap-2.5">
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

        <!-- Phần chi tiết khi mở 1 thứ (Image #1) -->
        <div
          v-if="day.weekdayIndex === expandedWeekday"
          class="border-t border-white/8"
        >
          <!-- Hàng tóm tắt số bài + Nút Đổi cả buổi (KHÔNG có nút Bắt đầu) -->
          <div class="flex items-center justify-between gap-2 px-4 py-3">
            <span class="text-sm font-medium text-white/60">{{ day.exercises.length }} bài</span>
            <button
              type="button"
              class="inline-flex min-h-10 cursor-pointer items-center gap-1.5 rounded-full border border-white/12 bg-white/[0.06] px-4 py-2 text-xs font-bold text-white transition hover:border-[#c8f135]/45 hover:bg-white/[0.1]"
              @click="openChangeWholeDay(day)"
            >
              <ArrowLeftRight class="h-3.5 w-3.5" />
              <span>Đổi cả buổi</span>
            </button>
          </div>

          <template v-if="!day.isRestDay || day.exercises.length > 0">
            <!-- Khởi động -->
            <button
              type="button"
              class="flex w-full cursor-pointer items-center justify-between gap-3 border-t border-white/7 px-4 py-3.5 text-left transition hover:bg-white/[0.03]"
              @click="routineSheetType = 'warmup'"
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

            <!-- Danh sách bài tập trong buổi (Image #1) -->
            <div v-if="day.exercises.length > 0" class="divide-y divide-white/7 border-t border-white/7">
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
                    class="h-14 w-14 shrink-0 overflow-hidden rounded-2xl border border-white/10 bg-[#0b0e11]"
                  >
                    <img
                      :src="ex.thumbnailUrl"
                      :alt="ex.name"
                      loading="lazy"
                      decoding="async"
                      class="h-full w-full object-cover"
                    />
                  </div>
                  <MuscleFigureSvg v-else :muscle="ex.primaryMuscle" compact />

                  <div class="min-w-0">
                    <p class="truncate text-base font-extrabold text-white">{{ ex.name }}</p>
                    <p class="truncate text-xs text-white/55">{{ ex.subtitleVi }}</p>
                    <div class="mt-1.5 flex flex-wrap items-center gap-2 text-xs text-white/75">
                      <span class="font-semibold tabular-nums">
                        {{ ex.sets }} × {{ ex.reps
                        }}<template v-if="ex.mode === 'reps' && ex.weightKg > 0">
                          · {{ ex.weightKg }}kg
                        </template>
                      </span>
                      <DifficultySignalBadge :level="ex.difficultyBadge" />
                    </div>
                  </div>
                </button>

                <div class="flex shrink-0 items-center gap-1">
                  <button
                    type="button"
                    class="flex h-10 w-10 cursor-pointer items-center justify-center rounded-full border border-white/12 bg-white/[0.06] text-white/80 transition hover:border-[#c8f135]/50 hover:text-[#c8f135]"
                    aria-label="Thay đổi bài tập"
                    title="Thay đổi bài tập"
                    @click="openSwapSingleExercise(day.weekdayIndex, ex)"
                  >
                    <ArrowLeftRight class="h-4 w-4" />
                  </button>
                  <button
                    type="button"
                    class="flex h-10 w-8 cursor-pointer items-center justify-center text-white/50 transition hover:text-white"
                    aria-label="Xem chi tiết bài tập"
                    title="Xem chi tiết bài tập"
                    @click="detailTarget = ex"
                  >
                    <ChevronRight class="h-5 w-5" />
                  </button>
                </div>
              </div>
            </div>

            <div v-else class="border-t border-white/7 px-4 py-5 text-center text-xs text-white/55">
              Chưa có bài tập nào trong buổi. Nhấn <strong>+ Thêm bài</strong> bên dưới để thêm bài tập.
            </div>

            <!-- Giãn cơ -->
            <button
              type="button"
              class="flex w-full cursor-pointer items-center justify-between gap-3 border-t border-white/7 px-4 py-3.5 text-left transition hover:bg-white/[0.03]"
              @click="routineSheetType = 'cooldown'"
            >
              <div class="flex items-center gap-3.5">
                <div
                  class="flex h-12 w-12 shrink-0 items-center justify-center rounded-2xl bg-[#192416] text-[#c8f135]"
                >
                  <Leaf class="h-5 w-5" />
                </div>
                <div>
                  <p class="text-sm font-bold text-white">Giãn cơ</p>
                  <p class="text-xs text-white/55">6 động tác · 6 phút</p>
                </div>
              </div>
              <ChevronRight class="h-5 w-5 text-white/40" />
            </button>
          </template>

          <div v-else class="border-t border-white/7 px-4 py-5 text-sm text-white/60">
            Ngày nghỉ ngơi giúp cơ bắp phục hồi và siêu bù năng lượng. Bạn vẫn có thể thêm bài hoặc sửa buổi tập bên dưới.
          </div>

          <!-- Thanh hành động đáy thẻ: [ + Thêm bài ] [ ✎ Sửa buổi ] (Image #1) -->
          <div class="flex items-center gap-2.5 border-t border-white/7 px-4 py-3.5">
            <button
              type="button"
              class="flex min-h-12 flex-1 cursor-pointer items-center justify-center gap-2 rounded-full border border-white/25 bg-transparent px-4 text-sm font-extrabold text-white transition hover:border-[#c8f135]/60 hover:bg-white/[0.04]"
              @click="openAddExercisePicker(day)"
            >
              <Plus class="h-4.5 w-4.5" />
              <span>Thêm bài</span>
            </button>

            <button
              type="button"
              class="inline-flex min-h-12 shrink-0 cursor-pointer items-center justify-center gap-2 rounded-full border border-white/10 bg-white/[0.07] px-5 text-sm font-extrabold text-white transition hover:border-[#c8f135]/50 hover:bg-white/[0.12]"
              @click="openSessionEditor(day)"
            >
              <Pencil class="h-4 w-4" />
              <span>Sửa buổi</span>
            </button>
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

    <!-- 1. Bảng Đổi cả buổi (Image #2 & #3) -->
    <ScheduleDayChangeSheet
      :open="changeDayTarget !== null"
      :day="changeDayTarget"
      :catalog="catalog"
      :active-injury-codes="activeInjuryCodes"
      @close="changeDayWeekday = null"
      @save="handleSaveWholeDay"
    />

    <!-- 2. Bảng Đổi 1 bài tập (Image #5) -->
    <ScheduleExerciseSwapSheet
      :open="swapContext !== null"
      :target="swapContext?.item ?? null"
      :catalog="catalog"
      :active-injury-codes="activeInjuryCodes"
      @close="swapContext = null"
      @confirm="handleConfirmSingleSwap"
      @open-library="openLibraryFromSwap"
    />

    <!-- 3. Màn Chi tiết bài tập từng bước chỉ xem (Image #6) -->
    <ScheduleExerciseDetailModal
      :open="detailTarget !== null"
      :exercise="detailTarget"
      @close="detailTarget = null"
    />

    <!-- 4. Màn Sửa buổi tập (Image #10, #11, #12) -->
    <ScheduleSessionEditorModal
      :open="editorDayTarget !== null"
      :day="editorDayTarget"
      @close="editorWeekday = null"
      @update="handleSessionEditorUpdate"
      @request-add="openAddFromSessionEditor"
    />

    <!-- 5. Màn Chọn bài tập + Bộ lọc Lọc & sắp xếp (Image #7, #8, #9 & #12) -->
    <ScheduleExercisePickerModal
      :open="pickerContext !== null"
      :catalog="catalog"
      :active-injury-codes="activeInjuryCodes"
      :preferred-muscle="pickerContext?.preferredMuscle ?? ''"
      :keep-body-locked-on-close="hasUnderlyingModalForPicker"
      @close="pickerContext = null"
      @select="handlePickerSelect"
    />

    <!-- Bảng xem các bước Khởi động / Giãn cơ -->
    <MemberBottomSheet
      :open="routineSheetType !== null"
      :title="routineSheetType === 'warmup' ? 'Khởi động đầu buổi' : 'Giãn cơ cuối buổi'"
      :subtitle="
        routineSheetType === 'warmup'
          ? '5 động tác · 4 phút làm nóng khớp & kích hoạt cơ'
          : '6 động tác · 6 phút thả lỏng & phục hồi cơ bắp'
      "
      @close="routineSheetType = null"
    >
      <div class="space-y-3 pb-2">
        <div
          v-for="(step, idx) in routineSheetType === 'warmup' ? WARMUP_STEPS : COOLDOWN_STEPS"
          :key="idx"
          class="flex items-start gap-3 rounded-2xl border border-white/8 bg-white/[0.04] p-3.5"
        >
          <span
            class="flex h-9 w-10 shrink-0 items-center justify-center rounded-xl border border-[#c8f135]/45 bg-[#1b2413] text-xs font-extrabold text-[#c8f135] tabular-nums"
          >
            {{ String(idx + 1).padStart(2, '0') }}
          </span>
          <p class="pt-1 text-sm leading-relaxed text-white/90">{{ step }}</p>
        </div>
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
          <span>Đặt &amp; quản lý lịch PT (120 phút)</span>
          <ChevronRight class="h-5 w-5 text-white/45" />
        </RouterLink>

        <RouterLink
          to="/member/workout-player"
          class="flex min-h-14 items-center justify-between rounded-2xl border border-white/10 bg-white/[0.04] px-4 py-3 text-sm font-bold text-white hover:border-[#c8f135]/40"
          @click="optionsSheetOpen = false"
        >
          <span>Mở trình tập chi tiết &amp; xử lý xung đột đồng bộ</span>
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
