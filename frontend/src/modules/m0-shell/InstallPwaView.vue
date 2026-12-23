<script setup lang="ts">
import {
  ArrowLeft,
  Bell,
  CheckCircle2,
  Download,
  MonitorSmartphone,
  PlusSquare,
  Share,
  ShieldCheck,
  Smartphone,
  SunMedium,
  Vibrate,
  Wifi,
  WifiOff,
} from 'lucide-vue-next'
import { computed, ref, type Component } from 'vue'
import { useRouter } from 'vue-router'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import { getPushCapability } from '@/platform/push'
import {
  SW_STATUS,
  canInstallAndroid,
  getStandaloneState,
  isIosSafari,
  isServiceWorkerSupported,
  promptInstallAndroid,
  registerServiceWorker,
  swError,
  swStatus,
} from '@/platform/pwa'
import { isVibrationSupported } from '@/platform/vibration'
import { WAKE_LOCK_IOS_FALLBACK_MESSAGE, isWakeLockSupported } from '@/platform/wakeLock'
import { TOAST_KINDS, useAppStore } from '@/stores/app'

interface DiagnosticItem {
  key: string
  label: string
  supported: boolean
  statusText: string
  detail: string
  icon: Component
}

const router = useRouter()
const appStore = useAppStore()

function goBack(): void {
  if (typeof window !== 'undefined' && window.history.length > 1) {
    router.back()
    return
  }
  void router.push('/')
}
const standalone = getStandaloneState()
const iosSafari = isIosSafari()
const installing = ref(false)
const retryingSw = ref(false)

const pushCapability = computed(() => getPushCapability())
const wakeLockSupported = isWakeLockSupported()
const vibrationSupported = isVibrationSupported()
const swSupported = isServiceWorkerSupported()

const swStatusLabel = computed<string>(() => {
  switch (swStatus.value) {
    case SW_STATUS.Registered:
      return 'Đã đăng ký'
    case SW_STATUS.Registering:
      return 'Đang đăng ký'
    case SW_STATUS.Unsupported:
      return 'Không hỗ trợ'
    case SW_STATUS.Error:
      return 'Lỗi đăng ký'
    default:
      return swSupported ? 'Sẵn sàng' : 'Không hỗ trợ'
  }
})

const diagnostics = computed<DiagnosticItem[]>(() => [
  {
    key: 'online',
    label: 'Kết nối mạng',
    supported: appStore.isOnline,
    statusText: appStore.isOnline ? 'Trực tuyến' : 'Ngoại tuyến',
    detail: appStore.isOnline
      ? 'Thiết bị đang kết nối mạng bình thường.'
      : 'Ứng dụng vẫn mở được từ bộ nhớ đệm (App Shell).',
    icon: appStore.isOnline ? Wifi : WifiOff,
  },
  {
    key: 'sw',
    label: 'Service Worker',
    supported: swSupported && swStatus.value !== SW_STATUS.Error,
    statusText: swStatusLabel.value,
    detail:
      swError.value ??
      (swStatus.value === SW_STATUS.Registered
        ? 'Bộ nhớ đệm App Shell đã hoạt động.'
        : swSupported
          ? 'Hoạt động đầy đủ trên HTTPS hoặc localhost (bản build production).'
          : 'Trình duyệt hiện tại không hỗ trợ Service Worker.'),
    icon: ShieldCheck,
  },
  {
    key: 'wake-lock',
    label: 'Giữ sáng màn hình (Wake Lock)',
    supported: wakeLockSupported,
    statusText: wakeLockSupported ? 'Hỗ trợ' : 'Cần thao tác tay',
    detail: wakeLockSupported
      ? 'Tự động giữ sáng màn hình khi đang ở màn tập luyện.'
      : WAKE_LOCK_IOS_FALLBACK_MESSAGE,
    icon: SunMedium,
  },
  {
    key: 'vibration',
    label: 'Rung phản hồi (Vibration)',
    supported: vibrationSupported,
    statusText: vibrationSupported ? 'Hỗ trợ' : 'Không hỗ trợ',
    detail: vibrationSupported
      ? 'Hỗ trợ rung khi hết giờ nghỉ giữa hiệp.'
      : 'Một số trình duyệt (như iOS Safari) không hỗ trợ rung, app sẽ dùng âm báo thay thế.',
    icon: Vibrate,
  },
  {
    key: 'push',
    label: 'Thông báo đẩy (Web Push)',
    supported: pushCapability.value.supported,
    statusText: pushCapability.value.supported ? 'Sẵn sàng' : 'Hạn chế',
    detail: pushCapability.value.guidanceVi,
    icon: Bell,
  },
  {
    key: 'standalone',
    label: 'Chế độ ứng dụng (Standalone)',
    supported: standalone.value,
    statusText: standalone.value ? 'Đã cài đặt' : 'Đang mở trình duyệt',
    detail: standalone.value
      ? 'Smart Fitness đang chạy như ứng dụng độc lập trên màn hình chính.'
      : 'Cài đặt ứng dụng để mở nhanh toàn màn hình và nhận thông báo ổn định hơn.',
    icon: MonitorSmartphone,
  },
])

async function onInstallAndroid(): Promise<void> {
  installing.value = true
  try {
    const outcome = await promptInstallAndroid()
    if (outcome === 'accepted') {
      appStore.pushToast({
        kind: TOAST_KINDS.Success,
        title: 'Đã cài đặt ứng dụng',
        message: 'Smart Fitness đang được thêm vào màn hình chính.',
      })
    } else if (outcome === 'dismissed') {
      appStore.pushToast({
        kind: TOAST_KINDS.Info,
        message: 'Bạn có thể cài đặt Smart Fitness bất kỳ lúc nào tại trang này.',
      })
    } else {
      appStore.pushToast({
        kind: TOAST_KINDS.Warning,
        message: 'Trình duyệt chưa sẵn sàng hộp thoại cài đặt nhanh.',
      })
    }
  } finally {
    installing.value = false
  }
}

async function onRetrySw(): Promise<void> {
  retryingSw.value = true
  try {
    const reg = await registerServiceWorker()
    if (reg) {
      appStore.pushToast({
        kind: TOAST_KINDS.Success,
        message: 'Đã đăng ký Service Worker thành công.',
      })
    }
  } finally {
    retryingSw.value = false
  }
}
</script>

<template>
  <div class="min-h-dvh bg-slate-50 text-slate-900">
    <header class="border-b border-slate-200 bg-white pt-[env(safe-area-inset-top)]">
      <div class="mx-auto flex h-16 max-w-4xl items-center justify-between gap-3 px-4 sm:px-6">
        <div class="flex min-w-0 items-center gap-3">
          <button
            type="button"
            class="flex min-h-12 min-w-12 cursor-pointer items-center justify-center rounded-xl border border-slate-200 text-slate-700 transition-colors hover:bg-slate-100"
            aria-label="Quay lại màn hình trước"
            @click="goBack"
          >
            <ArrowLeft class="h-5 w-5" aria-hidden="true" />
          </button>
          <div class="min-w-0">
            <h1 class="truncate text-lg font-bold text-slate-900">Cài đặt Smart Fitness (PWA)</h1>
            <p class="truncate text-xs text-slate-500">
              Trải nghiệm mượt mà như ứng dụng di động
            </p>
          </div>
        </div>

        <UiBadge :variant="standalone ? 'success' : 'secondary'">
          {{ standalone ? 'Đã cài đặt' : 'Trình duyệt' }}
        </UiBadge>
      </div>
    </header>

    <main class="mx-auto max-w-4xl space-y-6 px-4 py-6 sm:px-6 sm:py-8">
      <!-- Already Installed Banner -->
      <UiAlert v-if="standalone" variant="success" title="Ứng dụng đã được cài đặt">
        Bạn đang mở Smart Fitness ở chế độ ứng dụng độc lập (Standalone). Không cần cài thêm.
      </UiAlert>

      <!-- Android / Chromium 1-Tap Install -->
      <UiCard>
        <template #header>
          <div class="flex items-center justify-between gap-3">
            <div class="flex items-center gap-3">
              <div
                class="flex h-10 w-10 items-center justify-center rounded-xl bg-emerald-100 text-emerald-700"
              >
                <Smartphone class="h-5 w-5" aria-hidden="true" />
              </div>
              <div>
                <h2 class="text-base font-bold text-slate-900">Android / Chrome / Edge</h2>
                <p class="text-xs text-slate-500">Cài đặt nhanh 1 chạm vào màn hình chính</p>
              </div>
            </div>
            <UiBadge :variant="canInstallAndroid ? 'success' : 'secondary'">
              {{ canInstallAndroid ? 'Sẵn sàng' : 'Chờ trình duyệt' }}
            </UiBadge>
          </div>
        </template>

        <div class="space-y-4">
          <p class="text-sm leading-relaxed text-slate-600">
            Trên thiết bị Android hoặc trình duyệt Chrome/Edge qua kết nối HTTPS, bạn có thể nhấn
            nút bên dưới để thêm Smart Fitness trực tiếp lên màn hình chính.
          </p>

          <UiButton
            v-if="canInstallAndroid"
            size="mobile"
            class="w-full sm:w-auto"
            :disabled="installing"
            @click="onInstallAndroid"
          >
            <Download class="h-5 w-5" aria-hidden="true" />
            <span>{{ installing ? 'Đang mở hộp thoại...' : 'Cài đặt ứng dụng ngay' }}</span>
          </UiButton>

          <UiAlert v-else variant="info" title="Chưa có lời nhắc cài đặt tự động">
            <span v-if="standalone">
              Ứng dụng đã được cài trên thiết bị này.
            </span>
            <span v-else>
              Trình duyệt chưa phát sự kiện cài đặt (thường do đang mở bằng Safari iOS, HTTP không
              bảo mật, hoặc ứng dụng đã cài). Bạn vẫn có thể chọn menu trình duyệt →
              <strong>Thêm vào màn hình chính / Cài đặt ứng dụng</strong>.
            </span>
          </UiAlert>
        </div>
      </UiCard>

      <!-- iOS Safari Step-by-Step Guide -->
      <UiCard>
        <template #header>
          <div class="flex items-center justify-between gap-3">
            <div class="flex items-center gap-3">
              <div
                class="flex h-10 w-10 items-center justify-center rounded-xl bg-sky-100 text-sky-700"
              >
                <Share class="h-5 w-5" aria-hidden="true" />
              </div>
              <div>
                <h2 class="text-base font-bold text-slate-900">iPhone / iPad (Safari)</h2>
                <p class="text-xs text-slate-500">Hướng dẫn cài đặt thủ công 4 bước</p>
              </div>
            </div>
            <UiBadge v-if="iosSafari" variant="default">Thiết bị iOS hiện tại</UiBadge>
          </div>
        </template>

        <ol class="space-y-3 text-sm text-slate-700">
          <li class="flex items-start gap-3 rounded-xl bg-slate-50 p-3.5">
            <span
              class="flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-slate-900 text-xs font-bold text-white"
            >
              1
            </span>
            <p class="pt-0.5 leading-relaxed">
              Mở Smart Fitness bằng trình duyệt <strong>Safari</strong> trên iPhone hoặc iPad.
            </p>
          </li>
          <li class="flex items-start gap-3 rounded-xl bg-slate-50 p-3.5">
            <span
              class="flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-slate-900 text-xs font-bold text-white"
            >
              2
            </span>
            <p class="flex flex-wrap items-center gap-1.5 pt-0.5 leading-relaxed">
              Nhấn nút <strong>Chia sẻ</strong>
              <Share class="inline h-4 w-4 text-sky-600" aria-hidden="true" />
              ở thanh công cụ phía dưới màn hình.
            </p>
          </li>
          <li class="flex items-start gap-3 rounded-xl bg-slate-50 p-3.5">
            <span
              class="flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-slate-900 text-xs font-bold text-white"
            >
              3
            </span>
            <p class="flex flex-wrap items-center gap-1.5 pt-0.5 leading-relaxed">
              Cuộn xuống và chọn <strong>Thêm vào màn hình chính</strong>
              <PlusSquare class="inline h-4 w-4 text-slate-700" aria-hidden="true" />.
            </p>
          </li>
          <li class="flex items-start gap-3 rounded-xl bg-slate-50 p-3.5">
            <span
              class="flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-emerald-600 text-xs font-bold text-white"
            >
              4
            </span>
            <p class="flex flex-wrap items-center gap-1.5 pt-0.5 leading-relaxed">
              Nhấn <strong>Thêm</strong> ở góc trên bên phải để hoàn tất
              <CheckCircle2 class="inline h-4 w-4 text-emerald-600" aria-hidden="true" />.
            </p>
          </li>
        </ol>
      </UiCard>

      <!-- Capability Diagnostics -->
      <UiCard>
        <template #header>
          <div class="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
            <div>
              <h2 class="text-base font-bold text-slate-900">Chẩn đoán khả năng thiết bị</h2>
              <p class="text-xs text-slate-500">
                Kiểm tra trực tiếp các Web API được bọc trong lớp <code>src/platform/</code>
              </p>
            </div>
            <UiButton
              v-if="swSupported && swStatus === SW_STATUS.Error"
              variant="outline"
              size="sm"
              :disabled="retryingSw"
              @click="onRetrySw"
            >
              {{ retryingSw ? 'Đang thử lại...' : 'Đăng ký lại SW' }}
            </UiButton>
          </div>
        </template>

        <div class="grid gap-3 sm:grid-cols-2">
          <div
            v-for="item in diagnostics"
            :key="item.key"
            class="flex items-start gap-3 rounded-xl border border-slate-200 bg-slate-50/70 p-3.5"
          >
            <div
              class="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-white text-slate-700 shadow-xs"
            >
              <component :is="item.icon" class="h-4.5 w-4.5" aria-hidden="true" />
            </div>
            <div class="min-w-0 flex-1 space-y-1">
              <div class="flex flex-wrap items-center justify-between gap-2">
                <p class="text-sm font-semibold text-slate-900">{{ item.label }}</p>
                <UiBadge :variant="item.supported ? 'success' : 'warning'">
                  {{ item.statusText }}
                </UiBadge>
              </div>
              <p class="text-xs leading-relaxed text-slate-600">{{ item.detail }}</p>
            </div>
          </div>
        </div>
      </UiCard>
    </main>
  </div>
</template>
