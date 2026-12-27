<script setup lang="ts">
import { ChevronLeft, Play } from 'lucide-vue-next'
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { resolveExerciseVideoUrl } from '@/services/exerciseApi'
import { useAppStore } from '@/stores/app'
import {
  parseExerciseInstructionSteps,
  type WeeklyDayExerciseItem,
} from '../../useMemberWeeklyWorkout'
import DifficultySignalBadge from '../DifficultySignalBadge.vue'
import ExerciseVideoPlayer from '../ExerciseVideoPlayer.vue'
import MuscleFigureSvg from '../MuscleFigureSvg.vue'

const props = defineProps<{
  open: boolean
  exercise: WeeklyDayExerciseItem | null
}>()

const emit = defineEmits<{
  (e: 'close'): void
}>()

const appStore = useAppStore()
const playingVideo = ref(false)

const hasVideo = computed(() => {
  if (!props.exercise) return false
  return Boolean(resolveExerciseVideoUrl(props.exercise.code, props.exercise.videoUrl))
})

const instructionSteps = computed(() => {
  if (!props.exercise) return []
  return parseExerciseInstructionSteps(props.exercise.setupGuide)
})

const musclePills = computed(() => {
  if (!props.exercise) return []
  if (props.exercise.subMuscleLabels && props.exercise.subMuscleLabels.length > 0) {
    return props.exercise.subMuscleLabels
  }
  return [props.exercise.primaryMuscleLabel]
})

function handleKeydown(e: KeyboardEvent): void {
  if (e.key === 'Escape' && props.open) {
    emit('close')
  }
}

watch(
  () => props.open,
  (isOpen) => {
    if (typeof window === 'undefined') return
    if (isOpen) {
      playingVideo.value = false
      document.body.style.overflow = 'hidden'
      window.addEventListener('keydown', handleKeydown)
    } else {
      document.body.style.overflow = ''
      window.removeEventListener('keydown', handleKeydown)
    }
  },
)

onBeforeUnmount(() => {
  if (typeof window !== 'undefined') {
    document.body.style.overflow = ''
    window.removeEventListener('keydown', handleKeydown)
  }
})
</script>

<template>
  <Teleport to="body">
    <div
      v-if="open && exercise"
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
      :aria-label="`Chi tiết bài tập ${exercise.name}`"
    >
      <!-- Thanh tiêu đề trên cùng: < CHI TIẾT BÀI (Image #6) -->
      <header class="sticky top-0 z-10 bg-[#0b0e11]/90 backdrop-blur-md">
        <div class="mx-auto flex max-w-lg items-center justify-between px-4 py-3.5">
          <button
            type="button"
            class="flex h-10 w-10 cursor-pointer items-center justify-center rounded-full text-white/85 transition hover:bg-white/[0.08] hover:text-white"
            aria-label="Quay lại"
            @click="emit('close')"
          >
            <ChevronLeft class="h-6 w-6" />
          </button>

          <span class="text-xs font-extrabold tracking-[0.2em] text-white/80 uppercase">
            CHI TIẾT BÀI
          </span>

          <span class="h-10 w-10" aria-hidden="true" />
        </div>
      </header>

      <!-- Nội dung chi tiết bài tập + từng bước thực hiện (Image #6, không có banner quảng cáo/khóa) -->
      <div class="mx-auto w-full max-w-lg space-y-5 px-4 pt-2 pb-6">
        <div>
          <h2 class="text-2xl font-extrabold tracking-tight text-white">
            {{ exercise.name }}
          </h2>
          <p class="mt-1 text-sm text-white/60">
            {{ exercise.subtitleVi }}
          </p>
        </div>

        <!-- Khung hình minh họa / video -->
        <div
          class="relative overflow-hidden rounded-[1.75rem] border border-white/10 bg-[#12161d] p-2"
        >
          <ExerciseVideoPlayer
            v-if="playingVideo && hasVideo"
            :code="exercise.code"
            :video-url="exercise.videoUrl"
            :thumbnail-url="exercise.thumbnailUrl"
            :primary-muscle="exercise.primaryMuscle"
            :title="exercise.name"
          />

          <div
            v-else
            class="relative flex aspect-[16/10] w-full items-center justify-center overflow-hidden rounded-2xl bg-[#0e1218]"
          >
            <img
              v-if="exercise.thumbnailUrl"
              :src="exercise.thumbnailUrl"
              :alt="exercise.name"
              class="h-full w-full object-cover"
            />
            <div v-else class="h-44 w-44">
              <MuscleFigureSvg :muscle="exercise.primaryMuscle" />
            </div>

            <button
              v-if="hasVideo"
              type="button"
              data-sf-keep-white
              class="absolute right-3 bottom-3 inline-flex min-h-10 cursor-pointer items-center gap-2 rounded-full border border-[#c8f135]/65 bg-[#0b0e11]/85 px-4 py-2 text-xs font-bold text-white backdrop-blur-xs transition hover:border-[#c8f135] hover:bg-[#141a12]"
              @click="playingVideo = true"
            >
              <Play class="h-3.5 w-3.5 fill-[#c8f135] text-[#c8f135]" />
              <span>Xem video</span>
            </button>
          </div>
        </div>

        <!-- Các nhãn độ khó, nhóm cơ và dụng cụ (Image #6) -->
        <div class="flex flex-wrap items-center gap-2">
          <DifficultySignalBadge :level="exercise.difficultyBadge" />

          <span
            v-for="muscle in musclePills"
            :key="muscle"
            class="rounded-full border border-white/12 bg-white/[0.05] px-3.5 py-1.5 text-xs font-bold text-white/85"
          >
            {{ muscle }}
          </span>

          <span
            class="rounded-full bg-[#c8f135] px-3.5 py-1.5 text-xs font-extrabold text-[#0b0e11]"
          >
            {{ exercise.equipmentName ?? 'Tay không' }}
          </span>
        </div>

        <!-- Hướng dẫn từng bước 01, 02, 03... (Image #6) -->
        <section class="space-y-3 pt-1">
          <h3 class="text-lg font-extrabold text-white">Hướng dẫn</h3>

          <div
            class="space-y-4 rounded-[1.75rem] border border-white/10 bg-[#14181e] p-4"
          >
            <div
              v-for="(step, idx) in instructionSteps"
              :key="idx"
              class="flex items-start gap-3.5"
            >
              <span
                class="flex h-10 w-11 shrink-0 items-center justify-center rounded-xl border border-[#c8f135]/45 bg-[#1b2413] text-xs font-extrabold text-[#c8f135] tabular-nums"
              >
                {{ String(idx + 1).padStart(2, '0') }}
              </span>
              <p class="pt-1.5 text-sm leading-relaxed text-white/90">
                {{ step }}
              </p>
            </div>
          </div>
        </section>
      </div>
    </div>
  </Teleport>
</template>
