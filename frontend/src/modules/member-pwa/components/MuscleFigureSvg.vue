<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { useAppStore } from '@/stores/app'

const props = withDefaults(
  defineProps<{
    muscle?: string
    view?: 'front' | 'back'
    compact?: boolean
  }>(),
  {
    muscle: 'Legs',
    view: 'front',
    compact: false,
  },
)

const appStore = useAppStore()
const containerRef = ref<HTMLElement | null>(null)
const isVisible = ref(false)
let observer: IntersectionObserver | null = null

const normalized = computed(() => (props.muscle || 'FullBody').toLowerCase())

const isBackView = computed(
  () =>
    props.view === 'back' ||
    normalized.value.includes('back') ||
    normalized.value.includes('lưng') ||
    normalized.value.includes('glute'),
)

const highlightChest = computed(
  () => normalized.value.includes('chest') || normalized.value.includes('push') || normalized.value === 'fullbody',
)
const highlightShoulders = computed(
  () =>
    normalized.value.includes('shoulder') ||
    normalized.value.includes('push') ||
    normalized.value.includes('upperback') ||
    normalized.value === 'fullbody',
)
const highlightArms = computed(
  () =>
    normalized.value.includes('arm') ||
    normalized.value.includes('pull') ||
    normalized.value.includes('push') ||
    normalized.value === 'fullbody',
)
const highlightCore = computed(
  () =>
    normalized.value.includes('core') ||
    normalized.value.includes('cardio') ||
    normalized.value === 'fullbody',
)
const highlightBack = computed(
  () =>
    normalized.value.includes('back') ||
    normalized.value.includes('pull') ||
    normalized.value.includes('lowerback') ||
    normalized.value === 'fullbody',
)
const highlightLowerBack = computed(() => normalized.value.includes('lowerback'))
const highlightLegs = computed(
  () =>
    normalized.value.includes('leg') ||
    normalized.value.includes('cardio') ||
    normalized.value === 'fullbody',
)

onMounted(() => {
  if (typeof IntersectionObserver === 'undefined' || !containerRef.value) {
    isVisible.value = true
    return
  }
  observer = new IntersectionObserver(
    (entries) => {
      if (entries.some((e) => e.isIntersecting)) {
        isVisible.value = true
        observer?.disconnect()
        observer = null
      }
    },
    { rootMargin: '120px' },
  )
  observer.observe(containerRef.value)
})

onBeforeUnmount(() => {
  observer?.disconnect()
})
</script>

<template>
  <div
    ref="containerRef"
    :class="[
      'relative flex items-center justify-center overflow-hidden rounded-2xl',
      appStore.isMemberLight
        ? 'border border-slate-200/75 bg-gradient-to-b from-[#eef3f8] via-[#f8fafc] to-[#eef9dc]'
        : 'bg-gradient-to-b from-[#1a2029] via-[#131820] to-[#1a2414]',
      compact ? 'h-14 w-14 rounded-xl' : 'h-full w-full',
    ]"
  >
    <svg
      v-if="isVisible"
      viewBox="0 0 120 150"
      :class="[
        'h-full w-full p-1.5',
        appStore.isMemberLight
          ? 'drop-shadow-[0_4px_10px_rgba(15,23,42,0.14)]'
          : 'drop-shadow-[0_6px_14px_rgba(0,0,0,0.55)]',
      ]"
      aria-hidden="true"
    >
      <defs>
        <linearGradient id="sfBodyBase" x1="0" y1="0" x2="1" y2="1">
          <stop offset="0%" :stop-color="appStore.isMemberLight ? '#cbd5e1' : '#8b949e'" />
          <stop offset="55%" :stop-color="appStore.isMemberLight ? '#94a3b8' : '#4b535d'" />
          <stop offset="100%" :stop-color="appStore.isMemberLight ? '#64748b' : '#282e36'" />
        </linearGradient>
        <linearGradient id="sfClothBase" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" :stop-color="appStore.isMemberLight ? '#475569' : '#2d333b'" />
          <stop offset="100%" :stop-color="appStore.isMemberLight ? '#334155' : '#1b1f24'" />
        </linearGradient>
        <linearGradient id="sfMuscleGlow" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" :stop-color="appStore.isMemberLight ? '#a3e635' : '#e3ff5c'" />
          <stop offset="100%" :stop-color="appStore.isMemberLight ? '#65a30d' : '#b4e61d'" />
        </linearGradient>
      </defs>

      <!-- Bóng mặt sàn neon nhẹ -->
      <ellipse cx="60" cy="141" rx="34" ry="5" fill="rgba(200,241,53,0.18)" />

      <!-- Đầu & cổ 3D mannequin -->
      <circle cx="60" cy="20" r="9.5" fill="url(#sfBodyBase)" />
      <rect x="56" y="28" width="8" height="7" rx="3" fill="url(#sfBodyBase)" />

      <!-- Thân trên (Áo / Lưng) -->
      <path
        d="M42 35 C47 33, 73 33, 78 35 L74 75 L46 75 Z"
        fill="url(#sfClothBase)"
      />

      <!-- Vai (Shoulders) -->
      <ellipse
        cx="38"
        cy="42"
        rx="7.5"
        ry="8.5"
        :fill="highlightShoulders ? 'url(#sfMuscleGlow)' : 'url(#sfBodyBase)'"
      />
      <ellipse
        cx="82"
        cy="42"
        rx="7.5"
        ry="8.5"
        :fill="highlightShoulders ? 'url(#sfMuscleGlow)' : 'url(#sfBodyBase)'"
      />

      <!-- Ngực (Chest) hoặc Lưng trên (Back) -->
      <template v-if="!isBackView">
        <path
          d="M46 39 Q59 41 59 51 Q50 53 45 48 Z"
          :fill="highlightChest ? 'url(#sfMuscleGlow)' : '#373e47'"
        />
        <path
          d="M74 39 Q61 41 61 51 Q70 53 75 48 Z"
          :fill="highlightChest ? 'url(#sfMuscleGlow)' : '#373e47'"
        />
        <!-- Cơ bụng (Core) -->
        <rect
          x="52"
          y="54"
          width="16"
          height="19"
          rx="4"
          :fill="highlightCore ? 'url(#sfMuscleGlow)' : '#2f363f'"
        />
      </template>
      <template v-else>
        <!-- Cơ xô / lưng trên -->
        <path
          d="M44 38 L76 38 L72 58 L48 58 Z"
          :fill="highlightBack && !highlightLowerBack ? 'url(#sfMuscleGlow)' : '#3b434d'"
        />
        <!-- Thắt lưng (Lower Back) -->
        <rect
          x="51"
          y="58"
          width="18"
          height="16"
          rx="4"
          :fill="highlightLowerBack || highlightBack ? 'url(#sfMuscleGlow)' : '#2f363f'"
        />
      </template>

      <!-- Cánh tay trái & phải -->
      <path
        d="M32 49 L38 49 L35 76 L28 75 Z"
        :fill="highlightArms ? 'url(#sfMuscleGlow)' : 'url(#sfBodyBase)'"
      />
      <path
        d="M82 49 L88 49 L92 75 L85 76 Z"
        :fill="highlightArms ? 'url(#sfMuscleGlow)' : 'url(#sfBodyBase)'"
      />

      <!-- Quần short thể thao -->
      <path d="M46 74 L74 74 L77 92 L62 92 L60 85 L58 92 L43 92 Z" fill="#22272e" />

      <!-- Đùi trước / đùi sau (Quads / Hamstrings) -->
      <path
        d="M44 89 L57 89 L55 114 L43 113 Z"
        :fill="highlightLegs ? 'url(#sfMuscleGlow)' : 'url(#sfBodyBase)'"
      />
      <path
        d="M63 89 L76 89 L77 113 L65 114 Z"
        :fill="highlightLegs ? 'url(#sfMuscleGlow)' : 'url(#sfBodyBase)'"
      />

      <!-- Bắp chân & Giày -->
      <path
        d="M44 115 L54 115 L52 135 L45 135 Z"
        :fill="highlightLegs ? '#b9eb27' : 'url(#sfBodyBase)'"
      />
      <path
        d="M66 115 L76 115 L75 135 L68 135 Z"
        :fill="highlightLegs ? '#b9eb27' : 'url(#sfBodyBase)'"
      />
      <rect x="41" y="135" width="13" height="5" rx="2.5" fill="#9ca3af" />
      <rect x="66" y="135" width="13" height="5" rx="2.5" fill="#9ca3af" />
    </svg>
  </div>
</template>
