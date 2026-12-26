<script setup lang="ts">
import {
  CalendarDays,
  ChevronLeft,
  CloudOff,
  Home,
  LayoutGrid,
  RefreshCw,
  User,
  Utensils,
} from 'lucide-vue-next'
import { computed, onMounted, type Component } from 'vue'
import { RouterLink, RouterView, useRoute, useRouter } from 'vue-router'
import ContextualInstallSheet from '@/modules/member-pwa/components/ContextualInstallSheet.vue'
import MemberNotificationButton from '@/modules/member-pwa/components/MemberNotificationButton.vue'
import {
  initAutoOfflineSyncListeners,
  syncPendingOfflineSetsNow,
} from '@/modules/member-pwa/useMemberWeeklyWorkout'
import { pendingSetsCount } from '@/platform/offlineDb'
import { useAppStore } from '@/stores/app'

interface MemberPillTab {
  key: string
  label: string
  to: string
  icon: Component
  exact?: boolean
  matchPrefixes?: string[]
}

const route = useRoute()
const router = useRouter()
const appStore = useAppStore()

// ĐÚNG 5 tab nổi kiểu viên thuốc theo 8 ảnh thiết kế mẫu (>= 48x48px)
const pillTabs: MemberPillTab[] = [
  {
    key: 'today',
    label: 'Hôm nay',
    to: '/member',
    icon: Home,
    exact: true,
  },
  {
    key: 'schedule',
    label: 'Lịch tập',
    to: '/member/workouts',
    icon: CalendarDays,
    matchPrefixes: ['/member/workouts', '/member/bookings', '/member/workout-player'],
  },
  {
    key: 'tools',
    label: 'Công cụ',
    to: '/member/tools',
    icon: LayoutGrid,
    matchPrefixes: ['/member/tools', '/member/exercises', '/member/check-in'],
  },
  {
    key: 'nutrition',
    label: 'Thực đơn',
    to: '/member/nutrition',
    icon: Utensils,
    matchPrefixes: ['/member/nutrition', '/member/ai-nutrition'],
  },
  {
    key: 'profile',
    label: 'Tôi',
    to: '/member/profile',
    icon: User,
    matchPrefixes: ['/member/profile', '/member/plans', '/member/chat', '/member/account'],
  },
]

const rootTabPaths = new Set([
  '/member',
  '/member/workouts',
  '/member/tools',
  '/member/nutrition',
  '/member/profile',
])

const isSubScreen = computed(() => !rootTabPaths.has(route.path))
const isNotificationsScreen = computed(() => route.path === '/member/notifications')

// Toàn bộ màn con hội viên đã dùng giao diện đồng bộ (hỗ trợ cả Nền tối & Nền sáng)
const isLegacyLightSubScreen = computed(() => false)

const pageTitle = computed<string>(() =>
  typeof route.meta.title === 'string' ? route.meta.title : 'Smart Fitness',
)

function isActive(tab: MemberPillTab): boolean {
  if (tab.exact) {
    return route.path === tab.to
  }
  if (tab.matchPrefixes?.some((p) => route.path === p || route.path.startsWith(`${p}/`))) {
    return true
  }
  return route.path === tab.to || route.path.startsWith(`${tab.to}/`)
}

function goBackSafely(): void {
  if (typeof window !== 'undefined' && window.history.length > 1) {
    router.back()
    return
  }
  void router.push('/member')
}

onMounted(() => {
  initAutoOfflineSyncListeners()
})
</script>

<template>
  <div
    :class="['sf-member-pwa flex flex-col', appStore.isMemberLight && 'sf-member-light']"
    style="
      min-height: 100dvh;
      padding-left: env(safe-area-inset-left, 0px);
      padding-right: env(safe-area-inset-right, 0px);
    "
  >
    <!-- Dải báo Chưa đồng bộ Offline (hiện ngay khi có hiệp tập nằm trong IndexedDB) -->
    <div
      v-if="pendingSetsCount > 0"
      class="sticky top-0 z-40 border-b border-amber-400/25 bg-[#1b170d]/95 px-4 py-2 backdrop-blur-md"
      :style="!isSubScreen ? 'padding-top: calc(0.5rem + env(safe-area-inset-top, 0px))' : ''"
    >
      <div class="mx-auto flex max-w-lg items-center justify-between gap-2 text-xs">
        <span class="inline-flex items-center gap-1.5 font-semibold text-amber-300">
          <CloudOff class="h-3.5 w-3.5 shrink-0" />
          <span>Chưa đồng bộ {{ pendingSetsCount }} hiệp tập (đã lưu an toàn trên máy)</span>
        </span>
        <button
          type="button"
          class="inline-flex min-h-8 cursor-pointer items-center gap-1 rounded-full bg-amber-300/20 px-3 py-1 font-bold text-amber-200 transition hover:bg-amber-300/30"
          @click="syncPendingOfflineSetsNow()"
        >
          <RefreshCw class="h-3 w-3" />
          <span>Đồng bộ</span>
        </button>
      </div>
    </div>

    <!-- Header Màn Con: chế độ Standalone không có thanh trình duyệt -> màn con NÀO cũng có nút Quay lại (<) >= 48x48px -->
    <header
      v-if="isSubScreen"
      :class="[
        'sticky top-0 z-30 border-b px-4 pb-3 backdrop-blur-xl',
        appStore.isMemberLight
          ? isNotificationsScreen
            ? 'border-slate-200/85 bg-white/95'
            : 'border-slate-200/80 bg-[#f4f6f9]/92'
          : 'border-white/8 bg-[#0b0e11]/90',
      ]"
      style="padding-top: calc(0.75rem + env(safe-area-inset-top, 0px))"
    >
      <!-- Bố cục cân đối kiểu di động cho trang Thông báo (< ở trái, Thông báo chính giữa) -->
      <div
        v-if="isNotificationsScreen"
        class="mx-auto grid max-w-lg grid-cols-[3rem_1fr_3rem] items-center gap-2"
      >
        <button
          type="button"
          :class="[
            'flex h-11 w-11 cursor-pointer items-center justify-center rounded-full transition',
            appStore.isMemberLight
              ? 'text-slate-800 hover:bg-slate-100'
              : 'border border-white/12 bg-[#161b22] text-white hover:border-[#c8f135]/50 hover:bg-[#1d242e]',
          ]"
          aria-label="Quay lại màn trước"
          @click="goBackSafely"
        >
          <ChevronLeft class="h-6 w-6" aria-hidden="true" />
        </button>

        <h1
          :class="[
            'truncate text-center text-lg font-bold tracking-tight',
            appStore.isMemberLight ? 'text-slate-900' : 'text-white',
          ]"
        >
          {{ pageTitle }}
        </h1>

        <div class="h-11 w-11" aria-hidden="true" />
      </div>

      <!-- Bố cục chuẩn cho các màn con khác -->
      <div v-else class="mx-auto flex max-w-lg items-center justify-between gap-3">
        <div class="flex min-w-0 items-center gap-3">
          <button
            type="button"
            class="flex h-12 w-12 shrink-0 cursor-pointer items-center justify-center rounded-full border border-white/12 bg-[#161b22] text-white transition hover:border-[#c8f135]/50 hover:bg-[#1d242e]"
            aria-label="Quay lại màn trước"
            @click="goBackSafely"
          >
            <ChevronLeft class="h-6 w-6" aria-hidden="true" />
          </button>
          <h1 class="truncate text-xl font-extrabold tracking-tight text-white">
            {{ pageTitle }}
          </h1>
        </div>

        <MemberNotificationButton />
      </div>
    </header>

    <!-- Vùng nội dung chính -->
    <main
      class="mx-auto w-full flex-1"
      :class="isLegacyLightSubScreen ? 'max-w-2xl px-3 pt-4' : 'max-w-lg px-4'"
      :style="{
        paddingTop: !isSubScreen ? 'calc(1rem + env(safe-area-inset-top, 0px))' : undefined,
        paddingBottom: isNotificationsScreen
          ? 'calc(1.5rem + env(safe-area-inset-bottom, 0px))'
          : 'calc(6.75rem + env(safe-area-inset-bottom, 0px))',
      }"
    >
      <div
        v-if="isLegacyLightSubScreen"
        class="rounded-3xl bg-slate-50 p-4 text-slate-900 shadow-2xl sm:p-5"
      >
        <RouterView />
      </div>
      <RouterView v-else />
    </main>

    <!-- Thanh Tab Nổi Viên Thuốc 5 Mục (ẩn trên trang Thông báo chuyên dụng để giống hệt thiết kế mẫu) -->
    <div
      v-if="!isNotificationsScreen"
      class="pointer-events-none fixed inset-x-0 bottom-0 z-40 flex justify-center px-4"
      style="padding-bottom: calc(0.75rem + env(safe-area-inset-bottom, 0px))"
    >
      <nav
        aria-label="Điều hướng hội viên"
        :class="[
          'pointer-events-auto flex w-full max-w-md items-center justify-between gap-1 rounded-full border p-1.5 backdrop-blur-xl',
          appStore.isMemberLight
            ? 'border-slate-200/90 bg-white/95 shadow-[0_12px_32px_rgba(15,23,42,0.12)]'
            : 'border-white/12 bg-[#141920]/92 shadow-[0_12px_36px_rgba(0,0,0,0.72)]',
        ]"
      >
        <RouterLink
          v-for="tab in pillTabs"
          :key="tab.key"
          :to="tab.to"
          :aria-label="tab.label"
          :aria-current="isActive(tab) ? 'page' : undefined"
          :class="[
            'flex min-h-12 cursor-pointer items-center justify-center gap-2 rounded-full transition-all duration-200 select-none',
            isActive(tab)
              ? appStore.isMemberLight
                ? 'bg-[#c8f135] px-4 text-sm font-extrabold text-[#0b0e11] shadow-[0_4px_14px_rgba(132,204,22,0.35)]'
                : 'bg-[#c8f135] px-4 text-sm font-extrabold text-[#0b0e11] shadow-[0_0_22px_rgba(200,241,53,0.35)]'
              : appStore.isMemberLight
                ? 'min-w-12 flex-1 text-slate-500 hover:bg-slate-100 hover:text-slate-900'
                : 'min-w-12 flex-1 text-white/65 hover:bg-white/6 hover:text-white',
          ]"
        >
          <component :is="tab.icon" class="h-5 w-5 shrink-0" aria-hidden="true" />
          <span v-if="isActive(tab)" class="whitespace-nowrap">{{ tab.label }}</span>
        </RouterLink>
      </nav>
    </div>

    <!-- Bảng trượt mời cài đặt PWA ngữ cảnh (chỉ hiện sau buổi tập đầu hoặc khi bật nhắc nhở) -->
    <ContextualInstallSheet />
  </div>
</template>
