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

const deferredPrompt = ref<BeforeInstallPromptEvent | null>(null)
const standaloneState = ref<boolean>(false)
const swStatusState = ref<SwStatus>(SW_STATUS.Idle)
const swErrorState = ref<string | null>(null)
let listenersInitialized = false

export const canInstallAndroid = computed<boolean>(
  () => deferredPrompt.value !== null && !standaloneState.value,
)
export const swStatus = readonly(swStatusState)
export const swError = readonly(swErrorState)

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
 * Phát hiện trình duyệt Safari trên iOS/iPadOS (không hỗ trợ beforeinstallprompt).
 */
export function isIosSafari(): boolean {
  if (typeof window === 'undefined') {
    return false
  }
  const ua = window.navigator.userAgent
  const isIosDevice =
    /iPad|iPhone|iPod/i.test(ua) ||
    (window.navigator.platform === 'MacIntel' && window.navigator.maxTouchPoints > 1)
  const isWebKit = /WebKit/i.test(ua)
  const isOtherIosBrowser = /CriOS|FxiOS|OPiOS|EdgiOS/i.test(ua)
  return isIosDevice && isWebKit && !isOtherIosBrowser
}

export function isServiceWorkerSupported(): boolean {
  return typeof navigator !== 'undefined' && 'serviceWorker' in navigator
}

/**
 * Khởi tạo lắng nghe sự kiện cài đặt PWA trên Android/Chromium và trạng thái standalone.
 */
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
  })

  const mediaQuery = window.matchMedia?.('(display-mode: standalone)')
  mediaQuery?.addEventListener('change', () => {
    standaloneState.value = isStandalone()
  })
}

/**
 * Kích hoạt hộp thoại cài đặt PWA 1 chạm trên Android/Chromium.
 */
export async function promptInstallAndroid(): Promise<'accepted' | 'dismissed' | 'unavailable'> {
  const promptEvent = deferredPrompt.value
  if (!promptEvent) {
    return 'unavailable'
  }
  await promptEvent.prompt()
  const choice = await promptEvent.userChoice
  if (choice.outcome === 'accepted') {
    deferredPrompt.value = null
  }
  return choice.outcome
}

/**
 * Đăng ký Service Worker tại /sw.js (chỉ nên gọi ở production hoặc khi phục vụ qua HTTPS/localhost).
 */
export async function registerServiceWorker(): Promise<ServiceWorkerRegistration | null> {
  if (!isServiceWorkerSupported()) {
    swStatusState.value = SW_STATUS.Unsupported
    return null
  }

  swStatusState.value = SW_STATUS.Registering
  swErrorState.value = null

  try {
    const registration = await navigator.serviceWorker.register('/sw.js', { scope: '/' })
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
