<script setup lang="ts">
import { HubConnectionState, type HubConnection } from '@microsoft/signalr'
import { Bell, BellOff, CheckCheck, Loader2, RefreshCw, Smartphone } from 'lucide-vue-next'
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import { formatDateTimeVi } from '@/platform/format'
import {
  getPushCapability,
  requestNotificationPermission,
  type PushCapability,
} from '@/platform/push'
import { isIosSafari } from '@/platform/pwa'
import { ApiError } from '@/services/api'
import {
  arrayBufferToBase64,
  createNotificationsHubConnection,
  getUnreadNotificationCountApi,
  getVapidPublicKeyApi,
  listNotificationsApi,
  markAllNotificationsReadApi,
  markNotificationReadApi,
  removePushSubscriptionApi,
  savePushSubscriptionApi,
  urlBase64ToUint8Array,
  type NotificationDto,
  type NotificationRealtimePayload,
  type NotificationUnreadCountDto,
} from '@/services/notificationApi'
import { useAuthStore } from '@/stores/auth'

const router = useRouter()
const authStore = useAuthStore()

const rootRef = ref<HTMLElement | null>(null)
const isOpen = ref(false)
const isLoading = ref(false)
const isMarkingAll = ref(false)
const isUpdatingPush = ref(false)
const notifications = ref<NotificationDto[]>([])
const unreadCount = ref(0)
const errorMessage = ref('')
const pushMessage = ref('')
const pushSubscribed = ref(false)
const pushCapability = ref<PushCapability>(getPushCapability())
const realtimeConnected = ref(false)

let hubConnection: HubConnection | null = null
let disposed = false

const badgeLabel = computed<string>(() => {
  if (unreadCount.value <= 0) return ''
  return unreadCount.value > 99 ? '99+' : String(unreadCount.value)
})

const pushStatusNote = computed<string>(() => {
  if (pushMessage.value) return pushMessage.value
  if (!pushCapability.value.supported && !pushCapability.value.iosRequiresStandalone && isIosSafari()) {
    return 'Thiết bị đang dùng iOS Safari phiên bản thấp (yêu cầu iOS Safari 16.4+ và đã thêm vào màn hình chính để nhận thông báo đẩy).'
  }
  return pushCapability.value.guidanceVi
})

function badgeToneForType(type: string): string {
  switch (type) {
    case 'PtReminder':
      return 'bg-sky-100 text-sky-800'
    case 'SubscriptionExpiring':
      return 'bg-amber-100 text-amber-800'
    case 'Retention':
      return 'bg-rose-100 text-rose-800'
    case 'BookingUpdate':
      return 'bg-emerald-100 text-emerald-800'
    default:
      return 'bg-slate-100 text-slate-700'
  }
}

function isSafeInternalLink(deepLink: string | null): deepLink is string {
  return Boolean(deepLink && deepLink.startsWith('/') && !deepLink.startsWith('//'))
}

function extractErrorMessage(error: unknown, fallback: string): string {
  if (error instanceof ApiError) {
    return error.message
  }
  if (error instanceof Error && error.message) {
    return error.message
  }
  return fallback
}

async function loadUnreadCount(): Promise<void> {
  if (!authStore.isAuthenticated) {
    unreadCount.value = 0
    return
  }
  try {
    const res = await getUnreadNotificationCountApi()
    unreadCount.value = res.unreadCount
  } catch {
    // Giữ nguyên số lượng hiện tại nếu mạng chập chờn.
  }
}

async function loadNotifications(): Promise<void> {
  if (!authStore.isAuthenticated) {
    notifications.value = []
    unreadCount.value = 0
    return
  }

  isLoading.value = true
  errorMessage.value = ''
  try {
    const res = await listNotificationsApi({ limit: 30 })
    notifications.value = res.items
    unreadCount.value = res.unreadCount
  } catch (error) {
    errorMessage.value = extractErrorMessage(error, 'Không thể tải danh sách thông báo.')
  } finally {
    isLoading.value = false
  }
}

async function refreshPushState(): Promise<void> {
  pushCapability.value = getPushCapability()
  if (!pushCapability.value.supported) {
    pushSubscribed.value = false
    return
  }
  try {
    const registration = await navigator.serviceWorker.getRegistration('/')
    if (!registration) {
      pushSubscribed.value = false
      return
    }
    const existing = await registration.pushManager.getSubscription()
    pushSubscribed.value = existing !== null
  } catch {
    pushSubscribed.value = false
  }
}

async function togglePushSubscription(): Promise<void> {
  if (isUpdatingPush.value) return
  pushMessage.value = ''
  pushCapability.value = getPushCapability()

  if (pushCapability.value.iosRequiresStandalone || !pushCapability.value.supported) {
    pushMessage.value = pushCapability.value.guidanceVi
    return
  }

  isUpdatingPush.value = true
  try {
    const registration =
      (await navigator.serviceWorker.getRegistration('/')) ??
      (await navigator.serviceWorker.ready)

    if (pushSubscribed.value) {
      const existing = await registration.pushManager.getSubscription()
      if (existing) {
        const endpoint = existing.endpoint
        await existing.unsubscribe()
        await removePushSubscriptionApi(endpoint)
      }
      pushSubscribed.value = false
      pushMessage.value = 'Đã tắt thông báo đẩy trên thiết bị này.'
      return
    }

    const permission = await requestNotificationPermission()
    pushCapability.value = getPushCapability()
    if (permission !== 'granted') {
      pushMessage.value =
        permission === 'denied'
          ? 'Quyền thông báo đang bị chặn. Vui lòng bật lại trong cài đặt trình duyệt.'
          : 'Bạn chưa cấp quyền nhận thông báo đẩy.'
      return
    }

    const vapid = await getVapidPublicKeyApi()
    if (!vapid.configured || !vapid.publicKey) {
      pushMessage.value =
        'Máy chủ chưa cấu hình khóa thông báo đẩy (VAPID). Thông báo trong ứng dụng vẫn hoạt động bình thường.'
      return
    }

    const applicationServerKey = urlBase64ToUint8Array(vapid.publicKey)
    const subscription = await registration.pushManager.subscribe({
      userVisibleOnly: true,
      applicationServerKey,
    })

    const p256dh = arrayBufferToBase64(subscription.getKey('p256dh'))
    const auth = arrayBufferToBase64(subscription.getKey('auth'))

    await savePushSubscriptionApi({
      endpoint: subscription.endpoint,
      p256dh,
      auth,
      userAgent: typeof navigator !== 'undefined' ? navigator.userAgent : null,
    })

    pushSubscribed.value = true
    pushMessage.value = 'Đã bật thông báo đẩy trên thiết bị này.'
  } catch (error) {
    pushMessage.value = extractErrorMessage(error, 'Không thể cập nhật cài đặt thông báo đẩy.')
  } finally {
    isUpdatingPush.value = false
  }
}

async function stopHub(): Promise<void> {
  realtimeConnected.value = false
  if (!hubConnection) return
  const current = hubConnection
  hubConnection = null
  try {
    await current.stop()
  } catch {
    // Bỏ qua lỗi đóng kết nối khi component unmount.
  }
}

async function startHub(): Promise<void> {
  if (disposed || !authStore.isAuthenticated) {
    return
  }
  if (hubConnection && hubConnection.state !== HubConnectionState.Disconnected) {
    return
  }

  await stopHub()

  const connection = createNotificationsHubConnection(() => authStore.accessToken ?? '')
  connection.on('ReceiveNotification', (payload: NotificationRealtimePayload) => {
    if (!payload?.notification) return
    const incoming = payload.notification
    const exists = notifications.value.some((n) => n.id === incoming.id)
    if (!exists) {
      notifications.value = [incoming, ...notifications.value].slice(0, 30)
    }
    if (typeof payload.unreadCount === 'number') {
      unreadCount.value = Math.max(0, payload.unreadCount)
    }
  })

  connection.on('UnreadCountChanged', (payload: NotificationUnreadCountDto) => {
    if (typeof payload?.unreadCount === 'number') {
      unreadCount.value = Math.max(0, payload.unreadCount)
    }
  })

  connection.onreconnected(() => {
    realtimeConnected.value = true
    void loadUnreadCount()
    if (isOpen.value) {
      void loadNotifications()
    }
  })

  connection.onreconnecting(() => {
    realtimeConnected.value = false
  })

  connection.onclose(() => {
    realtimeConnected.value = false
  })

  hubConnection = connection

  try {
    await connection.start()
    if (disposed || hubConnection !== connection) {
      await connection.stop()
      return
    }
    realtimeConnected.value = true
  } catch {
    realtimeConnected.value = false
    // Dự phòng REST im lặng nếu SignalR tạm thời chưa sẵn sàng.
  }
}

async function toggleOpen(): Promise<void> {
  isOpen.value = !isOpen.value
  if (isOpen.value) {
    await Promise.all([loadNotifications(), refreshPushState()])
  }
}

async function handleItemClick(item: NotificationDto): Promise<void> {
  if (!item.isRead) {
    try {
      const updated = await markNotificationReadApi(item.id)
      const index = notifications.value.findIndex((n) => n.id === item.id)
      if (index !== -1) {
        notifications.value[index] = updated
      }
      unreadCount.value = Math.max(0, unreadCount.value - 1)
    } catch (error) {
      errorMessage.value = extractErrorMessage(error, 'Không thể đánh dấu thông báo đã đọc.')
    }
  }

  if (isSafeInternalLink(item.deepLink)) {
    isOpen.value = false
    await router.push(item.deepLink)
  }
}

async function handleMarkAllRead(): Promise<void> {
  if (isMarkingAll.value || unreadCount.value === 0) return
  isMarkingAll.value = true
  errorMessage.value = ''
  try {
    await markAllNotificationsReadApi()
    const nowIso = new Date().toISOString()
    notifications.value = notifications.value.map((n) =>
      n.isRead ? n : { ...n, isRead: true, readAt: n.readAt ?? nowIso },
    )
    unreadCount.value = 0
  } catch (error) {
    errorMessage.value = extractErrorMessage(error, 'Không thể đánh dấu tất cả thông báo đã đọc.')
  } finally {
    isMarkingAll.value = false
  }
}

function handleOutsideClick(event: MouseEvent): void {
  if (!isOpen.value || !rootRef.value) return
  const target = event.target as Node | null
  if (target && !rootRef.value.contains(target)) {
    isOpen.value = false
  }
}

function handleKeydown(event: KeyboardEvent): void {
  if (event.key === 'Escape' && isOpen.value) {
    isOpen.value = false
  }
}

watch(
  () => authStore.user?.id ?? null,
  (newUserId) => {
    notifications.value = []
    unreadCount.value = 0
    errorMessage.value = ''
    pushMessage.value = ''
    if (newUserId && authStore.isAuthenticated) {
      void loadUnreadCount()
      void startHub()
    } else {
      isOpen.value = false
      void stopHub()
    }
  },
)

onMounted(() => {
  document.addEventListener('click', handleOutsideClick)
  document.addEventListener('keydown', handleKeydown)
  if (authStore.isAuthenticated) {
    void loadUnreadCount()
    void startHub()
  }
  void refreshPushState()
})

onBeforeUnmount(() => {
  disposed = true
  document.removeEventListener('click', handleOutsideClick)
  document.removeEventListener('keydown', handleKeydown)
  void stopHub()
})
</script>

<template>
  <div ref="rootRef" class="relative shrink-0">
    <button
      type="button"
      class="relative flex min-h-11 min-w-11 cursor-pointer items-center justify-center rounded-xl text-slate-700 transition-colors hover:bg-slate-100 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-emerald-600 md:min-h-10 md:min-w-10 md:rounded-lg md:border md:border-slate-200 md:bg-white"
      :aria-expanded="isOpen"
      aria-haspopup="dialog"
      :aria-label="
        unreadCount > 0
          ? `Thông báo, có ${unreadCount} chưa đọc`
          : 'Thông báo'
      "
      title="Thông báo"
      @click="toggleOpen"
    >
      <Bell class="h-5 w-5 md:h-4 md:w-4" aria-hidden="true" />
      <span
        v-if="badgeLabel"
        class="absolute -right-0.5 -top-0.5 flex h-5 min-w-5 items-center justify-center rounded-full bg-rose-600 px-1 text-[10px] font-bold leading-none text-white ring-2 ring-white"
      >
        {{ badgeLabel }}
      </span>
    </button>

    <div
      v-if="isOpen"
      role="dialog"
      aria-label="Hộp thư thông báo"
      class="fixed inset-x-3 top-[4.25rem] z-50 flex max-h-[calc(100svh-5.5rem)] flex-col overflow-hidden rounded-2xl border border-slate-200 bg-white shadow-xl sm:absolute sm:inset-x-auto sm:right-0 sm:top-full sm:mt-2 sm:w-96 sm:max-h-[32rem]"
    >
      <div class="flex items-center justify-between gap-2 border-b border-slate-200 px-4 py-3">
        <div class="min-w-0">
          <div class="flex items-center gap-2">
            <h2 class="text-sm font-bold text-slate-900">Thông báo</h2>
            <span
              class="inline-block h-2 w-2 rounded-full"
              :class="realtimeConnected ? 'bg-emerald-500' : 'bg-slate-300'"
              :title="realtimeConnected ? 'Đang kết nối thời gian thực' : 'Chế độ tải thủ công'"
            />
          </div>
          <p class="text-xs text-slate-500">
            {{ unreadCount > 0 ? `${unreadCount} chưa đọc` : 'Bạn đã đọc hết thông báo' }}
          </p>
        </div>

        <div class="flex items-center gap-1">
          <button
            type="button"
            class="flex h-8 w-8 cursor-pointer items-center justify-center rounded-lg text-slate-500 transition-colors hover:bg-slate-100 hover:text-slate-800"
            aria-label="Làm mới thông báo"
            :disabled="isLoading"
            @click="loadNotifications"
          >
            <RefreshCw :class="['h-4 w-4', isLoading ? 'animate-spin' : '']" aria-hidden="true" />
          </button>
          <button
            v-if="unreadCount > 0"
            type="button"
            class="inline-flex h-8 cursor-pointer items-center gap-1 rounded-lg px-2 text-xs font-medium text-emerald-700 transition-colors hover:bg-emerald-50 disabled:opacity-50"
            :disabled="isMarkingAll"
            @click="handleMarkAllRead"
          >
            <CheckCheck class="h-3.5 w-3.5" aria-hidden="true" />
            <span>Đọc tất cả</span>
          </button>
        </div>
      </div>

      <div v-if="errorMessage" class="border-b border-rose-100 bg-rose-50 px-4 py-2 text-xs text-rose-700">
        {{ errorMessage }}
      </div>

      <div class="flex-1 overflow-y-auto overscroll-contain">
        <div
          v-if="isLoading && notifications.length === 0"
          class="flex items-center justify-center gap-2 px-4 py-10 text-sm text-slate-500"
        >
          <Loader2 class="h-4 w-4 animate-spin" aria-hidden="true" />
          <span>Đang tải thông báo...</span>
        </div>

        <div
          v-else-if="notifications.length === 0"
          class="flex flex-col items-center justify-center gap-2 px-4 py-10 text-center"
        >
          <Bell class="h-8 w-8 text-slate-300" aria-hidden="true" />
          <p class="text-sm font-medium text-slate-700">Chưa có thông báo nào</p>
          <p class="text-xs text-slate-500">
            Nhắc lịch tập PT và cập nhật gói tập sẽ hiển thị tại đây.
          </p>
        </div>

        <ul v-else class="divide-y divide-slate-100">
          <li v-for="item in notifications" :key="item.id">
            <button
              type="button"
              class="flex w-full cursor-pointer items-start gap-3 px-4 py-3 text-left transition-colors hover:bg-slate-50"
              :class="item.isRead ? 'bg-white' : 'bg-emerald-50/40'"
              @click="handleItemClick(item)"
            >
              <span
                class="mt-1.5 h-2 w-2 shrink-0 rounded-full"
                :class="item.isRead ? 'bg-transparent' : 'bg-emerald-600'"
                aria-hidden="true"
              />
              <div class="min-w-0 flex-1 space-y-1">
                <div class="flex items-center justify-between gap-2">
                  <span
                    class="inline-flex rounded-md px-1.5 py-0.5 text-[10px] font-semibold"
                    :class="badgeToneForType(item.type)"
                  >
                    {{ item.typeLabel }}
                  </span>
                  <span class="shrink-0 text-[11px] text-slate-400">
                    {{ formatDateTimeVi(item.createdAt) }}
                  </span>
                </div>
                <p
                  class="text-sm leading-snug text-slate-900"
                  :class="item.isRead ? 'font-medium' : 'font-bold'"
                >
                  {{ item.title }}
                </p>
                <p class="line-clamp-2 text-xs leading-relaxed text-slate-600">
                  {{ item.body }}
                </p>
              </div>
            </button>
          </li>
        </ul>
      </div>

      <!-- Cài đặt Web Push -->
      <div class="border-t border-slate-200 bg-slate-50 px-4 py-3">
        <div class="flex items-center justify-between gap-3">
          <div class="flex min-w-0 items-center gap-2">
            <Smartphone class="h-4 w-4 shrink-0 text-slate-500" aria-hidden="true" />
            <span class="truncate text-xs font-semibold text-slate-700">Thông báo đẩy (Web Push)</span>
          </div>

          <button
            v-if="pushCapability.supported && pushCapability.permission !== 'denied'"
            type="button"
            class="inline-flex shrink-0 cursor-pointer items-center gap-1 rounded-lg px-2.5 py-1.5 text-xs font-semibold transition-colors disabled:opacity-50"
            :class="
              pushSubscribed
                ? 'border border-slate-300 bg-white text-slate-700 hover:bg-slate-100'
                : 'bg-emerald-600 text-white hover:bg-emerald-700'
            "
            :disabled="isUpdatingPush"
            @click="togglePushSubscription"
          >
            <Loader2 v-if="isUpdatingPush" class="h-3.5 w-3.5 animate-spin" aria-hidden="true" />
            <BellOff v-else-if="pushSubscribed" class="h-3.5 w-3.5" aria-hidden="true" />
            <Bell v-else class="h-3.5 w-3.5" aria-hidden="true" />
            <span>{{ pushSubscribed ? 'Tắt' : 'Bật' }}</span>
          </button>
        </div>

        <p class="mt-1.5 text-[11px] leading-relaxed text-slate-600">
          {{ pushStatusNote }}
        </p>
      </div>
    </div>
  </div>
</template>
