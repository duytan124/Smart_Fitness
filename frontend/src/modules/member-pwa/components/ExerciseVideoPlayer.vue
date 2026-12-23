<script setup lang="ts">
import { Pause, Play } from 'lucide-vue-next'
import { computed, ref, watch } from 'vue'
import {
  resolveExerciseThumbnailUrl,
  resolveExerciseVideoUrl,
} from '@/services/exerciseApi'
import MuscleFigureSvg from './MuscleFigureSvg.vue'

const props = withDefaults(
  defineProps<{
    code?: string | null
    videoUrl?: string | null
    thumbnailUrl?: string | null
    primaryMuscle?: string
    title?: string
    compact?: boolean
  }>(),
  {
    code: null,
    videoUrl: null,
    thumbnailUrl: null,
    primaryMuscle: 'FullBody',
    title: 'Video minh họa bài tập',
    compact: false,
  },
)

const videoRef = ref<HTMLVideoElement | null>(null)
const videoFailed = ref(false)
const isPaused = ref(false)
const playbackRate = ref<1 | 0.75>(1)

const effectiveVideoUrl = computed(() => resolveExerciseVideoUrl(props.code, props.videoUrl))
const effectiveThumbUrl = computed(() =>
  resolveExerciseThumbnailUrl(props.code, props.thumbnailUrl),
)

watch(effectiveVideoUrl, () => {
  videoFailed.value = false
  isPaused.value = false
  playbackRate.value = 1
})

function togglePlayPause(): void {
  const el = videoRef.value
  if (!el) return
  if (el.paused) {
    void el.play().catch(() => {
      // Bỏ qua nếu trình duyệt chặn tự phát.
    })
    isPaused.value = false
  } else {
    el.pause()
    isPaused.value = true
  }
}

function togglePlaybackRate(): void {
  const next: 1 | 0.75 = playbackRate.value === 1 ? 0.75 : 1
  playbackRate.value = next
  if (videoRef.value) {
    videoRef.value.playbackRate = next
  }
}
</script>

<template>
  <div
    class="relative overflow-hidden rounded-2xl border border-white/10 bg-[#0b0e11]"
    :class="compact ? 'aspect-[4/3] w-full' : 'aspect-[4/3] w-full'"
  >
    <template v-if="effectiveVideoUrl && !videoFailed">
      <video
        ref="videoRef"
        :key="effectiveVideoUrl"
        :src="effectiveVideoUrl"
        :poster="effectiveThumbUrl ?? undefined"
        :aria-label="title"
        autoplay
        loop
        muted
        playsinline
        preload="metadata"
        class="h-full w-full object-cover"
        @play="isPaused = false"
        @pause="isPaused = true"
        @error="videoFailed = true"
      />

      <!-- Thanh điều khiển tối giản dễ chạm (>= 44x44px) -->
      <div
        class="pointer-events-none absolute inset-x-0 bottom-0 flex items-center justify-between gap-2 bg-gradient-to-t from-black/75 via-black/25 to-transparent px-2.5 pt-6 pb-2"
      >
        <button
          type="button"
          class="pointer-events-auto flex min-h-11 min-w-11 cursor-pointer items-center justify-center rounded-full border border-white/18 bg-[#0b0e11]/75 text-white backdrop-blur-sm transition hover:border-[#c8f135]/60 hover:text-[#c8f135]"
          :aria-label="isPaused ? 'Phát video bài tập' : 'Tạm dừng video bài tập'"
          @click.stop="togglePlayPause"
        >
          <Play v-if="isPaused" class="h-4.5 w-4.5 fill-current" />
          <Pause v-else class="h-4.5 w-4.5" />
        </button>

        <button
          type="button"
          class="pointer-events-auto inline-flex min-h-11 min-w-14 cursor-pointer items-center justify-center rounded-full border px-3 text-xs font-extrabold backdrop-blur-sm transition"
          :class="
            playbackRate === 0.75
              ? 'border-[#c8f135] bg-[#c8f135]/20 text-[#c8f135]'
              : 'border-white/18 bg-[#0b0e11]/75 text-white hover:border-[#c8f135]/50'
          "
          :aria-label="`Tốc độ phát hiện tại ${playbackRate}x`"
          @click.stop="togglePlaybackRate"
        >
          {{ playbackRate === 0.75 ? '0.75×' : '1×' }}
        </button>
      </div>
    </template>

    <div v-else class="flex h-full w-full items-center justify-center p-2">
      <MuscleFigureSvg :muscle="primaryMuscle" />
    </div>
  </div>
</template>
