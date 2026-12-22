<script setup lang="ts">
import {
  Download,
  Dumbbell,
  Home,
  LogOut,
  QrCode,
  Sparkles,
  User,
} from 'lucide-vue-next'
import { computed, type Component } from 'vue'
import { RouterLink, RouterView, useRoute, useRouter } from 'vue-router'
import NotificationBell from '@/components/NotificationBell.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import { cn } from '@/lib/utils'
import { useAppStore } from '@/stores/app'
import { useAuthStore } from '@/stores/auth'

interface MemberNavItem {
  label: string
  shortLabel: string
  to: string
  icon: Component
  exact?: boolean
  featured?: boolean
}

const route = useRoute()
const router = useRouter()
const appStore = useAppStore()
const authStore = useAuthStore()

async function handleLogout(): Promise<void> {
  await authStore.logout()
  await router.replace('/login')
}

// ĐÚNG 5 mục điều hướng dưới cùng theo thiết kế PWA Hội viên (>= 48x48px)
const bottomNavItems: MemberNavItem[] = [
  { label: 'Trang chủ', shortLabel: 'Trang chủ', to: '/member', icon: Home, exact: true },
  { label: 'Lịch tập', shortLabel: 'Lịch tập', to: '/member/workouts', icon: Dumbbell },
  {
    label: 'QR Check-in',
    shortLabel: 'QR Check-in',
    to: '/member/check-in',
    icon: QrCode,
    featured: true,
  },
  {
    label: 'AI/Dinh dưỡng',
    shortLabel: 'AI/Dinh dưỡng',
    to: '/member/nutrition',
    icon: Sparkles,
  },
  { label: 'Hồ sơ', shortLabel: 'Hồ sơ', to: '/member/profile', icon: User },
]

const pageTitle = computed<string>(() =>
  typeof route.meta.title === 'string' ? route.meta.title : 'Smart Fitness',
)

function isActive(item: MemberNavItem): boolean {
  if (item.exact) {
    return route.path === item.to
  }
  return route.path === item.to || route.path.startsWith(`${item.to}/`)
}
</script>

<template>
  <div class="flex min-h-svh flex-col bg-slate-50 text-slate-900">
    <!-- Top Header Mobile-First -->
    <header
      class="sticky top-0 z-30 flex h-16 items-center justify-between gap-3 border-b border-slate-200 bg-white/95 px-4 pt-[env(safe-area-inset-top)] backdrop-blur"
    >
      <div class="flex min-w-0 items-center gap-2.5">
        <RouterLink
          to="/"
          class="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-emerald-600 text-white"
          aria-label="Về cổng xem trước Smart Fitness"
        >
          <Dumbbell class="h-5 w-5" aria-hidden="true" />
        </RouterLink>
        <div class="min-w-0">
          <h1 class="truncate text-base font-bold leading-tight text-slate-900">
            {{ pageTitle }}
          </h1>
          <p class="truncate text-xs text-slate-500">
            {{ authStore.user?.fullName ? `${authStore.user.fullName} · Hội viên` : 'Hội viên · Smart Fitness' }}
          </p>
        </div>
      </div>

      <div class="flex shrink-0 items-center gap-1">
        <UiBadge :variant="appStore.isOnline ? 'success' : 'warning'" class="hidden sm:inline-flex">
          {{ appStore.isOnline ? 'Trực tuyến' : 'Ngoại tuyến' }}
        </UiBadge>
        <NotificationBell />
        <RouterLink
          to="/install"
          class="flex min-h-11 min-w-11 items-center justify-center rounded-xl text-slate-700 transition-colors hover:bg-slate-100"
          aria-label="Cài đặt ứng dụng PWA"
          title="Cài đặt PWA"
        >
          <Download class="h-5 w-5 text-emerald-600" aria-hidden="true" />
        </RouterLink>
        <button
          type="button"
          class="flex min-h-11 cursor-pointer items-center gap-1.5 rounded-xl px-2.5 text-sm font-medium text-red-600 transition-colors hover:bg-red-50"
          aria-label="Đăng xuất"
          title="Đăng xuất"
          @click="handleLogout"
        >
          <LogOut class="h-5 w-5" aria-hidden="true" />
          <span class="hidden sm:inline">Đăng xuất</span>
        </button>
      </div>
    </header>

    <!-- Main Scroll Area (chừa khoảng cho Bottom Navigation) -->
    <main class="mx-auto w-full max-w-2xl flex-1 px-4 py-5 pb-28">
      <RouterView />
    </main>

    <!-- Fixed Bottom Navigation — ĐÚNG 5 MỤC, mỗi mục >= 48x48px -->
    <nav
      class="fixed inset-x-0 bottom-0 z-40 border-t border-slate-200 bg-white/95 pb-[env(safe-area-inset-bottom)] shadow-[0_-4px_20px_-10px_rgba(15,23,42,0.18)] backdrop-blur"
      aria-label="Điều hướng hội viên"
    >
      <ul class="mx-auto grid max-w-2xl grid-cols-5 items-stretch">
        <li v-for="item in bottomNavItems" :key="item.to" class="flex">
          <RouterLink
            :to="item.to"
            :aria-label="item.label"
            :aria-current="isActive(item) ? 'page' : undefined"
            :class="
              cn(
                'flex min-h-14 min-w-12 flex-1 flex-col items-center justify-center gap-1 px-1 py-2 text-[11px] font-medium leading-tight transition-colors',
                item.featured
                  ? isActive(item)
                    ? 'text-emerald-700'
                    : 'text-emerald-600 hover:text-emerald-700'
                  : isActive(item)
                    ? 'text-emerald-700'
                    : 'text-slate-500 hover:text-slate-900',
              )
            "
          >
            <span
              v-if="item.featured"
              :class="
                cn(
                  'flex h-10 w-10 items-center justify-center rounded-2xl shadow-sm transition-colors',
                  isActive(item)
                    ? 'bg-emerald-700 text-white'
                    : 'bg-emerald-600 text-white',
                )
              "
            >
              <component :is="item.icon" class="h-5 w-5" aria-hidden="true" />
            </span>
            <component
              :is="item.icon"
              v-else
              class="h-5 w-5 shrink-0"
              aria-hidden="true"
            />
            <span class="max-w-full truncate text-[10px] sm:text-[11px]">{{ item.shortLabel }}</span>
          </RouterLink>
        </li>
      </ul>
    </nav>
  </div>
</template>
