import {
  HubConnectionBuilder,
  LogLevel,
  type HubConnection,
} from '@microsoft/signalr'
import { apiDelete, apiGet, apiPost } from './api'
import { getSignalRBaseUrl } from './signalr'

export const NOTIFICATION_TYPES = {
  PtReminder: 'PtReminder',
  SubscriptionExpiring: 'SubscriptionExpiring',
  Retention: 'Retention',
  BookingUpdate: 'BookingUpdate',
  WaterReminder: 'WaterReminder',
  System: 'System',
} as const

export type NotificationType =
  (typeof NOTIFICATION_TYPES)[keyof typeof NOTIFICATION_TYPES]

export interface NotificationDto {
  id: number
  userId: string
  type: string
  typeLabel: string
  title: string
  body: string
  deepLink: string | null
  isRead: boolean
  readAt: string | null
  expiresAt: string
  createdAt: string
}

export interface NotificationListDto {
  items: NotificationDto[]
  unreadCount: number
}

export interface NotificationUnreadCountDto {
  unreadCount: number
}

export interface NotificationReadAllResultDto {
  updatedCount: number
  unreadCount: number
}

export interface NotificationRealtimePayload {
  notification: NotificationDto
  unreadCount: number
}

export interface SavePushSubscriptionRequest {
  endpoint: string
  p256dh: string
  auth: string
  userAgent?: string | null
}

export interface VapidPublicKeyDto {
  publicKey: string | null
  configured: boolean
}

export function listNotificationsApi(
  params: { unreadOnly?: boolean; limit?: number } = {},
): Promise<NotificationListDto> {
  const search = new URLSearchParams()
  if (params.unreadOnly) {
    search.set('unreadOnly', 'true')
  }
  search.set('limit', String(params.limit ?? 30))
  return apiGet<NotificationListDto>(`/api/v1/notifications?${search.toString()}`)
}

export function getUnreadNotificationCountApi(): Promise<NotificationUnreadCountDto> {
  return apiGet<NotificationUnreadCountDto>('/api/v1/notifications/unread-count')
}

export function markNotificationReadApi(id: number): Promise<NotificationDto> {
  return apiPost<NotificationDto>(`/api/v1/notifications/${id}/read`)
}

export function markAllNotificationsReadApi(): Promise<NotificationReadAllResultDto> {
  return apiPost<NotificationReadAllResultDto>('/api/v1/notifications/read-all')
}

export function sendTestNotificationApi(): Promise<NotificationDto> {
  return apiPost<NotificationDto>('/api/v1/notifications/test')
}

export function getVapidPublicKeyApi(): Promise<VapidPublicKeyDto> {
  return apiGet<VapidPublicKeyDto>('/api/v1/push/vapid-public-key')
}

export function savePushSubscriptionApi(
  payload: SavePushSubscriptionRequest,
): Promise<void> {
  return apiPost<void>('/api/v1/push/subscribe', {
    endpoint: payload.endpoint,
    p256dh: payload.p256dh,
    auth: payload.auth,
    userAgent: payload.userAgent ?? null,
  })
}

export function removePushSubscriptionApi(endpoint: string): Promise<void> {
  return apiDelete<void>('/api/v1/push/subscribe', {
    body: { endpoint },
  })
}

export function createNotificationsHubConnection(
  accessTokenFactory?: () => string | Promise<string>,
): HubConnection {
  const hubUrl = `${getSignalRBaseUrl()}/hubs/notifications`
  return new HubConnectionBuilder()
    .withUrl(hubUrl, {
      accessTokenFactory,
    })
    .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
    .configureLogging(import.meta.env.DEV ? LogLevel.Information : LogLevel.Warning)
    .build()
}

export function urlBase64ToUint8Array(base64String: string): Uint8Array<ArrayBuffer> {
  const padding = '='.repeat((4 - (base64String.length % 4)) % 4)
  const base64 = (base64String + padding).replace(/-/g, '+').replace(/_/g, '/')
  const rawData = window.atob(base64)
  const buffer = new ArrayBuffer(rawData.length)
  const outputArray = new Uint8Array(buffer)
  for (let i = 0; i < rawData.length; i += 1) {
    outputArray[i] = rawData.charCodeAt(i)
  }
  return outputArray
}

export function arrayBufferToBase64(buffer: ArrayBuffer | null): string {
  if (!buffer) {
    return ''
  }
  const bytes = new Uint8Array(buffer)
  let binary = ''
  for (let i = 0; i < bytes.byteLength; i += 1) {
    binary += String.fromCharCode(bytes[i] ?? 0)
  }
  return window.btoa(binary)
}
