<script setup lang="ts">
import {
  Banknote,
  CheckCircle2,
  ClipboardCheck,
  Loader2,
  PauseCircle,
  QrCode,
  XCircle,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import { formatDateTimeVi, formatVnd } from '@/platform/format'
import { getDailyReconciliation, type DailyReconciliationDto } from '@/services/billingApi'
import { getVietnamDateInputValue } from '@/services/bookingApi'
import {
  CHECKIN_METHOD_LABELS,
  formatRejectReasonVi,
  listCheckinLogsApi,
  type CheckinLogDto,
} from '@/services/checkinApi'
import { useAuthStore } from '@/stores/auth'

const authStore = useAuthStore()
const todayVn = getVietnamDateInputValue(0)
const loading = ref(true)
const recentCheckins = ref<CheckinLogDto[]>([])
const totalCheckinsToday = ref(0)
const reconciliation = ref<DailyReconciliationDto | null>(null)

const successCountToday = computed(
  () => recentCheckins.value.filter((c) => c.status === 'Success').length,
)

onMounted(async () => {
  loading.value = true
  try {
    const [logsRes, reconRes] = await Promise.allSettled([
      listCheckinLogsApi({ date: todayVn, page: 1, pageSize: 8 }),
      getDailyReconciliation(todayVn),
    ])
    if (logsRes.status === 'fulfilled') {
      recentCheckins.value = logsRes.value.items
      totalCheckinsToday.value = logsRes.value.totalCount
    }
    if (reconRes.status === 'fulfilled') {
      reconciliation.value = reconRes.value
    }
  } finally {
    loading.value = false
  }
})
</script>

<template>
  <div class="space-y-6">
    <div class="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
      <div>
        <h1 class="text-2xl font-bold tracking-tight text-slate-900">
          Quầy lễ tân · {{ authStore.user?.fullName || 'Nhân viên' }}
        </h1>
        <p class="mt-1 text-sm text-slate-600">
          Trung tâm vận hành quét QR vào cửa, thu tiền mặt, bảo lưu gói hội viên và đối soát cuối ca.
        </p>
      </div>
      <div class="flex flex-wrap gap-2">
        <UiButton as-child>
          <RouterLink to="/staff/check-in">
            <QrCode class="h-4 w-4" aria-hidden="true" />
            <span>Mở máy quét Check-in</span>
          </RouterLink>
        </UiButton>
        <UiButton as-child variant="outline">
          <RouterLink to="/staff/cashier">
            <Banknote class="h-4 w-4 text-emerald-700" aria-hidden="true" />
            <span>Lập phiếu thu tiền mặt</span>
          </RouterLink>
        </UiButton>
      </div>
    </div>

    <div class="grid grid-cols-1 gap-4 sm:grid-cols-3">
      <UiCard>
        <div class="flex items-center gap-3">
          <div class="rounded-xl bg-sky-50 p-2.5 text-sky-700">
            <QrCode class="h-5 w-5" aria-hidden="true" />
          </div>
          <div>
            <p class="text-xs font-medium text-slate-500">Lượt quét QR hôm nay</p>
            <p class="text-xl font-bold text-slate-900 tabular-nums">{{ totalCheckinsToday }}</p>
            <p class="text-xs text-slate-500">{{ successCountToday }} lượt gần đây thành công</p>
          </div>
        </div>
      </UiCard>

      <UiCard>
        <div class="flex items-center gap-3">
          <div class="rounded-xl bg-emerald-50 p-2.5 text-emerald-700">
            <Banknote class="h-5 w-5" aria-hidden="true" />
          </div>
          <div>
            <p class="text-xs font-medium text-slate-500">Thu tiền mặt hôm nay</p>
            <p class="text-xl font-bold text-emerald-700 tabular-nums">
              {{ formatVnd(reconciliation?.totalCashVnd ?? 0) }}
            </p>
            <p class="text-xs text-slate-500">
              {{ reconciliation?.totalCount ?? 0 }} phiếu thu
            </p>
          </div>
        </div>
      </UiCard>

      <UiCard>
        <div class="flex flex-col justify-between gap-2">
          <p class="text-xs font-medium text-slate-500">Thao tác nghiệp vụ khác</p>
          <div class="flex flex-wrap gap-2">
            <UiButton as-child variant="outline" size="sm">
              <RouterLink to="/staff/freeze">
                <PauseCircle class="h-4 w-4 text-amber-600" aria-hidden="true" />
                <span>Bảo lưu / Đổi PT</span>
              </RouterLink>
            </UiButton>
            <UiButton as-child variant="outline" size="sm">
              <RouterLink to="/staff/reconciliation">
                <ClipboardCheck class="h-4 w-4 text-sky-600" aria-hidden="true" />
                <span>Đối soát ngày</span>
              </RouterLink>
            </UiButton>
          </div>
        </div>
      </UiCard>
    </div>

    <UiCard>
      <template #header>
        <div class="flex items-center justify-between">
          <h2 class="text-base font-bold text-slate-900">Lượt check-in hôm nay</h2>
          <RouterLink to="/staff/check-in" class="text-xs font-semibold text-sky-700 hover:underline">
            Xem tất cả →
          </RouterLink>
        </div>
      </template>
      <div v-if="loading" class="flex items-center gap-2 py-6 text-sm text-slate-500">
        <Loader2 class="h-4 w-4 animate-spin" aria-hidden="true" />
        <span>Đang tải nhật ký check-in...</span>
      </div>
      <div v-else-if="recentCheckins.length === 0" class="py-6 text-sm text-slate-500">
        Chưa ghi nhận lượt check-in nào trong hôm nay.
      </div>
      <ul v-else class="divide-y divide-slate-100 text-sm">
        <li
          v-for="item in recentCheckins"
          :key="item.id"
          class="flex flex-wrap items-center justify-between gap-2 py-2.5 first:pt-0 last:pb-0"
        >
          <div class="flex items-center gap-2.5">
            <CheckCircle2
              v-if="item.status === 'Success'"
              class="h-4 w-4 text-emerald-600"
              aria-hidden="true"
            />
            <XCircle v-else class="h-4 w-4 text-rose-600" aria-hidden="true" />
            <div>
              <p class="font-semibold text-slate-900">{{ item.memberName }}</p>
              <p class="text-xs text-slate-500">
                {{ CHECKIN_METHOD_LABELS[item.method] ?? item.method }} ·
                {{ formatDateTimeVi(item.checkedInAt) }}
              </p>
            </div>
          </div>
          <UiBadge :variant="item.status === 'Success' ? 'success' : 'destructive'">
            {{ item.status === 'Success' ? 'Hợp lệ' : formatRejectReasonVi(item.rejectReason) }}
          </UiBadge>
        </li>
      </ul>
    </UiCard>
  </div>
</template>
