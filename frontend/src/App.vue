<script setup lang="ts">
import { AlertCircle, AlertTriangle, CheckCircle2, Info, WifiOff, X } from 'lucide-vue-next'
import { onBeforeUnmount, watch } from 'vue'
import { RouterView } from 'vue-router'
import { TOAST_KINDS, useAppStore, type ToastKind } from '@/stores/app'
import { useAuthStore } from '@/stores/auth'
import { useNotificationStore } from '@/stores/notifications'

const appStore = useAppStore()
const authStore = useAuthStore()
const notificationStore = useNotificationStore()

watch(
  () => [authStore.isAuthenticated, authStore.user?.id] as const,
  () => {
    notificationStore.syncWithAuth()
  },
  { immediate: true },
)

onBeforeUnmount(() => {
  void notificationStore.stopHub()
})

function toastClasses(kind: ToastKind): string {
  switch (kind) {
    case TOAST_KINDS.Success:
      return 'border-emerald-200 bg-emerald-50 text-emerald-950'
    case TOAST_KINDS.Warning:
      return 'border-amber-200 bg-amber-50 text-amber-950'
    case TOAST_KINDS.Error:
      return 'border-red-200 bg-red-50 text-red-950'
    default:
      return 'border-slate-200 bg-white text-slate-900'
  }
}

function toastIcon(kind: ToastKind) {
  switch (kind) {
    case TOAST_KINDS.Success:
      return CheckCircle2
    case TOAST_KINDS.Warning:
      return AlertTriangle
    case TOAST_KINDS.Error:
      return AlertCircle
    default:
      return Info
  }
}
</script>

<template>
  <div class="min-h-dvh bg-slate-50 text-slate-900">
    <!-- Global Offline Banner -->
    <div
      v-if="appStore.isOffline"
      role="status"
      class="sticky top-0 z-50 flex items-center justify-center gap-2 border-b border-amber-300 bg-amber-100 px-4 py-2 text-center text-xs font-medium text-amber-950 sm:text-sm"
    >
      <WifiOff class="h-4 w-4 shrink-0" aria-hidden="true" />
      <span>
        Bạn đang ngoại tuyến. Một số chức năng yêu cầu kết nối mạng sẽ tạm thời không khả dụng.
      </span>
    </div>

    <RouterView />

    <!-- Global Toast Queue -->
    <div
      aria-live="polite"
      aria-atomic="false"
      class="pointer-events-none fixed inset-x-0 bottom-20 z-50 mx-auto flex w-full max-w-md flex-col gap-2 px-4 sm:inset-x-auto sm:right-4 sm:bottom-4 sm:mx-0"
    >
      <div
        v-for="toast in appStore.toasts"
        :key="toast.id"
        :class="[
          'pointer-events-auto flex items-start gap-3 rounded-xl border p-3.5 shadow-lg',
          toastClasses(toast.kind),
        ]"
        :role="toast.kind === TOAST_KINDS.Error ? 'alert' : 'status'"
      >
        <component :is="toastIcon(toast.kind)" class="mt-0.5 h-5 w-5 shrink-0" aria-hidden="true" />
        <div class="min-w-0 flex-1 text-sm">
          <p v-if="toast.title" class="font-semibold leading-snug">{{ toast.title }}</p>
          <p class="leading-relaxed">{{ toast.message }}</p>
        </div>
        <button
          type="button"
          class="flex h-8 w-8 shrink-0 items-center justify-center rounded-lg opacity-70 transition-opacity hover:opacity-100"
          aria-label="Đóng thông báo"
          @click="appStore.dismissToast(toast.id)"
        >
          <X class="h-4 w-4" aria-hidden="true" />
        </button>
      </div>
    </div>
  </div>
</template>
