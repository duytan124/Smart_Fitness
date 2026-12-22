<script setup lang="ts">
import { HubConnectionState, type HubConnection } from '@microsoft/signalr'
import {
  ArrowLeft,
  ImagePlus,
  Loader2,
  Lock,
  MessageSquare,
  MessageSquarePlus,
  RefreshCw,
  Send,
  Wifi,
  WifiOff,
} from 'lucide-vue-next'
import { computed, nextTick, onBeforeUnmount, onMounted, ref } from 'vue'
import { UiAlert, UiBadge, UiButton, UiCard } from '@/components/ui'
import { formatDateTimeVi, formatTimeVi } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  CHAT_DEFAULT_PAGE_SIZE,
  CHAT_IMAGE_ACCEPT,
  CHAT_IMAGE_MAX_BYTES,
  createChatHubConnection,
  ensureDirectChatThreadApi,
  getDirectChatMessagesApi,
  listDirectChatThreadsApi,
  sendDirectChatMessageApi,
  uploadDirectChatImageApi,
  type DirectChatMessageDto,
  type DirectChatThreadDto,
  type ThreadReadOnlyChangedDto,
} from '@/services/directChatApi'
import { USER_ROLES, useAuthStore } from '@/stores/auth'

const authStore = useAuthStore()

const isMember = computed<boolean>(() => authStore.user?.role === USER_ROLES.Member)
const isPt = computed<boolean>(() => authStore.user?.role === USER_ROLES.PT)
const isAdmin = computed<boolean>(() => authStore.user?.role === USER_ROLES.Admin)
const canWriteRole = computed<boolean>(() => isMember.value || isPt.value)

const threads = ref<DirectChatThreadDto[]>([])
const selectedThreadId = ref<string | null>(null)
const messages = ref<DirectChatMessageDto[]>([])
const hasMore = ref(false)
const nextBeforeId = ref<number | null>(null)

const isLoadingThreads = ref(false)
const isEnsuringThread = ref(false)
const isLoadingMessages = ref(false)
const isLoadingOlder = ref(false)
const isSending = ref(false)
const isUploadingImage = ref(false)

const messageText = ref('')
const errorMessage = ref('')
const infoMessage = ref('')
const fileInputRef = ref<HTMLInputElement | null>(null)
const scrollContainerRef = ref<HTMLElement | null>(null)

// Mobile view toggle: show sidebar vs conversation on smaller viewports
const mobileShowConversation = ref(false)

// SignalR connection state
const realtimeStatus = ref<'connecting' | 'connected' | 'reconnecting' | 'fallback'>('connecting')
let hubConnection: HubConnection | null = null
let joinedThreadId: string | null = null
let disposed = false

const activeThread = computed<DirectChatThreadDto | null>(
  () => threads.value.find((t) => t.id === selectedThreadId.value) ?? null,
)

const isComposerLocked = computed<boolean>(
  () =>
    !activeThread.value ||
    !canWriteRole.value ||
    activeThread.value.isReadOnly ||
    isSending.value ||
    isUploadingImage.value,
)

const realtimeBadgeLabel = computed<string>(() => {
  switch (realtimeStatus.value) {
    case 'connected':
      return 'Thời gian thực'
    case 'reconnecting':
      return 'Đang kết nối lại...'
    case 'connecting':
      return 'Đang kết nối...'
    default:
      return 'Dự phòng REST'
  }
})

const realtimeBadgeVariant = computed<'success' | 'warning' | 'secondary'>(() => {
  if (realtimeStatus.value === 'connected') return 'success'
  if (realtimeStatus.value === 'reconnecting' || realtimeStatus.value === 'connecting') {
    return 'warning'
  }
  return 'secondary'
})

function threadCounterpartName(thread: DirectChatThreadDto): string {
  if (isMember.value) return thread.ptName
  if (isPt.value) return thread.memberName
  return `${thread.memberName} ↔ ${thread.ptName}`
}

function threadRoleSubtitle(thread: DirectChatThreadDto): string {
  if (isMember.value) {
    return thread.subscriptionPlanName
      ? `Huấn luyện viên · ${thread.subscriptionPlanName}`
      : 'Huấn luyện viên phụ trách'
  }
  if (isPt.value) {
    return thread.subscriptionPlanName
      ? `Hội viên · ${thread.subscriptionPlanName}`
      : 'Hội viên phụ trách'
  }
  return thread.subscriptionPlanName ?? 'Luồng PT – Hội viên'
}

function extractApiError(error: unknown, fallback: string): string {
  if (error instanceof ApiError) {
    return error.message
  }
  if (error instanceof Error && error.message.trim().length > 0) {
    return error.message
  }
  return fallback
}

function parseHubErrorMessage(error: unknown): { code: string | null; message: string } | null {
  if (!(error instanceof Error)) return null
  const raw = error.message
  const match = raw.match(/(CHAT_READ_ONLY|FORBIDDEN|EMPTY_CHAT_MESSAGE|CHAT_MESSAGE_TOO_LONG|INVALID_IMAGE_URL|CHAT_THREAD_NOT_FOUND):\s*(.+)$/)
  if (!match) return null
  return { code: match[1] ?? null, message: match[2] ?? raw }
}

function isMyMessage(msg: DirectChatMessageDto): boolean {
  return msg.senderId === authStore.user?.id
}

function isSafeImageUrl(url: string | null): boolean {
  if (!url) return false
  return url.startsWith('https://') || url.startsWith('http://') || (url.startsWith('/') && !url.startsWith('//'))
}

function appendMessageDedup(incoming: DirectChatMessageDto): void {
  const exists = messages.value.some((m) => m.id === incoming.id)
  if (!exists) {
    const updated = [...messages.value, incoming].sort((a, b) => a.id - b.id)
    messages.value = updated
  }

  const preview = incoming.text && incoming.text.trim().length > 0
    ? (incoming.text.trim().length > 80 ? `${incoming.text.trim().slice(0, 80)}...` : incoming.text.trim())
    : incoming.imageUrl
      ? '[Hình ảnh]'
      : ''

  threads.value = threads.value
    .map((thread) =>
      thread.id === incoming.threadId
        ? {
            ...thread,
            lastMessageAt: incoming.createdAt,
            lastMessagePreview: preview || thread.lastMessagePreview,
            updatedAt: incoming.createdAt,
          }
        : thread,
    )
    .sort((a, b) => {
      const timeA = new Date(a.lastMessageAt ?? a.updatedAt).getTime()
      const timeB = new Date(b.lastMessageAt ?? b.updatedAt).getTime()
      return timeB - timeA
    })
}

function applyReadOnlyEvent(payload: ThreadReadOnlyChangedDto): void {
  threads.value = threads.value.map((thread) =>
    thread.id === payload.threadId
      ? {
          ...thread,
          isReadOnly: payload.isReadOnly,
          readOnlyReason: payload.reason,
        }
      : thread,
  )
}

function scrollToBottom(): void {
  const el = scrollContainerRef.value
  if (el) {
    el.scrollTop = el.scrollHeight
  }
}

async function joinHubThread(threadId: string): Promise<void> {
  if (!hubConnection || hubConnection.state !== HubConnectionState.Connected) {
    return
  }

  if (joinedThreadId && joinedThreadId !== threadId) {
    try {
      await hubConnection.invoke('LeaveThread', joinedThreadId)
    } catch {
      // Bỏ qua lỗi rời nhóm cũ nếu kết nối đang thay đổi.
    }
    joinedThreadId = null
  }

  if (joinedThreadId === threadId) {
    return
  }

  try {
    await hubConnection.invoke('JoinThread', threadId)
    joinedThreadId = threadId
  } catch {
    realtimeStatus.value = 'fallback'
  }
}

async function initSignalR(): Promise<void> {
  if (typeof window === 'undefined') {
    realtimeStatus.value = 'fallback'
    return
  }

  realtimeStatus.value = 'connecting'
  const connection = createChatHubConnection(async () => {
    if (authStore.accessToken) {
      return authStore.accessToken
    }
    return (await authStore.tryRefreshToken()) ?? ''
  })

  connection.on('ReceiveMessage', (incoming: DirectChatMessageDto) => {
    if (incoming.threadId === selectedThreadId.value) {
      appendMessageDedup(incoming)
      void nextTick(scrollToBottom)
    } else {
      appendMessagePreviewOnly(incoming)
    }
  })

  connection.on('ThreadReadOnlyChanged', (payload: ThreadReadOnlyChangedDto) => {
    applyReadOnlyEvent(payload)
  })

  connection.onreconnecting(() => {
    if (!disposed) {
      realtimeStatus.value = 'reconnecting'
    }
  })

  connection.onreconnected(async () => {
    if (disposed) return
    realtimeStatus.value = 'connected'
    joinedThreadId = null
    if (selectedThreadId.value) {
      await joinHubThread(selectedThreadId.value)
      await reloadMessagesSilently(selectedThreadId.value)
    }
  })

  connection.onclose(() => {
    if (!disposed) {
      realtimeStatus.value = 'fallback'
      joinedThreadId = null
    }
  })

  hubConnection = connection

  try {
    await connection.start()
    if (disposed) {
      await connection.stop()
      return
    }
    realtimeStatus.value = 'connected'
    if (selectedThreadId.value) {
      await joinHubThread(selectedThreadId.value)
    }
  } catch {
    if (!disposed) {
      realtimeStatus.value = 'fallback'
    }
  }
}

function appendMessagePreviewOnly(incoming: DirectChatMessageDto): void {
  const preview = incoming.text && incoming.text.trim().length > 0
    ? (incoming.text.trim().length > 80 ? `${incoming.text.trim().slice(0, 80)}...` : incoming.text.trim())
    : incoming.imageUrl
      ? '[Hình ảnh]'
      : ''

  threads.value = threads.value
    .map((thread) =>
      thread.id === incoming.threadId
        ? {
            ...thread,
            lastMessageAt: incoming.createdAt,
            lastMessagePreview: preview || thread.lastMessagePreview,
            updatedAt: incoming.createdAt,
          }
        : thread,
    )
    .sort((a, b) => {
      const timeA = new Date(a.lastMessageAt ?? a.updatedAt).getTime()
      const timeB = new Date(b.lastMessageAt ?? b.updatedAt).getTime()
      return timeB - timeA
    })
}

async function loadThreads(selectFirstIfEmpty = true): Promise<void> {
  isLoadingThreads.value = true
  errorMessage.value = ''
  try {
    const items = await listDirectChatThreadsApi()
    threads.value = items

    if (selectFirstIfEmpty && items.length > 0) {
      const keepCurrent = selectedThreadId.value && items.some((t) => t.id === selectedThreadId.value)
      if (!keepCurrent) {
        const preferred = items.find((t) => !t.isReadOnly) ?? items[0]
        if (preferred) {
          await selectThread(preferred.id, false)
        }
      }
    }
  } catch (error) {
    errorMessage.value = extractApiError(error, 'Không thể tải danh sách cuộc trò chuyện.')
  } finally {
    isLoadingThreads.value = false
  }
}

async function reloadMessagesSilently(threadId: string): Promise<void> {
  try {
    const history = await getDirectChatMessagesApi(threadId, { limit: CHAT_DEFAULT_PAGE_SIZE })
    if (selectedThreadId.value !== threadId) return
    threads.value = threads.value.map((t) => (t.id === history.thread.id ? history.thread : t))
    const merged = new Map<number, DirectChatMessageDto>()
    for (const m of messages.value) merged.set(m.id, m)
    for (const m of history.items) merged.set(m.id, m)
    messages.value = Array.from(merged.values()).sort((a, b) => a.id - b.id)
    hasMore.value = messages.value.length <= history.items.length ? history.hasMore : hasMore.value
    nextBeforeId.value = messages.value.length > 0 ? (hasMore.value ? messages.value[0]?.id ?? null : null) : null
  } catch {
    // Bỏ qua lỗi làm mới nền sau khi kết nối lại.
  }
}

async function selectThread(threadId: string, openOnMobile = true): Promise<void> {
  selectedThreadId.value = threadId
  if (openOnMobile) {
    mobileShowConversation.value = true
  }
  errorMessage.value = ''
  infoMessage.value = ''
  isLoadingMessages.value = true
  messages.value = []
  hasMore.value = false
  nextBeforeId.value = null

  try {
    const history = await getDirectChatMessagesApi(threadId, { limit: CHAT_DEFAULT_PAGE_SIZE })
    if (selectedThreadId.value !== threadId) return
    threads.value = threads.value.map((t) => (t.id === history.thread.id ? history.thread : t))
    messages.value = history.items
    hasMore.value = history.hasMore
    nextBeforeId.value = history.nextBeforeId
    await joinHubThread(threadId)
    await nextTick()
    scrollToBottom()
  } catch (error) {
    errorMessage.value = extractApiError(error, 'Không thể tải lịch sử tin nhắn.')
  } finally {
    isLoadingMessages.value = false
  }
}

async function loadOlderMessages(): Promise<void> {
  const threadId = selectedThreadId.value
  if (!threadId || !hasMore.value || !nextBeforeId.value || isLoadingOlder.value) {
    return
  }

  const el = scrollContainerRef.value
  const prevHeight = el?.scrollHeight ?? 0

  isLoadingOlder.value = true
  errorMessage.value = ''
  try {
    const history = await getDirectChatMessagesApi(threadId, {
      beforeId: nextBeforeId.value,
      limit: CHAT_DEFAULT_PAGE_SIZE,
    })
    if (selectedThreadId.value !== threadId) return
    const existingIds = new Set(messages.value.map((m) => m.id))
    const older = history.items.filter((m) => !existingIds.has(m.id))
    messages.value = [...older, ...messages.value]
    hasMore.value = history.hasMore
    nextBeforeId.value = history.nextBeforeId
    threads.value = threads.value.map((t) => (t.id === history.thread.id ? history.thread : t))
    await nextTick()
    if (el) {
      el.scrollTop += el.scrollHeight - prevHeight
    }
  } catch (error) {
    errorMessage.value = extractApiError(error, 'Không thể tải thêm tin nhắn cũ.')
  } finally {
    isLoadingOlder.value = false
  }
}

async function handleEnsureThread(): Promise<void> {
  if (isEnsuringThread.value) return
  isEnsuringThread.value = true
  errorMessage.value = ''
  infoMessage.value = ''
  try {
    const ensured = await ensureDirectChatThreadApi()
    const exists = threads.value.some((t) => t.id === ensured.id)
    if (!exists) {
      threads.value = [ensured, ...threads.value]
    } else {
      threads.value = threads.value.map((t) => (t.id === ensured.id ? ensured : t))
    }
    await selectThread(ensured.id, true)
    infoMessage.value = `Đã mở cuộc trò chuyện với huấn luyện viên ${ensured.ptName}.`
  } catch (error) {
    errorMessage.value = extractApiError(
      error,
      'Chưa tìm thấy gói PT đang hoạt động với huấn luyện viên phụ trách.',
    )
  } finally {
    isEnsuringThread.value = false
  }
}

async function handleSendText(): Promise<void> {
  const thread = activeThread.value
  const trimmed = messageText.value.trim()
  if (!thread || !trimmed || isComposerLocked.value) {
    return
  }

  errorMessage.value = ''
  infoMessage.value = ''
  isSending.value = true
  messageText.value = ''

  try {
    let sent: DirectChatMessageDto | null = null

    if (hubConnection && hubConnection.state === HubConnectionState.Connected) {
      try {
        sent = await hubConnection.invoke<DirectChatMessageDto>(
          'SendMessage',
          thread.id,
          trimmed,
          null,
        )
      } catch (hubError) {
        const parsed = parseHubErrorMessage(hubError)
        if (parsed) {
          if (parsed.code === 'CHAT_READ_ONLY') {
            applyReadOnlyEvent({ threadId: thread.id, isReadOnly: true, reason: parsed.message })
          }
          throw new Error(parsed.message)
        }
        // Fallback REST nếu mất kết nối WS giữa chừng
        realtimeStatus.value = 'fallback'
        sent = await sendDirectChatMessageApi(thread.id, { text: trimmed })
      }
    } else {
      sent = await sendDirectChatMessageApi(thread.id, { text: trimmed })
    }

    if (sent) {
      appendMessageDedup(sent)
      await nextTick()
      scrollToBottom()
    }
  } catch (error) {
    messageText.value = trimmed
    if (error instanceof ApiError && error.code === 'CHAT_READ_ONLY') {
      applyReadOnlyEvent({ threadId: thread.id, isReadOnly: true, reason: error.message })
    }
    errorMessage.value = extractApiError(error, 'Không thể gửi tin nhắn. Vui lòng thử lại.')
  } finally {
    isSending.value = false
  }
}

function triggerImagePicker(): void {
  if (isComposerLocked.value) return
  fileInputRef.value?.click()
}

async function handleImageSelected(event: Event): Promise<void> {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  input.value = ''

  const thread = activeThread.value
  if (!file || !thread || isComposerLocked.value) {
    return
  }

  const lowerName = file.name.toLowerCase()
  const isValidExt =
    lowerName.endsWith('.jpg') ||
    lowerName.endsWith('.jpeg') ||
    lowerName.endsWith('.png') ||
    lowerName.endsWith('.webp')

  if (!isValidExt) {
    errorMessage.value = 'Chỉ chấp nhận tệp hình ảnh .jpg, .jpeg, .png hoặc .webp.'
    return
  }

  if (file.size <= 0) {
    errorMessage.value = 'Tệp hình ảnh bị rỗng hoặc không hợp lệ.'
    return
  }

  if (file.size > CHAT_IMAGE_MAX_BYTES) {
    errorMessage.value = 'Dung lượng hình ảnh vượt quá giới hạn cho phép (tối đa 5 MB).'
    return
  }

  errorMessage.value = ''
  infoMessage.value = ''
  isUploadingImage.value = true

  try {
    const caption = messageText.value.trim() || null
    const sent = await uploadDirectChatImageApi(thread.id, file, caption)
    if (caption) {
      messageText.value = ''
    }
    appendMessageDedup(sent)
    await nextTick()
    scrollToBottom()
  } catch (error) {
    if (error instanceof ApiError && error.code === 'CHAT_READ_ONLY') {
      applyReadOnlyEvent({ threadId: thread.id, isReadOnly: true, reason: error.message })
    }
    errorMessage.value = extractApiError(error, 'Không thể tải ảnh lên. Vui lòng thử lại.')
  } finally {
    isUploadingImage.value = false
  }
}

onMounted(async () => {
  await loadThreads(true)
  void initSignalR()
})

onBeforeUnmount(async () => {
  disposed = true
  const conn = hubConnection
  hubConnection = null
  if (conn) {
    try {
      if (joinedThreadId && conn.state === HubConnectionState.Connected) {
        await conn.invoke('LeaveThread', joinedThreadId)
      }
      await conn.stop()
    } catch {
      // Bỏ qua lỗi đóng kết nối khi rời trang.
    }
  }
})
</script>

<template>
  <div class="space-y-4">
    <!-- Page Header -->
    <div class="flex flex-wrap items-center justify-between gap-2">
      <div>
        <h2 class="text-xl font-bold text-slate-900">
          {{ isMember ? 'Trò chuyện với huấn luyện viên (PT)' : 'Tin nhắn trực tiếp với hội viên' }}
        </h2>
        <p class="mt-0.5 text-xs text-slate-600">
          Trao đổi lịch tập, kỹ thuật và theo dõi tiến độ. Luồng cũ luôn được giữ lại ở chế độ chỉ đọc khi đổi PT hoặc hết hạn/bảo lưu.
        </p>
      </div>

      <div class="flex flex-wrap items-center gap-2">
        <UiBadge :variant="realtimeBadgeVariant">
          <Wifi v-if="realtimeStatus === 'connected'" class="h-3.5 w-3.5" aria-hidden="true" />
          <WifiOff v-else class="h-3.5 w-3.5" aria-hidden="true" />
          <span>{{ realtimeBadgeLabel }}</span>
        </UiBadge>

        <UiButton
          v-if="isMember"
          size="sm"
          :disabled="isEnsuringThread"
          @click="handleEnsureThread"
        >
          <Loader2 v-if="isEnsuringThread" class="h-4 w-4 animate-spin" aria-hidden="true" />
          <MessageSquarePlus v-else class="h-4 w-4" aria-hidden="true" />
          <span>Nhắn tin với PT</span>
        </UiButton>

        <UiButton
          variant="outline"
          size="icon"
          aria-label="Tải lại danh sách trò chuyện"
          :disabled="isLoadingThreads"
          @click="loadThreads(true)"
        >
          <RefreshCw
            :class="['h-4 w-4', isLoadingThreads ? 'animate-spin' : '']"
            aria-hidden="true"
          />
        </UiButton>
      </div>
    </div>

    <UiAlert v-if="errorMessage" variant="destructive" title="Thông báo trò chuyện">
      {{ errorMessage }}
    </UiAlert>
    <UiAlert v-if="infoMessage" variant="success">
      {{ infoMessage }}
    </UiAlert>

    <div class="grid gap-4 lg:grid-cols-[18rem_1fr]">
      <!-- Thread Sidebar -->
      <UiCard
        :class="[
          'flex max-h-[38rem] flex-col overflow-hidden p-0',
          mobileShowConversation && activeThread ? 'hidden lg:flex' : 'flex',
        ]"
      >
        <div class="flex items-center justify-between border-b border-slate-200 px-4 py-3">
          <span class="text-sm font-bold text-slate-900">Cuộc trò chuyện</span>
          <UiBadge variant="secondary">{{ threads.length }}</UiBadge>
        </div>

        <div class="flex-1 overflow-y-auto p-2">
          <div
            v-if="isLoadingThreads && threads.length === 0"
            class="flex items-center justify-center gap-2 py-10 text-xs text-slate-500"
          >
            <Loader2 class="h-4 w-4 animate-spin text-emerald-600" aria-hidden="true" />
            <span>Đang tải danh sách...</span>
          </div>

          <div
            v-else-if="threads.length === 0"
            class="space-y-3 px-3 py-8 text-center"
          >
            <MessageSquare class="mx-auto h-7 w-7 text-slate-400" aria-hidden="true" />
            <p class="text-xs leading-relaxed text-slate-500">
              {{
                isMember
                  ? 'Bạn chưa có cuộc trò chuyện nào với PT. Nhấn "Nhắn tin với PT" để bắt đầu với huấn luyện viên phụ trách hiện tại.'
                  : 'Chưa có cuộc trò chuyện nào được khởi tạo với hội viên.'
              }}
            </p>
            <UiButton
              v-if="isMember"
              size="sm"
              class="w-full"
              :disabled="isEnsuringThread"
              @click="handleEnsureThread"
            >
              <Loader2 v-if="isEnsuringThread" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <MessageSquarePlus v-else class="h-4 w-4" aria-hidden="true" />
              <span>Mở luồng với PT hiện tại</span>
            </UiButton>
          </div>

          <div v-else class="space-y-1.5">
            <button
              v-for="thread in threads"
              :key="thread.id"
              type="button"
              :class="[
                'flex w-full cursor-pointer flex-col gap-1 rounded-xl border p-3 text-left transition-colors',
                thread.id === selectedThreadId
                  ? 'border-emerald-500 bg-emerald-50/70'
                  : 'border-slate-200 bg-white hover:border-slate-300 hover:bg-slate-50',
              ]"
              @click="selectThread(thread.id, true)"
            >
              <div class="flex items-start justify-between gap-2">
                <p class="truncate text-sm font-bold text-slate-900">
                  {{ threadCounterpartName(thread) }}
                </p>
                <UiBadge v-if="thread.isReadOnly" variant="warning" class="shrink-0">
                  <Lock class="h-3 w-3" aria-hidden="true" />
                  <span>Chỉ đọc</span>
                </UiBadge>
              </div>

              <p class="truncate text-[11px] font-medium text-slate-500">
                {{ thread.subscriptionPlanName ?? 'Gói PT' }}
              </p>

              <p v-if="thread.lastMessagePreview" class="truncate text-xs text-slate-600">
                {{ thread.lastMessagePreview }}
              </p>

              <p class="text-[11px] text-slate-400">
                {{ thread.lastMessageAt ? formatDateTimeVi(thread.lastMessageAt) : 'Chưa có tin nhắn' }}
              </p>
            </button>
          </div>
        </div>
      </UiCard>

      <!-- Active Conversation Panel -->
      <UiCard
        :class="[
          'flex min-h-[28rem] max-h-[38rem] flex-col overflow-hidden p-0',
          !mobileShowConversation && threads.length > 0 ? 'hidden lg:flex' : 'flex',
        ]"
      >
        <div
          v-if="!activeThread"
          class="flex flex-1 flex-col items-center justify-center gap-3 px-6 py-12 text-center"
        >
          <MessageSquare class="h-10 w-10 text-slate-300" aria-hidden="true" />
          <div class="space-y-1">
            <p class="text-sm font-bold text-slate-800">Chọn một cuộc trò chuyện</p>
            <p class="max-w-xs text-xs text-slate-500">
              {{
                isMember
                  ? 'Chọn luồng bên trái hoặc nhấn "Nhắn tin với PT" để bắt đầu trao đổi.'
                  : 'Chọn hội viên từ danh sách để xem lịch sử và phản hồi tin nhắn.'
              }}
            </p>
          </div>
        </div>

        <template v-else>
          <!-- Conversation Header -->
          <div class="flex items-center justify-between gap-2 border-b border-slate-200 px-4 py-3">
            <div class="flex min-w-0 items-center gap-2">
              <button
                type="button"
                class="flex min-h-10 min-w-10 shrink-0 cursor-pointer items-center justify-center rounded-xl text-slate-600 hover:bg-slate-100 lg:hidden"
                aria-label="Quay lại danh sách cuộc trò chuyện"
                @click="mobileShowConversation = false"
              >
                <ArrowLeft class="h-5 w-5" aria-hidden="true" />
              </button>
              <div class="min-w-0">
                <p class="truncate text-sm font-bold text-slate-900">
                  {{ threadCounterpartName(activeThread) }}
                </p>
                <p class="truncate text-xs text-slate-500">
                  {{ threadRoleSubtitle(activeThread) }}
                </p>
              </div>
            </div>

            <div class="flex shrink-0 items-center gap-1.5">
              <UiBadge v-if="activeThread.isReadOnly" variant="warning">
                <Lock class="h-3 w-3" aria-hidden="true" />
                <span>Chỉ đọc</span>
              </UiBadge>
              <UiButton
                variant="outline"
                size="icon"
                aria-label="Làm mới tin nhắn"
                :disabled="isLoadingMessages"
                @click="selectThread(activeThread.id, mobileShowConversation)"
              >
                <RefreshCw
                  :class="['h-4 w-4', isLoadingMessages ? 'animate-spin' : '']"
                  aria-hidden="true"
                />
              </UiButton>
            </div>
          </div>

          <!-- Read-only Banner -->
          <div
            v-if="activeThread.isReadOnly || isAdmin"
            class="border-b border-amber-200 bg-amber-50 px-4 py-2.5 text-xs text-amber-950"
            role="status"
          >
            <div class="flex items-start gap-2">
              <Lock class="mt-0.5 h-4 w-4 shrink-0 text-amber-700" aria-hidden="true" />
              <div>
                <p class="font-semibold">
                  {{
                    activeThread.isReadOnly
                      ? activeThread.readOnlyReason ?? 'Luồng trò chuyện hiện đang ở chế độ chỉ đọc.'
                      : 'Bạn đang xem luồng trò chuyện với quyền Quản trị viên (chỉ đọc).'
                  }}
                </p>
                <p class="mt-0.5 text-amber-800">
                  Bạn vẫn có thể xem và tải lại toàn bộ lịch sử tin nhắn cũ (BR-36).
                </p>
              </div>
            </div>
          </div>

          <!-- Message History Scroll Area -->
          <div
            ref="scrollContainerRef"
            class="flex-1 space-y-3 overflow-y-auto bg-slate-50/70 p-4"
            aria-live="polite"
          >
            <div v-if="hasMore" class="flex justify-center pb-1">
              <UiButton
                variant="outline"
                size="sm"
                class="min-h-10 bg-white"
                :disabled="isLoadingOlder"
                @click="loadOlderMessages"
              >
                <Loader2 v-if="isLoadingOlder" class="h-3.5 w-3.5 animate-spin" aria-hidden="true" />
                <span>Tải thêm 20 tin cũ hơn</span>
              </UiButton>
            </div>

            <div
              v-if="isLoadingMessages && messages.length === 0"
              class="flex items-center justify-center gap-2 py-12 text-xs text-slate-500"
            >
              <Loader2 class="h-5 w-5 animate-spin text-emerald-600" aria-hidden="true" />
              <span>Đang tải lịch sử tin nhắn...</span>
            </div>

            <div
              v-else-if="messages.length === 0"
              class="py-10 text-center text-xs text-slate-500"
            >
              Chưa có tin nhắn nào trong cuộc trò chuyện này. Hãy gửi lời chào hoặc hình ảnh tư thế tập luyện!
            </div>

            <div
              v-for="msg in messages"
              :key="msg.id"
              :class="[
                'flex flex-col gap-1',
                isMyMessage(msg) ? 'items-end' : 'items-start',
              ]"
            >
              <span
                v-if="!isMyMessage(msg)"
                class="px-1 text-[11px] font-medium text-slate-500"
              >
                {{ msg.senderName }}
              </span>

              <div
                :class="[
                  'max-w-[85%] space-y-2 rounded-2xl px-3.5 py-2.5 text-sm leading-relaxed whitespace-pre-wrap sm:max-w-[75%]',
                  isMyMessage(msg)
                    ? 'rounded-br-sm bg-emerald-600 text-white'
                    : 'rounded-bl-sm border border-slate-200 bg-white text-slate-800 shadow-xs',
                ]"
              >
                <a
                  v-if="msg.imageUrl && isSafeImageUrl(msg.imageUrl)"
                  :href="msg.imageUrl"
                  target="_blank"
                  rel="noopener noreferrer"
                  class="block overflow-hidden rounded-xl"
                >
                  <img
                    :src="msg.imageUrl"
                    alt="Hình ảnh đính kèm trong cuộc trò chuyện"
                    class="max-h-64 w-full rounded-xl object-cover"
                    loading="lazy"
                  />
                </a>
                <p v-if="msg.text">{{ msg.text }}</p>
              </div>

              <span class="px-1 text-[11px] text-slate-400">
                {{ formatTimeVi(msg.createdAt) }}
              </span>
            </div>
          </div>

          <!-- Composer -->
          <div class="border-t border-slate-200 bg-white p-3">
            <input
              ref="fileInputRef"
              type="file"
              :accept="CHAT_IMAGE_ACCEPT"
              class="hidden"
              @change="handleImageSelected"
            />
            <form class="flex items-center gap-2" @submit.prevent="handleSendText">
              <UiButton
                type="button"
                variant="outline"
                size="icon"
                class="min-h-11 min-w-11 shrink-0"
                :disabled="isComposerLocked"
                aria-label="Đính kèm hình ảnh (tối đa 5 MB)"
                title="Gửi ảnh (.jpg, .png, .webp ≤ 5 MB)"
                @click="triggerImagePicker"
              >
                <Loader2
                  v-if="isUploadingImage"
                  class="h-4 w-4 animate-spin text-emerald-600"
                  aria-hidden="true"
                />
                <ImagePlus v-else class="h-4 w-4 text-slate-700" aria-hidden="true" />
              </UiButton>

              <label for="direct-chat-input" class="sr-only">Nhập tin nhắn</label>
              <input
                id="direct-chat-input"
                v-model="messageText"
                type="text"
                maxlength="2000"
                :disabled="isComposerLocked"
                :placeholder="
                  activeThread.isReadOnly
                    ? 'Cuộc trò chuyện đang ở chế độ chỉ đọc'
                    : isAdmin
                      ? 'Chế độ xem quản trị viên (chỉ đọc)'
                      : 'Nhập tin nhắn hoặc đính kèm ảnh (≤ 5 MB)...'
                "
                class="min-h-11 flex-1 rounded-xl border border-slate-300 bg-white px-3.5 text-sm text-slate-900 placeholder:text-slate-400 focus:border-emerald-600 focus:outline-none focus:ring-2 focus:ring-emerald-600/20 disabled:cursor-not-allowed disabled:bg-slate-100 disabled:text-slate-500"
              />

              <UiButton
                type="submit"
                class="min-h-11 shrink-0 px-4"
                :disabled="isComposerLocked || !messageText.trim()"
              >
                <Loader2 v-if="isSending" class="h-4 w-4 animate-spin" aria-hidden="true" />
                <Send v-else class="h-4 w-4" aria-hidden="true" />
                <span class="hidden sm:inline">Gửi</span>
              </UiButton>
            </form>
            <p class="mt-1.5 text-[11px] text-slate-400">
              Hỗ trợ ảnh .jpg, .jpeg, .png, .webp tối đa 5 MB.
            </p>
          </div>
        </template>
      </UiCard>
    </div>
  </div>
</template>
