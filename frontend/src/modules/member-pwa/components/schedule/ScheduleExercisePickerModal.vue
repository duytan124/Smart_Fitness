<script setup lang="ts">
import { ChevronLeft, ChevronRight, Search, SlidersHorizontal, X } from 'lucide-vue-next'
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { resolveExerciseThumbnailUrl, type ExerciseDto } from '@/services/exerciseApi'
import { useAppStore } from '@/stores/app'
import {
  deriveExerciseCategory,
  deriveExerciseSubMuscles,
  difficultyRank,
  mapDifficultyShortVi,
  splitExerciseDisplayNames,
  SUB_MUSCLE_LABELS,
  type ExerciseCategoryLabel,
  type SubMuscleLabel,
} from '../../useMemberWeeklyWorkout'
import DifficultySignalBadge from '../DifficultySignalBadge.vue'
import MuscleFigureSvg from '../MuscleFigureSvg.vue'

type SortOption = 'recommended' | 'name-asc' | 'diff-asc' | 'diff-desc'
type EquipmentFilterOption = 'all' | 'bodyweight' | 'equipment'
type DifficultyFilterOption = 'ALL' | 'Dễ' | 'Vừa' | 'Khó'

const props = withDefaults(
  defineProps<{
    open: boolean
    catalog: ExerciseDto[]
    activeInjuryCodes: Set<string>
    preferredMuscle?: string
    keepBodyLockedOnClose?: boolean
  }>(),
  {
    preferredMuscle: '',
    keepBodyLockedOnClose: false,
  },
)

const emit = defineEmits<{
  (e: 'close'): void
  (e: 'select', exercise: ExerciseDto): void
}>()

const appStore = useAppStore()

const searchQuery = ref('')
const onlyDoable = ref(true)
const equipmentFilter = ref<EquipmentFilterOption>('all')
const showEquipmentSelector = ref(false)
const sortBy = ref<SortOption>('recommended')
const selectedCategory = ref<'ALL' | ExerciseCategoryLabel>('ALL')
const selectedMuscle = ref<'ALL' | SubMuscleLabel>('ALL')
const selectedDifficulty = ref<DifficultyFilterOption>('ALL')
const filterSheetOpen = ref(false)

const equipmentFilterLabel = computed(() => {
  if (equipmentFilter.value === 'bodyweight') return 'Tay không'
  if (equipmentFilter.value === 'equipment') return 'Tạ & Máy tập'
  return 'Tất cả dụng cụ'
})

function hasInjuryConflict(ex: ExerciseDto): boolean {
  if (props.activeInjuryCodes.size === 0) return false
  return ex.contraindications.some((c) =>
    props.activeInjuryCodes.has(c.code.trim().toUpperCase()),
  )
}

function isEquipmentBlocked(ex: ExerciseDto): boolean {
  return (
    ex.equipmentStatus === 'Broken' ||
    ex.equipmentStatus === 'Maintenance' ||
    ex.equipmentStatus === 'Decommissioned'
  )
}

interface PickerCardItem {
  dto: ExerciseDto
  displayTitle: string
  subtitleVi: string
  subMuscles: SubMuscleLabel[]
  category: ExerciseCategoryLabel
  difficultyBadge: 'Dễ' | 'Vừa' | 'Khó'
  diffRank: number
  thumbnailUrl: string | null
  equipmentLabel: string
}

const enrichedCatalog = computed<PickerCardItem[]>(() => {
  return props.catalog
    .filter((ex) => ex.isActive)
    .map((ex) => {
      const equipLabel = ex.equipmentName ?? 'Tay không'
      const fallbackSub = `${ex.primaryMuscleLabel} · ${equipLabel}`
      const { title, subtitleVi } = splitExerciseDisplayNames(ex.name, fallbackSub)
      return {
        dto: ex,
        displayTitle: title,
        subtitleVi,
        subMuscles: deriveExerciseSubMuscles(ex),
        category: deriveExerciseCategory(ex),
        difficultyBadge: mapDifficultyShortVi(ex.difficulty),
        diffRank: difficultyRank(ex.difficulty),
        thumbnailUrl: resolveExerciseThumbnailUrl(ex.code, ex.thumbnailUrl),
        equipmentLabel: equipLabel,
      }
    })
})

const filteredExercises = computed<PickerCardItem[]>(() => {
  const q = searchQuery.value.trim().toLowerCase()

  const list = enrichedCatalog.value.filter((item) => {
    const ex = item.dto
    if (onlyDoable.value) {
      if (hasInjuryConflict(ex) || isEquipmentBlocked(ex)) {
        return false
      }
    }
    if (equipmentFilter.value === 'bodyweight' && ex.equipmentId !== null) {
      return false
    }
    if (equipmentFilter.value === 'equipment' && ex.equipmentId === null) {
      return false
    }
    if (selectedCategory.value !== 'ALL' && item.category !== selectedCategory.value) {
      return false
    }
    if (
      selectedMuscle.value !== 'ALL' &&
      !item.subMuscles.includes(selectedMuscle.value)
    ) {
      return false
    }
    if (
      selectedDifficulty.value !== 'ALL' &&
      item.difficultyBadge !== selectedDifficulty.value
    ) {
      return false
    }
    if (q) {
      const haystack =
        `${ex.name} ${item.displayTitle} ${item.subtitleVi} ${ex.primaryMuscleLabel} ${item.subMuscles.join(' ')} ${item.equipmentLabel}`.toLowerCase()
      if (!haystack.includes(q)) return false
    }
    return true
  })

  const sorted = [...list]
  if (sortBy.value === 'name-asc') {
    sorted.sort((a, b) => a.displayTitle.localeCompare(b.displayTitle, 'vi'))
  } else if (sortBy.value === 'diff-asc') {
    sorted.sort((a, b) => a.diffRank - b.diffRank || a.displayTitle.localeCompare(b.displayTitle))
  } else if (sortBy.value === 'diff-desc') {
    sorted.sort((a, b) => b.diffRank - a.diffRank || a.displayTitle.localeCompare(b.displayTitle))
  } else if (props.preferredMuscle) {
    sorted.sort((a, b) => {
      const aMatch = a.dto.primaryMuscle === props.preferredMuscle ? 0 : 1
      const bMatch = b.dto.primaryMuscle === props.preferredMuscle ? 0 : 1
      return aMatch - bMatch
    })
  }
  return sorted
})

function resetFilters(): void {
  onlyDoable.value = true
  equipmentFilter.value = 'all'
  showEquipmentSelector.value = false
  sortBy.value = 'recommended'
  selectedCategory.value = 'ALL'
  selectedMuscle.value = 'ALL'
  selectedDifficulty.value = 'ALL'
}

function handlePick(item: PickerCardItem): void {
  emit('select', item.dto)
}

function handleKeydown(e: KeyboardEvent): void {
  if (e.key !== 'Escape' || !props.open) return
  if (filterSheetOpen.value) {
    filterSheetOpen.value = false
  } else {
    emit('close')
  }
}

watch(
  () => props.open,
  (isOpen) => {
    if (typeof window === 'undefined') return
    if (isOpen) {
      searchQuery.value = ''
      filterSheetOpen.value = false
      showEquipmentSelector.value = false
      document.body.style.overflow = 'hidden'
      window.addEventListener('keydown', handleKeydown)
    } else {
      filterSheetOpen.value = false
      document.body.style.overflow = props.keepBodyLockedOnClose ? 'hidden' : ''
      window.removeEventListener('keydown', handleKeydown)
    }
  },
)

onBeforeUnmount(() => {
  if (typeof window !== 'undefined') {
    window.removeEventListener('keydown', handleKeydown)
  }
})
</script>

<template>
  <Teleport to="body">
    <div
      v-if="open"
      :class="[
        'sf-member-pwa fixed inset-0 z-[60] flex flex-col overflow-hidden',
        appStore.isMemberLight ? 'sf-member-light bg-[#f4f6f9]' : 'bg-[#0b0e11]',
      ]"
      style="
        padding-top: env(safe-area-inset-top, 0px);
        padding-left: env(safe-area-inset-left, 0px);
        padding-right: env(safe-area-inset-right, 0px);
      "
      role="dialog"
      aria-modal="true"
      aria-label="Chọn bài tập"
    >
      <!-- Header Chọn bài tập (Image #7 & #8) -->
      <div class="mx-auto w-full max-w-lg shrink-0 space-y-3.5 px-4 pt-4 pb-2">
        <div class="flex items-center gap-3.5">
          <button
            type="button"
            class="flex h-11 w-11 shrink-0 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white/85 transition hover:bg-white/[0.12] hover:text-white"
            aria-label="Quay lại"
            @click="emit('close')"
          >
            <ChevronLeft class="h-5 w-5" />
          </button>
          <h2 class="text-2xl font-extrabold tracking-tight text-white">Chọn bài tập</h2>
        </div>

        <!-- Thanh tìm kiếm + Nút mở Lọc & sắp xếp (Image #7 & #8) -->
        <div
          class="flex min-h-13 items-center gap-3 rounded-full border border-white/10 bg-[#14181e] px-4 focus-within:border-[#c8f135]/60"
        >
          <Search class="h-5 w-5 shrink-0 text-white/45" />
          <input
            v-model="searchQuery"
            type="search"
            placeholder="Tìm bài tập, nhóm cơ..."
            class="min-w-0 flex-1 bg-transparent text-base text-white placeholder:text-white/40 focus:outline-none"
          />
          <button
            type="button"
            class="flex h-10 w-10 shrink-0 cursor-pointer items-center justify-center rounded-full text-white/75 transition hover:bg-white/[0.08] hover:text-white"
            aria-label="Mở lọc và sắp xếp"
            @click="filterSheetOpen = true"
          >
            <SlidersHorizontal class="h-4.5 w-4.5" />
          </button>
        </div>

        <!-- Dải chip lọc nhanh ngang (Image #7 & #8) -->
        <div class="flex gap-2 overflow-x-auto pb-1">
          <button
            type="button"
            class="inline-flex min-h-10 shrink-0 cursor-pointer items-center gap-1.5 rounded-full border px-4 text-xs font-bold transition"
            :class="
              onlyDoable
                ? 'border-[#c8f135] bg-[#1e2a14] text-[#c8f135]'
                : 'border-white/12 bg-[#14181e] text-white/75'
            "
            @click="onlyDoable = !onlyDoable"
          >
            <span>Chỉ bài tôi làm được</span>
            <X v-if="onlyDoable" class="h-3.5 w-3.5" />
          </button>

          <button
            v-for="muscle in SUB_MUSCLE_LABELS"
            :key="muscle"
            type="button"
            class="min-h-10 shrink-0 cursor-pointer rounded-full border px-4 text-xs font-bold transition"
            :class="
              selectedMuscle === muscle
                ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                : 'border-white/12 bg-[#14181e] text-white/80 hover:bg-white/[0.06]'
            "
            @click="selectedMuscle = selectedMuscle === muscle ? 'ALL' : muscle"
          >
            {{ muscle }}
          </button>
        </div>

        <div class="flex items-center justify-end text-xs font-semibold text-white/50">
          <span>{{ filteredExercises.length }} bài</span>
        </div>
      </div>

      <!-- Lưới 2 cột danh sách bài tập (Image #7 & #8) -->
      <div
        class="mx-auto w-full max-w-lg flex-1 overflow-y-auto overscroll-contain px-4 pt-1"
        style="padding-bottom: calc(1.5rem + env(safe-area-inset-bottom, 0px))"
      >
        <div
          v-if="filteredExercises.length === 0"
          class="rounded-3xl border border-white/8 bg-[#14181e] px-4 py-10 text-center text-sm text-white/55"
        >
          Không tìm thấy bài tập khớp với bộ lọc hiện tại.
        </div>

        <div v-else class="grid grid-cols-2 gap-3">
          <button
            v-for="item in filteredExercises"
            :key="item.dto.id"
            type="button"
            class="flex cursor-pointer flex-col justify-between rounded-[1.6rem] border border-white/8 bg-[#14181e] p-3 text-left transition hover:border-[#c8f135]/50 active:scale-[0.99]"
            @click="handlePick(item)"
          >
            <div>
              <div class="relative h-36 w-full overflow-hidden rounded-2xl bg-[#0e1218]">
                <img
                  v-if="item.thumbnailUrl"
                  :src="item.thumbnailUrl"
                  :alt="item.displayTitle"
                  loading="lazy"
                  decoding="async"
                  class="h-full w-full object-cover"
                />
                <MuscleFigureSvg v-else :muscle="item.dto.primaryMuscle" />
              </div>

              <h3 class="mt-2.5 line-clamp-1 text-sm font-extrabold text-white">
                {{ item.displayTitle }}
              </h3>
              <p class="mt-0.5 line-clamp-1 text-xs text-white/55">
                {{ item.subtitleVi }}
              </p>
            </div>

            <div class="mt-2.5 flex flex-wrap items-center gap-1.5">
              <DifficultySignalBadge :level="item.difficultyBadge" />
              <span
                class="max-w-26 truncate rounded-full border border-white/10 bg-white/[0.06] px-2.5 py-0.5 text-[11px] font-semibold text-white/75"
              >
                {{ item.equipmentLabel }}
              </span>
            </div>
          </button>
        </div>
      </div>

      <!-- Bảng trượt Lọc & sắp xếp (Image #9) -->
      <div
        v-if="filterSheetOpen"
        class="fixed inset-0 z-[70] flex items-end justify-center bg-black/70 backdrop-blur-xs"
        role="dialog"
        aria-modal="true"
        aria-label="Lọc và sắp xếp bài tập"
        @click.self="filterSheetOpen = false"
      >
        <div
          class="flex max-h-[88dvh] w-full max-w-lg flex-col overflow-hidden rounded-t-[2rem] border-t border-white/12 bg-[#161b22] text-[#f4f7f5] shadow-[0_-16px_48px_rgba(0,0,0,0.75)]"
          style="padding-bottom: calc(1rem + env(safe-area-inset-bottom, 0px))"
        >
          <!-- Thanh kéo -->
          <div class="flex justify-center pt-3 pb-1">
            <span class="h-1.25 w-11 rounded-full bg-white/25" aria-hidden="true" />
          </div>

          <!-- Header Lọc & sắp xếp -->
          <div class="relative flex items-center justify-center px-5 pt-1 pb-3">
            <h3 class="text-xl font-extrabold tracking-tight text-white">Lọc &amp; sắp xếp</h3>
            <button
              type="button"
              class="absolute right-5 flex h-10 w-10 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white/75 transition hover:bg-white/[0.12] hover:text-white"
              aria-label="Đóng bộ lọc"
              @click="filterSheetOpen = false"
            >
              <X class="h-5 w-5" />
            </button>
          </div>

          <div class="flex-1 space-y-5 overflow-y-auto overscroll-contain px-5 py-2">
            <!-- Toggle Chỉ bài tập được + Sửa dụng cụ (Image #9) -->
            <div class="rounded-3xl border border-white/10 bg-white/[0.04] p-3.5">
              <div class="flex items-center justify-between gap-3">
                <div class="flex items-center gap-3">
                  <button
                    type="button"
                    role="switch"
                    :aria-checked="onlyDoable"
                    class="relative inline-flex h-8 w-14 shrink-0 cursor-pointer items-center rounded-full p-1 transition"
                    :class="onlyDoable ? 'bg-[#c8f135]' : 'bg-white/20'"
                    @click="onlyDoable = !onlyDoable"
                  >
                    <span
                      class="h-6 w-6 rounded-full bg-white shadow transition-transform"
                      :class="onlyDoable ? 'translate-x-6' : 'translate-x-0'"
                    />
                  </button>
                  <div>
                    <p class="text-sm font-extrabold text-white">Chỉ bài tập được</p>
                    <p class="text-xs text-white/55">{{ equipmentFilterLabel }}</p>
                  </div>
                </div>

                <button
                  type="button"
                  class="inline-flex cursor-pointer items-center gap-0.5 text-xs font-extrabold text-[#c8f135]"
                  @click="showEquipmentSelector = !showEquipmentSelector"
                >
                  <span>Sửa dụng cụ</span>
                  <ChevronRight class="h-4 w-4" />
                </button>
              </div>

              <div v-if="showEquipmentSelector" class="mt-3 flex flex-wrap gap-2 border-t border-white/8 pt-3">
                <button
                  v-for="eqOpt in [
                    { id: 'all' as const, label: 'Tất cả dụng cụ' },
                    { id: 'bodyweight' as const, label: 'Tay không' },
                    { id: 'equipment' as const, label: 'Tạ & Máy tập' },
                  ]"
                  :key="eqOpt.id"
                  type="button"
                  class="min-h-9 cursor-pointer rounded-full border px-3.5 text-xs font-bold transition"
                  :class="
                    equipmentFilter === eqOpt.id
                      ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                      : 'border-white/10 bg-white/[0.05] text-white/80'
                  "
                  @click="equipmentFilter = eqOpt.id"
                >
                  {{ eqOpt.label }}
                </button>
              </div>
            </div>

            <!-- SẮP XẾP -->
            <div class="space-y-2.5">
              <p class="text-[11px] font-bold tracking-[0.14em] text-white/45 uppercase">SẮP XẾP</p>
              <div class="grid grid-cols-2 gap-2.5">
                <button
                  v-for="opt in [
                    { id: 'recommended' as const, label: 'Phù hợp với bạn' },
                    { id: 'name-asc' as const, label: 'Tên A–Z' },
                    { id: 'diff-asc' as const, label: 'Dễ → Khó' },
                    { id: 'diff-desc' as const, label: 'Khó → Dễ' },
                  ]"
                  :key="opt.id"
                  type="button"
                  class="min-h-12 cursor-pointer rounded-full border px-3 text-xs font-extrabold transition"
                  :class="
                    sortBy === opt.id
                      ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                      : 'border-white/10 bg-white/[0.05] text-white/85 hover:bg-white/[0.1]'
                  "
                  @click="sortBy = opt.id"
                >
                  {{ opt.label }}
                </button>
              </div>
            </div>

            <!-- LOẠI BÀI -->
            <div class="space-y-2.5">
              <p class="text-[11px] font-bold tracking-[0.14em] text-white/45 uppercase">
                LOẠI BÀI
              </p>
              <div class="flex flex-wrap gap-2">
                <button
                  v-for="cat in ['ALL', 'Sức mạnh', 'Giãn cơ', 'Cardio'] as const"
                  :key="cat"
                  type="button"
                  class="min-h-10 cursor-pointer rounded-full border px-4 text-xs font-extrabold transition"
                  :class="
                    selectedCategory === cat
                      ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                      : 'border-white/10 bg-white/[0.05] text-white/85 hover:bg-white/[0.1]'
                  "
                  @click="selectedCategory = cat"
                >
                  {{ cat === 'ALL' ? 'Tất cả' : cat }}
                </button>
              </div>
            </div>

            <!-- NHÓM CƠ -->
            <div class="space-y-2.5">
              <p class="text-[11px] font-bold tracking-[0.14em] text-white/45 uppercase">NHÓM CƠ</p>
              <div class="flex flex-wrap gap-2">
                <button
                  type="button"
                  class="min-h-10 cursor-pointer rounded-full border px-4 text-xs font-extrabold transition"
                  :class="
                    selectedMuscle === 'ALL'
                      ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                      : 'border-white/10 bg-white/[0.05] text-white/85 hover:bg-white/[0.1]'
                  "
                  @click="selectedMuscle = 'ALL'"
                >
                  Tất cả
                </button>
                <button
                  v-for="m in SUB_MUSCLE_LABELS"
                  :key="m"
                  type="button"
                  class="min-h-10 cursor-pointer rounded-full border px-4 text-xs font-extrabold transition"
                  :class="
                    selectedMuscle === m
                      ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                      : 'border-white/10 bg-white/[0.05] text-white/85 hover:bg-white/[0.1]'
                  "
                  @click="selectedMuscle = m"
                >
                  {{ m }}
                </button>
              </div>
            </div>

            <!-- MỨC ĐỘ -->
            <div class="space-y-2.5 pb-2">
              <p class="text-[11px] font-bold tracking-[0.14em] text-white/45 uppercase">MỨC ĐỘ</p>
              <div class="flex flex-wrap gap-2">
                <button
                  v-for="lv in [
                    { id: 'ALL' as const, label: 'Mọi mức' },
                    { id: 'Dễ' as const, label: 'Dễ' },
                    { id: 'Vừa' as const, label: 'Vừa' },
                    { id: 'Khó' as const, label: 'Khó' },
                  ]"
                  :key="lv.id"
                  type="button"
                  class="min-h-10 cursor-pointer rounded-full border px-4 text-xs font-extrabold transition"
                  :class="
                    selectedDifficulty === lv.id
                      ? 'border-[#c8f135] bg-[#c8f135] text-[#0b0e11]'
                      : 'border-white/10 bg-white/[0.05] text-white/85 hover:bg-white/[0.1]'
                  "
                  @click="selectedDifficulty = lv.id"
                >
                  {{ lv.label }}
                </button>
              </div>
            </div>
          </div>

          <!-- Footer Đặt lại / Xem N bài (Image #9) -->
          <div class="flex items-center gap-3 border-t border-white/8 px-5 pt-3">
            <button
              type="button"
              class="min-h-13 shrink-0 cursor-pointer rounded-full border border-white/10 bg-white/[0.06] px-6 text-sm font-bold text-white transition hover:bg-white/[0.12]"
              @click="resetFilters"
            >
              Đặt lại
            </button>
            <button
              type="button"
              class="min-h-13 flex-1 cursor-pointer rounded-full bg-[#c8f135] px-5 text-sm font-extrabold text-[#0b0e11] shadow-[0_0_24px_rgba(200,241,53,0.28)] transition hover:bg-[#d5f94e]"
              @click="filterSheetOpen = false"
            >
              Xem {{ filteredExercises.length }} bài
            </button>
          </div>
        </div>
      </div>
    </div>
  </Teleport>
</template>
