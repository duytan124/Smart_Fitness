<script setup lang="ts">
import { Check, Search, X } from 'lucide-vue-next'
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { resolveExerciseThumbnailUrl, type ExerciseDto } from '@/services/exerciseApi'
import { getSafeExerciseAlternativesApi } from '@/services/workoutApi'
import { useAppStore } from '@/stores/app'
import {
  difficultyRank,
  mapDifficultyShortVi,
  splitExerciseDisplayNames,
  type WeeklyDayExerciseItem,
} from '../../useMemberWeeklyWorkout'
import DifficultySignalBadge from '../DifficultySignalBadge.vue'
import MuscleFigureSvg from '../MuscleFigureSvg.vue'

type SwapTab = 'same' | 'easier' | 'harder'

const props = defineProps<{
  open: boolean
  target: WeeklyDayExerciseItem | null
  catalog: ExerciseDto[]
  activeInjuryCodes: Set<string>
}>()

const emit = defineEmits<{
  (e: 'close'): void
  (e: 'confirm', replacement: ExerciseDto): void
  (e: 'open-library'): void
}>()

const appStore = useAppStore()

const activeTab = ref<SwapTab>('same')
const selectedCandidateId = ref<string>('')
const apiAlternativeIds = ref<Set<string>>(new Set())
const loading = ref(false)

function isSafeExercise(ex: ExerciseDto): boolean {
  if (!ex.isActive) return false
  if (
    ex.equipmentStatus === 'Broken' ||
    ex.equipmentStatus === 'Maintenance' ||
    ex.equipmentStatus === 'Decommissioned'
  ) {
    return false
  }
  if (
    props.activeInjuryCodes.size > 0 &&
    ex.contraindications.some((c) => props.activeInjuryCodes.has(c.code.trim().toUpperCase()))
  ) {
    return false
  }
  return true
}

const targetRank = computed(() => difficultyRank(props.target?.difficulty ?? 'Intermediate'))

interface SwapCandidateView {
  dto: ExerciseDto
  displayTitle: string
  subtitleVi: string
  thumbnailUrl: string | null
  difficultyBadge: 'Dễ' | 'Vừa' | 'Khó'
  relativeHint: string | null
}

const filteredCandidates = computed<SwapCandidateView[]>(() => {
  const target = props.target
  if (!target) return []

  const pool = props.catalog.filter(
    (ex) =>
      isSafeExercise(ex) &&
      ex.id !== target.exerciseId &&
      ex.code.toUpperCase() !== target.code.toUpperCase(),
  )

  const sameMuscle = pool.filter((ex) => ex.primaryMuscle === target.primaryMuscle)
  const baseList = sameMuscle.length > 0 ? sameMuscle : pool

  let filtered: ExerciseDto[]
  if (activeTab.value === 'easier') {
    const strictlyEasier = baseList.filter((ex) => difficultyRank(ex.difficulty) < targetRank.value)
    filtered =
      strictlyEasier.length > 0
        ? strictlyEasier
        : baseList.filter((ex) => difficultyRank(ex.difficulty) <= targetRank.value)
  } else if (activeTab.value === 'harder') {
    const strictlyHarder = baseList.filter((ex) => difficultyRank(ex.difficulty) > targetRank.value)
    filtered =
      strictlyHarder.length > 0
        ? strictlyHarder
        : baseList.filter((ex) => difficultyRank(ex.difficulty) >= targetRank.value)
  } else {
    filtered = [...baseList].sort((a, b) => {
      const aPreferred = apiAlternativeIds.value.has(a.id) ? 0 : 1
      const bPreferred = apiAlternativeIds.value.has(b.id) ? 0 : 1
      if (aPreferred !== bPreferred) return aPreferred - bPreferred
      const diffDeltaA = Math.abs(difficultyRank(a.difficulty) - targetRank.value)
      const diffDeltaB = Math.abs(difficultyRank(b.difficulty) - targetRank.value)
      return diffDeltaA - diffDeltaB
    })
  }

  return filtered.slice(0, 12).map((dto) => {
    const fallbackSub = `${dto.primaryMuscleLabel}${dto.equipmentName ? ` · ${dto.equipmentName}` : ' · Tay không'}`
    const { title, subtitleVi } = splitExerciseDisplayNames(dto.name, fallbackSub)
    const candRank = difficultyRank(dto.difficulty)
    let relativeHint: string | null = null
    if (candRank > targetRank.value) relativeHint = '↑ khó hơn'
    else if (candRank < targetRank.value) relativeHint = '↓ dễ hơn'

    return {
      dto,
      displayTitle: title,
      subtitleVi,
      thumbnailUrl: resolveExerciseThumbnailUrl(dto.code, dto.thumbnailUrl),
      difficultyBadge: mapDifficultyShortVi(dto.difficulty),
      relativeHint,
    }
  })
})

watch(filteredCandidates, (list) => {
  if (!list.some((c) => c.dto.id === selectedCandidateId.value)) {
    selectedCandidateId.value = list[0]?.dto.id ?? ''
  }
})

async function loadServerAlternatives(): Promise<void> {
  const exId = props.target?.exerciseId
  apiAlternativeIds.value = new Set()
  if (!exId || typeof navigator === 'undefined' || !navigator.onLine) {
    selectedCandidateId.value = filteredCandidates.value[0]?.dto.id ?? ''
    return
  }
  loading.value = true
  try {
    const res = await getSafeExerciseAlternativesApi(exId)
    apiAlternativeIds.value = new Set(res.alternatives.map((a) => a.id))
  } catch {
    apiAlternativeIds.value = new Set()
  } finally {
    loading.value = false
    if (!selectedCandidateId.value && filteredCandidates.value[0]) {
      selectedCandidateId.value = filteredCandidates.value[0].dto.id
    }
  }
}

function handleConfirm(): void {
  const found = props.catalog.find((c) => c.id === selectedCandidateId.value)
  if (!found) return
  emit('confirm', found)
}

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
      activeTab.value = 'same'
      selectedCandidateId.value = ''
      document.body.style.overflow = 'hidden'
      window.addEventListener('keydown', handleKeydown)
      void loadServerAlternatives()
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
      v-if="open && target"
      :class="[
        'sf-member-pwa fixed inset-0 z-50 flex items-end justify-center backdrop-blur-xs',
        appStore.isMemberLight ? 'sf-member-light bg-slate-900/45' : 'bg-black/75',
      ]"
      role="dialog"
      aria-modal="true"
      :aria-label="`Đổi bài ${target.name}`"
      @click.self="emit('close')"
    >
      <div
        class="flex max-h-[90dvh] w-full max-w-lg flex-col overflow-hidden rounded-t-[2rem] border-t border-white/12 bg-[#14181e] text-[#f4f7f5] shadow-[0_-16px_48px_rgba(0,0,0,0.7)]"
        style="
          padding-bottom: calc(1rem + env(safe-area-inset-bottom, 0px));
          padding-left: env(safe-area-inset-left, 0px);
          padding-right: env(safe-area-inset-right, 0px);
        "
      >
        <!-- Thanh kéo trượt -->
        <div class="flex justify-center pt-3 pb-1">
          <span class="h-1.25 w-11 rounded-full bg-white/25" aria-hidden="true" />
        </div>

        <!-- Thông tin bài hiện tại + Nút đóng (Image #5) -->
        <div class="flex items-start justify-between gap-3 px-5 pt-2 pb-3">
          <div class="min-w-0">
            <h2 class="truncate text-2xl font-extrabold tracking-tight text-white">
              {{ target.name }}
            </h2>
            <p class="mt-0.5 truncate text-sm text-white/60">{{ target.subtitleVi }}</p>
            <div class="mt-2 flex flex-wrap items-center gap-2 text-xs text-white/65">
              <span>{{ target.primaryMuscleLabel }} · {{ target.equipmentName ?? 'Tay không' }}</span>
              <DifficultySignalBadge :level="target.difficultyBadge" />
            </div>
          </div>

          <button
            type="button"
            class="flex h-10 w-10 shrink-0 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white/80 transition hover:bg-white/[0.12] hover:text-white"
            aria-label="Đóng bảng đổi bài"
            @click="emit('close')"
          >
            <X class="h-5 w-5" />
          </button>
        </div>

        <!-- 3 chip phân loại: Cùng động tác / Dễ hơn / Khó hơn (Image #5) -->
        <div class="flex gap-2 overflow-x-auto px-5 pb-3">
          <button
            v-for="tab in [
              { id: 'same' as const, label: 'Cùng động tác' },
              { id: 'easier' as const, label: 'Dễ hơn' },
              { id: 'harder' as const, label: 'Khó hơn' },
            ]"
            :key="tab.id"
            type="button"
            class="inline-flex min-h-10 shrink-0 cursor-pointer items-center gap-1.5 rounded-full border px-4 text-xs font-bold transition"
            :class="
              activeTab === tab.id
                ? 'border-[#c8f135] bg-[#1e2a14] text-[#c8f135]'
                : 'border-white/10 bg-white/[0.05] text-white/80 hover:bg-white/[0.1]'
            "
            @click="activeTab = tab.id"
          >
            <span>{{ tab.label }}</span>
            <Check v-if="activeTab === tab.id" class="h-3.5 w-3.5" />
          </button>
        </div>

        <!-- Danh sách bài tương đương -->
        <div class="flex-1 space-y-2.5 overflow-y-auto overscroll-contain px-5 py-1">
          <p class="text-[11px] font-bold tracking-[0.14em] text-white/50 uppercase">
            BÀI TƯƠNG ĐƯƠNG · {{ target.primaryMuscleLabel }}
          </p>

          <!-- Bài ĐANG DÙNG ở đầu danh sách (Image #5) -->
          <div
            class="flex items-center justify-between gap-3 rounded-[1.4rem] border border-white/8 bg-white/[0.03] p-3 opacity-85"
          >
            <div class="flex min-w-0 items-center gap-3">
              <div
                v-if="target.thumbnailUrl"
                class="h-14 w-14 shrink-0 overflow-hidden rounded-2xl border border-white/10 bg-[#0b0e11]"
              >
                <img
                  :src="target.thumbnailUrl"
                  :alt="target.name"
                  loading="lazy"
                  decoding="async"
                  class="h-full w-full object-cover"
                />
              </div>
              <MuscleFigureSvg v-else :muscle="target.primaryMuscle" compact />

              <div class="min-w-0">
                <p class="truncate text-sm font-extrabold text-white/80">{{ target.name }}</p>
                <p class="mt-0.5 truncate text-xs text-white/50">{{ target.subtitleVi }}</p>
                <div class="mt-1.5">
                  <DifficultySignalBadge :level="target.difficultyBadge" />
                </div>
              </div>
            </div>

            <span
              class="shrink-0 rounded-full bg-white/[0.08] px-3 py-1 text-[11px] font-bold tracking-wider text-white/55 uppercase"
            >
              ĐANG DÙNG
            </span>
          </div>

          <p v-if="loading && filteredCandidates.length === 0" class="py-4 text-center text-xs text-white/55">
            Đang tải gợi ý thay thế phù hợp...
          </p>

          <p
            v-else-if="filteredCandidates.length === 0"
            class="rounded-2xl border border-white/8 bg-white/[0.03] px-4 py-6 text-center text-xs text-white/55"
          >
            Chưa có bài thay thế ở mục này. Bạn có thể nhấn "Tìm trong thư viện" bên dưới để chọn bất kỳ bài tập nào.
          </p>

          <!-- Các ứng viên thay thế (Image #5) -->
          <button
            v-for="cand in filteredCandidates"
            :key="cand.dto.id"
            type="button"
            class="flex w-full cursor-pointer items-center justify-between gap-3 rounded-[1.4rem] p-3 text-left transition"
            :class="
              selectedCandidateId === cand.dto.id
                ? 'border-2 border-[#c8f135] bg-[#1a2214] shadow-[0_0_20px_rgba(200,241,53,0.12)]'
                : 'border border-white/10 bg-white/[0.04] hover:border-white/20'
            "
            @click="selectedCandidateId = cand.dto.id"
          >
            <div class="flex min-w-0 items-center gap-3">
              <div
                v-if="cand.thumbnailUrl"
                class="h-14 w-14 shrink-0 overflow-hidden rounded-2xl border border-white/10 bg-[#0b0e11]"
              >
                <img
                  :src="cand.thumbnailUrl"
                  :alt="cand.displayTitle"
                  loading="lazy"
                  decoding="async"
                  class="h-full w-full object-cover"
                />
              </div>
              <MuscleFigureSvg v-else :muscle="cand.dto.primaryMuscle" compact />

              <div class="min-w-0">
                <p class="truncate text-sm font-extrabold text-white">{{ cand.displayTitle }}</p>
                <p class="mt-0.5 truncate text-xs text-white/55">{{ cand.subtitleVi }}</p>
                <div class="mt-1.5 flex flex-wrap items-center gap-2 text-xs text-white/55">
                  <DifficultySignalBadge :level="cand.difficultyBadge" />
                  <span v-if="cand.relativeHint">{{ cand.relativeHint }}</span>
                  <span>· {{ cand.dto.equipmentName ?? 'Tay không' }}</span>
                </div>
              </div>
            </div>

            <span
              class="flex h-6 w-6 shrink-0 items-center justify-center rounded-full border transition"
              :class="
                selectedCandidateId === cand.dto.id
                  ? 'border-[#c8f135] text-[#c8f135]'
                  : 'border-white/30'
              "
            >
              <Check v-if="selectedCandidateId === cand.dto.id" class="h-3.5 w-3.5 stroke-[2.75]" />
            </span>
          </button>
        </div>

        <!-- Tìm trong thư viện + Nút Đổi bài này (Image #5) -->
        <div class="space-y-2.5 border-t border-white/8 px-5 pt-2.5">
          <div class="flex justify-center">
            <button
              type="button"
              class="inline-flex min-h-9 cursor-pointer items-center gap-1.5 px-3 text-sm font-bold text-[#c8f135] transition hover:underline"
              @click="emit('open-library')"
            >
              <Search class="h-4 w-4" />
              <span>Tìm trong thư viện</span>
            </button>
          </div>

          <button
            type="button"
            class="flex min-h-14 w-full cursor-pointer items-center justify-center rounded-full bg-[#c8f135] text-base font-extrabold text-[#0b0e11] shadow-[0_0_24px_rgba(200,241,53,0.25)] transition hover:bg-[#d5f94e] disabled:cursor-not-allowed disabled:opacity-45"
            :disabled="!selectedCandidateId"
            @click="handleConfirm"
          >
            Đổi bài này
          </button>
        </div>
      </div>
    </div>
  </Teleport>
</template>
