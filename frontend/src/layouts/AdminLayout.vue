<script setup lang="ts">
import {
  CreditCard,
  Download,
  Dumbbell,
  Home,
  LayoutDashboard,
  LogOut,
  Menu,
  ShieldCheck,
  UserCog,
  Users,
  Wallet,
  X,
} from 'lucide-vue-next'
import { computed, ref, type Component } from 'vue'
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
  exact?: boolean
}

const route = useRoute()
const router = useRouter()
const appStore = useAppStore()
const authStore = useAuthStore()
const mobileMenuOpen = ref(false)

async function handleLogout(): Promise<void> {
  mobileMenuOpen.value = false
  await authStore.logout()
  await router.replace('/login')
}

const navItems: NavItem[] = [
  { label: 'Tổng quan', to: '/admin', icon: LayoutDashboard, exact: true },
  { label: 'Hội viên', to: '/admin/members', icon: Users },
  { label: 'Nhân sự', to: '/admin/staff', icon: UserCog },
  { label: 'Gói tập', to: '/admin/plans', icon: CreditCard },
  { label: 'Thiết bị', to: '/admin/equipment', icon: Dumbbell },
  { label: 'Bảng lương', to: '/admin/payroll', icon: Wallet },
]

const pageTitle = computed<string>(() =>
  typeof route.meta.title === 'string' ? route.meta.title : 'Quản trị hệ thống',
)

function isActive(item: NavItem): boolean {
  if (item.exact) {
    return route.path === item.to
  }
  return route.path === item.to || route.path.startsWith(`${item.to}/`)
}
</script>

<template>
  <div class="flex min-h-svh bg-slate-50 text-slate-900">
    <!-- Sidebar Desktop -->
    <aside
      class="hidden w-64 shrink-0 flex-col border-r border-slate-200 bg-slate-950 text-slate-100 lg:flex"
      aria-label="Điều hướng quản trị"
    >
      <div class="flex h-16 items-center gap-3 border-b border-slate-800 px-5">
        <div
          class="flex h-9 w-9 items-center justify-center rounded-xl bg-emerald-500 text-slate-950"
        >
          <ShieldCheck class="h-5 w-5" aria-hidden="true" />
        </div>
        <div class="min-w-0">
          <p class="truncate text-sm font-bold tracking-tight text-white">Smart Fitness</p>
          <p class="truncate text-xs text-slate-400">Quản trị viên (Admin)</p>
        </div>
      </div>

      <nav class="flex-1 space-y-1 p-3">
        <RouterLink
          v-for="item in navItems"
          :key="item.to"
          :to="item.to"
          :aria-current="isActive(item) ? 'page' : undefined"
          :class="
            cn(
              'flex min-h-11 items-center gap-3 rounded-xl px-3.5 py-2.5 text-sm font-medium transition-colors',
              isActive(item)
                ? 'bg-emerald-500 text-slate-950 shadow-xs'
                : 'text-slate-300 hover:bg-slate-800/80 hover:text-white',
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
          class="flex min-h-11 items-center gap-3 rounded-xl px-3.5 py-2.5 text-sm font-medium text-emerald-300 transition-colors hover:bg-slate-800 hover:text-emerald-200"
        >
          <Download class="h-5 w-5 shrink-0" aria-hidden="true" />
          <span>Cài đặt PWA</span>
        </RouterLink>
        <RouterLink
          to="/"
          class="flex min-h-11 items-center gap-3 rounded-xl px-3.5 py-2.5 text-sm font-medium text-slate-300 transition-colors hover:bg-slate-800 hover:text-white"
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

    <!-- Mobile Drawer -->
    <div v-if="mobileMenuOpen" class="fixed inset-0 z-50 flex lg:hidden">
      <button
        type="button"
        class="fixed inset-0 bg-slate-950/60"
        aria-label="Đóng menu"
        @click="mobileMenuOpen = false"
      />
      <aside
        class="relative flex w-72 max-w-[85vw] flex-col bg-slate-950 text-slate-100 shadow-xl"
        aria-label="Menu quản trị di động"
      >
        <div class="flex h-16 items-center justify-between border-b border-slate-800 px-5">
          <div class="flex items-center gap-2.5">
            <ShieldCheck class="h-5 w-5 text-emerald-400" aria-hidden="true" />
            <span class="text-sm font-bold text-white">Smart Fitness · Admin</span>
          </div>
          <button
            type="button"
            class="flex h-10 w-10 items-center justify-center rounded-lg text-slate-300 hover:bg-slate-800"
            aria-label="Đóng điều hướng"
            @click="mobileMenuOpen = false"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <nav class="flex-1 space-y-1 p-3">
          <RouterLink
            v-for="item in navItems"
            :key="item.to"
            :to="item.to"
            :aria-current="isActive(item) ? 'page' : undefined"
            :class="
              cn(
                'flex min-h-12 items-center gap-3 rounded-xl px-3.5 py-2.5 text-sm font-medium transition-colors',
                isActive(item)
                  ? 'bg-emerald-500 text-slate-950'
                  : 'text-slate-300 hover:bg-slate-800 hover:text-white',
              )
            "
            @click="mobileMenuOpen = false"
          >
            <component :is="item.icon" class="h-5 w-5 shrink-0" aria-hidden="true" />
            <span>{{ item.label }}</span>
          </RouterLink>
        </nav>

        <div class="space-y-1 border-t border-slate-800 p-3">
          <RouterLink
            to="/install"
            class="flex min-h-12 items-center gap-3 rounded-xl px-3.5 py-2.5 text-sm font-medium text-emerald-300 hover:bg-slate-800"
            @click="mobileMenuOpen = false"
          >
            <Download class="h-5 w-5 shrink-0" aria-hidden="true" />
            <span>Cài đặt PWA</span>
          </RouterLink>
          <RouterLink
            to="/"
            class="flex min-h-12 items-center gap-3 rounded-xl px-3.5 py-2.5 text-sm font-medium text-slate-300 hover:bg-slate-800"
            @click="mobileMenuOpen = false"
          >
            <Home class="h-5 w-5 shrink-0" aria-hidden="true" />
            <span>Cổng xem trước</span>
          </RouterLink>
          <button
            type="button"
            class="flex min-h-12 w-full cursor-pointer items-center gap-3 rounded-xl px-3.5 py-2.5 text-left text-sm font-medium text-red-300 hover:bg-slate-800"
            @click="handleLogout"
          >
            <LogOut class="h-5 w-5 shrink-0" aria-hidden="true" />
            <span>Đăng xuất</span>
          </button>
        </div>
      </aside>
    </div>

    <!-- Main Area -->
    <div class="flex min-w-0 flex-1 flex-col">
      <header
        class="sticky top-0 z-30 flex h-16 items-center justify-between gap-4 border-b border-slate-200 bg-white/95 px-4 backdrop-blur lg:px-8"
      >
        <div class="flex min-w-0 items-center gap-3">
          <button
            type="button"
            class="flex h-10 w-10 shrink-0 items-center justify-center rounded-lg border border-slate-200 text-slate-700 hover:bg-slate-100 lg:hidden"
            aria-label="Mở menu quản trị"
            @click="mobileMenuOpen = true"
          >
            <Menu class="h-5 w-5" aria-hidden="true" />
          </button>
          <h1 class="truncate text-lg font-bold tracking-tight text-slate-900">
            {{ pageTitle }}
          </h1>
        </div>

        <div class="flex shrink-0 items-center gap-2.5">
          <span
            v-if="authStore.user?.fullName"
            class="hidden max-w-44 truncate text-sm font-medium text-slate-700 md:inline"
          >
            {{ authStore.user.fullName }}
          </span>
          <UiBadge :variant="appStore.isOnline ? 'success' : 'warning'">
            {{ appStore.isOnline ? 'Trực tuyến' : 'Ngoại tuyến' }}
          </UiBadge>
          <NotificationBell />
          <RouterLink
            to="/install"
            class="hidden min-h-10 items-center gap-2 rounded-lg border border-slate-200 bg-slate-50 px-3 text-sm font-medium text-slate-700 transition-colors hover:bg-slate-100 sm:inline-flex"
          >
            <Download class="h-4 w-4 text-emerald-600" aria-hidden="true" />
            <span>Cài đặt PWA</span>
          </RouterLink>
          <button
            type="button"
            class="inline-flex min-h-10 cursor-pointer items-center gap-1.5 rounded-lg border border-slate-200 bg-white px-3 text-sm font-medium text-red-600 transition-colors hover:bg-red-50"
            @click="handleLogout"
          >
            <LogOut class="h-4 w-4" aria-hidden="true" />
            <span class="hidden sm:inline">Đăng xuất</span>
          </button>
        </div>
      </header>

      <main class="mx-auto w-full max-w-6xl flex-1 p-4 sm:p-6 lg:p-8">
        <RouterView />
      </main>
    </div>
  </div>
</template>
