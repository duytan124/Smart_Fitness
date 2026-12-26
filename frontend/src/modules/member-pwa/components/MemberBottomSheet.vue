<script setup lang="ts">
import { X } from 'lucide-vue-next'
import { onBeforeUnmount, watch } from 'vue'
import { useRouter } from 'vue-router'
import { useAppStore } from '@/stores/app'

const appStore = useAppStore()
const router = useRouter()

const props = withDefaults(
  defineProps<{
    open: boolean
    title?: string
    subtitle?: string
    maxWidthClass?: string
  }>(),
  {
    title: '',
    subtitle: '',
    maxWidthClass: 'max-w-lg',
  },
)

const emit = defineEmits<{
  (e: 'close'): void
}>()

const sheetToken = `sf-sheet-${Math.random().toString(36).slice(2, 9)}`
let pushedHistoryState = false
let closingFromPopstate = false
let navigatingFromSheet = false

const removeBeforeEachGuard = router.beforeEach(() => {
  if (props.open) {
    navigatingFromSheet = true
    pushedHistoryState = false
  }
})

function handleContentClickCapture(event: MouseEvent): void {
  if (event.target instanceof Element && event.target.closest('a[href]')) {
    navigatingFromSheet = true
  }
}

function handlePopState(): void {
  if (!props.open) {
    return
  }
  const currentToken =
    typeof window !== 'undefined' && window.history.state
      ? (window.history.state as Record<string, unknown>).sfSheetToken
      : undefined
  if (currentToken !== sheetToken) {
    closingFromPopstate = true
    pushedHistoryState = false
    emit('close')
  }
}

function handleKeydown(event: KeyboardEvent): void {
  if (event.key === 'Escape' && props.open) {
    requestClose()
  }
}

function requestClose(): void {
  if (!props.open) {
    return
  }
  emit('close')
}

watch(
  () => props.open,
  (isOpen) => {
    if (typeof window === 'undefined') {
      return
    }
    if (isOpen) {
      closingFromPopstate = false
      navigatingFromSheet = false
      const nextState = { ...(window.history.state ?? {}), sfSheetToken: sheetToken }
      window.history.pushState(nextState, '')
      pushedHistoryState = true
      window.addEventListener('popstate', handlePopState)
      window.addEventListener('keydown', handleKeydown)
      document.body.style.overflow = 'hidden'
    } else {
      window.removeEventListener('popstate', handlePopState)
      window.removeEventListener('keydown', handleKeydown)
      document.body.style.overflow = ''
      if (pushedHistoryState && !closingFromPopstate && !navigatingFromSheet) {
        pushedHistoryState = false
        const currentToken = window.history.state
          ? (window.history.state as Record<string, unknown>).sfSheetToken
          : undefined
        if (currentToken === sheetToken) {
          window.history.back()
        }
      } else {
        pushedHistoryState = false
      }
      closingFromPopstate = false
      navigatingFromSheet = false
    }
  },
  { immediate: true },
)

onBeforeUnmount(() => {
  removeBeforeEachGuard()
  if (typeof window !== 'undefined') {
    window.removeEventListener('popstate', handlePopState)
    window.removeEventListener('keydown', handleKeydown)
    document.body.style.overflow = ''
  }
})
</script>

<template>
  <Teleport to="body">
    <div
      v-if="open"
      :class="[
        'sf-member-pwa fixed inset-0 z-50 flex items-end justify-center backdrop-blur-xs',
        appStore.isMemberLight ? 'sf-member-light bg-slate-900/40' : 'bg-black/75',
      ]"
      style="min-height: 100dvh"
      role="dialog"
      aria-modal="true"
      :aria-label="title || 'Bảng tùy chọn'"
      @click.capture="handleContentClickCapture"
      @click.self="requestClose"
    >
      <div
        :class="[
          'w-full overflow-hidden rounded-t-[1.75rem] border-t border-white/12 bg-[#161b22] text-[#f4f7f5] shadow-[0_-16px_48px_rgba(0,0,0,0.65)]',
          maxWidthClass,
        ]"
        style="
          max-height: 88dvh;
          padding-bottom: calc(1.25rem + env(safe-area-inset-bottom, 0px));
          padding-left: env(safe-area-inset-left, 0px);
          padding-right: env(safe-area-inset-right, 0px);
        "
      >
        <!-- Handle kéo trượt -->
        <div class="flex justify-center pt-3 pb-1">
          <span class="h-1.25 w-11 rounded-full bg-white/25" aria-hidden="true" />
        </div>

        <div
          v-if="title || $slots.header"
          class="flex items-start justify-between gap-3 px-5 pt-2 pb-3"
        >
          <slot name="header">
            <div class="min-w-0">
              <h2 class="truncate text-lg font-bold tracking-tight text-white">{{ title }}</h2>
              <p v-if="subtitle" class="mt-0.5 text-xs text-white/55">{{ subtitle }}</p>
            </div>
          </slot>
          <button
            type="button"
            class="flex h-12 w-12 shrink-0 cursor-pointer items-center justify-center rounded-full border border-white/10 bg-white/5 text-white/75 transition hover:bg-white/10 hover:text-white"
            aria-label="Đóng bảng trượt"
            @click="requestClose"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <div class="overflow-y-auto overscroll-contain px-5 pt-1" style="max-height: 74dvh">
          <slot />
        </div>
      </div>
    </div>
  </Teleport>
</template>
