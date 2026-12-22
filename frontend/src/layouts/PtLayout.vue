<script setup lang="ts">
import {
  CalendarDays,
  ClipboardList,
  Download,
  Dumbbell,
  Home,
  LogOut,
  MessageSquare,
  Users,
  Wallet,
} from 'lucide-vue-next'
import { computed, type Component } from 'vue'
import { RouterLink, RouterView, useRoute, useRouter } from 'vue-router'
import NotificationBell from '@/components/NotificationBell.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import { cn } from '@/lib/utils'
import { useAppStore } from '@/stores/app'
import { useAuthStore } from '@/stores/auth'

interface NavItem {
  label: string
  to: string
  icon: Component
}

const route = useRoute()
const router = useRouter()
const appStore = useAppStore()
const authStore = useAuthStore()

async function handleLogout(): Promise<void> {
  await authStore.logout()
  await router.replace('/login')
}

const navItems: NavItem[] = [
  { label: 'Lịch dạy', to: '/pt/schedule', icon: CalendarDays },
  { label: 'Hội viên', to: '/pt/members', icon: Users },
  { label: 'Giáo án', to: '/pt/plans', icon: ClipboardList },
  { label: 'Chat', to: '/pt/chat', icon: MessageSquare },
  { label: 'Thu nhập', to: '/pt/earnings', icon: Wallet },
]

const pageTitle = computed<string>(() =>
  typeof route.meta.title === 'string' ? route.meta.title : 'Huấn luyện viên',
)

function isActive(to: string): boolean {
  return route.path === to || route.path.startsWith(`${to}/`)
}
</script>

<template>
  <div class="flex min-h-svh bg-slate-50 text-slate-900">
    <!-- Desktop Sidebar -->
    <aside
      class="hidden w-64 shrink-0 flex-col border-r border-slate-200 bg-slate-900 text-slate-100 md:flex"
      aria-label="Điều hướng huấn luyện viên"
    >
      <RouterLink
        to="/pt"
        class="flex h-16 items-center gap-3 border-b border-slate-800 px-5 transition-colors hover:bg-slate-800/60"
      >
        <div
          class="flex h-9 w-9 items-center justify-center rounded-xl bg-amber-500 text-slate-950"
        >
          <Dumbbell class="h-5 w-5" aria-hidden="true" />
        </div>
        <div class="min-w-0">
          <p class="truncate text-sm font-bold tracking-tight text-white">Smart Fitness</p>
          <p class="truncate text-xs text-slate-400">Huấn luyện viên (PT)</p>
        </div>
      </RouterLink>

      <nav class="flex-1 space-y-1 p-3">
        <RouterLink
          v-for="item in navItems"
          :key="item.to"
          :to="item.to"
          :aria-current="isActive(item.to) ? 'page' : undefined"
          :class="
            cn(
              'flex min-h-12 items-center gap-3 rounded-xl px-3.5 py-2.5 text-sm font-medium transition-colors',
              isActive(item.to)
                ? 'bg-amber-500 text-slate-950 shadow-xs'
                : 'text-slate-300 hover:bg-slate-800 hover:text-white',
            )
          "
        >
          <component :is="item.icon" class="h-5 w-5 shrink-0" aria-hidden="true" />
          <span class="truncate">{{ item.label }}</span>
        </RouterLink>
      </nav>

      <div class="space-y-1 border-t border-slate-800 p-3">
        <RouterLink
          to="/install"
          class="flex min-h-11 items-center gap-3 rounded-xl px-3.5 py-2.5 text-sm font-medium text-emerald-300 transition-colors hover:bg-slate-800"
        >
          <Download class="h-5 w-5 shrink-0" aria-hidden="true" />
          <span>Cài đặt PWA</span>
        </RouterLink>
        <RouterLink
          to="/"
          class="flex min-h-11 items-center gap-3 rounded-xl px-3.5 py-2.5 text-sm font-medium text-slate-300 transition-colors hover:bg-slate-800"
        >
          <Home class="h-5 w-5 shrink-0" aria-hidden="true" />
          <span>Cổng xem trước</span>
        </RouterLink>
        <button
          type="button"
          class="flex min-h-11 w-full cursor-pointer items-center gap-3 rounded-xl px-3.5 py-2.5 text-left text-sm font-medium text-red-300 transition-colors hover:bg-slate-800 hover:text-red-200"
          @click="handleLogout"
        >
          <LogOut class="h-5 w-5 shrink-0" aria-hidden="true" />
          <span>Đăng xuất</span>
        </button>
      </div>
    </aside>

    <!-- Content Area -->
    <div class="flex min-w-0 flex-1 flex-col">
      <header
        class="sticky top-0 z-30 flex h-16 items-center justify-between gap-3 border-b border-slate-200 bg-white/95 px-4 backdrop-blur md:px-8"
      >
        <div class="flex min-w-0 items-center gap-2.5">
          <RouterLink
            to="/pt"
            class="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-amber-500 text-slate-950 md:hidden"
            aria-label="Tổng quan PT"
          >
            <Dumbbell class="h-5 w-5" aria-hidden="true" />
          </RouterLink>
          <h1 class="truncate text-lg font-bold tracking-tight text-slate-900">
            {{ pageTitle }}
          </h1>
        </div>

        <div class="flex shrink-0 items-center gap-2">
          <span
            v-if="authStore.user?.fullName"
            class="hidden max-w-40 truncate text-sm font-medium text-slate-700 lg:inline"
          >
            {{ authStore.user.fullName }}
          </span>
          <UiBadge :variant="appStore.isOnline ? 'success' : 'warning'">
            {{ appStore.isOnline ? 'Trực tuyến' : 'Ngoại tuyến' }}
          </UiBadge>
          <NotificationBell />
          <RouterLink
            to="/install"
            class="flex min-h-12 min-w-12 items-center justify-center rounded-xl text-slate-700 hover:bg-slate-100 md:min-h-10 md:min-w-0 md:gap-2 md:border md:border-slate-200 md:px-3 md:text-sm md:font-medium"
            aria-label="Cài đặt PWA"
          >
            <Download class="h-5 w-5 text-emerald-600 md:h-4 md:w-4" aria-hidden="true" />
            <span class="hidden md:inline">Cài đặt PWA</span>
          </RouterLink>
          <button
            type="button"
            class="flex min-h-11 cursor-pointer items-center gap-1.5 rounded-xl border border-slate-200 bg-white px-2.5 text-sm font-medium text-red-600 hover:bg-red-50 md:min-h-10 md:rounded-lg md:px-3"
            aria-label="Đăng xuất"
            @click="handleLogout"
          >
            <LogOut class="h-4 w-4" aria-hidden="true" />
            <span class="hidden sm:inline">Đăng xuất</span>
          </button>
        </div>
      </header>

      <main class="mx-auto w-full max-w-5xl flex-1 p-4 pb-28 md:p-6 md:pb-8 lg:p-8">
        <RouterView />
      </main>
    </div>

    <!-- Mobile Bottom Navigation -->
    <nav
      class="fixed inset-x-0 bottom-0 z-40 border-t border-slate-200 bg-white/95 pb-[env(safe-area-inset-bottom)] backdrop-blur md:hidden"
      aria-label="Điều hướng huấn luyện viên di động"
    >
      <ul class="grid grid-cols-5">
        <li v-for="item in navItems" :key="item.to" class="flex">
          <RouterLink
            :to="item.to"
            :aria-current="isActive(item.to) ? 'page' : undefined"
            :class="
              cn(
                'flex min-h-14 min-w-12 flex-1 flex-col items-center justify-center gap-1 px-1 py-2 text-[11px] font-medium transition-colors',
                isActive(item.to) ? 'text-amber-700' : 'text-slate-500 hover:text-slate-900',
              )
            "
          >
            <component :is="item.icon" class="h-5 w-5 shrink-0" aria-hidden="true" />
            <span class="truncate">{{ item.label }}</span>
          </RouterLink>
        </li>
      </ul>
    </nav>
  </div>
</template>
