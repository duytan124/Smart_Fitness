<script setup lang="ts">
import { AlertTriangle, Play, Search, SlidersHorizontal, X } from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import {
  listExercisesApi,
  resolveExerciseThumbnailUrl,
  type ExerciseDto,
} from '@/services/exerciseApi'
import { listMyInjuriesApi, type MemberInjuryDto } from '@/services/profileApi'
import DifficultySignalBadge from './components/DifficultySignalBadge.vue'
import ExerciseVideoPlayer from './components/ExerciseVideoPlayer.vue'
import MemberBottomSheet from './components/MemberBottomSheet.vue'
import MuscleFigureSvg from './components/MuscleFigureSvg.vue'
import { mapDifficultyShortVi } from './useMemberWeeklyWorkout'

const route = useRoute()

const exercises = ref<ExerciseDto[]>([])
const activeInjuries = ref<MemberInjuryDto[]>([])
const loading = ref(true)

const searchText = ref(typeof route.query.q === 'string' ? route.query.q : '')
const onlyDoableForMe = ref(true)
const selectedMuscle = ref<string>('')
const selectedDifficulty = ref<string>('')
const filterSheetOpen = ref(false)
const detailItem = ref<ExerciseDto | null>(null)

const muscleChips = [
  { value: 'Chest', label: 'Ngực' },
  { value: 'Back', label: 'Lưng' },
  { value: 'Legs', label: 'Đùi trước' },
  { value: 'Shoulders', label: 'Vai' },
  { value: 'Arms', label: 'Tay' },
  { value: 'Core', label: 'Cơ bụng' },
] as const

const activeInjuryCodes = computed(
  () => new Set(activeInjuries.value.filter((i) => i.isActive).map((i) => i.injuryCode)),
)

function hasInjuryConflict(ex: ExerciseDto): boolean {
  if (activeInjuryCodes.value.size === 0) return false
  return ex.contraindications.some((c) => activeInjuryCodes.value.has(c.code))
}

function isEquipmentBlocked(ex: ExerciseDto): boolean {
  return (
    ex.equipmentStatus === 'Maintenance' ||
    ex.equipmentStatus === 'Broken' ||
    ex.equipmentStatus === 'Decommissioned'
  )
}

const filteredExercises = computed(() => {
  const q = searchText.value.trim().toLowerCase()
  return exercises.value.filter((ex) => {
    if (!ex.isActive) return false
    if (onlyDoableForMe.value) {
      if (hasInjuryConflict(ex) || isEquipmentBlocked(ex)) {
        return false
      }
    }
    if (selectedMuscle.value && ex.primaryMuscle !== selectedMuscle.value) {
      return false
    }
    if (selectedDifficulty.value && ex.difficulty !== selectedDifficulty.value) {
      return false
    }
    if (q) {
      const haystack = `${ex.name} ${ex.primaryMuscleLabel} ${ex.equipmentName ?? ''}`.toLowerCase()
      if (!haystack.includes(q)) return false
    }
    return true
  })
})

onMounted(async () => {
  loading.value = true
  try {
    const [exRes, injRes] = await Promise.all([
      listExercisesApi().catch(() => []),
      listMyInjuriesApi().catch(() => []),
    ])
    exercises.value = exRes
    activeInjuries.value = injRes
  } finally {
    loading.value = false
  }
})
</script>

<template>
  <div class="space-y-4 pt-3">
    <!-- Ô tìm kiếm >= 16px (Image #8) -->
    <div
      class="flex min-h-13 items-center gap-3 rounded-full border border-white/10 bg-[#14181e] px-4 focus-within:border-[#c8f135]/60"
    >
      <Search class="h-5 w-5 shrink-0 text-white/50" />
      <input
        v-model="searchText"
        type="search"
        placeholder="Tìm bài tập, nhóm cơ..."
        class="min-w-0 flex-1 bg-transparent text-base text-white placeholder:text-white/45 focus:outline-none"
      />
      <button
        type="button"
        class="flex h-10 w-10 shrink-0 cursor-pointer items-center justify-center rounded-full text-white/65 hover:text-white"
        aria-label="Lọc theo độ khó"
        @click="filterSheetOpen = true"
      >
        <SlidersHorizontal class="h-4.5 w-4.5" />
      </button>
    </div>

    <!-- Thanh chip lọc ngang: "Chỉ bài tôi làm được ×" + Nhóm cơ (Image #8) -->
    <div class="flex gap-2 overflow-x-auto pb-1">
      <button
        type="button"
        class="inline-flex min-h-10 shrink-0 cursor-pointer items-center gap-1.5 rounded-full border px-4 text-xs font-bold transition"
        :class="
          onlyDoableForMe
            ? 'border-[#c8f135] bg-[#1e2a14] text-white'
            : 'border-white/12 bg-[#14181e] text-white/70'
        "
        @click="onlyDoableForMe = !onlyDoableForMe"
      >
        <span>Chỉ bài tôi làm được</span>
        <X v-if="onlyDoableForMe" class="h-3.5 w-3.5 text-white/75" />
      </button>

      <button
        v-for="chip in muscleChips"
        :key="chip.value"
        type="button"
        class="min-h-10 shrink-0 cursor-pointer rounded-full border px-4 text-xs font-bold transition"
        :class="
          selectedMuscle === chip.value
            ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
            : 'border-white/12 bg-[#14181e] text-white/80 hover:bg-white/[0.06]'
        "
        @click="selectedMuscle = selectedMuscle === chip.value ? '' : chip.value"
      >
        {{ chip.label }}
      </button>
    </div>

    <div class="flex items-center justify-end text-xs font-medium text-white/55">
      <span>{{ filteredExercises.length }} bài</span>
    </div>

    <!-- Lưới 2 cột bài tập (Image #8 — hình minh họa 3D lazy-load khi cuộn tới) -->
    <div v-if="loading" class="py-12 text-center text-sm text-white/55">
      Đang tải thư viện bài tập...
    </div>

    <div
      v-else-if="filteredExercises.length === 0"
      class="rounded-3xl border border-white/8 bg-[#14181e] p-8 text-center text-sm text-white/60"
    >
      Không tìm thấy bài tập khớp bộ lọc hiện tại.
    </div>

    <div v-else class="grid grid-cols-2 gap-3">
      <button
        v-for="ex in filteredExercises"
        :key="ex.id"
        type="button"
        class="flex cursor-pointer flex-col justify-between rounded-[1.6rem] border border-white/8 bg-[#14181e] p-3 text-left transition hover:border-[#c8f135]/45"
        @click="detailItem = ex"
      >
        <div>
          <div class="relative h-36 w-full overflow-hidden rounded-2xl bg-[#0b0e11]">
            <img
              v-if="resolveExerciseThumbnailUrl(ex.code, ex.thumbnailUrl)"
              :src="resolveExerciseThumbnailUrl(ex.code, ex.thumbnailUrl) ?? undefined"
              :alt="ex.name"
              loading="lazy"
              decoding="async"
              class="h-full w-full object-cover"
            />
            <MuscleFigureSvg v-else :muscle="ex.primaryMuscle" />
            <span
              v-if="resolveExerciseThumbnailUrl(ex.code, ex.thumbnailUrl)"
              class="absolute right-2 bottom-2 flex h-7 w-7 items-center justify-center rounded-full border border-[#c8f135]/40 bg-[#0b0e11]/80 text-[#c8f135]"
              aria-hidden="true"
            >
              <Play class="h-3.5 w-3.5 fill-current" />
            </span>
          </div>

          <h2 class="mt-2.5 line-clamp-1 text-sm font-extrabold text-white">{{ ex.name }}</h2>
          <p class="mt-0.5 line-clamp-1 text-xs text-white/55">
            {{ ex.primaryMuscleLabel }} · {{ ex.setupGuide }}
          </p>
        </div>

        <div class="mt-2.5 flex flex-wrap items-center gap-1.5">
          <DifficultySignalBadge :level="mapDifficultyShortVi(ex.difficulty)" />
          <span
            class="max-w-26 truncate rounded-full border border-white/10 bg-white/[0.06] px-2.5 py-0.5 text-[11px] font-medium text-white/75"
          >
            {{ ex.equipmentName ?? 'Tay không' }}
          </span>
          <span
            v-if="hasInjuryConflict(ex)"
            class="inline-flex items-center gap-1 rounded-full bg-red-500/20 px-2 py-0.5 text-[10px] font-bold text-red-300"
          >
            <AlertTriangle class="h-3 w-3" />
            <span>Chấn thương</span>
          </span>
        </div>
      </button>
    </div>

    <!-- Bảng trượt Lọc theo độ khó -->
    <MemberBottomSheet
      :open="filterSheetOpen"
      title="Bộ lọc thư viện"
      subtitle="Chọn mức độ khó phù hợp thể lực"
      @close="filterSheetOpen = false"
    >
      <div class="space-y-3 pb-2">
        <div class="grid grid-cols-2 gap-2">
          <button
            v-for="opt in [
              { value: '', label: 'Tất cả độ khó' },
              { value: 'Beginner', label: 'Dễ (Cơ bản)' },
              { value: 'Intermediate', label: 'Vừa (Trung cấp)' },
              { value: 'Advanced', label: 'Khó (Nâng cao)' },
            ]"
            :key="opt.value"
            type="button"
            class="min-h-12 cursor-pointer rounded-2xl border px-3 text-xs font-bold"
            :class="
              selectedDifficulty === opt.value
                ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                : 'border-white/12 bg-white/[0.04] text-white'
            "
            @click="
              selectedDifficulty = opt.value;
              filterSheetOpen = false
            "
          >
            {{ opt.label }}
          </button>
        </div>
      </div>
    </MemberBottomSheet>

    <!-- Bảng trượt Chi tiết bài tập & Video hướng dẫn (chỉ tải video khi mở!) -->
    <MemberBottomSheet
      :open="detailItem !== null"
      :title="detailItem?.name ?? ''"
      :subtitle="`${detailItem?.primaryMuscleLabel ?? ''} · ${detailItem?.equipmentName ?? 'Tay không'}`"
      @close="detailItem = null"
    >
      <div v-if="detailItem" class="space-y-4 pb-2">
        <ExerciseVideoPlayer
          :code="detailItem.code"
          :video-url="detailItem.videoUrl"
          :thumbnail-url="detailItem.thumbnailUrl"
          :primary-muscle="detailItem.primaryMuscle"
          :title="detailItem.name"
        />

        <div class="flex flex-wrap items-center gap-2">
          <DifficultySignalBadge :level="mapDifficultyShortVi(detailItem.difficulty)" />
          <span class="rounded-full bg-white/8 px-3 py-1 text-xs text-white/80">
            {{ detailItem.equipmentName ?? 'Tay không' }}
          </span>
        </div>

        <div
          v-if="hasInjuryConflict(detailItem)"
          class="rounded-2xl border border-red-400/35 bg-red-500/15 p-3 text-xs font-semibold text-red-200"
        >
          Cảnh báo: Bài tập này có chống chỉ định với chấn thương đang khai báo trong hồ sơ của bạn.
        </div>

        <p class="rounded-2xl bg-white/[0.04] p-4 text-sm leading-relaxed text-white/85">
          {{ detailItem.setupGuide }}
        </p>
      </div>
    </MemberBottomSheet>
  </div>
</template>
