import { HubConnectionState, type HubConnection } from '@microsoft/signalr'
import { defineStore } from 'pinia'
import { ref } from 'vue'
import { ApiError } from '@/services/api'
import {
  createNotificationsHubConnection,
  getUnreadNotificationCountApi,
  listNotificationsApi,
  markAllNotificationsReadApi,
  markNotificationReadApi,
  sendTestNotificationApi,
  type NotificationDto,
  type NotificationRealtimePayload,
  type NotificationUnreadCountDto,
} from '@/services/notificationApi'
import { TOAST_KINDS, useAppStore } from './app'
import { useAuthStore } from './auth'

function extractErrorMessage(error: unknown, fallback: string): string {
  if (error instanceof ApiError) {
    return error.message
  }
  if (error instanceof Error && error.message) {
    return error.message
  }
  return fallback
}

export const useNotificationStore = defineStore('notifications', () => {
  const notifications = ref<NotificationDto[]>([])
  const unreadCount = ref(0)
  const isLoading = ref(false)
  const isMarkingAll = ref(false)
  const isSendingTest = ref(false)
  const errorMessage = ref('')
  const realtimeConnected = ref(false)

  let hubConnection: HubConnection | null = null
  let connectedUserId: string | null = null

  async function loadUnreadCount(): Promise<void> {
    const authStore = useAuthStore()
    if (!authStore.isAuthenticated) {
      unreadCount.value = 0
      return
    }
    try {
      const res = await getUnreadNotificationCountApi()
      unreadCount.value = res.unreadCount
    } catch {
      // Giữ nguyên bộ đếm hiện tại nếu mạng chập chờn
    }
  }

  async function loadNotifications(limit = 30): Promise<void> {
    const authStore = useAuthStore()
    if (!authStore.isAuthenticated) {
      notifications.value = []
      unreadCount.value = 0
      return
    }

    isLoading.value = true
    errorMessage.value = ''
    try {
      const res = await listNotificationsApi({ limit })
      notifications.value = res.items
      unreadCount.value = res.unreadCount
    } catch (error) {
      errorMessage.value = extractErrorMessage(error, 'Không thể tải danh sách thông báo.')
    } finally {
      isLoading.value = false
    }
  }

  async function markAsRead(id: number): Promise<NotificationDto | null> {
    errorMessage.value = ''
    try {
      const updated = await markNotificationReadApi(id)
      const index = notifications.value.findIndex((n) => n.id === id)
      if (index !== -1) {
        notifications.value[index] = updated
      }
      unreadCount.value = Math.max(0, unreadCount.value - 1)
      return updated
    } catch (error) {
      errorMessage.value = extractErrorMessage(error, 'Không thể đánh dấu thông báo đã đọc.')
      return null
    }
  }

  async function markAllAsRead(): Promise<void> {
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
      errorMessage.value = extractErrorMessage(
        error,
        'Không thể đánh dấu tất cả thông báo đã đọc.',
      )
    } finally {
      isMarkingAll.value = false
    }
  }

  async function sendSelfTest(): Promise<NotificationDto | null> {
    if (isSendingTest.value) return null
    isSendingTest.value = true
    errorMessage.value = ''
    try {
      const created = await sendTestNotificationApi()
      if (!notifications.value.some((n) => n.id === created.id)) {
        notifications.value = [created, ...notifications.value].slice(0, 30)
        unreadCount.value += 1
      }
      if (!realtimeConnected.value) {
        useAppStore().pushToast({
          kind: TOAST_KINDS.Info,
          title: created.title,
          message: created.body,
          durationMs: 6000,
        })
      }
      return created
    } catch (error) {
      errorMessage.value = extractErrorMessage(error, 'Không thể gửi thông báo kiểm tra.')
      return null
    } finally {
      isSendingTest.value = false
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
      // Bỏ qua lỗi khi đóng kết nối
    }
  }

  async function startHub(): Promise<void> {
    const authStore = useAuthStore()
    if (!authStore.isAuthenticated) {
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
        useAppStore().pushToast({
          kind:
            incoming.type === 'SubscriptionExpiring' || incoming.type === 'Retention'
              ? TOAST_KINDS.Warning
              : incoming.type === 'BookingUpdate'
                ? TOAST_KINDS.Success
                : TOAST_KINDS.Info,
          title: incoming.title,
          message: incoming.body,
          durationMs: 6000,
        })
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
      if (hubConnection !== connection) {
        await connection.stop()
        return
      }
      realtimeConnected.value = true
    } catch {
      realtimeConnected.value = false
    }
  }

  function syncWithAuth(): void {
    const authStore = useAuthStore()
    const nextUserId = authStore.isAuthenticated ? (authStore.user?.id ?? null) : null
    if (nextUserId === connectedUserId) {
      return
    }

    connectedUserId = nextUserId
    notifications.value = []
    unreadCount.value = 0
    errorMessage.value = ''

    if (nextUserId) {
      void loadUnreadCount()
      void startHub()
    } else {
      void stopHub()
    }
  }

  return {
    notifications,
    unreadCount,
    isLoading,
    isMarkingAll,
    isSendingTest,
    errorMessage,
    realtimeConnected,
    loadUnreadCount,
    loadNotifications,
    markAsRead,
    markAllAsRead,
    sendSelfTest,
    syncWithAuth,
    stopHub,
  }
})
