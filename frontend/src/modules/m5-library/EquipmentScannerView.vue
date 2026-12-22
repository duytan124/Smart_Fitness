<script setup lang="ts">
import {
  AlertTriangle,
  ArrowLeft,
  Ban,
  Camera,
  CameraOff,
  Dumbbell,
  PlayCircle,
  QrCode,
  RefreshCw,
  Search,
  ShieldAlert,
  Wrench,
} from 'lucide-vue-next'
import { computed, nextTick, onBeforeUnmount, ref } from 'vue'
import { useRouter } from 'vue-router'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import {
  isCameraSupported,
  mapCameraErrorVi,
  requestCameraStream,
  stopCameraStream,
} from '@/platform/camera'
import { ApiError } from '@/services/api'
import { getEquipmentStatusLabel, getEquipmentStatusVariant } from '@/services/equipmentApi'
import {
  getDifficultyLabel,
  getDifficultyVariant,
  getExercisesByEquipmentCodeApi,
  getMuscleGroupLabel,
  type EquipmentExercisesResponseDto,
} from '@/services/exerciseApi'
import { homeRouteForRole, useAuthStore } from '@/stores/auth'

interface DetectedBarcode {
  rawValue?: string
}

interface BarcodeDetectorLike {
  detect(source: HTMLVideoElement): Promise<DetectedBarcode[]>
}

interface BarcodeDetectorConstructor {
  new (options?: { formats?: string[] }): BarcodeDetectorLike
}

const CAMERA_IDLE_TIMEOUT_SECONDS = 20

const QUICK_CODES = [
  { code: 'EQ-RACK-01', label: 'EQ-RACK-01 (Squat Rack)' },
  { code: 'EQ-SHPRESS-01', label: 'EQ-SHPRESS-01 (Đang bảo trì)' },
  { code: 'EQ-LEGCURL-01', label: 'EQ-LEGCURL-01 (Hỏng)' },
  { code: 'EQ-OLDMILL-01', label: 'EQ-OLDMILL-01 (Ngừng dùng)' },
  { code: 'EQ-TREAD-01', label: 'EQ-TREAD-01 (Máy chạy bộ)' },
] as const

function getBarcodeDetectorCtor(): BarcodeDetectorConstructor | null {
  if (typeof window === 'undefined') {
    return null
  }
  const maybeCtor = (window as unknown as { BarcodeDetector?: unknown }).BarcodeDetector
  if (typeof maybeCtor === 'function') {
    return maybeCtor as BarcodeDetectorConstructor
  }
  return null
}

const router = useRouter()
const authStore = useAuthStore()

const manualCode = ref('')
const isLoading = ref(false)
const lookupError = ref('')
const scanResult = ref<EquipmentExercisesResponseDto | null>(null)
const failedVideoIds = ref<Set<string>>(new Set())

const videoRef = ref<HTMLVideoElement | null>(null)
const isCameraActive = ref(false)
const cameraStarting = ref(false)
const cameraError = ref('')
const cameraCountdown = ref(CAMERA_IDLE_TIMEOUT_SECONDS)
const hasCameraApi = ref(isCameraSupported())
const hasBarcodeDetector = ref(getBarcodeDetectorCtor() !== null)

let activeStream: MediaStream | null = null
let scanInterval: ReturnType<typeof setInterval> | null = null
let timeoutTimer: ReturnType<typeof setInterval> | null = null
let detector: BarcodeDetectorLike | null = null
let isDetectingFrame = false
let isDisposed = false

const backRoute = computed(() =>
  authStore.user ? homeRouteForRole(authStore.user.role) : '/',
)

const isMemberRole = computed(() => authStore.user?.role === 'Member')

const warningExercisesCount = computed(
  () => scanResult.value?.exercises.filter((ex) => ex.hasInjuryWarning).length ?? 0,
)

function stopCamera(reasonMessage = ''): void {
  if (scanInterval) {
    clearInterval(scanInterval)
    scanInterval = null
  }
  if (timeoutTimer) {
    clearInterval(timeoutTimer)
    timeoutTimer = null
  }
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

async function startCamera(): Promise<void> {
  if (isCameraActive.value || cameraStarting.value) {
    return
  }

  cameraError.value = ''
  if (!isCameraSupported()) {
    cameraError.value =
      'Thiết bị hoặc trình duyệt hiện tại không hỗ trợ truy cập camera. Vui lòng nhập mã thiết bị thủ công.'
    return
  }

  const BarcodeDetectorCtor = getBarcodeDetectorCtor()
  if (!BarcodeDetectorCtor) {
    hasBarcodeDetector.value = false
    cameraError.value =
      'Trình duyệt này chưa hỗ trợ API BarcodeDetector để quét QR trực tiếp. Vui lòng dùng Chrome/Edge hoặc nhập mã thiết bị thủ công.'
    return
  }

  cameraStarting.value = true
  try {
    const stream = await requestCameraStream({
      video: { facingMode: 'environment' },
      audio: false,
    })

    if (isDisposed) {
      stopCameraStream(stream)
      return
    }

    activeStream = stream
    isCameraActive.value = true
    cameraCountdown.value = CAMERA_IDLE_TIMEOUT_SECONDS

    await nextTick()
    if (videoRef.value) {
      videoRef.value.srcObject = stream
      await videoRef.value.play()
    }

    detector = new BarcodeDetectorCtor({ formats: ['qr_code'] })

    timeoutTimer = setInterval(() => {
      cameraCountdown.value = Math.max(0, cameraCountdown.value - 1)
      if (cameraCountdown.value <= 0) {
        stopCamera('Camera đã tự động tắt sau 20 giây để tiết kiệm pin.')
      }
    }, 1000)

    scanInterval = setInterval(() => {
      void scanVideoFrame()
    }, 250)
  } catch (error: unknown) {
    stopCamera()
    cameraError.value = mapCameraErrorVi(error).message
  } finally {
    cameraStarting.value = false
  }
}

async function scanVideoFrame(): Promise<void> {
  if (
    !isCameraActive.value ||
    !videoRef.value ||
    !detector ||
    isDetectingFrame ||
    isLoading.value
  ) {
    return
  }

  if (videoRef.value.readyState < 2) {
    return
  }

  isDetectingFrame = true
  try {
    const detected = await detector.detect(videoRef.value)
    const rawValue = detected[0]?.rawValue?.trim()
    if (rawValue && rawValue.length > 0) {
      stopCamera()
      manualCode.value = rawValue.toUpperCase()
      await lookupEquipment(rawValue)
    }
  } catch {
    // Bỏ qua lỗi khung hình tạm thời khi camera đang lấy nét.
  } finally {
    isDetectingFrame = false
  }
}

async function lookupEquipment(rawCode: string): Promise<void> {
  const code = rawCode.trim().toUpperCase()
  if (!code) {
    lookupError.value = 'Vui lòng nhập hoặc quét mã thiết bị (ví dụ: EQ-RACK-01).'
    return
  }

  manualCode.value = code
  lookupError.value = ''
  isLoading.value = true
  failedVideoIds.value = new Set()

  try {
    const data = await getExercisesByEquipmentCodeApi(code)
    if (isDisposed) return
    scanResult.value = data
  } catch (error: unknown) {
    if (isDisposed) return
    scanResult.value = null
    lookupError.value =
      error instanceof ApiError
        ? error.message
        : 'Không thể tra cứu thông tin thiết bị. Vui lòng thử lại.'
  } finally {
    isLoading.value = false
  }
}

function handleQuickSelect(code: string): void {
  void lookupEquipment(code)
}

function handleVideoError(exerciseId: string): void {
  const next = new Set(failedVideoIds.value)
  next.add(exerciseId)
  failedVideoIds.value = next
}

function canPlayVideo(videoUrl: string | null, exerciseId: string): boolean {
  return Boolean(videoUrl && videoUrl.trim().length > 0 && !failedVideoIds.value.has(exerciseId))
}

function goBack(): void {
  void router.push(backRoute.value)
}

onBeforeUnmount(() => {
  isDisposed = true
  stopCamera()
})
</script>

<template>
  <div class="flex min-h-svh flex-col bg-slate-50 text-slate-900">
    <!-- Top Header -->
    <header
      class="sticky top-0 z-30 flex h-16 items-center justify-between gap-3 border-b border-slate-200 bg-white/95 px-4 pt-[env(safe-area-inset-top)] backdrop-blur"
    >
      <div class="flex min-w-0 items-center gap-2.5">
        <button
          type="button"
          class="flex h-10 w-10 shrink-0 cursor-pointer items-center justify-center rounded-xl border border-slate-200 bg-white text-slate-700 transition-colors hover:bg-slate-100"
          aria-label="Quay lại"
          @click="goBack"
        >
          <ArrowLeft class="h-5 w-5" aria-hidden="true" />
        </button>
        <div class="min-w-0">
          <h1 class="truncate text-base font-bold leading-tight text-slate-900">
            Quét QR thiết bị
          </h1>
          <p class="truncate text-xs text-slate-500">
            Hướng dẫn tập luyện &amp; cảnh báo chấn thương cá nhân hóa
          </p>
        </div>
      </div>

      <UiBadge v-if="isMemberRole" variant="default" class="shrink-0">
        Đối chiếu chấn thương
      </UiBadge>
    </header>

    <main class="mx-auto w-full max-w-4xl flex-1 space-y-5 px-4 py-5 pb-12">
      <!-- Camera + Manual lookup grid -->
      <div class="grid gap-5 lg:grid-cols-2">
        <!-- Webcam / Camera Scanner -->
        <UiCard>
          <template #header>
            <div class="flex items-center justify-between gap-2">
              <div class="flex items-center gap-2">
                <QrCode class="h-5 w-5 text-emerald-600" aria-hidden="true" />
                <h2 class="text-sm font-bold text-slate-900">Quét tem QR trên máy tập</h2>
              </div>
              <UiBadge v-if="isCameraActive" variant="warning">
                Tự tắt {{ cameraCountdown }}s
              </UiBadge>
            </div>
          </template>

          <div class="space-y-3">
            <UiAlert v-if="!hasBarcodeDetector" variant="info">
              Trình duyệt hiện tại không hỗ trợ API <code>BarcodeDetector</code>. Bạn có thể nhập mã
              thiết bị hoặc chọn nhanh ở khung bên cạnh.
            </UiAlert>
            <UiAlert v-else-if="!hasCameraApi" variant="warning">
              Không tìm thấy camera trên thiết bị. Vui lòng nhập mã thiết bị thủ công.
            </UiAlert>
            <UiAlert v-if="cameraError" variant="warning">
              {{ cameraError }}
            </UiAlert>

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
                class="pointer-events-none absolute inset-0 flex items-center justify-center"
              >
                <div class="h-40 w-40 rounded-2xl border-4 border-emerald-400/90 shadow-lg" />
              </div>
              <div
                v-else
                class="flex flex-col items-center gap-2 px-4 text-center text-sm text-slate-300"
              >
                <Camera class="h-9 w-9 text-slate-500" aria-hidden="true" />
                <p>Đưa camera lại gần mã QR tĩnh dán trên thiết bị phòng tập.</p>
              </div>
            </div>

            <div class="flex gap-2">
              <UiButton
                v-if="!isCameraActive"
                class="flex-1"
                size="mobile"
                :disabled="cameraStarting || !hasCameraApi || !hasBarcodeDetector"
                @click="startCamera"
              >
                <Camera class="h-4.5 w-4.5" aria-hidden="true" />
                <span>{{ cameraStarting ? 'Đang mở camera...' : 'Bật camera quét QR' }}</span>
              </UiButton>
              <UiButton
                v-else
                variant="destructive"
                class="flex-1"
                size="mobile"
                @click="stopCamera()"
              >
                <CameraOff class="h-4.5 w-4.5" aria-hidden="true" />
                <span>Dừng camera ({{ cameraCountdown }}s)</span>
              </UiButton>
            </div>
          </div>
        </UiCard>

        <!-- Manual code input & Quick hint chips -->
        <UiCard>
          <template #header>
            <div class="flex items-center gap-2">
              <Search class="h-5 w-5 text-emerald-600" aria-hidden="true" />
              <h2 class="text-sm font-bold text-slate-900">Nhập mã thiết bị thủ công</h2>
            </div>
          </template>

          <form class="space-y-4" @submit.prevent="lookupEquipment(manualCode)">
            <div class="space-y-1.5">
              <label for="equipment-code-input" class="block text-sm font-medium text-slate-700">
                Mã thiết bị (in dưới mã QR)
              </label>
              <input
                id="equipment-code-input"
                v-model="manualCode"
                type="text"
                autocomplete="off"
                autocapitalize="characters"
                spellcheck="false"
                placeholder="Ví dụ: EQ-RACK-01"
                class="flex min-h-12 w-full rounded-xl border border-slate-300 bg-white px-4 py-2.5 font-mono text-base uppercase text-slate-900 placeholder:font-sans placeholder:normal-case placeholder:text-slate-400 focus-visible:border-emerald-600 focus-visible:outline-2 focus-visible:outline-emerald-600/25 disabled:bg-slate-100"
                :disabled="isLoading"
              />
            </div>

            <UiButton
              type="submit"
              class="w-full"
              size="mobile"
              :disabled="isLoading || manualCode.trim().length === 0"
            >
              <RefreshCw v-if="isLoading" class="h-4.5 w-4.5 animate-spin" aria-hidden="true" />
              <Search v-else class="h-4.5 w-4.5" aria-hidden="true" />
              <span>{{ isLoading ? 'Đang tra cứu...' : 'Xem bài tập trên máy này' }}</span>
            </UiButton>

            <div class="space-y-2 border-t border-slate-100 pt-3">
              <p class="text-xs font-semibold text-slate-600">Gợi ý mã thiết bị mẫu:</p>
              <div class="flex flex-wrap gap-2">
                <button
                  v-for="chip in QUICK_CODES"
                  :key="chip.code"
                  type="button"
                  class="cursor-pointer rounded-full border border-slate-200 bg-slate-50 px-3 py-1.5 font-mono text-xs font-semibold text-slate-700 transition-colors hover:border-emerald-500 hover:bg-emerald-50 hover:text-emerald-800"
                  :disabled="isLoading"
                  @click="handleQuickSelect(chip.code)"
                >
                  {{ chip.label }}
                </button>
              </div>
            </div>
          </form>
        </UiCard>
      </div>

      <UiAlert v-if="lookupError" variant="destructive" title="Không tìm thấy thiết bị">
        {{ lookupError }}
      </UiAlert>

      <!-- Lookup Result -->
      <section v-if="scanResult" class="space-y-4">
        <!-- Equipment Info Banner -->
        <UiCard>
          <div class="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
            <div class="space-y-1">
              <div class="flex flex-wrap items-center gap-2">
                <span
                  class="inline-flex rounded-md border border-slate-200 bg-slate-100 px-2.5 py-1 font-mono text-xs font-bold text-slate-900"
                >
                  {{ scanResult.equipment.code }}
                </span>
                <UiBadge :variant="getEquipmentStatusVariant(scanResult.equipment.status)">
                  {{
                    scanResult.equipment.statusLabel ||
                    getEquipmentStatusLabel(scanResult.equipment.status)
                  }}
                </UiBadge>
                <span class="text-xs font-medium text-slate-500">
                  {{ scanResult.equipment.zone }}
                </span>
              </div>
              <h2 class="text-xl font-bold text-slate-900">
                {{ scanResult.equipment.name }}
              </h2>
              <p v-if="scanResult.equipment.description" class="text-sm text-slate-600">
                {{ scanResult.equipment.description }}
              </p>
            </div>

            <div
              v-if="warningExercisesCount > 0"
              class="inline-flex shrink-0 items-center gap-2 rounded-xl border-2 border-red-600 bg-red-50 px-3.5 py-2 text-xs font-bold text-red-700"
            >
              <ShieldAlert class="h-4.5 w-4.5 shrink-0" aria-hidden="true" />
              <span>{{ warningExercisesCount }} bài có cảnh báo chấn thương</span>
            </div>
          </div>
        </UiCard>

        <!-- Status Warnings: Decommissioned / Broken / Maintenance -->
        <UiAlert
          v-if="scanResult.isDecommissioned"
          variant="destructive"
          title="Thiết bị đã ngừng sử dụng"
        >
          <template #icon>
            <Ban class="mt-0.5 h-5 w-5 shrink-0" aria-hidden="true" />
          </template>
          {{
            scanResult.warningMessage ||
            'Thiết bị đã ngừng sử dụng. Vui lòng không tập trên máy này và liên hệ lễ tân để được hướng dẫn.'
          }}
        </UiAlert>

        <UiAlert
          v-else-if="scanResult.equipment.status === 'Broken'"
          variant="destructive"
          title="Thiết bị đang hỏng — Không sử dụng"
        >
          <template #icon>
            <AlertTriangle class="mt-0.5 h-5 w-5 shrink-0" aria-hidden="true" />
          </template>
          {{
            scanResult.warningMessage ||
            'Cảnh báo: Thiết bị đang hỏng, vui lòng không sử dụng.'
          }}
          Bạn vẫn có thể tham khảo danh sách bài tập bên dưới để trao đổi với PT chọn bài thay thế.
        </UiAlert>

        <UiAlert
          v-else-if="scanResult.equipment.status === 'Maintenance'"
          variant="warning"
          title="Thiết bị đang bảo trì"
        >
          <template #icon>
            <Wrench class="mt-0.5 h-5 w-5 shrink-0" aria-hidden="true" />
          </template>
          {{
            scanResult.warningMessage ||
            'Lưu ý: Thiết bị đang được bảo trì, vui lòng sử dụng thiết bị khác.'
          }}
        </UiAlert>

        <!-- Empty state for decommissioned or no exercises -->
        <UiCard v-if="scanResult.exercises.length === 0" class="py-10 text-center">
          <Dumbbell class="mx-auto h-10 w-10 text-slate-300" aria-hidden="true" />
          <p class="mt-3 text-sm font-semibold text-slate-700">
            {{
              scanResult.isDecommissioned
                ? 'Không hiển thị bài tập cho thiết bị đã ngừng sử dụng.'
                : 'Chưa có bài tập nào được gắn với thiết bị này.'
            }}
          </p>
        </UiCard>

        <!-- Exercise List -->
        <div v-else class="grid gap-4 md:grid-cols-2">
          <article
            v-for="exercise in scanResult.exercises"
            :key="exercise.id"
            class="flex flex-col overflow-hidden rounded-2xl bg-white shadow-xs transition-shadow"
            :class="
              exercise.hasInjuryWarning
                ? 'border-4 border-red-600 bg-red-50/30 shadow-red-100'
                : 'border border-slate-200'
            "
          >
            <!-- Prominent RED warning banner when injury matches -->
            <div
              v-if="exercise.hasInjuryWarning"
              class="flex items-start gap-2.5 bg-red-600 px-4 py-3 text-white"
              role="alert"
            >
              <ShieldAlert class="mt-0.5 h-5 w-5 shrink-0" aria-hidden="true" />
              <div class="space-y-1">
                <p class="text-xs font-extrabold uppercase tracking-wider">
                  Cảnh báo chấn thương
                </p>
                <p class="text-xs font-medium text-red-50">
                  Không phù hợp với hồ sơ chấn thương của bạn:
                  <strong>
                    {{ exercise.matchedInjuries.map((i) => i.labelVi).join(', ') }}
                  </strong>
                </p>
              </div>
            </div>

            <!-- Unavailable badge banner -->
            <div
              v-if="exercise.equipmentUnavailable"
              class="flex items-center gap-2 border-b border-amber-200 bg-amber-50 px-4 py-2 text-xs font-semibold text-amber-800"
            >
              <Wrench class="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
              <span>Máy tạm thời không khả dụng ({{ scanResult.equipment.statusLabel }})</span>
            </div>

            <div class="flex flex-1 flex-col gap-3 p-4">
              <div class="space-y-1.5">
                <div class="flex flex-wrap items-center gap-1.5">
                  <span class="font-mono text-[11px] font-bold text-slate-500">
                    {{ exercise.code }}
                  </span>
                  <UiBadge variant="default">
                    {{ exercise.primaryMuscleLabel || getMuscleGroupLabel(exercise.primaryMuscle) }}
                  </UiBadge>
                  <UiBadge :variant="getDifficultyVariant(exercise.difficulty)">
                    {{ exercise.difficultyLabel || getDifficultyLabel(exercise.difficulty) }}
                  </UiBadge>
                </div>
                <h3 class="text-base font-bold text-slate-900">
                  {{ exercise.name }}
                </h3>
                <p v-if="exercise.secondaryMuscles.length > 0" class="text-xs text-slate-500">
                  Cơ phụ:
                  {{ exercise.secondaryMuscles.map(getMuscleGroupLabel).join(', ') }}
                </p>
              </div>

              <!-- Video preview with graceful text SetupGuide fallback -->
              <div
                v-if="canPlayVideo(exercise.videoUrl, exercise.id)"
                class="overflow-hidden rounded-xl border border-slate-200 bg-slate-950"
              >
                <video
                  :src="exercise.videoUrl || undefined"
                  playsinline
                  muted
                  controls
                  loop
                  preload="metadata"
                  class="aspect-video w-full object-contain"
                  @error="handleVideoError(exercise.id)"
                />
              </div>
              <div
                v-else
                class="flex items-center gap-2 rounded-xl border border-dashed border-slate-300 bg-slate-50 px-3 py-2 text-xs text-slate-600"
              >
                <PlayCircle class="h-4 w-4 shrink-0 text-slate-400" aria-hidden="true" />
                <span>Chưa có video minh họa — vui lòng xem hướng dẫn chi tiết bên dưới.</span>
              </div>

              <!-- SetupGuide -->
              <div class="rounded-xl bg-slate-50 p-3 text-sm leading-relaxed text-slate-700">
                <p class="mb-1 text-xs font-bold uppercase tracking-wide text-slate-500">
                  Hướng dẫn thực hiện
                </p>
                <p class="whitespace-pre-line">{{ exercise.setupGuide }}</p>
              </div>

              <!-- Contraindication tags -->
              <div
                v-if="exercise.contraindications.length > 0"
                class="mt-auto space-y-1.5 border-t border-slate-100 pt-2.5"
              >
                <p class="text-[11px] font-semibold text-slate-500">
                  Lưu ý chống chỉ định:
                </p>
                <div class="flex flex-wrap gap-1.5">
                  <UiBadge
                    v-for="tag in exercise.contraindications"
                    :key="tag.code"
                    :variant="
                      exercise.matchedInjuries.some((m) => m.code === tag.code)
                        ? 'destructive'
                        : 'secondary'
                    "
                  >
                    {{ tag.labelVi }}
                  </UiBadge>
                </div>
              </div>
            </div>
          </article>
        </div>
      </section>
    </main>
  </div>
</template>
