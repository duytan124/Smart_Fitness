<script setup lang="ts">
import { ChevronDown, ChevronLeft, ChevronUp, Minus, Plus, Trash2 } from 'lucide-vue-next'
import { onBeforeUnmount, ref, watch } from 'vue'
import { useAppStore } from '@/stores/app'
import {
  normalizeDayExerciseItem,
  type ExerciseTargetMode,
  type WeeklyDayExerciseItem,
  type WeeklyDaySchedule,
} from '../../useMemberWeeklyWorkout'

const props = defineProps<{
  open: boolean
  day: WeeklyDaySchedule | null
}>()

const emit = defineEmits<{
  (e: 'close'): void
  (e: 'request-add'): void
  (
    e: 'update',
    payload: { focusTitle: string; items: WeeklyDayExerciseItem[] },
  ): void
}>()

const appStore = useAppStore()

const sessionTitle = ref('')
const draftItems = ref<WeeklyDayExerciseItem[]>([])

function syncFromProps(day: WeeklyDaySchedule | null): void {
  if (!day) {
    sessionTitle.value = ''
    draftItems.value = []
    return
  }
  sessionTitle.value = day.focusTitle
  draftItems.value = day.exercises.map((it) => normalizeDayExerciseItem({ ...it }))
}

function commitChanges(): void {
  emit('update', {
    focusTitle: sessionTitle.value.trim() || props.day?.focusTitle || 'Buổi tập',
    items: draftItems.value.map((it) => normalizeDayExerciseItem({ ...it })),
  })
}

function setItemMode(index: number, mode: ExerciseTargetMode): void {
  const item = draftItems.value[index]
  if (!item || item.mode === mode) return
  item.mode = mode
  if (mode === 'time' && (!item.durationSeconds || item.durationSeconds < 5)) {
    item.durationSeconds = 45
  }
  if (mode === 'reps' && (!item.repCount || item.repCount < 1)) {
    item.repCount = 10
  }
  draftItems.value[index] = normalizeDayExerciseItem(item)
  commitChanges()
}

function adjustSets(index: number, delta: number): void {
  const item = draftItems.value[index]
  if (!item) return
  item.sets = Math.min(20, Math.max(1, item.sets + delta))
  draftItems.value[index] = normalizeDayExerciseItem(item)
  commitChanges()
}

function adjustReps(index: number, delta: number): void {
  const item = draftItems.value[index]
  if (!item) return
  item.repCount = Math.min(100, Math.max(1, item.repCount + delta))
  draftItems.value[index] = normalizeDayExerciseItem(item)
  commitChanges()
}

function adjustDuration(index: number, delta: number): void {
  const item = draftItems.value[index]
  if (!item) return
  item.durationSeconds = Math.min(600, Math.max(5, item.durationSeconds + delta))
  draftItems.value[index] = normalizeDayExerciseItem(item)
  commitChanges()
}

function adjustWeight(index: number, delta: number): void {
  const item = draftItems.value[index]
  if (!item) return
  item.weightKg = Math.min(500, Math.max(0, Math.round((item.weightKg + delta) * 10) / 10))
  draftItems.value[index] = normalizeDayExerciseItem(item)
  commitChanges()
}

function adjustRest(index: number, delta: number): void {
  const item = draftItems.value[index]
  if (!item) return
  item.restSeconds = Math.min(600, Math.max(0, item.restSeconds + delta))
  draftItems.value[index] = normalizeDayExerciseItem(item)
  commitChanges()
}

function adjustTempoEccentric(index: number, delta: number): void {
  const item = draftItems.value[index]
  if (!item) return
  const prev = item.tempoEccentric ?? 0
  const next = Math.min(15, Math.max(0, prev + delta))
  item.tempoEccentric = next
  if (prev === 0 && next > 0) {
    if (!item.tempoPause && item.tempoPause !== 0) item.tempoPause = 1
    if (!item.tempoConcentric || item.tempoConcentric < 1) item.tempoConcentric = 2
  }
  draftItems.value[index] = normalizeDayExerciseItem(item)
  commitChanges()
}

function adjustTempoPause(index: number, delta: number): void {
  const item = draftItems.value[index]
  if (!item) return
  item.tempoPause = Math.min(15, Math.max(0, (item.tempoPause ?? 1) + delta))
  draftItems.value[index] = normalizeDayExerciseItem(item)
  commitChanges()
}

function adjustTempoConcentric(index: number, delta: number): void {
  const item = draftItems.value[index]
  if (!item) return
  item.tempoConcentric = Math.min(15, Math.max(1, (item.tempoConcentric ?? 2) + delta))
  draftItems.value[index] = normalizeDayExerciseItem(item)
  commitChanges()
}

function moveItem(index: number, direction: -1 | 1): void {
  const targetIdx = index + direction
  if (targetIdx < 0 || targetIdx >= draftItems.value.length) return
  const next = [...draftItems.value]
  const temp = next[index]!
  next[index] = next[targetIdx]!
  next[targetIdx] = temp
  draftItems.value = next
  commitChanges()
}

function removeItem(index: number): void {
  draftItems.value = draftItems.value.filter((_, i) => i !== index)
  commitChanges()
}

function handleBack(): void {
  commitChanges()
  emit('close')
}

watch(
  () => props.open,
  (isOpen) => {
    if (typeof window === 'undefined') return
    if (isOpen) {
      syncFromProps(props.day)
      document.body.style.overflow = 'hidden'
    } else {
      document.body.style.overflow = ''
    }
  },
)

// Khi người dùng nhấn "Thêm bài" ở cuối màn Sửa buổi tập, danh sách mới thêm sẽ đồng bộ ngay vào cuối
watch(
  () => props.day?.exercises.length,
  (newLen, oldLen) => {
    if (!props.open || !props.day) return
    if (typeof newLen === 'number' && typeof oldLen === 'number' && newLen > draftItems.value.length) {
      const existingKeys = new Set(draftItems.value.map((d) => d.key))
      const appended = props.day.exercises
        .filter((ex) => !existingKeys.has(ex.key))
        .map((ex) => normalizeDayExerciseItem({ ...ex }))
      if (appended.length > 0) {
        draftItems.value = [...draftItems.value, ...appended]
      }
    }
  },
)

onBeforeUnmount(() => {
  if (typeof window !== 'undefined') {
    document.body.style.overflow = ''
  }
})
</script>

<template>
  <Teleport to="body">
    <div
      v-if="open && day"
      :class="[
        'sf-member-pwa fixed inset-0 z-50 flex flex-col overflow-y-auto',
        appStore.isMemberLight ? 'sf-member-light bg-[#f4f6f9]' : 'bg-[#0b0e11]',
      ]"
      style="
        padding-top: env(safe-area-inset-top, 0px);
        padding-bottom: calc(1.5rem + env(safe-area-inset-bottom, 0px));
        padding-left: env(safe-area-inset-left, 0px);
        padding-right: env(safe-area-inset-right, 0px);
      "
      role="dialog"
      aria-modal="true"
      aria-label="Sửa buổi tập"
    >
      <!-- Thanh tiêu đề trên cùng: < SỬA BUỔI TẬP (Image #10, #11, #12) -->
      <header class="sticky top-0 z-10 bg-[#0b0e11]/92 backdrop-blur-md">
        <div class="mx-auto flex max-w-lg items-center justify-between px-4 py-3.5">
          <button
            type="button"
            class="flex h-10 w-10 cursor-pointer items-center justify-center rounded-full text-white/85 transition hover:bg-white/[0.08] hover:text-white"
            aria-label="Quay lại lịch tập"
            @click="handleBack"
          >
            <ChevronLeft class="h-6 w-6" />
          </button>

          <span class="text-xs font-extrabold tracking-[0.2em] text-white/80 uppercase">
            SỬA BUỔI TẬP
          </span>

          <span class="h-10 w-10" aria-hidden="true" />
        </div>
      </header>

      <div class="mx-auto w-full max-w-lg space-y-4 px-4 pt-2 pb-6">
        <!-- Ô TÊN BUỔI (Image #10) -->
        <div class="rounded-[1.6rem] border border-white/10 bg-[#14181e] px-4 py-3.5">
          <label class="block">
            <span class="block text-[11px] font-bold tracking-[0.14em] text-white/45 uppercase">
              TÊN BUỔI
            </span>
            <input
              v-model="sessionTitle"
              type="text"
              maxlength="40"
              placeholder="Ví dụ: Pull, Push, Legs..."
              class="mt-1 w-full bg-transparent text-lg font-extrabold text-white placeholder:text-white/35 focus:outline-none"
              @change="commitChanges"
              @blur="commitChanges"
            />
          </label>
        </div>

        <div
          v-if="draftItems.length === 0"
          class="rounded-[1.75rem] border border-dashed border-white/12 bg-[#14181e] px-4 py-8 text-center text-sm text-white/55"
        >
          Chưa có bài tập nào trong buổi. Nhấn <strong>Thêm bài</strong> bên dưới để bổ sung bài tập.
        </div>

        <!-- Danh sách thẻ chỉnh sửa từng bài tập (Image #10, #11, #12) -->
        <article
          v-for="(item, index) in draftItems"
          :key="item.key"
          class="space-y-4 rounded-[1.75rem] border border-white/10 bg-[#14181e] p-4"
        >
          <!-- Header thẻ: Tên bài + Đổi thứ tự ^ v + Xoá -->
          <div class="flex items-start justify-between gap-2">
            <div class="min-w-0">
              <h3 class="truncate text-base font-extrabold text-white">{{ item.name }}</h3>
              <p class="mt-0.5 truncate text-xs text-white/55">{{ item.subtitleVi }}</p>
            </div>

            <div class="flex shrink-0 items-center gap-1">
              <button
                type="button"
                class="flex h-9 w-9 cursor-pointer items-center justify-center rounded-full text-white/75 transition hover:bg-white/[0.08] hover:text-white disabled:cursor-not-allowed disabled:opacity-25"
                :disabled="index === 0"
                :aria-label="`Đưa ${item.name} lên trên`"
                @click="moveItem(index, -1)"
              >
                <ChevronUp class="h-5 w-5" />
              </button>
              <button
                type="button"
                class="flex h-9 w-9 cursor-pointer items-center justify-center rounded-full text-white/75 transition hover:bg-white/[0.08] hover:text-white disabled:cursor-not-allowed disabled:opacity-25"
                :disabled="index === draftItems.length - 1"
                :aria-label="`Đưa ${item.name} xuống dưới`"
                @click="moveItem(index, 1)"
              >
                <ChevronDown class="h-5 w-5" />
              </button>
              <button
                type="button"
                class="flex h-9 w-9 cursor-pointer items-center justify-center rounded-full text-rose-400 transition hover:bg-rose-500/15 hover:text-rose-300"
                :aria-label="`Xoá bài ${item.name}`"
                @click="removeItem(index)"
              >
                <Trash2 class="h-4.5 w-4.5" />
              </button>
            </div>
          </div>

          <!-- Toggle Theo rep / Tính giờ (Image #10 & #12) -->
          <div class="grid grid-cols-2 rounded-full border border-white/8 bg-[#0e1217] p-1">
            <button
              type="button"
              class="min-h-11 cursor-pointer rounded-full text-xs font-extrabold transition"
              :class="
                item.mode === 'reps'
                  ? 'bg-[#c8f135] text-[#0b0e11] shadow-[0_0_16px_rgba(200,241,53,0.25)]'
                  : 'text-white/70 hover:text-white'
              "
              @click="setItemMode(index, 'reps')"
            >
              Theo rep
            </button>
            <button
              type="button"
              class="min-h-11 cursor-pointer rounded-full text-xs font-extrabold transition"
              :class="
                item.mode === 'time'
                  ? 'bg-[#c8f135] text-[#0b0e11] shadow-[0_0_16px_rgba(200,241,53,0.25)]'
                  : 'text-white/70 hover:text-white'
              "
              @click="setItemMode(index, 'time')"
            >
              Tính giờ
            </button>
          </div>

          <!-- CÁC CHỈ SỐ KHI CHỌN "THEO REP" (Image #10 & #12) -->
          <div v-if="item.mode === 'reps'" class="space-y-3 pt-1">
            <!-- Số set -->
            <div class="flex items-center justify-between gap-3">
              <span class="text-sm font-semibold text-white/90">Số set</span>
              <div class="flex items-center gap-2">
                <button
                  type="button"
                  class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12] disabled:opacity-35"
                  :disabled="item.sets <= 1"
                  aria-label="Giảm số set"
                  @click="adjustSets(index, -1)"
                >
                  <Minus class="h-4 w-4" />
                </button>
                <span class="w-16 text-center text-xl font-black text-white tabular-nums">
                  {{ item.sets }}
                </span>
                <button
                  type="button"
                  class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12]"
                  aria-label="Tăng số set"
                  @click="adjustSets(index, 1)"
                >
                  <Plus class="h-4 w-4" />
                </button>
              </div>
            </div>

            <!-- Rep -->
            <div class="flex items-center justify-between gap-3">
              <span class="text-sm font-semibold text-white/90">Rep</span>
              <div class="flex items-center gap-2">
                <button
                  type="button"
                  class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12] disabled:opacity-35"
                  :disabled="item.repCount <= 1"
                  aria-label="Giảm số rep"
                  @click="adjustReps(index, -1)"
                >
                  <Minus class="h-4 w-4" />
                </button>
                <span class="w-16 text-center text-xl font-black text-white tabular-nums">
                  {{ item.repCount }}
                </span>
                <button
                  type="button"
                  class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12]"
                  aria-label="Tăng số rep"
                  @click="adjustReps(index, 1)"
                >
                  <Plus class="h-4 w-4" />
                </button>
              </div>
            </div>

            <!-- Mức tạ (kg) -->
            <div class="flex items-center justify-between gap-3">
              <span class="text-sm font-semibold text-white/90">Mức tạ (kg)</span>
              <div class="flex items-center gap-2">
                <button
                  type="button"
                  class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12] disabled:opacity-35"
                  :disabled="item.weightKg <= 0"
                  aria-label="Giảm mức tạ"
                  @click="adjustWeight(index, -1)"
                >
                  <Minus class="h-4 w-4" />
                </button>
                <span class="w-16 text-center text-xl font-black text-white tabular-nums">
                  {{ item.weightKg }}
                </span>
                <button
                  type="button"
                  class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12]"
                  aria-label="Tăng mức tạ"
                  @click="adjustWeight(index, 1)"
                >
                  <Plus class="h-4 w-4" />
                </button>
              </div>
            </div>

            <!-- Nghỉ giữa set (giây) -->
            <div class="flex items-center justify-between gap-3">
              <span class="text-sm font-semibold text-white/90">Nghỉ giữa set (giây)</span>
              <div class="flex items-center gap-2">
                <button
                  type="button"
                  class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12] disabled:opacity-35"
                  :disabled="item.restSeconds <= 0"
                  aria-label="Giảm thời gian nghỉ"
                  @click="adjustRest(index, -15)"
                >
                  <Minus class="h-4 w-4" />
                </button>
                <span class="w-16 text-center text-xl font-black text-white tabular-nums">
                  {{ item.restSeconds }}
                </span>
                <button
                  type="button"
                  class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12]"
                  aria-label="Tăng thời gian nghỉ"
                  @click="adjustRest(index, 15)"
                >
                  <Plus class="h-4 w-4" />
                </button>
              </div>
            </div>

            <!-- Tempo · hạ (giây): 0 hiển thị "Tắt", >0 mở thêm Giữ & Đẩy (Image #10 & #12) -->
            <div class="flex items-center justify-between gap-3">
              <span class="text-sm font-semibold text-white/90">Tempo · hạ (giây)</span>
              <div class="flex items-center gap-2">
                <button
                  type="button"
                  class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12] disabled:opacity-35"
                  :disabled="item.tempoEccentric <= 0"
                  aria-label="Giảm nhịp hạ tempo"
                  @click="adjustTempoEccentric(index, -1)"
                >
                  <Minus class="h-4 w-4" />
                </button>
                <span class="w-16 text-center text-xl font-black text-white tabular-nums">
                  {{ item.tempoEccentric > 0 ? item.tempoEccentric : 'Tắt' }}
                </span>
                <button
                  type="button"
                  class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12]"
                  aria-label="Tăng nhịp hạ tempo"
                  @click="adjustTempoEccentric(index, 1)"
                >
                  <Plus class="h-4 w-4" />
                </button>
              </div>
            </div>

            <template v-if="item.tempoEccentric > 0">
              <!-- Giữ (giây) -->
              <div class="flex items-center justify-between gap-3">
                <span class="text-sm font-semibold text-white/90">Giữ (giây)</span>
                <div class="flex items-center gap-2">
                  <button
                    type="button"
                    class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12] disabled:opacity-35"
                    :disabled="item.tempoPause <= 0"
                    aria-label="Giảm nhịp giữ tempo"
                    @click="adjustTempoPause(index, -1)"
                  >
                    <Minus class="h-4 w-4" />
                  </button>
                  <span class="w-16 text-center text-xl font-black text-white tabular-nums">
                    {{ item.tempoPause }}
                  </span>
                  <button
                    type="button"
                    class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12]"
                    aria-label="Tăng nhịp giữ tempo"
                    @click="adjustTempoPause(index, 1)"
                  >
                    <Plus class="h-4 w-4" />
                  </button>
                </div>
              </div>

              <!-- Đẩy (giây) -->
              <div class="flex items-center justify-between gap-3">
                <span class="text-sm font-semibold text-white/90">Đẩy (giây)</span>
                <div class="flex items-center gap-2">
                  <button
                    type="button"
                    class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12] disabled:opacity-35"
                    :disabled="item.tempoConcentric <= 1"
                    aria-label="Giảm nhịp đẩy tempo"
                    @click="adjustTempoConcentric(index, -1)"
                  >
                    <Minus class="h-4 w-4" />
                  </button>
                  <span class="w-16 text-center text-xl font-black text-white tabular-nums">
                    {{ item.tempoConcentric }}
                  </span>
                  <button
                    type="button"
                    class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12]"
                    aria-label="Tăng nhịp đẩy tempo"
                    @click="adjustTempoConcentric(index, 1)"
                  >
                    <Plus class="h-4 w-4" />
                  </button>
                </div>
              </div>
            </template>
          </div>

          <!-- CÁC CHỈ SỐ KHI CHỌN "TÍNH GIỜ" (Image #12) -->
          <div v-else class="space-y-3 pt-1">
            <!-- Số set -->
            <div class="flex items-center justify-between gap-3">
              <span class="text-sm font-semibold text-white/90">Số set</span>
              <div class="flex items-center gap-2">
                <button
                  type="button"
                  class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12] disabled:opacity-35"
                  :disabled="item.sets <= 1"
                  aria-label="Giảm số set"
                  @click="adjustSets(index, -1)"
                >
                  <Minus class="h-4 w-4" />
                </button>
                <span class="w-16 text-center text-xl font-black text-white tabular-nums">
                  {{ item.sets }}
                </span>
                <button
                  type="button"
                  class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12]"
                  aria-label="Tăng số set"
                  @click="adjustSets(index, 1)"
                >
                  <Plus class="h-4 w-4" />
                </button>
              </div>
            </div>

            <!-- Giây -->
            <div class="flex items-center justify-between gap-3">
              <span class="text-sm font-semibold text-white/90">Giây</span>
              <div class="flex items-center gap-2">
                <button
                  type="button"
                  class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12] disabled:opacity-35"
                  :disabled="item.durationSeconds <= 5"
                  aria-label="Giảm số giây"
                  @click="adjustDuration(index, -5)"
                >
                  <Minus class="h-4 w-4" />
                </button>
                <span class="w-16 text-center text-xl font-black text-white tabular-nums">
                  {{ item.durationSeconds }}
                </span>
                <button
                  type="button"
                  class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12]"
                  aria-label="Tăng số giây"
                  @click="adjustDuration(index, 5)"
                >
                  <Plus class="h-4 w-4" />
                </button>
              </div>
            </div>

            <!-- Nghỉ giữa set (giây) -->
            <div class="flex items-center justify-between gap-3">
              <span class="text-sm font-semibold text-white/90">Nghỉ giữa set (giây)</span>
              <div class="flex items-center gap-2">
                <button
                  type="button"
                  class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12] disabled:opacity-35"
                  :disabled="item.restSeconds <= 0"
                  aria-label="Giảm thời gian nghỉ"
                  @click="adjustRest(index, -15)"
                >
                  <Minus class="h-4 w-4" />
                </button>
                <span class="w-16 text-center text-xl font-black text-white tabular-nums">
                  {{ item.restSeconds }}
                </span>
                <button
                  type="button"
                  class="flex h-11 w-11 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white transition hover:bg-white/[0.12]"
                  aria-label="Tăng thời gian nghỉ"
                  @click="adjustRest(index, 15)"
                >
                  <Plus class="h-4 w-4" />
                </button>
              </div>
            </div>
          </div>
        </article>

        <!-- Nút Thêm bài ở cuối màn Sửa buổi tập (Image #12) -->
        <button
          type="button"
          class="flex min-h-14 w-full cursor-pointer items-center justify-center rounded-full bg-[#c8f135] text-base font-extrabold text-[#0b0e11] shadow-[0_0_24px_rgba(200,241,53,0.25)] transition hover:bg-[#d5f94e]"
          @click="emit('request-add')"
        >
          Thêm bài
        </button>
      </div>
    </div>
  </Teleport>
</template>
