<script setup lang="ts">
import {
  Camera,
  CameraOff,
  CheckCircle2,
  Flame,
  ImagePlus,
  Keyboard,
  RefreshCw,
  ScanLine,
  XCircle,
} from 'lucide-vue-next'
import { computed, nextTick, onBeforeUnmount, onMounted, ref } from 'vue'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import {
  isCameraSupported,
  listVideoInputDevices,
  mapCameraErrorVi,
  requestCameraStream,
  stopCameraStream,
} from '@/platform/camera'
import { APP_TIMEZONE, formatDateTimeVi, formatDateVi, formatTimeVi } from '@/platform/format'
import {
  createVideoQrScanner,
  decodeQrFromImageFile,
  type VideoQrScanner,
} from '@/platform/qrScanner'
import { ApiError } from '@/services/api'
import {
  CHECKIN_METHOD_LABELS,
  CHECKIN_STATUS_LABELS,
  formatRejectReasonVi,
  listCheckinLogsApi,
  verifyQrCheckinApi,
  type CheckinLogDto,
  type CheckinVerifyResult,
} from '@/services/checkinApi'

const CAMERA_IDLE_TIMEOUT_SECONDS = 45

function getTodayVietnamDateString(): string {
  return new Intl.DateTimeFormat('en-CA', {
    timeZone: APP_TIMEZONE,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).format(new Date())
}

const manualInput = ref('')
const manualInputRef = ref<HTMLInputElement | null>(null)
const qrFileInputRef = ref<HTMLInputElement | null>(null)
const isVerifying = ref(false)
const verifyError = ref('')
const lastResult = ref<CheckinVerifyResult | null>(null)

const videoRef = ref<HTMLVideoElement | null>(null)
const isCameraActive = ref(false)
const cameraStarting = ref(false)
const cameraError = ref('')
const cameraCountdown = ref(CAMERA_IDLE_TIMEOUT_SECONDS)
const hasCameraApi = ref(isCameraSupported())
const isSecureOrigin = ref(typeof window === 'undefined' ? true : window.isSecureContext)
const videoDevices = ref<MediaDeviceInfo[]>([])
const selectedDeviceId = ref('')

const todayDate = ref(getTodayVietnamDateString())
const logs = ref<CheckinLogDto[]>([])
const totalLogs = ref(0)
const isLoadingLogs = ref(false)
const logsError = ref('')

let activeStream: MediaStream | null = null
let scanInterval: ReturnType<typeof setInterval> | null = null
let timeoutTimer: ReturnType<typeof setInterval> | null = null
let qrScanner: VideoQrScanner | null = null
let isDetectingFrame = false
let isDisposed = false

const successCount = computed(() => logs.value.filter((item) => item.status === 'Success').length)
const rejectedCount = computed(() => logs.value.filter((item) => item.status === 'Rejected').length)

function playScanBeep(): void {
  if (typeof window === 'undefined') return
  try {
    const AudioCtx =
      window.AudioContext ||
      (window as unknown as { webkitAudioContext?: typeof AudioContext }).webkitAudioContext
    if (!AudioCtx) return
    const ctx = new AudioCtx()
    const osc = ctx.createOscillator()
    const gain = ctx.createGain()
    osc.type = 'sine'
    osc.frequency.value = 1046
    gain.gain.value = 0.08
    osc.connect(gain)
    gain.connect(ctx.destination)
    osc.start()
    osc.stop(ctx.currentTime + 0.12)
  } catch {
    // Bỏ qua nếu trình duyệt chặn âm thanh tự động
  }
}

function stopCamera(reasonMessage = ''): void {
  if (scanInterval) {
    clearInterval(scanInterval)
    scanInterval = null
  }
  if (timeoutTimer) {
    clearInterval(timeoutTimer)
    timeoutTimer = null
  }
  qrScanner?.dispose()
  qrScanner = null
  stopCameraStream(activeStream)
  activeStream = null
  if (videoRef.value) {
    videoRef.value.srcObject = null
  }
  isCameraActive.value = false
  cameraStarting.value = false
  isDetectingFrame = false
  cameraCountdown.value = CAMERA_IDLE_TIMEOUT_SECONDS
  if (reasonMessage) {
    cameraError.value = reasonMessage
  }
}

async function refreshVideoDevices(): Promise<void> {
  try {
    const devices = await listVideoInputDevices()
    videoDevices.value = devices
    if (!selectedDeviceId.value && devices.length > 0) {
      selectedDeviceId.value = devices[0].deviceId
    }
  } catch {
    // Bỏ qua nếu trình duyệt chưa cho enumerateDevices
  }
}

async function startCamera(): Promise<void> {
  if (isCameraActive.value || cameraStarting.value) {
    return
  }

  cameraError.value = ''
  verifyError.value = ''
  hasCameraApi.value = isCameraSupported()
  isSecureOrigin.value = typeof window === 'undefined' ? true : window.isSecureContext

  if (!hasCameraApi.value) {
    cameraError.value = !isSecureOrigin.value
      ? 'Trình duyệt chặn camera do trang đang chạy qua HTTP không bảo mật. Vui lòng mở qua localhost hoặc HTTPS, hoặc dùng nút Quét ảnh QR / nhập mã 8 ký tự.'
      : 'Thiết bị hoặc trình duyệt hiện tại không hỗ trợ truy cập camera. Vui lòng dùng Quét ảnh QR hoặc nhập mã ngắn dự phòng.'
    return
  }

  cameraStarting.value = true
  try {
    const videoConstraints: MediaTrackConstraints = selectedDeviceId.value
      ? {
          deviceId: { exact: selectedDeviceId.value },
          width: { ideal: 1280 },
          height: { ideal: 720 },
        }
      : {
          facingMode: { ideal: 'environment' },
          width: { ideal: 1280 },
          height: { ideal: 720 },
        }

    const stream = await requestCameraStream({
      video: videoConstraints,
      audio: false,
    })

    if (isDisposed) {
      stopCameraStream(stream)
      return
    }

    activeStream = stream
    isCameraActive.value = true
    cameraCountdown.value = CAMERA_IDLE_TIMEOUT_SECONDS
    qrScanner = createVideoQrScanner(720)

    await refreshVideoDevices()
    await nextTick()
    if (videoRef.value) {
      videoRef.value.srcObject = stream
      await videoRef.value.play()
    }

    timeoutTimer = setInterval(() => {
      cameraCountdown.value = Math.max(0, cameraCountdown.value - 1)
      if (cameraCountdown.value <= 0) {
        stopCamera('Camera đã tự động tắt sau 45 giây không phát hiện mã QR để tiết kiệm tài nguyên.')
      }
    }, 1000)

    scanInterval = setInterval(() => {
      void scanVideoFrame()
    }, 150)
  } catch (error: unknown) {
    stopCamera()
    const mapped = mapCameraErrorVi(error)
    cameraError.value = mapped.message
  } finally {
    cameraStarting.value = false
  }
}

async function handleSwitchCameraDevice(): Promise<void> {
  if (!isCameraActive.value) return
  stopCamera()
  await startCamera()
}

async function scanVideoFrame(): Promise<void> {
  if (
    !isCameraActive.value ||
    !videoRef.value ||
    !qrScanner ||
    isDetectingFrame ||
    isVerifying.value
  ) {
    return
  }

  if (videoRef.value.readyState < 2 || videoRef.value.videoWidth === 0) {
    return
  }

  isDetectingFrame = true
  try {
    const rawValue = await qrScanner.detectFromVideo(videoRef.value)
    if (rawValue && rawValue.length > 0) {
      playScanBeep()
      stopCamera()
      await submitVerification(rawValue)
    }
  } catch {
    // Bỏ qua lỗi khung hình tạm thời khi camera đang lấy nét.
  } finally {
    isDetectingFrame = false
  }
}

function triggerQrImagePicker(): void {
  qrFileInputRef.value?.click()
}

async function handleQrImageSelected(event: Event): Promise<void> {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  input.value = ''
  if (!file) return

  cameraError.value = ''
  verifyError.value = ''
  try {
    const decoded = await decodeQrFromImageFile(file)
    if (!decoded) {
      verifyError.value =
        'Không tìm thấy mã QR hợp lệ trong ảnh đã chọn. Hãy chọn ảnh rõ nét hơn hoặc nhập mã 8 ký tự.'
      return
    }
    playScanBeep()
    await submitVerification(decoded)
  } catch {
    verifyError.value = 'Không thể giải mã ảnh QR này. Vui lòng thử ảnh khác hoặc nhập mã tay.'
  }
}

async function submitVerification(tokenOrCode: string): Promise<void> {
  const trimmed = tokenOrCode.trim()
  if (!trimmed || isVerifying.value) {
    return
  }

  isVerifying.value = true
  verifyError.value = ''

  try {
    const result = await verifyQrCheckinApi(trimmed)
    if (isDisposed) {
      return
    }
    lastResult.value = result
    manualInput.value = ''
    await loadTodayLogs()
    await nextTick()
    manualInputRef.value?.focus()
  } catch (error: unknown) {
    if (isDisposed) {
      return
    }
    verifyError.value =
      error instanceof ApiError
        ? error.message
        : 'Không thể xác thực mã check-in lúc này. Vui lòng thử lại.'
  } finally {
    isVerifying.value = false
  }
}

async function handleManualSubmit(): Promise<void> {
  if (!manualInput.value.trim()) {
    verifyError.value = 'Vui lòng nhập mã ngắn 8 ký tự hoặc dán mã QR của hội viên.'
    return
  }
  await submitVerification(manualInput.value)
}

async function loadTodayLogs(): Promise<void> {
  if (isLoadingLogs.value || isDisposed) {
    return
  }

  todayDate.value = getTodayVietnamDateString()
  isLoadingLogs.value = true
  logsError.value = ''

  try {
    const result = await listCheckinLogsApi({
      date: todayDate.value,
      page: 1,
      pageSize: 50,
    })
    if (isDisposed) {
      return
    }
    logs.value = result.items
    totalLogs.value = result.totalCount
  } catch (error: unknown) {
    if (isDisposed) {
      return
    }
    logsError.value =
      error instanceof ApiError
        ? error.message
        : 'Không thể tải nhật ký check-in hôm nay.'
  } finally {
    isLoadingLogs.value = false
  }
}

onMounted(() => {
  void loadTodayLogs()
  void refreshVideoDevices()
})

onBeforeUnmount(() => {
  isDisposed = true
  stopCamera()
})
</script>

<template>
  <div class="space-y-6">
    <!-- Biểu ngữ kết quả xác thực XANH / ĐỎ cỡ lớn -->
    <section
      v-if="lastResult"
      role="status"
      aria-live="assertive"
      class="rounded-3xl border-2 p-6 text-white shadow-lg transition-all sm:p-8"
      :class="
        lastResult.allowed
          ? 'border-emerald-700 bg-emerald-600'
          : 'border-red-700 bg-red-600'
      "
    >
      <div class="flex flex-col gap-4 sm:flex-row sm:items-center sm:justify-between">
        <div class="flex items-start gap-4">
          <div class="flex h-16 w-16 shrink-0 items-center justify-center rounded-2xl bg-white/20">
            <CheckCircle2 v-if="lastResult.allowed" class="h-10 w-10 text-white" aria-hidden="true" />
            <XCircle v-else class="h-10 w-10 text-white" aria-hidden="true" />
          </div>
          <div class="space-y-1.5">
            <p class="text-xs font-bold uppercase tracking-widest text-white/85">
              {{ lastResult.allowed ? 'Xác thực thành công' : `Từ chối · ${lastResult.code}` }}
            </p>
            <h2 class="text-2xl font-extrabold tracking-tight sm:text-3xl">
              {{ lastResult.allowed ? 'CHO PHÉP VÀO PHÒNG TẬP' : 'TỪ CHỐI CHECK-IN' }}
            </h2>
            <p class="text-base font-medium text-white/95">
              {{ lastResult.message }}
            </p>
          </div>
        </div>

        <div class="flex flex-wrap items-center gap-2.5 self-start sm:self-center">
          <div
            v-if="lastResult.allowed"
            class="inline-flex shrink-0 items-center gap-2 rounded-2xl bg-white px-4 py-2.5 text-sm font-bold"
            :class="lastResult.isFirstCheckinToday ? 'text-amber-700' : 'text-emerald-800'"
          >
            <Flame v-if="lastResult.isFirstCheckinToday" class="h-5 w-5 text-amber-500" aria-hidden="true" />
            <span>
              {{
                lastResult.isFirstCheckinToday
                  ? 'Lần đầu hôm nay (+1 Streak)'
                  : 'Vào lại trong ngày'
              }}
            </span>
          </div>

          <button
            v-if="hasCameraApi && !isCameraActive"
            type="button"
            class="inline-flex min-h-11 shrink-0 cursor-pointer items-center gap-2 rounded-2xl bg-black/25 px-4 py-2 text-sm font-bold text-white ring-1 ring-white/30 transition hover:bg-black/35"
            @click="startCamera"
          >
            <Camera class="h-4 w-4" aria-hidden="true" />
            <span>Quét lượt tiếp theo</span>
          </button>
        </div>
      </div>

      <div
        class="mt-5 grid gap-3 rounded-2xl bg-black/15 p-4 text-sm sm:grid-cols-3"
      >
        <div>
          <p class="text-xs text-white/75">Hội viên</p>
          <p class="mt-0.5 text-base font-bold text-white">
            {{ lastResult.memberName || 'Không xác định' }}
          </p>
        </div>
        <div>
          <p class="text-xs text-white/75">Hạn gói hội viên</p>
          <p class="mt-0.5 text-base font-bold text-white">
            {{ lastResult.membershipEndAt ? formatDateVi(lastResult.membershipEndAt) : 'Không hiệu lực' }}
          </p>
        </div>
        <div>
          <p class="text-xs text-white/75">Thời gian ghi nhận</p>
          <p class="mt-0.5 text-base font-bold text-white">
            {{ formatDateTimeVi(lastResult.checkedInAt) }}
          </p>
        </div>
      </div>
    </section>

    <UiAlert v-if="verifyError" variant="destructive" title="Lỗi xác thực check-in">
      <p>{{ verifyError }}</p>
    </UiAlert>

    <!-- Hai kênh quét: Webcam + Nhập tay -->
    <div class="grid gap-6 lg:grid-cols-2">
      <!-- Quét bằng Webcam -->
      <UiCard>
        <template #header>
          <div class="flex items-center justify-between gap-2">
            <div class="flex items-center gap-2.5">
              <div class="flex h-9 w-9 items-center justify-center rounded-xl bg-sky-100 text-sky-700">
                <ScanLine class="h-5 w-5" aria-hidden="true" />
              </div>
              <div>
                <h2 class="text-base font-bold text-slate-900">Quét QR bằng webcam</h2>
                <p class="text-xs text-slate-500">Hỗ trợ mọi trình duyệt · Tự tắt sau {{ CAMERA_IDLE_TIMEOUT_SECONDS }}s chờ</p>
              </div>
            </div>
            <UiBadge v-if="isCameraActive" variant="warning">
              Tự tắt sau {{ cameraCountdown }}s
            </UiBadge>
          </div>
        </template>

        <div class="space-y-4">
          <input
            ref="qrFileInputRef"
            type="file"
            accept="image/*"
            class="sr-only"
            @change="handleQrImageSelected"
          />

          <UiAlert
            v-if="!hasCameraApi && !isSecureOrigin"
            variant="warning"
            title="Kết nối HTTP chặn quyền camera"
          >
            <p>
              Trình duyệt chỉ mở webcam trên <code>localhost</code> hoặc kết nối bảo mật
              <code>HTTPS</code>. Bạn vẫn có thể chọn ảnh QR từ máy hoặc nhập mã ngắn 8 ký tự.
            </p>
          </UiAlert>

          <UiAlert v-else-if="!hasCameraApi" variant="warning" title="Không tìm thấy camera">
            <p>
              Thiết bị hiện chưa có API truy cập camera. Bạn có thể chọn ảnh chứa mã QR hoặc nhập
              mã thủ công bên cạnh.
            </p>
          </UiAlert>

          <UiAlert v-if="cameraError" variant="warning">
            {{ cameraError }}
          </UiAlert>

          <div v-if="videoDevices.length > 1" class="space-y-1">
            <label for="checkin-camera-select" class="block text-xs font-medium text-slate-600">
              Chọn camera tại quầy lễ tân
            </label>
            <select
              id="checkin-camera-select"
              v-model="selectedDeviceId"
              class="flex min-h-10 w-full rounded-xl border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-emerald-600/25"
              @change="handleSwitchCameraDevice"
            >
              <option
                v-for="(cam, idx) in videoDevices"
                :key="cam.deviceId || idx"
                :value="cam.deviceId"
              >
                {{ cam.label || `Camera ${idx + 1}` }}
              </option>
            </select>
          </div>

          <div
            class="relative flex aspect-video w-full items-center justify-center overflow-hidden rounded-2xl border border-slate-200 bg-slate-900"
          >
            <video
              v-show="isCameraActive"
              ref="videoRef"
              autoplay
              muted
              playsinline
              class="h-full w-full object-cover"
            />

            <div
              v-if="isCameraActive"
              class="pointer-events-none absolute inset-0 flex flex-col items-center justify-center gap-2"
            >
              <div class="h-44 w-44 rounded-2xl border-4 border-emerald-400/90 shadow-lg" />
              <span class="rounded-full bg-black/60 px-3 py-1 text-xs font-medium text-white">
                Đang dò mã QR từ camera...
              </span>
            </div>

            <div
              v-else
              class="flex flex-col items-center gap-2 px-4 text-center text-sm text-slate-300"
            >
              <Camera class="h-10 w-10 text-slate-500" aria-hidden="true" />
              <p>Nhấn "Bật webcam quét QR" để bắt đầu quét mã từ điện thoại hội viên.</p>
            </div>
          </div>

          <div class="flex flex-wrap gap-2.5">
            <UiButton
              v-if="!isCameraActive"
              class="flex-1"
              size="lg"
              :disabled="cameraStarting || !hasCameraApi"
              @click="startCamera"
            >
              <Camera class="h-4 w-4" aria-hidden="true" />
              <span>{{ cameraStarting ? 'Đang mở camera...' : 'Bật webcam quét QR' }}</span>
            </UiButton>
            <UiButton
              v-else
              variant="destructive"
              class="flex-1"
              size="lg"
              @click="stopCamera()"
            >
              <CameraOff class="h-4 w-4" aria-hidden="true" />
              <span>Dừng webcam ({{ cameraCountdown }}s)</span>
            </UiButton>

            <UiButton
              type="button"
              variant="outline"
              size="lg"
              :disabled="isVerifying"
              @click="triggerQrImagePicker"
            >
              <ImagePlus class="h-4 w-4" aria-hidden="true" />
              <span>Quét từ ảnh</span>
            </UiButton>
          </div>
        </div>
      </UiCard>

      <!-- Nhập mã dự phòng thủ công -->
      <UiCard>
        <template #header>
          <div class="flex items-center gap-2.5">
            <div class="flex h-9 w-9 items-center justify-center rounded-xl bg-emerald-100 text-emerald-700">
              <Keyboard class="h-5 w-5" aria-hidden="true" />
            </div>
            <div>
              <h2 class="text-base font-bold text-slate-900">Nhập mã dự phòng / dán token</h2>
              <p class="text-xs text-slate-500">Luôn khả dụng khi không có webcam</p>
            </div>
          </div>
        </template>

        <form class="space-y-4" @submit.prevent="handleManualSubmit">
          <div class="space-y-2">
            <label for="checkin-token-input" class="block text-sm font-medium text-slate-700">
              Mã ngắn 8 ký tự hoặc chuỗi QR đã ký
            </label>
            <input
              id="checkin-token-input"
              ref="manualInputRef"
              v-model="manualInput"
              type="text"
              autocomplete="off"
              autocapitalize="characters"
              spellcheck="false"
              placeholder="Ví dụ: ABCD-2345 hoặc dán mã QR..."
              class="flex min-h-12 w-full rounded-xl border border-slate-300 bg-white px-4 py-2.5 font-mono text-base text-slate-900 placeholder:font-sans placeholder:text-slate-400 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-emerald-600/25 disabled:bg-slate-100"
              :disabled="isVerifying"
            />
            <p class="text-xs text-slate-500">
              Không phân biệt chữ hoa/thường hoặc dấu gạch nối. Mỗi mã chỉ xác thực được 1 lần.
            </p>
          </div>

          <div class="flex flex-wrap gap-2.5">
            <UiButton
              type="submit"
              class="flex-1"
              size="lg"
              :disabled="isVerifying || manualInput.trim().length === 0"
            >
              <CheckCircle2 v-if="!isVerifying" class="h-4 w-4" aria-hidden="true" />
              <RefreshCw v-else class="h-4 w-4 animate-spin" aria-hidden="true" />
              <span>{{ isVerifying ? 'Đang kiểm tra...' : 'Xác thực check-in' }}</span>
            </UiButton>
            <UiButton
              type="button"
              variant="outline"
              size="lg"
              :disabled="manualInput.length === 0 || isVerifying"
              @click="manualInput = ''"
            >
              Xóa
            </UiButton>
          </div>

          <!-- Thống kê nhanh trong ngày -->
          <div class="grid grid-cols-3 gap-3 pt-2">
            <div class="rounded-xl border border-slate-200 bg-slate-50 p-3 text-center">
              <p class="text-xs text-slate-500">Tổng lượt</p>
              <p class="mt-0.5 text-2xl font-bold text-slate-900">{{ totalLogs }}</p>
            </div>
            <div class="rounded-xl border border-emerald-200 bg-emerald-50 p-3 text-center">
              <p class="text-xs text-emerald-700">Hợp lệ</p>
              <p class="mt-0.5 text-2xl font-bold text-emerald-800">{{ successCount }}</p>
            </div>
            <div class="rounded-xl border border-red-200 bg-red-50 p-3 text-center">
              <p class="text-xs text-red-700">Từ chối</p>
              <p class="mt-0.5 text-2xl font-bold text-red-700">{{ rejectedCount }}</p>
            </div>
          </div>
        </form>
      </UiCard>
    </div>

    <!-- Nhật ký check-in hôm nay -->
    <UiCard>
      <template #header>
        <div class="flex flex-wrap items-center justify-between gap-3">
          <div>
            <h2 class="text-base font-bold text-slate-900">
              Nhật ký check-in ngày {{ formatDateVi(`${todayDate}T00:00:00+07:00`) }}
            </h2>
            <p class="text-xs text-slate-500">Tự động cập nhật sau mỗi lần quét</p>
          </div>
          <UiButton variant="outline" size="sm" :disabled="isLoadingLogs" @click="loadTodayLogs">
            <RefreshCw class="h-4 w-4" :class="isLoadingLogs && 'animate-spin'" aria-hidden="true" />
            <span>Làm mới</span>
          </UiButton>
        </div>
      </template>

      <UiAlert v-if="logsError" variant="destructive" class="mb-4">
        {{ logsError }}
      </UiAlert>

      <div v-if="isLoadingLogs && logs.length === 0" class="py-8 text-center text-sm text-slate-500">
        Đang tải nhật ký check-in hôm nay...
      </div>

      <div v-else-if="logs.length === 0" class="py-8 text-center text-sm text-slate-500">
        Chưa có lượt check-in nào trong ngày hôm nay.
      </div>

      <div v-else class="overflow-x-auto">
        <table class="w-full min-w-[640px] border-collapse text-left text-sm">
          <thead>
            <tr class="border-b border-slate-200 text-xs font-semibold uppercase tracking-wide text-slate-500">
              <th class="px-3 py-2.5">Giờ</th>
              <th class="px-3 py-2.5">Hội viên</th>
              <th class="px-3 py-2.5">Kênh</th>
              <th class="px-3 py-2.5">Trạng thái</th>
              <th class="px-3 py-2.5">Streak / Lý do</th>
              <th class="px-3 py-2.5">Lễ tân</th>
            </tr>
          </thead>
          <tbody class="divide-y divide-slate-100">
            <tr v-for="item in logs" :key="item.id" class="hover:bg-slate-50/70">
              <td class="whitespace-nowrap px-3 py-3 font-mono text-slate-700">
                {{ formatTimeVi(item.checkedInAt) }}
              </td>
              <td class="px-3 py-3 font-medium text-slate-900">
                {{ item.memberName || '—' }}
              </td>
              <td class="whitespace-nowrap px-3 py-3 text-slate-600">
                {{ CHECKIN_METHOD_LABELS[item.method] ?? item.method }}
              </td>
              <td class="whitespace-nowrap px-3 py-3">
                <UiBadge :variant="item.status === 'Success' ? 'success' : 'destructive'">
                  {{ CHECKIN_STATUS_LABELS[item.status] ?? item.status }}
                </UiBadge>
              </td>
              <td class="px-3 py-3 text-slate-600">
                <template v-if="item.status === 'Success'">
                  <UiBadge v-if="item.isFirstCheckinToday" variant="warning">
                    <Flame class="h-3 w-3" aria-hidden="true" />
                    <span>+1 Streak</span>
                  </UiBadge>
                  <span v-else class="text-xs text-slate-500">Vào lại trong ngày</span>
                </template>
                <span v-else class="text-xs font-medium text-red-700">
                  {{ formatRejectReasonVi(item.rejectReason) }}
                </span>
              </td>
              <td class="whitespace-nowrap px-3 py-3 text-slate-600">
                {{ item.staffName || '—' }}
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </UiCard>
  </div>
</template>
