<script setup lang="ts">
import { computed } from 'vue'
import { useAppStore } from '@/stores/app'

const props = withDefaults(
  defineProps<{
    value: number
    max: number
    size?: number
    tone?: 'lime' | 'cyan'
    segments?: number
  }>(),
  {
    size: 132,
    tone: 'lime',
    segments: 44,
  },
)

const ratio = computed(() => {
  if (props.max <= 0) return 0
  return Math.min(Math.max(props.value / props.max, 0), 1)
})

const activeSegments = computed(() => Math.round(ratio.value * props.segments))

const appStore = useAppStore()

const accentColor = computed(() => {
  if (props.tone === 'cyan') {
    return appStore.isMemberLight ? '#0284c7' : '#2bc4ff'
  }
  return appStore.isMemberLight ? '#65a30d' : '#c8f135'
})

const inactiveTickColor = computed(() =>
  appStore.isMemberLight ? 'rgba(15, 23, 42, 0.14)' : 'rgba(255, 255, 255, 0.16)',
)

const innerTrackColor = computed(() =>
  appStore.isMemberLight ? 'rgba(15, 23, 42, 0.08)' : 'rgba(255, 255, 255, 0.08)',
)
const glowFilterId = `sf-ring-glow-${Math.random().toString(36).slice(2, 8)}`

const ticks = computed(() => {
  const list: Array<{
    x1: number
    y1: number
    x2: number
    y2: number
    active: boolean
    major: boolean
  }> = []
  const cx = 60
  const cy = 60
  const rOuter = 54
  for (let i = 0; i < props.segments; i += 1) {
    const angleDeg = -90 + (i / props.segments) * 360
    const rad = (angleDeg * Math.PI) / 180
    const major = i % 4 === 0
    const rInner = major ? 45.5 : 47.5
    list.push({
      x1: cx + rInner * Math.cos(rad),
      y1: cy + rInner * Math.sin(rad),
      x2: cx + rOuter * Math.cos(rad),
      y2: cy + rOuter * Math.sin(rad),
      active: i < activeSegments.value,
      major,
    })
  }
  return list
})

const arcPath = computed(() => {
  const cx = 60
  const cy = 60
  const r = 40
  const clamped = Math.min(ratio.value, 0.999)
  if (clamped <= 0.005) {
    return ''
  }
  const endAngle = -90 + clamped * 360
  const startRad = (-90 * Math.PI) / 180
  const endRad = (endAngle * Math.PI) / 180
  const x1 = cx + r * Math.cos(startRad)
  const y1 = cy + r * Math.sin(startRad)
  const x2 = cx + r * Math.cos(endRad)
  const y2 = cy + r * Math.sin(endRad)
  const largeArc = clamped > 0.5 ? 1 : 0
  return `M ${x1} ${y1} A ${r} ${r} 0 ${largeArc} 1 ${x2} ${y2}`
})

const dotCoords = computed(() => {
  if (ratio.value <= 0.005) return null
  const cx = 60
  const cy = 60
  const r = 40
  const endAngle = -90 + Math.min(ratio.value, 0.999) * 360
  const rad = (endAngle * Math.PI) / 180
  return {
    x: cx + r * Math.cos(rad),
    y: cy + r * Math.sin(rad),
  }
})
</script>

<template>
  <div
    class="relative inline-flex shrink-0 items-center justify-center select-none"
    :style="{ width: `${size}px`, height: `${size}px` }"
  >
    <svg viewBox="0 0 120 120" class="h-full w-full overflow-visible" aria-hidden="true">
      <defs>
        <filter :id="glowFilterId" x="-30%" y="-30%" width="160%" height="160%">
          <feGaussianBlur stdDeviation="2.5" result="blur" />
          <feMerge>
            <feMergeNode in="blur" />
            <feMergeNode in="SourceGraphic" />
          </feMerge>
        </filter>
      </defs>

      <!-- Vòng tick chia vạch -->
      <line
        v-for="(tick, idx) in ticks"
        :key="idx"
        :x1="tick.x1"
        :y1="tick.y1"
        :x2="tick.x2"
        :y2="tick.y2"
        :stroke="tick.active ? accentColor : inactiveTickColor"
        :stroke-width="tick.major ? 1.8 : 1.3"
        stroke-linecap="round"
      />

      <!-- Vòng nền trong -->
      <circle
        cx="60"
        cy="60"
        r="40"
        fill="none"
        :stroke="innerTrackColor"
        stroke-width="5"
      />

      <!-- Cung tiến độ phát sáng -->
      <path
        v-if="arcPath"
        :d="arcPath"
        fill="none"
        :stroke="accentColor"
        stroke-width="5.5"
        stroke-linecap="round"
        :filter="appStore.isMemberLight ? undefined : `url(#${glowFilterId})`"
      />

      <!-- Chấm sáng ở đầu mút -->
      <circle
        v-if="dotCoords"
        :cx="dotCoords.x"
        :cy="dotCoords.y"
        r="4"
        fill="#ffffff"
        :stroke="accentColor"
        stroke-width="2"
      />
    </svg>

    <div class="pointer-events-none absolute inset-0 flex flex-col items-center justify-center text-center">
      <slot />
    </div>
  </div>
</template>
