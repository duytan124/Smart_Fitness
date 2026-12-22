import {
  HubConnectionBuilder,
  LogLevel,
  type HubConnection,
} from '@microsoft/signalr'
import { apiGet, apiPost } from './api'
import { getSignalRBaseUrl } from './signalr'

export const CHAT_IMAGE_MAX_BYTES = 5 * 1024 * 1024
export const CHAT_IMAGE_ACCEPT = '.jpg,.jpeg,.png,.webp,image/jpeg,image/png,image/webp' as const
export const CHAT_DEFAULT_PAGE_SIZE = 20

export interface DirectChatThreadDto {
  id: string
  memberId: string
  memberName: string
  ptId: string
  ptName: string
  subscriptionId: string
  subscriptionPlanName: string | null
  isReadOnly: boolean
  readOnlyReason: string | null
  lastMessageAt: string | null
  lastMessagePreview: string | null
  createdAt: string
  updatedAt: string
}

export interface DirectChatMessageDto {
  id: number
  threadId: string
  senderId: string
  senderName: string
  senderRole: string
  text: string | null
  imageUrl: string | null
  createdAt: string
}

export interface DirectChatHistoryDto {
  thread: DirectChatThreadDto
  items: DirectChatMessageDto[]
  hasMore: boolean
  nextBeforeId: number | null
}

export interface ThreadReadOnlyChangedDto {
  threadId: string
  isReadOnly: boolean
  reason: string | null
}

export function listDirectChatThreadsApi(): Promise<DirectChatThreadDto[]> {
  return apiGet<DirectChatThreadDto[]>('/api/v1/chat/threads')
}

export function ensureDirectChatThreadApi(
  subscriptionId?: string | null,
): Promise<DirectChatThreadDto> {
  const payload = subscriptionId ? { subscriptionId } : {}
  return apiPost<DirectChatThreadDto>('/api/v1/chat/threads/ensure', payload)
}

export function getDirectChatMessagesApi(
  threadId: string,
  params: { beforeId?: number | null; limit?: number } = {},
): Promise<DirectChatHistoryDto> {
  const search = new URLSearchParams()
  if (typeof params.beforeId === 'number' && params.beforeId > 0) {
    search.set('beforeId', String(params.beforeId))
  }
  search.set('limit', String(params.limit ?? CHAT_DEFAULT_PAGE_SIZE))
  return apiGet<DirectChatHistoryDto>(`/api/v1/chat/threads/${threadId}/messages?${search.toString()}`)
}

export function sendDirectChatMessageApi(
  threadId: string,
  payload: { text?: string | null; imageUrl?: string | null },
): Promise<DirectChatMessageDto> {
  return apiPost<DirectChatMessageDto>(`/api/v1/chat/threads/${threadId}/messages`, payload)
}

export function uploadDirectChatImageApi(
  threadId: string,
  file: File,
  caption?: string | null,
): Promise<DirectChatMessageDto> {
  const formData = new FormData()
  formData.append('file', file)
  if (caption && caption.trim().length > 0) {
    formData.append('caption', caption.trim())
  }
  return apiPost<DirectChatMessageDto>(`/api/v1/chat/threads/${threadId}/image`, formData)
}

export function createChatHubConnection(
  accessTokenFactory?: () => string | Promise<string>,
): HubConnection {
  const hubUrl = `${getSignalRBaseUrl()}/hubs/chat`
  return new HubConnectionBuilder()
    .withUrl(hubUrl, {
      accessTokenFactory,
    })
    .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
    .configureLogging(import.meta.env.DEV ? LogLevel.Information : LogLevel.Warning)
    .build()
}
