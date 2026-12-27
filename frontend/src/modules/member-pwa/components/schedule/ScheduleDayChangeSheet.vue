<script setup lang="ts">
import { Check, Plus, Search, X } from 'lucide-vue-next'
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { resolveExerciseThumbnailUrl, type ExerciseDto } from '@/services/exerciseApi'
import { useAppStore } from '@/stores/app'
import {
  createDayExerciseItemFromCatalog,
  deriveExerciseSubMuscles,
  mapDifficultyShortVi,
  splitExerciseDisplayNames,
  SUB_MUSCLE_LABELS,
  WEEKDAY_FULL_LABELS,
  type SubMuscleLabel,
  type WeeklyDayExerciseItem,
  type WeeklyDaySchedule,
} from '../../useMemberWeeklyWorkout'
import DifficultySignalBadge from '../DifficultySignalBadge.vue'
import MuscleFigureSvg from '../MuscleFigureSvg.vue'

const props = defineProps<{
  open: boolean
  day: WeeklyDaySchedule | null
  catalog: ExerciseDto[]
  activeInjuryCodes: Set<string>
}>()

const emit = defineEmits<{
  (e: 'close'): void
  (e: 'save', items: WeeklyDayExerciseItem[]): void
}>()

const appStore = useAppStore()

const draftItems = ref<WeeklyDayExerciseItem[]>([])
const searchQuery = ref('')
const selectedSubMuscle = ref<'ALL' | SubMuscleLabel>('ALL')

function inferSessionSubMuscles(day: WeeklyDaySchedule | null): SubMuscleLabel[] {
  if (!day) return [...SUB_MUSCLE_LABELS]
  const titleLower = `${day.focusTitle} ${day.muscleSubtitle}`.toLowerCase()
  if (titleLower.includes('leg') || titleLower.includes('chân') || titleLower.includes('đùi')) {
    return ['Đùi trước', 'Mông', 'Bắp chân', 'Đùi sau', 'Bụng']
  }
  if (titleLower.includes('push') || titleLower.includes('ngực')) {
    return ['Ngực', 'Vai', 'Tay sau', 'Bụng']
  }
  if (titleLower.includes('pull') || titleLower.includes('lưng') || titleLower.includes('xô')) {
    return ['Lưng', 'Vai', 'Tay trước', 'Bụng']
  }

  const fromCurrent = new Set<SubMuscleLabel>()
  for (const ex of day.exercises) {
    for (const tag of ex.subMuscleLabels ?? []) {
      fromCurrent.add(tag)
    }
  }
  if (fromCurrent.size > 0) {
    return Array.from(fromCurrent)
  }
  return [...SUB_MUSCLE_LABELS]
}

const sessionMuscleTabs = computed<SubMuscleLabel[]>(() => inferSessionSubMuscles(props.day))

const dayHeaderSubtitle = computed(() => {
  if (!props.day) return ''
  const weekdayLabel = WEEKDAY_FULL_LABELS[props.day.shortDay] ?? props.day.shortDay
  return `${props.day.focusTitle} · ${weekdayLabel}`
})

const selectedExerciseIds = computed(() => {
  const ids = new Set<string>()
  for (const it of draftItems.value) {
    if (it.exerciseId) ids.add(it.exerciseId)
    if (it.code) ids.add(it.code)
  }
  return ids
})

function isSafeCatalogExercise(ex: ExerciseDto): boolean {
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

interface EnrichedCandidate {
  dto: ExerciseDto
  displayTitle: string
  subtitleVi: string
  primarySubMuscle: SubMuscleLabel
  subMuscles: SubMuscleLabel[]
  thumbnailUrl: string | null
  difficultyBadge: 'Dễ' | 'Vừa' | 'Khó'
}

const availableGroups = computed<Array<{ groupLabel: SubMuscleLabel; items: EnrichedCandidate[] }>>(
  () => {
    const q = searchQuery.value.trim().toLowerCase()
    const allowedSessionMuscles = new Set<SubMuscleLabel>(sessionMuscleTabs.value)

    const candidates: EnrichedCandidate[] = []
    for (const ex of props.catalog) {
      if (!isSafeCatalogExercise(ex)) continue
      if (selectedExerciseIds.value.has(ex.id) || selectedExerciseIds.value.has(ex.code)) {
        continue
      }

      const subMuscles = deriveExerciseSubMuscles(ex)
      const fallbackSub = `${ex.primaryMuscleLabel}${ex.equipmentName ? ` · ${ex.equipmentName}` : ' · Tay không'}`
      const { title, subtitleVi } = splitExerciseDisplayNames(ex.name, fallbackSub)

      if (selectedSubMuscle.value !== 'ALL') {
        if (!subMuscles.includes(selectedSubMuscle.value)) continue
      } else if (!q) {
        if (!subMuscles.some((m) => allowedSessionMuscles.has(m))) continue
      }

      if (q) {
        const haystack =
          `${ex.name} ${title} ${subtitleVi} ${ex.primaryMuscleLabel} ${subMuscles.join(' ')} ${ex.equipmentName ?? 'tay không'}`.toLowerCase()
        if (!haystack.includes(q)) continue
      }

      const matchedTab =
        selectedSubMuscle.value !== 'ALL'
          ? selectedSubMuscle.value
          : subMuscles.find((m) => allowedSessionMuscles.has(m)) ?? subMuscles[0] ?? 'Toàn thân'

      candidates.push({
        dto: ex,
        displayTitle: title,
        subtitleVi,
        primarySubMuscle: matchedTab,
        subMuscles,
        thumbnailUrl: resolveExerciseThumbnailUrl(ex.code, ex.thumbnailUrl),
        difficultyBadge: mapDifficultyShortVi(ex.difficulty),
      })
    }

    const orderedGroups: SubMuscleLabel[] =
      selectedSubMuscle.value !== 'ALL'
        ? [selectedSubMuscle.value]
        : q
          ? [...SUB_MUSCLE_LABELS]
          : sessionMuscleTabs.value

    const grouped: Array<{ groupLabel: SubMuscleLabel; items: EnrichedCandidate[] }> = []
    for (const g of orderedGroups) {
      const items = candidates.filter((c) => c.primarySubMuscle === g)
      if (items.length > 0) {
        grouped.push({ groupLabel: g, items })
      }
    }
    return grouped
  },
)

function removeDraftItem(key: string): void {
  draftItems.value = draftItems.value.filter((it) => it.key !== key)
}

function addCandidate(cand: EnrichedCandidate): void {
  const dayIdx = props.day?.weekdayIndex ?? 0
  const key = `${dayIdx}:batch:${cand.dto.id}:${Date.now()}-${Math.random().toString(36).slice(2, 6)}`
  const nextItem = createDayExerciseItemFromCatalog(cand.dto, key)
  draftItems.value = [...draftItems.value, nextItem]
}

function handleSave(): void {
  emit('save', draftItems.value)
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
      draftItems.value = (props.day?.exercises ?? []).map((it) => ({ ...it }))
      searchQuery.value = ''
      selectedSubMuscle.value = 'ALL'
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
      v-if="open && day"
      :class="[
        'sf-member-pwa fixed inset-0 z-50 flex items-end justify-center backdrop-blur-xs',
        appStore.isMemberLight ? 'sf-member-light bg-slate-900/45' : 'bg-black/75',
      ]"
      role="dialog"
      aria-modal="true"
      aria-label="Đổi cả buổi"
      @click.self="emit('close')"
    >
      <div
        class="flex max-h-[92dvh] w-full max-w-lg flex-col overflow-hidden rounded-t-[2rem] border-t border-white/12 bg-[#14181e] text-[#f4f7f5] shadow-[0_-16px_48px_rgba(0,0,0,0.7)]"
        style="
          padding-bottom: calc(1rem + env(safe-area-inset-bottom, 0px));
          padding-left: env(safe-area-inset-left, 0px);
          padding-right: env(safe-area-inset-right, 0px);
        "
      >
        <!-- Header: Nút X bên trái + Tiêu đề Đổi cả buổi (Image #2 & #3) -->
        <div class="flex items-center gap-3.5 px-5 pt-5 pb-3">
          <button
            type="button"
            class="flex h-10 w-10 shrink-0 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/[0.06] text-white/80 transition hover:bg-white/[0.12] hover:text-white"
            aria-label="Đóng đổi cả buổi"
            @click="emit('close')"
          >
            <X class="h-5 w-5" />
          </button>
          <div class="min-w-0">
            <h2 class="truncate text-2xl font-extrabold tracking-tight text-white">Đổi cả buổi</h2>
            <p class="mt-0.5 text-xs font-medium text-white/55">{{ dayHeaderSubtitle }}</p>
          </div>
        </div>

        <!-- Nội dung cuộn -->
        <div class="flex-1 space-y-4 overflow-y-auto overscroll-contain px-5 py-2">
          <!-- Phần 1: ĐÃ CHỌN (N) -->
          <div class="space-y-2.5">
            <p class="text-xs font-bold tracking-[0.14em] text-white/55 uppercase">
              ĐÃ CHỌN ({{ draftItems.length }})
            </p>

            <div
              v-if="draftItems.length === 0"
              class="rounded-3xl border border-dashed border-white/12 bg-white/[0.02] px-4 py-6 text-center text-xs text-white/55"
            >
              Chưa có bài tập nào được chọn. Hãy nhấn dấu + bên dưới để thêm bài cho buổi tập.
            </div>

            <div v-else class="space-y-2.5">
              <div
                v-for="item in draftItems"
                :key="item.key"
                class="flex items-center justify-between gap-3 rounded-[1.4rem] border border-white/8 bg-white/[0.04] p-3"
              >
                <div class="flex min-w-0 items-center gap-3">
                  <div
                    v-if="item.thumbnailUrl"
                    class="h-14 w-14 shrink-0 overflow-hidden rounded-2xl border border-white/10 bg-[#0b0e11]"
                  >
                    <img
                      :src="item.thumbnailUrl"
                      :alt="item.name"
                      loading="lazy"
                      decoding="async"
                      class="h-full w-full object-cover"
                    />
                  </div>
                  <MuscleFigureSvg v-else :muscle="item.primaryMuscle" compact />

                  <div class="min-w-0">
                    <p class="truncate text-sm font-extrabold text-white">{{ item.name }}</p>
                    <p class="mt-0.5 truncate text-xs text-white/55">{{ item.subtitleVi }}</p>
                    <div class="mt-1.5">
                      <DifficultySignalBadge :level="item.difficultyBadge" />
                    </div>
                  </div>
                </div>

                <button
                  type="button"
                  class="flex h-9 w-9 shrink-0 cursor-pointer items-center justify-center rounded-full bg-white/[0.08] text-white/75 transition hover:bg-white/[0.16] hover:text-white"
                  :aria-label="`Bỏ bài ${item.name}`"
                  @click="removeDraftItem(item.key)"
                >
                  <X class="h-4 w-4" />
                </button>
              </div>
            </div>
          </div>

          <!-- Ô tìm kiếm + Chip lọc nhóm cơ (Image #2 & #3) -->
          <div class="space-y-2.5 pt-1">
            <div
              class="flex min-h-12 items-center gap-2.5 rounded-full border border-white/10 bg-white/[0.04] px-4 focus-within:border-[#c8f135]/60"
            >
              <Search class="h-4.5 w-4.5 shrink-0 text-white/45" />
              <input
                v-model="searchQuery"
                type="search"
                placeholder="Tìm bài (tiếng Việt hoặc tiếng Anh)"
                class="min-w-0 flex-1 bg-transparent text-base text-white placeholder:text-white/40 focus:outline-none"
              />
            </div>

            <div class="flex gap-2 overflow-x-auto pb-1">
              <button
                type="button"
                class="inline-flex min-h-10 shrink-0 cursor-pointer items-center gap-1.5 rounded-full border px-4 text-xs font-bold transition"
                :class="
                  selectedSubMuscle === 'ALL'
                    ? 'border-[#c8f135] bg-[#1e2a14] text-[#c8f135]'
                    : 'border-white/10 bg-white/[0.05] text-white/80 hover:bg-white/[0.09]'
                "
                @click="selectedSubMuscle = 'ALL'"
              >
                <span>Tất cả</span>
                <Check v-if="selectedSubMuscle === 'ALL'" class="h-3.5 w-3.5" />
              </button>

              <button
                v-for="tab in sessionMuscleTabs"
                :key="tab"
                type="button"
                class="inline-flex min-h-10 shrink-0 cursor-pointer items-center gap-1.5 rounded-full border px-4 text-xs font-bold transition"
                :class="
                  selectedSubMuscle === tab
                    ? 'border-[#c8f135] bg-[#1e2a14] text-[#c8f135]'
                    : 'border-white/10 bg-white/[0.05] text-white/80 hover:bg-white/[0.09]'
                "
                @click="selectedSubMuscle = selectedSubMuscle === tab ? 'ALL' : tab"
              >
                <span>{{ tab }}</span>
                <Check v-if="selectedSubMuscle === tab" class="h-3.5 w-3.5" />
              </button>
            </div>
          </div>

          <!-- Phần 2: BÀI TẬP CHO NHÓM CƠ NÀY -->
          <div class="space-y-3 pb-3">
            <p class="text-xs font-bold tracking-[0.14em] text-white/55 uppercase">
              BÀI TẬP CHO NHÓM CƠ NÀY
            </p>

            <div
              v-if="availableGroups.length === 0"
              class="rounded-3xl border border-white/8 bg-white/[0.03] px-4 py-6 text-center text-xs text-white/55"
            >
              Không còn bài tập phù hợp với từ khóa hoặc nhóm cơ đang lọc.
            </div>

            <div v-for="group in availableGroups" :key="group.groupLabel" class="space-y-2.5">
              <p class="text-[11px] font-bold tracking-[0.14em] text-white/45 uppercase">
                {{ group.groupLabel }}
              </p>

              <div
                v-for="cand in group.items"
                :key="cand.dto.id"
                class="flex items-center justify-between gap-3 rounded-[1.4rem] border border-white/8 bg-white/[0.04] p-3"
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
                    <p class="truncate text-sm font-extrabold text-white">
                      {{ cand.displayTitle }}
                    </p>
                    <p class="mt-0.5 truncate text-xs text-white/55">{{ cand.subtitleVi }}</p>
                    <div class="mt-1.5 flex flex-wrap items-center gap-2 text-xs text-white/55">
                      <DifficultySignalBadge :level="cand.difficultyBadge" />
                      <span>· {{ cand.dto.equipmentName ?? 'Tay không' }}</span>
                    </div>
                  </div>
                </div>

                <button
                  type="button"
                  class="flex h-10 w-10 shrink-0 cursor-pointer items-center justify-center rounded-full bg-[#c8f135] text-[#0b0e11] shadow-[0_0_16px_rgba(200,241,53,0.28)] transition hover:bg-[#d5f94e]"
                  :aria-label="`Thêm bài ${cand.displayTitle}`"
                  @click="addCandidate(cand)"
                >
                  <Plus class="h-5 w-5 stroke-[2.5]" />
                </button>
              </div>
            </div>
          </div>
        </div>

        <!-- Nút Lưu cố định đáy (Image #2 & #3) -->
        <div class="border-t border-white/8 px-5 pt-3">
          <button
            type="button"
            class="flex min-h-14 w-full cursor-pointer items-center justify-center rounded-full bg-[#c8f135] text-base font-extrabold text-[#0b0e11] shadow-[0_0_24px_rgba(200,241,53,0.25)] transition hover:bg-[#d5f94e]"
            @click="handleSave"
          >
            Lưu ({{ draftItems.length }} bài)
          </button>
        </div>
      </div>
    </div>
  </Teleport>
</template>
