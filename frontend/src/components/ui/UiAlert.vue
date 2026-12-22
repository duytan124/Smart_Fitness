<script setup lang="ts">
import { cva, type VariantProps } from 'class-variance-authority'
import { AlertCircle, AlertTriangle, CheckCircle2, Info } from 'lucide-vue-next'
import { computed, type HTMLAttributes } from 'vue'
import { cn } from '@/lib/utils'

const alertVariants = cva(
  'relative flex items-start gap-3 rounded-xl border p-4 text-sm',
  {
    variants: {
      variant: {
        default: 'border-slate-200 bg-white text-slate-800',
        info: 'border-sky-200 bg-sky-50 text-sky-900',
        success: 'border-emerald-200 bg-emerald-50 text-emerald-900',
        warning: 'border-amber-200 bg-amber-50 text-amber-900',
        destructive: 'border-red-200 bg-red-50 text-red-900',
      },
    },
    defaultVariants: {
      variant: 'default',
    },
  },
)

type AlertVariants = VariantProps<typeof alertVariants>

interface Props {
  variant?: AlertVariants['variant']
  title?: string
  class?: HTMLAttributes['class']
}

const props = withDefaults(defineProps<Props>(), {
  variant: 'default',
})

const classes = computed(() => cn(alertVariants({ variant: props.variant }), props.class))

const iconComponent = computed(() => {
  switch (props.variant) {
    case 'success':
      return CheckCircle2
    case 'warning':
      return AlertTriangle
    case 'destructive':
      return AlertCircle
    default:
      return Info
  }
})
</script>

<template>
  <div :role="props.variant === 'destructive' ? 'alert' : 'status'" :class="classes">
    <slot name="icon">
      <component :is="iconComponent" class="mt-0.5 h-5 w-5 shrink-0" aria-hidden="true" />
    </slot>
    <div class="min-w-0 flex-1 space-y-1">
      <p v-if="props.title" class="font-semibold leading-snug">
        {{ props.title }}
      </p>
      <div class="leading-relaxed">
        <slot />
      </div>
    </div>
  </div>
</template>
