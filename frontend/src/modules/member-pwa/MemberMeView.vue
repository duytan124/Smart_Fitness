<script setup lang="ts">
import {
  Bell,
  CalendarClock,
  ChevronRight,
  CreditCard,
  Download,
  FileText,
  Flame,
  LogOut,
  MessageSquare,
  Moon,
  Printer,
  QrCode,
  Settings,
  Sun,
  Trophy,
  UserCog,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import { RouterLink, useRouter } from 'vue-router'
import { getStandaloneState, requestContextualInstallPrompt } from '@/platform/pwa'
import { storagePersisted } from '@/platform/offlineDb'
import { getMySubscriptionsApi, SUBSCRIPTION_STATUS_LABELS } from '@/services/billingApi'
import { useAppStore } from '@/stores/app'
import { useAuthStore } from '@/stores/auth'
import MemberBottomSheet from './components/MemberBottomSheet.vue'
import { useMemberWeeklyWorkout } from './useMemberWeeklyWorkout'

const router = useRouter()
const appStore = useAppStore()
const authStore = useAuthStore()
const standalone = getStandaloneState()
const { progress, loadWeeklyBundle } = useMemberWeeklyWorkout()

const settingsOpen = ref(false)
const reportOpen = ref(false)
const gateStatusLabel = ref('Đang kiểm tra...')

const displayName = computed(() => authStore.user?.fullName?.trim() || 'Bạn')

const avatarInitials = computed(() => {
  const parts = displayName.value.split(/\s+/).filter(Boolean)
  if (parts.length === 0) return 'HV'
  if (parts.length === 1) return (parts[0] ?? 'HV').slice(0, 2).toUpperCase()
  const first = parts[0]?.[0] ?? 'H'
  const last = parts[parts.length - 1]?.[0] ?? 'V'
  return `${first}${last}`.toUpperCase()
})

const totalSessionsCount = computed(() => progress.value?.recentSessions.length ?? 0)

const totalVolumeKg = computed(() => {
  const sum = (progress.value?.recentSessions ?? []).reduce(
    (acc, s) => acc + (s.totalVolumeKg || 0),
    0,
  )
  return Math.round(sum)
})

const streakDays = computed(() => progress.value?.streak.currentStreak ?? 0)

const weeklyVolumeBars = computed(() => {
  const sessions = progress.value?.recentSessions ?? []
  const now = Date.now()
  const buckets = Array.from({ length: 8 }, (_, idx) => ({
    label: `T${idx + 1}`,
    volume: 0,
  }))

  for (const s of sessions) {
    const dt = new Date(s.startedAt).getTime()
    if (Number.isNaN(dt)) continue
    const weeksAgo = Math.floor((now - dt) / (7 * 24 * 3600 * 1000))
    if (weeksAgo >= 0 && weeksAgo < 8) {
      const bucketIdx = 7 - weeksAgo
      const b = buckets[bucketIdx]
      if (b) {
        b.volume += Math.round(s.totalVolumeKg || 0)
      }
    }
  }

  const maxVal = Math.max(100, ...buckets.map((b) => b.volume))
  return {
    maxVal,
    items: buckets.map((b) => ({
      ...b,
      heightPct: Math.max(4, Math.round((b.volume / maxVal) * 100)),
    })),
  }
})

const personalRecords = computed(() =>
  (progress.value?.exerciseProgress ?? [])
    .filter((item) => item.bestWeightKg > 0)
    .sort((a, b) => b.bestWeightKg - a.bestWeightKg)
    .slice(0, 5),
)

function formatNumberVi(n: number): string {
  return new Intl.NumberFormat('vi-VN').format(n)
}

function triggerPrintReport(): void {
  if (typeof window !== 'undefined') {
    window.print()
  }
}

async function handleLogout(): Promise<void> {
  settingsOpen.value = false
  await authStore.logout()
  await router.replace('/login')
}

onMounted(() => {
  if (authStore.user?.id) {
    void loadWeeklyBundle(authStore.user.id)
  }
  getMySubscriptionsApi()
    .then((res) => {
      gateStatusLabel.value =
        SUBSCRIPTION_STATUS_LABELS[res.currentGateStatus] ?? res.currentGateStatus
    })
    .catch(() => {
      gateStatusLabel.value = 'Hội viên'
    })
})
</script>

<template>
  <div class="space-y-5">
    <!-- Top Header: Avatar + Tên + Cài đặt (Image #7) -->
    <div class="flex items-center justify-between gap-2.5 pt-1">
      <div class="flex min-w-0 items-center gap-3">
        <div
          class="flex h-13 w-13 shrink-0 items-center justify-center rounded-full bg-gradient-to-br from-[#c8f135] via-[#9fd856] to-[#8364e8] text-base font-black text-[#0b0e11]"
        >
          {{ avatarInitials }}
        </div>
        <div class="min-w-0">
          <h1 class="truncate text-lg font-extrabold text-white sm:text-2xl">{{ displayName }}</h1>
          <p class="mt-0.5 text-[11px] font-bold tracking-[0.12em] text-white/55 uppercase">
            HỒ SƠ CỦA TÔI · {{ gateStatusLabel }}
          </p>
        </div>
      </div>

      <button
        type="button"
        class="inline-flex min-h-11 shrink-0 cursor-pointer items-center gap-1.5 rounded-full border border-white/12 bg-[#161b22] px-3.5 py-2 text-xs font-bold text-white transition hover:border-[#c8f135]/50"
        @click="settingsOpen = true"
      >
        <Settings class="h-4 w-4" />
        <span>Cài đặt</span>
      </button>
    </div>

    <!-- Bento 2 cột: TỔNG BUỔI & KHỐI LƯỢNG (Image #7) -->
    <div class="grid grid-cols-2 gap-3">
      <div class="rounded-[1.75rem] border border-white/8 bg-[#14181e] p-5">
        <p class="text-xs font-bold tracking-[0.14em] text-white/55 uppercase">TỔNG BUỔI</p>
        <p class="mt-2 text-4xl font-black text-white tabular-nums">
          {{ formatNumberVi(totalSessionsCount) }}
        </p>
        <p class="mt-1 text-sm text-white/60">buổi</p>
      </div>

      <div class="rounded-[1.75rem] border border-white/8 bg-[#14181e] p-5">
        <p class="text-xs font-bold tracking-[0.14em] text-white/55 uppercase">KHỐI LƯỢNG</p>
        <p class="mt-2 text-4xl font-black text-white tabular-nums">
          {{ formatNumberVi(totalVolumeKg) }}
        </p>
        <p class="mt-1 text-sm text-white/60">kg</p>
      </div>
    </div>

    <!-- Thẻ CHUỖI TẬP (Image #7) -->
    <div
      class="flex items-center justify-between gap-4 rounded-[1.75rem] border border-white/8 bg-[#14181e] px-5 py-4"
    >
      <div>
        <p class="text-xs font-bold tracking-[0.14em] text-white/55 uppercase">CHUỖI TẬP</p>
        <p class="mt-1 text-3xl font-black text-white tabular-nums">{{ streakDays }} ngày</p>
      </div>
      <div
        class="flex h-12 w-12 shrink-0 items-center justify-center rounded-2xl bg-[#c8f135]/12 text-[#c8f135]"
      >
        <Flame class="h-7 w-7" />
      </div>
    </div>

    <!-- Báo cáo tập luyện (PDF) (Image #7) -->
    <button
      type="button"
      class="flex w-full cursor-pointer items-center justify-between gap-3.5 rounded-[1.75rem] border border-white/8 bg-[#14181e] p-4 text-left transition hover:border-[#c8f135]/40"
      @click="reportOpen = true"
    >
      <div class="flex items-center gap-3.5">
        <div
          class="flex h-12 w-12 shrink-0 items-center justify-center rounded-full border border-[#c8f135]/40 bg-[#c8f135]/12 text-[#c8f135]"
        >
          <FileText class="h-5 w-5" />
        </div>
        <div>
          <p class="text-sm font-extrabold text-white">Báo cáo tập luyện (PDF)</p>
          <p class="mt-0.5 text-xs text-white/55">Tạ trung bình, kỷ lục, chuyên cần...</p>
        </div>
      </div>
      <ChevronRight class="h-5 w-5 shrink-0 text-white/45" />
    </button>

    <!-- Biểu đồ Khối lượng 8 tuần (Image #7) -->
    <section class="rounded-[1.8rem] border border-white/8 bg-[#14181e] p-5">
      <h2 class="text-lg font-extrabold text-white">Khối lượng 8 tuần</h2>
      <p class="mt-0.5 text-xs font-bold tracking-[0.14em] text-white/50 uppercase">
        8 TUẦN GẦN ĐÂY
      </p>

      <div class="mt-5 flex gap-3">
        <!-- Trục tung -->
        <div class="flex h-36 flex-col justify-between text-[11px] text-white/40 tabular-nums">
          <span>{{ formatNumberVi(weeklyVolumeBars.maxVal) }}</span>
          <span>{{ formatNumberVi(Math.round(weeklyVolumeBars.maxVal * 0.75)) }}</span>
          <span>{{ formatNumberVi(Math.round(weeklyVolumeBars.maxVal * 0.5)) }}</span>
          <span>{{ formatNumberVi(Math.round(weeklyVolumeBars.maxVal * 0.25)) }}</span>
          <span>0</span>
        </div>

        <!-- Cột T1..T8 -->
        <div class="relative flex h-36 flex-1 items-end justify-between gap-2 border-b border-white/10 pb-1">
          <div
            v-for="bar in weeklyVolumeBars.items"
            :key="bar.label"
            class="flex h-full flex-1 flex-col items-center justify-end"
          >
            <div
              class="w-full max-w-6 rounded-full bg-gradient-to-t from-[#96c91e] to-[#c8f135] transition-all"
              :style="{ height: `${bar.heightPct}%` }"
              :title="`${bar.label}: ${bar.volume} kg`"
            />
          </div>
        </div>
      </div>

      <div class="mt-2 flex justify-between pl-8 text-xs font-medium text-white/55">
        <span v-for="bar in weeklyVolumeBars.items" :key="bar.label" class="flex-1 text-center">
          {{ bar.label }}
        </span>
      </div>
    </section>

    <!-- Kỷ lục cá nhân (Image #7) -->
    <section class="space-y-3">
      <h2 class="text-xl font-extrabold text-white">Kỷ lục cá nhân</h2>

      <div
        v-if="personalRecords.length === 0"
        class="rounded-[1.6rem] border border-white/8 bg-[#14181e] p-4 text-sm leading-relaxed text-white/75"
      >
        Chưa có kỷ lục. Hoàn thành buổi tập đầu tiên với mức tạ nhé!
      </div>

      <div v-else class="space-y-2.5">
        <div
          v-for="pr in personalRecords"
          :key="pr.exerciseId"
          class="flex items-center justify-between gap-3 rounded-[1.5rem] border border-white/8 bg-[#14181e] px-4 py-3.5"
        >
          <div class="flex min-w-0 items-center gap-3">
            <Trophy class="h-5 w-5 shrink-0 text-[#c8f135]" />
            <div class="min-w-0">
              <p class="truncate text-sm font-bold text-white">{{ pr.exerciseName }}</p>
              <p class="text-xs text-white/55">
                {{ pr.primaryMuscleLabel }} · {{ pr.totalSetsLogged }} hiệp đã lưu
              </p>
            </div>
          </div>
          <span class="shrink-0 text-base font-black text-[#c8f135] tabular-nums">
            {{ pr.bestWeightKg }} kg
          </span>
        </div>
      </div>
    </section>

    <!-- Lối tắt Quản lý Hồ sơ thể trạng, Gói tập VNPay & Lịch PT -->
    <section class="space-y-2.5 pt-1">
      <RouterLink
        to="/member/account"
        class="flex min-h-15 items-center justify-between rounded-[1.5rem] border border-white/8 bg-[#14181e] px-4 py-3 transition hover:border-[#c8f135]/40"
      >
        <div class="flex items-center gap-3">
          <UserCog class="h-5 w-5 text-[#c8f135]" />
          <div>
            <p class="text-sm font-bold text-white">Chỉ số cơ thể & Hồ sơ chấn thương</p>
            <p class="text-xs text-white/55">Cập nhật chiều cao, cân nặng, mục tiêu & cảnh báo</p>
          </div>
        </div>
        <ChevronRight class="h-5 w-5 text-white/40" />
      </RouterLink>

      <RouterLink
        to="/member/plans"
        class="flex min-h-15 items-center justify-between rounded-[1.5rem] border border-white/8 bg-[#14181e] px-4 py-3 transition hover:border-[#c8f135]/40"
      >
        <div class="flex items-center gap-3">
          <CreditCard class="h-5 w-5 text-[#2bc4ff]" />
          <div>
            <p class="text-sm font-bold text-white">Gói tập, Gia hạn VNPay & Hóa đơn</p>
            <p class="text-xs text-white/55">Xem hạn gói hội viên, gói PT và mã khuyến mãi</p>
          </div>
        </div>
        <ChevronRight class="h-5 w-5 text-white/40" />
      </RouterLink>
    </section>

    <!-- Bảng trượt Cài đặt tài khoản & PWA -->
    <MemberBottomSheet
      :open="settingsOpen"
      title="Cài đặt & Tài khoản"
      subtitle="Quản lý ứng dụng PWA, dịch vụ hội viên và quyền riêng tư"
      @close="settingsOpen = false"
    >
      <div class="space-y-2.5 pb-2">
        <!-- Chuyển đổi Nền tối / Nền sáng toàn bộ giao diện hội viên (chỉ trong Cài đặt) -->
        <div
          :class="[
            'rounded-2xl border p-3',
            appStore.isMemberLight
              ? 'border-slate-200 bg-white'
              : 'border-white/10 bg-white/[0.04]',
          ]"
        >
          <p class="px-1 text-xs font-bold tracking-wider text-white/60 uppercase">
            Màu nền giao diện
          </p>
          <div
            :class="[
              'mt-2 grid grid-cols-2 gap-1.5 rounded-xl p-1',
              appStore.isMemberLight ? 'bg-slate-100' : 'bg-[#0e1217]',
            ]"
          >
            <button
              type="button"
              class="inline-flex min-h-10 cursor-pointer items-center justify-center gap-2 rounded-lg text-xs font-bold transition"
              :class="
                !appStore.isMemberLight
                  ? 'bg-[#c8f135] text-[#0b0e11] shadow-xs'
                  : 'text-slate-600 hover:text-slate-900'
              "
              @click="appStore.setMemberTheme('dark')"
            >
              <Moon class="h-4 w-4" />
              <span>Nền tối</span>
            </button>
            <button
              type="button"
              class="inline-flex min-h-10 cursor-pointer items-center justify-center gap-2 rounded-lg text-xs font-bold transition"
              :class="
                appStore.isMemberLight
                  ? 'bg-[#c8f135] text-[#0b0e11] shadow-xs'
                  : 'text-white/70 hover:text-white'
              "
              @click="appStore.setMemberTheme('light')"
            >
              <Sun class="h-4 w-4" />
              <span>Nền sáng</span>
            </button>
          </div>
        </div>

        <div class="rounded-2xl border border-white/10 bg-white/[0.04] px-4 py-3 text-xs text-white/75">
          <p>
            Chế độ hiển thị:
            <strong class="text-[#c8f135]">{{
              standalone ? 'Ứng dụng độc lập (Standalone)' : 'Trình duyệt di động'
            }}</strong>
          </p>
          <p class="mt-1">
            Lưu trữ bền vững Offline:
            <strong>{{ storagePersisted ? 'Đã bảo vệ (Persisted)' : 'Tiêu chuẩn IndexedDB' }}</strong>
          </p>
        </div>

        <button
          v-if="!standalone"
          type="button"
          class="flex min-h-13 w-full cursor-pointer items-center justify-between rounded-2xl border border-[#c8f135]/35 bg-[#c8f135]/12 px-4 text-sm font-bold text-[#c8f135]"
          @click="
            settingsOpen = false;
            requestContextualInstallPrompt('manual')
          "
        >
          <span class="inline-flex items-center gap-2.5">
            <Download class="h-4 w-4" />
            <span>Thêm ứng dụng vào Màn hình chính</span>
          </span>
          <ChevronRight class="h-4 w-4" />
        </button>

        <RouterLink
          to="/member/notifications"
          class="flex min-h-13 items-center justify-between rounded-2xl border border-white/10 bg-white/[0.04] px-4 text-sm font-semibold text-white"
          @click="settingsOpen = false"
        >
          <span class="inline-flex items-center gap-2.5">
            <Bell class="h-4 w-4 text-[#ee4d2d]" />
            <span>Thông báo hội viên</span>
          </span>
          <ChevronRight class="h-4 w-4 text-white/40" />
        </RouterLink>

        <RouterLink
          to="/member/check-in"
          class="flex min-h-13 items-center justify-between rounded-2xl border border-white/10 bg-white/[0.04] px-4 text-sm font-semibold text-white"
          @click="settingsOpen = false"
        >
          <span class="inline-flex items-center gap-2.5">
            <QrCode class="h-4 w-4 text-[#c8f135]" />
            <span>Mã QR Check-in phòng tập</span>
          </span>
          <ChevronRight class="h-4 w-4 text-white/40" />
        </RouterLink>

        <RouterLink
          to="/member/bookings"
          class="flex min-h-13 items-center justify-between rounded-2xl border border-white/10 bg-white/[0.04] px-4 text-sm font-semibold text-white"
          @click="settingsOpen = false"
        >
          <span class="inline-flex items-center gap-2.5">
            <CalendarClock class="h-4 w-4 text-[#2bc4ff]" />
            <span>Đặt lịch PT 120 phút</span>
          </span>
          <ChevronRight class="h-4 w-4 text-white/40" />
        </RouterLink>

        <RouterLink
          to="/member/chat"
          class="flex min-h-13 items-center justify-between rounded-2xl border border-white/10 bg-white/[0.04] px-4 text-sm font-semibold text-white"
          @click="settingsOpen = false"
        >
          <span class="inline-flex items-center gap-2.5">
            <MessageSquare class="h-4 w-4 text-emerald-300" />
            <span>Chat trực tiếp với PT</span>
          </span>
          <ChevronRight class="h-4 w-4 text-white/40" />
        </RouterLink>

        <RouterLink
          to="/install"
          class="flex min-h-13 items-center justify-between rounded-2xl border border-white/10 bg-white/[0.04] px-4 text-sm font-semibold text-white"
          @click="settingsOpen = false"
        >
          <span>Chẩn đoán thiết bị & Web Push PWA</span>
          <ChevronRight class="h-4 w-4 text-white/40" />
        </RouterLink>

        <button
          type="button"
          class="flex min-h-13 w-full cursor-pointer items-center justify-center gap-2 rounded-full border border-red-400/35 bg-red-500/12 text-sm font-bold text-red-300 transition hover:bg-red-500/20"
          @click="handleLogout"
        >
          <LogOut class="h-4 w-4" />
          <span>Đăng xuất</span>
        </button>
      </div>
    </MemberBottomSheet>

    <!-- Bảng trượt Báo cáo tập luyện (In / Lưu PDF) -->
    <MemberBottomSheet
      :open="reportOpen"
      title="Báo cáo tập luyện cá nhân"
      subtitle="Tổng hợp tiến độ, khối lượng tạ và chuỗi chuyên cần"
      @close="reportOpen = false"
    >
      <div class="space-y-4 pb-2">
        <div class="grid grid-cols-3 gap-2 text-center">
          <div class="rounded-2xl border border-white/10 bg-white/[0.04] p-3">
            <p class="text-[11px] text-white/55">Tổng buổi</p>
            <p class="mt-0.5 text-lg font-black text-white">{{ totalSessionsCount }}</p>
          </div>
          <div class="rounded-2xl border border-white/10 bg-white/[0.04] p-3">
            <p class="text-[11px] text-white/55">Tổng tạ</p>
            <p class="mt-0.5 text-lg font-black text-[#c8f135]">
              {{ formatNumberVi(totalVolumeKg) }} kg
            </p>
          </div>
          <div class="rounded-2xl border border-white/10 bg-white/[0.04] p-3">
            <p class="text-[11px] text-white/55">Chuỗi tập</p>
            <p class="mt-0.5 text-lg font-black text-white">{{ streakDays }} ngày</p>
          </div>
        </div>

        <button
          type="button"
          class="flex min-h-12 w-full cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] text-sm font-extrabold text-[#0b0e11]"
          @click="triggerPrintReport"
        >
          <Printer class="h-4 w-4" />
          <span>In / Lưu thành tệp PDF</span>
        </button>
      </div>
    </MemberBottomSheet>
  </div>
</template>
