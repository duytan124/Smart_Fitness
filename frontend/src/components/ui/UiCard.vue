<script setup lang="ts">
import type { HTMLAttributes } from 'vue'
import { cn } from '@/lib/utils'

interface Props {
  class?: HTMLAttributes['class']
}

const props = defineProps<Props>()
</script>

<template>
  <div
    :class="
      cn(
        'rounded-2xl border border-slate-200 bg-white text-slate-900 shadow-xs',
        props.class,
      )
    "
  >
    <div v-if="$slots.header" class="border-b border-slate-100 px-5 py-4">
      <slot name="header" />
    </div>
    <div class="p-5">
      <slot />
    </div>
    <div v-if="$slots.footer" class="border-t border-slate-100 px-5 py-3.5">
      <slot name="footer" />
    </div>
  </div>
</template>
