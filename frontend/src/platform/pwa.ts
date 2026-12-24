import { computed, readonly, ref } from 'vue'

export interface BeforeInstallPromptEvent extends Event {
  readonly platforms: string[]
  readonly userChoice: Promise<{
    outcome: 'accepted' | 'dismissed'
    platform: string
  }>
  prompt: () => Promise<void>
}

export const SW_STATUS = {
  Idle: 'idle',
  Unsupported: 'unsupported',
  Registering: 'registering',
  Registered: 'registered',
  Error: 'error',
} as const

export type SwStatus = (typeof SW_STATUS)[keyof typeof SW_STATUS]

export type ContextualInstallReason = 'first-workout' | 'reminder-enabled' | 'manual'

const INSTALL_DISMISSED_KEY = 'sf_pwa_install_dismissed_v1'
const FIRST_WORKOUT_PROMPTED_KEY = 'sf_pwa_first_workout_prompted_v1'

const deferredPrompt = ref<BeforeInstallPromptEvent | null>(null)
const standaloneState = ref<boolean>(false)
const swStatusState = ref<SwStatus>(SW_STATUS.Idle)
const swErrorState = ref<string | null>(null)

const installSheetOpenState = ref<boolean>(false)
const installReasonState = ref<ContextualInstallReason>('manual')

let listenersInitialized = false

export const canInstallAndroid = computed<boolean>(
  () => deferredPrompt.value !== null && !standaloneState.value,
)
export const swStatus = readonly(swStatusState)
export const swError = readonly(swErrorState)
export const installSheetOpen = readonly(installSheetOpenState)
export const installSheetReason = readonly(installReasonState)

/**
 * Kiểm tra ứng dụng đang chạy ở chế độ cài đặt độc lập (Standalone / Home Screen).
 */
export function isStandalone(): boolean {
  if (typeof window === 'undefined') {
    return false
  }
  const nav = window.navigator as Navigator & { standalone?: boolean }
  const displayModeStandalone = window.matchMedia?.('(display-mode: standalone)').matches ?? false
  return Boolean(displayModeStandalone || nav.standalone === true)
}

/**
 * Phát hiện trình duyệt trên iPhone/iPad (hướng dẫn Chia sẻ > Thêm vào Màn hình chính).
 */
export function isIosDevice(): boolean {
  if (typeof window === 'undefined') {
    return false
  }
  const ua = window.navigator.userAgent
  return (
    /iPad|iPhone|iPod/i.test(ua) ||
    (window.navigator.platform === 'MacIntel' && window.navigator.maxTouchPoints > 1)
  )
}

export function isIosSafari(): boolean {
  if (typeof window === 'undefined') {
    return false
  }
  const ua = window.navigator.userAgent
  const isWebKit = /WebKit/i.test(ua)
  const isOtherIosBrowser = /CriOS|FxiOS|OPiOS|EdgiOS/i.test(ua)
  return isIosDevice() && isWebKit && !isOtherIosBrowser
}

export function isServiceWorkerSupported(): boolean {
  return typeof navigator !== 'undefined' && 'serviceWorker' in navigator
}

export function initPwaListeners(): void {
  if (typeof window === 'undefined' || listenersInitialized) {
    return
  }
  listenersInitialized = true
  standaloneState.value = isStandalone()

  window.addEventListener('beforeinstallprompt', (event: Event) => {
    event.preventDefault()
    deferredPrompt.value = event as BeforeInstallPromptEvent
  })

  window.addEventListener('appinstalled', () => {
    deferredPrompt.value = null
    standaloneState.value = true
    installSheetOpenState.value = false
  })

  const mediaQuery = window.matchMedia?.('(display-mode: standalone)')
  mediaQuery?.addEventListener('change', () => {
    standaloneState.value = isStandalone()
  })
}

export async function promptInstallAndroid(): Promise<'accepted' | 'dismissed' | 'unavailable'> {
  const promptEvent = deferredPrompt.value
  if (!promptEvent) {
    return 'unavailable'
  }
  await promptEvent.prompt()
  const choice = await promptEvent.userChoice
  if (choice.outcome === 'accepted') {
    deferredPrompt.value = null
    installSheetOpenState.value = false
  }
  return choice.outcome
}

/**
 * CHỈ mời cài đặt PWA đúng ngữ cảnh:
 * 1) Ngay sau khi hoàn thành buổi tập đầu tiên ('first-workout')
 * 2) Khi người dùng bấm bật nhắc nhở ('reminder-enabled')
 * 3) Hoặc khi người dùng chủ động mở từ Cài đặt ('manual')
 */
export function requestContextualInstallPrompt(reason: ContextualInstallReason): boolean {
  standaloneState.value = isStandalone()
  if (standaloneState.value) {
    return false
  }

  if (reason !== 'manual' && typeof localStorage !== 'undefined') {
    if (localStorage.getItem(INSTALL_DISMISSED_KEY) === '1') {
      return false
    }
    if (reason === 'first-workout') {
      if (localStorage.getItem(FIRST_WORKOUT_PROMPTED_KEY) === '1') {
        return false
      }
      localStorage.setItem(FIRST_WORKOUT_PROMPTED_KEY, '1')
    }
  }

  installReasonState.value = reason
  installSheetOpenState.value = true
  return true
}

export function closeContextualInstallPrompt(markDismissed = false): void {
  installSheetOpenState.value = false
  if (markDismissed && typeof localStorage !== 'undefined') {
    localStorage.setItem(INSTALL_DISMISSED_KEY, '1')
  }
}

export async function registerServiceWorker(): Promise<ServiceWorkerRegistration | null> {
  if (!isServiceWorkerSupported()) {
    swStatusState.value = SW_STATUS.Unsupported
    return null
  }

  swStatusState.value = SW_STATUS.Registering
  swErrorState.value = null

  try {
    // Bản Production dùng /sw.js (đã importScripts /sw-push.js); bản Dev đăng ký thẳng /sw-push.js để Web Push hoạt động cả ở localhost:5173.
    const scriptUrl = import.meta.env.PROD ? '/sw.js' : '/sw-push.js'
    const registration = await navigator.serviceWorker.register(scriptUrl, { scope: '/' })
    swStatusState.value = SW_STATUS.Registered
    return registration
  } catch (error) {
    swStatusState.value = SW_STATUS.Error
    swErrorState.value =
      error instanceof Error ? error.message : 'Không thể đăng ký Service Worker.'
    return null
  }
}

export function getStandaloneState() {
  return readonly(standaloneState)
}
