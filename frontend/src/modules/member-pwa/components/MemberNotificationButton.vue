<script setup lang="ts">
import { Bell } from 'lucide-vue-next'
import { computed, onMounted } from 'vue'
import { RouterLink } from 'vue-router'
import { useAppStore } from '@/stores/app'
import { useNotificationStore } from '@/stores/notifications'

withDefaults(
  defineProps<{
    size?: 'md' | 'sm'
  }>(),
  {
    size: 'md',
  },
)

const appStore = useAppStore()
const notificationStore = useNotificationStore()

const unreadCount = computed(() => notificationStore.unreadCount)
const badgeLabel = computed(() => {
  if (unreadCount.value <= 0) return ''
  return unreadCount.value > 99 ? '99+' : String(unreadCount.value)
})

onMounted(() => {
  notificationStore.syncWithAuth()
})
</script>

<template>
  <RouterLink
    to="/member/notifications"
    :class="[
      'relative flex shrink-0 items-center justify-center rounded-full border transition',
      size === 'sm' ? 'h-10.5 w-10.5' : 'h-12 w-12',
      appStore.isMemberLight
        ? 'border-slate-200 bg-white text-slate-800 shadow-xs hover:border-lime-500/60 hover:bg-slate-50'
        : 'border-white/12 bg-[#161b22] text-white hover:border-[#c8f135]/50 hover:bg-[#1d242e]',
    ]"
    :aria-label="
      unreadCount > 0 ? `Thông báo, có ${unreadCount} chưa đọc` : 'Thông báo'
    "
    title="Thông báo"
  >
    <Bell class="h-5 w-5" aria-hidden="true" />
    <span
      v-if="badgeLabel"
      data-sf-keep-white
      class="absolute -top-0.5 -right-0.5 flex h-5 min-w-5 items-center justify-center rounded-full bg-[#ee4d2d] px-1 text-[10px] font-bold leading-none text-white ring-2"
      :class="appStore.isMemberLight ? 'ring-white' : 'ring-[#0b0e11]'"
    >
      {{ badgeLabel }}
    </span>
  </RouterLink>
</template>
