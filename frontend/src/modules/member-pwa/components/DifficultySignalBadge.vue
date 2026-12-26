<script setup lang="ts">
import { computed } from 'vue'
import { useAppStore } from '@/stores/app'

const props = defineProps<{
  level: 'Dễ' | 'Vừa' | 'Khó' | string
}>()

const appStore = useAppStore()

const config = computed(() => {
  const light = appStore.isMemberLight
  if (props.level === 'Dễ' || props.level === 'Beginner') {
    return {
      label: 'Dễ',
      bars: 1,
      pillClass: light
        ? 'bg-lime-100 text-lime-800 border-lime-300'
        : 'bg-[#2a3818] text-[#b9f227] border-[#b9f227]/20',
      activeBarClass: light ? 'bg-lime-600' : 'bg-[#b9f227]',
      inactiveBarClass: light ? 'bg-slate-300' : 'bg-white/20',
    }
  }
  if (props.level === 'Khó' || props.level === 'Advanced') {
    return {
      label: 'Khó',
      bars: 3,
      pillClass: light
        ? 'bg-orange-100 text-orange-800 border-orange-300'
        : 'bg-[#3b2117] text-[#ff7b3a] border-[#ff7b3a]/25',
      activeBarClass: light ? 'bg-orange-600' : 'bg-[#ff7b3a]',
      inactiveBarClass: light ? 'bg-slate-300' : 'bg-white/20',
    }
  }
  return {
    label: 'Vừa',
    bars: 2,
    pillClass: light
      ? 'bg-slate-100 text-slate-700 border-slate-200'
      : 'bg-white/[0.08] text-white/80 border-white/10',
    activeBarClass: light ? 'bg-slate-500' : 'bg-[#8fa3bf]',
    inactiveBarClass: light ? 'bg-slate-300' : 'bg-white/20',
  }
})
</script>

<template>
  <span
    :class="[
      'inline-flex items-center gap-1.5 rounded-full border px-2.5 py-0.5 text-xs font-semibold',
      config.pillClass,
    ]"
  >
    <span class="inline-flex items-end gap-0.5" aria-hidden="true">
      <span
        class="w-0.75 rounded-xs"
        :class="[config.bars >= 1 ? config.activeBarClass : config.inactiveBarClass]"
        style="height: 5px"
      />
      <span
        class="w-0.75 rounded-xs"
        :class="[config.bars >= 2 ? config.activeBarClass : config.inactiveBarClass]"
        style="height: 8px"
      />
      <span
        class="w-0.75 rounded-xs"
        :class="[config.bars >= 3 ? config.activeBarClass : config.inactiveBarClass]"
        style="height: 11px"
      />
    </span>
    <span>{{ config.label }}</span>
  </span>
</template>
