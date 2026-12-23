<script setup lang="ts">
import { computed } from 'vue'

const props = defineProps<{
  level: 'Dễ' | 'Vừa' | 'Khó' | string
}>()

const config = computed(() => {
  if (props.level === 'Dễ' || props.level === 'Beginner') {
    return {
      label: 'Dễ',
      bars: 1,
      pillClass: 'bg-[#2a3818] text-[#b9f227] border-[#b9f227]/20',
      activeBarClass: 'bg-[#b9f227]',
    }
  }
  if (props.level === 'Khó' || props.level === 'Advanced') {
    return {
      label: 'Khó',
      bars: 3,
      pillClass: 'bg-[#3b2117] text-[#ff7b3a] border-[#ff7b3a]/25',
      activeBarClass: 'bg-[#ff7b3a]',
    }
  }
  return {
    label: 'Vừa',
    bars: 2,
    pillClass: 'bg-white/[0.08] text-white/80 border-white/10',
    activeBarClass: 'bg-[#8fa3bf]',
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
        :class="[config.bars >= 1 ? config.activeBarClass : 'bg-white/20']"
        style="height: 5px"
      />
      <span
        class="w-0.75 rounded-xs"
        :class="[config.bars >= 2 ? config.activeBarClass : 'bg-white/20']"
        style="height: 8px"
      />
      <span
        class="w-0.75 rounded-xs"
        :class="[config.bars >= 3 ? config.activeBarClass : 'bg-white/20']"
        style="height: 11px"
      />
    </span>
    <span>{{ config.label }}</span>
  </span>
</template>
