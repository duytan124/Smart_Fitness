<script setup lang="ts">
import {
  ArrowRight,
  Clock,
  Download,
  Dumbbell,
  LogIn,
  ShieldCheck,
  Smartphone,
  Store,
  UserPlus,
  Wifi,
  WifiOff,
} from 'lucide-vue-next'
import { computed, type Component } from 'vue'
import { RouterLink } from 'vue-router'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import { APP_TIMEZONE, formatDateVi, formatTimeVi, formatVnd } from '@/platform/format'
import { useAppStore } from '@/stores/app'

interface RoleCard {
  key: string
  title: string
  subtitle: string
  description: string
  to: string
  icon: Component
  accentClass: string
  badgeText: string
}

const appStore = useAppStore()
const now = computed(() => new Date())

const roleCards: RoleCard[] = [
  {
    key: 'admin',
    title: 'Quản trị viên (Admin)',
    subtitle: 'Giao diện máy tính',
    description:
      'Quản lý hội viên, nhân sự, gói tập, thiết bị, bảng lương và chỉ số vận hành phòng tập.',
    to: '/admin',
    icon: ShieldCheck,
    accentClass: 'bg-slate-900 text-emerald-400',
    badgeText: 'Thanh bên máy tính',
  },
  {
    key: 'staff',
    title: 'Lễ tân (Staff)',
    subtitle: 'Quầy giao dịch',
    description:
      'Quét QR Check-in nhanh, thu tiền mặt tại quầy, xử lý bảo lưu và đối soát cuối ngày.',
    to: '/staff',
    icon: Store,
    accentClass: 'bg-sky-600 text-white',
    badgeText: 'Quầy máy tính',
  },
  {
    key: 'pt',
    title: 'Huấn luyện viên (PT)',
    subtitle: 'PWA đa thiết bị',
    description:
      'Quản lý lịch dạy, theo dõi hội viên phụ trách, soạn giáo án, chat trực tiếp và xem thu nhập.',
    to: '/pt',
    icon: Dumbbell,
    accentClass: 'bg-amber-500 text-slate-950',
    badgeText: 'PWA đa thiết bị',
  },
  {
    key: 'member',
    title: 'Hội viên (Member)',
    subtitle: 'PWA ưu tiên di động',
    description:
      'Trang chủ cá nhân, lịch tập ngoại tuyến, QR Check-in động, AI/Dinh dưỡng và hồ sơ thể trạng.',
    to: '/member',
    icon: Smartphone,
    accentClass: 'bg-emerald-600 text-white',
    badgeText: 'Thanh dưới 5 mục',
  },
]
</script>

<template>
  <div class="min-h-svh bg-slate-50 text-slate-900">
    <!-- Hero Header -->
    <header class="border-b border-slate-200 bg-slate-950 text-slate-50">
      <div class="mx-auto max-w-6xl px-4 py-10 sm:px-6 sm:py-14 lg:px-8">
        <div class="flex flex-col gap-6 lg:flex-row lg:items-center lg:justify-between">
          <div class="max-w-2xl space-y-4">
            <div class="flex flex-wrap items-center gap-2.5">
              <div
                class="flex h-10 w-10 items-center justify-center rounded-xl bg-emerald-500 text-slate-950"
              >
                <Dumbbell class="h-5 w-5" aria-hidden="true" />
              </div>
              <span class="text-sm font-semibold tracking-wide text-emerald-400">
                SMART FITNESS · M0 PWA SHELL
              </span>
              <UiBadge
                :variant="appStore.isOnline ? 'success' : 'warning'"
                class="border-slate-700 bg-slate-900 text-slate-100"
              >
                <Wifi v-if="appStore.isOnline" class="h-3.5 w-3.5 text-emerald-400" aria-hidden="true" />
                <WifiOff v-else class="h-3.5 w-3.5 text-amber-400" aria-hidden="true" />
                <span>{{ appStore.isOnline ? 'Trực tuyến' : 'Ngoại tuyến' }}</span>
              </UiBadge>
            </div>

            <h1 class="text-3xl font-extrabold tracking-tight text-white sm:text-4xl">
              Nền tảng quản lý phòng tập &amp; đồng hành luyện tập
            </h1>

            <p class="text-base leading-relaxed text-slate-300">
              Hệ thống xác thực, phân quyền 4 vai trò và bảo mật phiên đăng nhập đã sẵn sàng.
              Đăng nhập hoặc tạo tài khoản hội viên để bắt đầu sử dụng.
            </p>
          </div>

          <div class="flex flex-col gap-3 sm:flex-row lg:flex-col">
            <UiButton as-child size="mobile" class="w-full sm:w-auto">
              <RouterLink to="/login">
                <LogIn class="h-5 w-5" aria-hidden="true" />
                <span>Đăng nhập</span>
              </RouterLink>
            </UiButton>
            <UiButton
              as-child
              variant="outline"
              size="mobile"
              class="w-full border-emerald-500/60 bg-emerald-950/60 text-emerald-200 hover:bg-emerald-900/70 hover:text-white sm:w-auto"
            >
              <RouterLink to="/register">
                <UserPlus class="h-5 w-5" aria-hidden="true" />
                <span>Đăng ký hội viên</span>
              </RouterLink>
            </UiButton>
            <UiButton
              as-child
              variant="outline"
              size="mobile"
              class="w-full border-slate-700 bg-slate-900 text-slate-100 hover:bg-slate-800 hover:text-white sm:w-auto"
            >
              <RouterLink to="/install">
                <Download class="h-5 w-5" aria-hidden="true" />
                <span>Hướng dẫn cài PWA</span>
              </RouterLink>
            </UiButton>
          </div>
        </div>
      </div>
    </header>

    <!-- Main Content -->
    <main class="mx-auto max-w-6xl space-y-8 px-4 py-8 sm:px-6 lg:px-8">
      <!-- Role Cards -->
      <section class="space-y-4" aria-labelledby="role-shells-heading">
        <div class="flex flex-col gap-1 sm:flex-row sm:items-end sm:justify-between">
          <div>
            <h2 id="role-shells-heading" class="text-xl font-bold tracking-tight text-slate-900">
              Chọn khung giao diện theo vai trò
            </h2>
            <p class="text-sm text-slate-600">
              Xem nhanh cấu trúc điều hướng và kiểm tra khả năng tương thích thiết bị.
            </p>
          </div>
        </div>

        <div class="grid gap-4 sm:grid-cols-2 lg:gap-5">
          <UiCard
            v-for="role in roleCards"
            :key="role.key"
            class="flex h-full flex-col transition-shadow hover:shadow-md"
          >
            <div class="flex flex-1 flex-col gap-4">
              <div class="flex items-start justify-between gap-3">
                <div
                  :class="['flex h-12 w-12 shrink-0 items-center justify-center rounded-2xl', role.accentClass]"
                >
                  <component :is="role.icon" class="h-6 w-6" aria-hidden="true" />
                </div>
                <UiBadge variant="secondary">{{ role.badgeText }}</UiBadge>
              </div>

              <div class="space-y-1">
                <h3 class="text-lg font-bold text-slate-900">{{ role.title }}</h3>
                <p class="text-xs font-medium uppercase tracking-wide text-slate-500">
                  {{ role.subtitle }}
                </p>
              </div>

              <p class="flex-1 text-sm leading-relaxed text-slate-600">
                {{ role.description }}
              </p>

              <UiButton as-child variant="outline" size="mobile" class="w-full justify-between">
                <RouterLink :to="role.to">
                  <span>Truy cập giao diện</span>
                  <ArrowRight class="h-4 w-4" aria-hidden="true" />
                </RouterLink>
              </UiButton>
            </div>
          </UiCard>
        </div>
      </section>

      <!-- Localization Summary Strip -->
      <section aria-label="Cấu hình bản địa hóa">
        <UiCard class="bg-white">
          <div class="flex flex-col gap-4 sm:flex-row sm:items-center sm:justify-between">
            <div class="flex items-start gap-3">
              <div
                class="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-emerald-50 text-emerald-700"
              >
                <Clock class="h-5 w-5" aria-hidden="true" />
              </div>
              <div class="space-y-0.5">
                <p class="text-sm font-semibold text-slate-900">Chuẩn hiển thị Việt Nam</p>
                <p class="text-xs text-slate-600">
                  Múi giờ {{ APP_TIMEZONE }} · Ngày {{ formatDateVi(now) }} · Giờ
                  {{ formatTimeVi(now) }} · Ví dụ tiền tệ: {{ formatVnd(1500000) }}
                </p>
              </div>
            </div>
            <UiBadge variant="outline">Sẵn sàng mở rộng Capacitor</UiBadge>
          </div>
        </UiCard>
      </section>
    </main>
  </div>
</template>
