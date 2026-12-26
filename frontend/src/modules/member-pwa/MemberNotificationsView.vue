<script setup lang="ts">
import { Bell, Loader2 } from 'lucide-vue-next'
import { computed, onMounted } from 'vue'
import { useRouter } from 'vue-router'
import { APP_TIMEZONE } from '@/platform/format'
import type { NotificationDto } from '@/services/notificationApi'
import { useAppStore } from '@/stores/app'
import { useNotificationStore } from '@/stores/notifications'

const router = useRouter()
const appStore = useAppStore()
const notificationStore = useNotificationStore()

const notifications = computed(() => notificationStore.notifications)
const unreadCount = computed(() => notificationStore.unreadCount)
const isLoading = computed(() => notificationStore.isLoading)
const isMarkingAll = computed(() => notificationStore.isMarkingAll)
const errorMessage = computed(() => notificationStore.errorMessage)

const datePartsFormatter = new Intl.DateTimeFormat('en-GB', {
  timeZone: APP_TIMEZONE,
  day: '2-digit',
  month: '2-digit',
  year: 'numeric',
  hour: '2-digit',
  minute: '2-digit',
  hourCycle: 'h23',
})

function formatNotificationTimestamp(input: string): string {
  const date = new Date(input)
  if (Number.isNaN(date.getTime())) {
    return '--'
  }
  const parts = datePartsFormatter.formatToParts(date)
  const get = (type: string) => parts.find((p) => p.type === type)?.value ?? '--'
  return `${get('day')}-${get('month')}-${get('year')} ${get('hour')}:${get('minute')}`
}

function isSafeInternalLink(deepLink: string | null): deepLink is string {
  return Boolean(deepLink && deepLink.startsWith('/') && !deepLink.startsWith('//'))
}

async function handleItemClick(item: NotificationDto): Promise<void> {
  if (!item.isRead) {
    await notificationStore.markAsRead(item.id)
  }
  if (isSafeInternalLink(item.deepLink)) {
    await router.push(item.deepLink)
  }
}

async function handleMarkAllRead(): Promise<void> {
  await notificationStore.markAllAsRead()
}

onMounted(() => {
  notificationStore.syncWithAuth()
  void notificationStore.loadNotifications(50)
})
</script>

<template>
  <div class="-mx-4 overflow-hidden">
    <!-- Thanh tiêu đề nhóm & Đọc tất cả (giống mẫu thiết kế di động) -->
    <div
      :class="[
        'flex items-center justify-between px-4 py-2.5 text-[13px]',
        appStore.isMemberLight
          ? 'border-b border-slate-200/80 bg-[#f5f6f8] text-slate-600'
          : 'border-b border-white/8 bg-white/[0.04] text-white/60',
      ]"
    >
      <span class="font-medium">Cập nhật Smart Fitness</span>

      <button
        type="button"
        class="cursor-pointer font-medium transition disabled:cursor-default"
        :class="
          unreadCount > 0
            ? appStore.isMemberLight
              ? 'text-slate-700 hover:text-slate-950'
              : 'text-[#c8f135] hover:underline'
            : appStore.isMemberLight
              ? 'text-slate-400'
              : 'text-white/35'
        "
        :disabled="isMarkingAll || unreadCount === 0"
        @click="handleMarkAllRead"
      >
        {{ isMarkingAll ? 'Đang xử lý...' : 'Đọc tất cả' }}
      </button>
    </div>

    <div
      v-if="errorMessage"
      role="alert"
      :class="[
        'px-4 py-3 text-xs font-medium',
        appStore.isMemberLight
          ? 'border-b border-rose-200 bg-rose-50 text-rose-700'
          : 'border-b border-rose-400/25 bg-rose-500/12 text-rose-200',
      ]"
    >
      {{ errorMessage }}
    </div>

    <!-- Đang tải -->
    <div
      v-if="isLoading && notifications.length === 0"
      :class="[
        'flex items-center justify-center gap-2.5 py-16 text-sm',
        appStore.isMemberLight ? 'bg-white text-slate-500' : 'bg-[#14181e] text-white/55',
      ]"
    >
      <Loader2
        class="h-5 w-5 animate-spin"
        :class="appStore.isMemberLight ? 'text-emerald-600' : 'text-[#c8f135]'"
        aria-hidden="true"
      />
      <span>Đang tải thông báo...</span>
    </div>

    <!-- Trạng thái trống -->
    <div
      v-else-if="notifications.length === 0"
      :class="[
        'flex flex-col items-center justify-center gap-2.5 px-6 py-20 text-center',
        appStore.isMemberLight ? 'bg-white' : 'bg-[#14181e]',
      ]"
    >
      <div
        :class="[
          'flex h-14 w-14 items-center justify-center rounded-full',
          appStore.isMemberLight ? 'bg-slate-100 text-slate-400' : 'bg-white/[0.06] text-white/40',
        ]"
      >
        <Bell class="h-7 w-7" aria-hidden="true" />
      </div>
      <p
        :class="[
          'text-base font-semibold',
          appStore.isMemberLight ? 'text-slate-800' : 'text-white',
        ]"
      >
        Chưa có thông báo nào
      </p>
      <p
        :class="[
          'max-w-xs text-xs leading-relaxed',
          appStore.isMemberLight ? 'text-slate-500' : 'text-white/50',
        ]"
      >
        Các cập nhật gói tập, lịch hẹn PT và ưu đãi mới sẽ hiển thị tại đây.
      </p>
    </div>

    <!-- Danh sách thông báo -->
    <ul
      v-else
      :class="[
        'divide-y',
        appStore.isMemberLight
          ? 'divide-slate-100 bg-white'
          : 'divide-white/8 bg-[#14181e]',
      ]"
    >
      <li v-for="item in notifications" :key="item.id">
        <button
          type="button"
          class="flex w-full cursor-pointer flex-col items-stretch px-4 py-4 text-left transition"
          :class="
            appStore.isMemberLight
              ? item.isRead
                ? 'bg-white hover:bg-slate-50/90'
                : 'bg-[#fff9f7] hover:bg-[#fff3ef]'
              : item.isRead
                ? 'bg-transparent hover:bg-white/[0.03]'
                : 'bg-[#c8f135]/[0.05] hover:bg-[#c8f135]/[0.08]'
          "
          @click="handleItemClick(item)"
        >
          <div class="flex items-start justify-between gap-3">
            <p
              :class="[
                'min-w-0 flex-1 text-[15px] leading-snug',
                item.isRead ? 'font-normal' : 'font-semibold',
                appStore.isMemberLight ? 'text-slate-900' : 'text-white',
              ]"
            >
              {{ item.title }}
            </p>
            <span
              v-if="!item.isRead"
              class="mt-1.5 h-2 w-2 shrink-0 rounded-full bg-[#ee4d2d]"
              aria-label="Chưa đọc"
            />
          </div>

          <p
            :class="[
              'mt-1 text-[13.5px] leading-[1.45] whitespace-pre-line',
              appStore.isMemberLight ? 'text-slate-600' : 'text-white/70',
            ]"
          >
            {{ item.body }}
          </p>

          <p
            :class="[
              'mt-1.5 text-xs tabular-nums',
              appStore.isMemberLight ? 'text-slate-400' : 'text-white/45',
            ]"
          >
            {{ formatNotificationTimestamp(item.createdAt) }}
          </p>
        </button>
      </li>
    </ul>
  </div>
</template>
