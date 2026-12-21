import { defineStore } from 'pinia'
import { computed, ref } from 'vue'

export const TOAST_KINDS = {
  Info: 'info',
  Success: 'success',
  Warning: 'warning',
  Error: 'error',
} as const

export type ToastKind = (typeof TOAST_KINDS)[keyof typeof TOAST_KINDS]

export interface AppToast {
  id: string
  kind: ToastKind
  title?: string
  message: string
  durationMs: number
}

export interface PushToastInput {
  kind?: ToastKind
  title?: string
  message: string
  durationMs?: number
}

let toastSequence = 0
const toastTimers = new Map<string, ReturnType<typeof setTimeout>>()

export const useAppStore = defineStore('app', () => {
  const isOnline = ref<boolean>(typeof navigator !== 'undefined' ? navigator.onLine : true)
  const toasts = ref<AppToast[]>([])
  let listenersBound = false

  const isOffline = computed<boolean>(() => !isOnline.value)

  function dismissToast(id: string): void {
    const timer = toastTimers.get(id)
    if (timer) {
      clearTimeout(timer)
      toastTimers.delete(id)
    }
    toasts.value = toasts.value.filter((item) => item.id !== id)
  }

  function pushToast(input: PushToastInput): string {
    toastSequence += 1
    const id = `toast-${Date.now()}-${toastSequence}`
    const durationMs = input.durationMs ?? 4500

    const toast: AppToast = {
      id,
      kind: input.kind ?? TOAST_KINDS.Info,
      title: input.title,
      message: input.message,
      durationMs,
    }

    toasts.value = [...toasts.value.slice(-3), toast]

    if (durationMs > 0 && typeof window !== 'undefined') {
      const timer = setTimeout(() => dismissToast(id), durationMs)
      toastTimers.set(id, timer)
    }

    return id
  }

  function handleOnline(): void {
    isOnline.value = true
    pushToast({
      kind: TOAST_KINDS.Success,
      title: 'Đã khôi phục kết nối',
      message: 'Ứng dụng đã trực tuyến trở lại.',
      durationMs: 3000,
    })
  }

  function handleOffline(): void {
    isOnline.value = false
    pushToast({
      kind: TOAST_KINDS.Warning,
      title: 'Mất kết nối mạng',
      message: 'Đang chuyển sang chế độ ngoại tuyến. Dữ liệu giao dịch cần mạng để thực hiện.',
      durationMs: 5000,
    })
  }

  function initNetworkListeners(): void {
    if (typeof window === 'undefined' || listenersBound) {
      return
    }
    listenersBound = true
    isOnline.value = navigator.onLine
    window.addEventListener('online', handleOnline)
    window.addEventListener('offline', handleOffline)
  }

  return {
    isOnline,
    isOffline,
    toasts,
    pushToast,
    dismissToast,
    initNetworkListeners,
  }
})
