<script setup lang="ts">
import {
  Activity,
  CalendarDays,
  Download,
  QrCode,
  RefreshCw,
  Server,
  WifiOff,
} from 'lucide-vue-next'
import { computed, ref } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import { APP_TIMEZONE, formatDateTimeVi, formatVnd } from '@/platform/format'
import { ApiError, getApiBaseUrl, probeHealth, type HealthProbeResult } from '@/services/api'
import { useAppStore } from '@/stores/app'

const route = useRoute()
const appStore = useAppStore()

const probing = ref(false)
const healthResult = ref<HealthProbeResult | null>(null)
const healthError = ref<string | null>(null)

const sectionTitle = computed<string>(() =>
  typeof route.meta.title === 'string' ? route.meta.title : 'Tổng quan',
)

const roleLabel = computed<string>(() =>
  typeof route.meta.roleLabel === 'string' ? route.meta.roleLabel : 'Hệ thống',
)

const description = computed<string>(() =>
  typeof route.meta.description === 'string'
    ? route.meta.description
    : 'Khung giao diện M0 đã sẵn sàng. Các chức năng nghiệp vụ sẽ được bổ sung ở các giai đoạn tiếp theo.',
)

const isMemberShortcutVisible = computed<boolean>(
  () => route.path === '/member' || route.path === '/member/workouts',
)

const apiBaseUrl = getApiBaseUrl()
const nowFormatted = computed(() => formatDateTimeVi(new Date()))
const sampleCurrency = formatVnd(1500000)

async function onProbeHealth(): Promise<void> {
  probing.value = true
  healthError.value = null
  healthResult.value = null

  try {
    healthResult.value = await probeHealth()
  } catch (error) {
    if (error instanceof ApiError) {
      healthError.value = error.traceId
        ? `${error.message} (Mã tra cứu: ${error.traceId})`
        : error.message
    } else {
      healthError.value =
        'Không thể kết nối tới máy chủ. Vui lòng kiểm tra backend đang chạy và thử lại.'
    }
  } finally {
    probing.value = false
  }
}
</script>

<template>
  <div class="space-y-5">
    <!-- Offline notice -->
    <UiAlert
      v-if="appStore.isOffline"
      variant="warning"
      title="Thiết bị đang ngoại tuyến"
    >
      <template #icon>
        <WifiOff class="mt-0.5 h-5 w-5 shrink-0" aria-hidden="true" />
      </template>
      Bạn vẫn có thể điều hướng giao diện từ bộ nhớ đệm. Các thao tác kiểm tra máy chủ và giao
      dịch cần kết nối mạng.
    </UiAlert>

    <!-- Role Overview Card -->
    <UiCard>
      <div class="space-y-4">
        <div class="flex flex-wrap items-center gap-2">
          <UiBadge variant="default">{{ roleLabel }}</UiBadge>
          <UiBadge variant="secondary">Khung nền M0</UiBadge>
        </div>

        <div class="space-y-1.5">
          <h2 class="text-2xl font-bold tracking-tight text-slate-900">
            {{ sectionTitle }}
          </h2>
          <p class="max-w-2xl text-sm leading-relaxed text-slate-600">
            {{ description }}
          </p>
        </div>

        <div class="flex flex-wrap gap-3 pt-1">
          <UiButton size="mobile" :disabled="probing" @click="onProbeHealth">
            <RefreshCw :class="['h-4.5 w-4.5', probing && 'animate-spin']" aria-hidden="true" />
            <span>{{ probing ? 'Đang kiểm tra...' : 'Kiểm tra kết nối máy chủ' }}</span>
          </UiButton>
          <UiButton v-if="isMemberShortcutVisible" as-child variant="outline" size="mobile">
            <RouterLink to="/member/bookings">
              <CalendarDays class="h-4.5 w-4.5 text-emerald-600" aria-hidden="true" />
              <span>Đặt lịch PT 120 phút</span>
            </RouterLink>
          </UiButton>
          <UiButton as-child variant="outline" size="mobile">
            <RouterLink to="/equipment/scan">
              <QrCode class="h-4.5 w-4.5 text-emerald-600" aria-hidden="true" />
              <span>Quét QR thiết bị</span>
            </RouterLink>
          </UiButton>
          <UiButton as-child variant="outline" size="mobile">
            <RouterLink to="/install">
              <Download class="h-4.5 w-4.5" aria-hidden="true" />
              <span>Cài đặt PWA</span>
            </RouterLink>
          </UiButton>
        </div>
      </div>
    </UiCard>

    <!-- Backend Health Probe Result -->
    <UiAlert
      v-if="healthResult"
      variant="success"
      title="Kết nối máy chủ thành công"
    >
      <div class="space-y-1 text-sm">
        <p>
          Endpoint <code>{{ apiBaseUrl }}/health</code> phản hồi mã
          <strong>{{ healthResult.status }}</strong> trong
          <strong>{{ healthResult.latencyMs }} ms</strong>.
        </p>
        <p class="text-xs opacity-80">
          Thời điểm kiểm tra: {{ formatDateTimeVi(healthResult.checkedAtIso) }}
        </p>
      </div>
    </UiAlert>

    <UiAlert
      v-else-if="healthError"
      variant="destructive"
      title="Chưa kết nối được máy chủ"
    >
      <div class="space-y-1 text-sm">
        <p>{{ healthError }}</p>
        <p class="text-xs opacity-85">
          Địa chỉ cấu hình hiện tại: <code>{{ apiBaseUrl }}/health</code>
        </p>
      </div>
    </UiAlert>

    <!-- Info Grid -->
    <div class="grid gap-4 sm:grid-cols-2">
      <UiCard>
        <div class="flex items-start gap-3">
          <div
            class="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-slate-100 text-slate-700"
          >
            <Server class="h-5 w-5" aria-hidden="true" />
          </div>
          <div class="min-w-0 space-y-1">
            <p class="text-sm font-semibold text-slate-900">Địa chỉ API Backend</p>
            <p class="break-all font-mono text-xs text-slate-600">{{ apiBaseUrl }}</p>
            <p class="text-xs text-slate-500">
              Cấu hình qua biến môi trường <code>VITE_API_BASE_URL</code>.
            </p>
          </div>
        </div>
      </UiCard>

      <UiCard>
        <div class="flex items-start gap-3">
          <div
            class="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-emerald-50 text-emerald-700"
          >
            <Activity class="h-5 w-5" aria-hidden="true" />
          </div>
          <div class="min-w-0 space-y-1">
            <p class="text-sm font-semibold text-slate-900">Thông tin bản địa hóa</p>
            <p class="text-xs text-slate-600">
              Múi giờ: <strong>{{ APP_TIMEZONE }}</strong>
            </p>
            <p class="text-xs text-slate-600">
              Thời gian hiện tại: <strong>{{ nowFormatted }}</strong>
            </p>
            <p class="text-xs text-slate-600">
              Định dạng tiền mẫu: <strong>{{ sampleCurrency }}</strong>
            </p>
          </div>
        </div>
      </UiCard>
    </div>
  </div>
</template>
