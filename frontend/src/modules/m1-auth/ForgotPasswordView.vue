<script setup lang="ts">
import {
  ArrowLeft,
  CheckCircle2,
  Dumbbell,
  KeyRound,
  Loader2,
  MailCheck,
  Send,
} from 'lucide-vue-next'
import { ref } from 'vue'
import { RouterLink } from 'vue-router'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import UiInput from '@/components/ui/UiInput.vue'
import { ApiError } from '@/services/api'
import { forgotPasswordApi, resetPasswordApi } from '@/services/authApi'

const step = ref<1 | 2>(1)
const identifier = ref('')
const otp = ref('')
const newPassword = ref('')
const confirmPassword = ref('')

const submitting = ref(false)
const errorMessage = ref('')
const infoMessage = ref('')
const resetSuccess = ref(false)

async function handleRequestOtp(): Promise<void> {
  errorMessage.value = ''
  infoMessage.value = ''

  const trimmed = identifier.value.trim()
  if (!trimmed) {
    errorMessage.value = 'Vui lòng nhập email hoặc số điện thoại.'
    return
  }

  submitting.value = true
  try {
    const res = await forgotPasswordApi(trimmed)
    infoMessage.value = res.message
    step.value = 2
  } catch (err) {
    if (err instanceof ApiError) {
      errorMessage.value = err.message
    } else {
      errorMessage.value = 'Không thể gửi mã OTP lúc này. Vui lòng thử lại sau.'
    }
  } finally {
    submitting.value = false
  }
}

async function handleResetPassword(): Promise<void> {
  errorMessage.value = ''

  const trimmedIdentifier = identifier.value.trim()
  const trimmedOtp = otp.value.trim()

  if (!/^\d{6}$/.test(trimmedOtp)) {
    errorMessage.value = 'Mã OTP phải gồm đúng 6 chữ số.'
    return
  }

  if (newPassword.value.length < 8) {
    errorMessage.value = 'Mật khẩu mới phải có ít nhất 8 ký tự.'
    return
  }

  if (newPassword.value !== confirmPassword.value) {
    errorMessage.value = 'Mật khẩu xác nhận không khớp.'
    return
  }

  submitting.value = true
  try {
    const res = await resetPasswordApi({
      identifier: trimmedIdentifier,
      otp: trimmedOtp,
      newPassword: newPassword.value,
    })
    infoMessage.value = res.message
    resetSuccess.value = true
  } catch (err) {
    if (err instanceof ApiError) {
      errorMessage.value = err.message
    } else {
      errorMessage.value = 'Không thể đặt lại mật khẩu lúc này. Vui lòng thử lại sau.'
    }
  } finally {
    submitting.value = false
  }
}

function goBackToStepOne(): void {
  errorMessage.value = ''
  step.value = 1
}
</script>

<template>
  <div class="flex min-h-svh flex-col bg-slate-50 text-slate-900">
    <!-- Top bar -->
    <header class="border-b border-slate-200 bg-white">
      <div class="mx-auto flex h-16 max-w-5xl items-center justify-between px-4 sm:px-6">
        <RouterLink
          to="/"
          class="inline-flex items-center gap-2.5 text-sm font-semibold text-slate-800 transition-colors hover:text-emerald-700"
        >
          <div
            class="flex h-9 w-9 items-center justify-center rounded-xl bg-emerald-600 text-white"
          >
            <Dumbbell class="h-5 w-5" aria-hidden="true" />
          </div>
          <span class="font-bold tracking-tight">Smart Fitness</span>
        </RouterLink>

        <RouterLink
          to="/login"
          class="inline-flex min-h-10 items-center gap-1.5 rounded-lg border border-slate-200 bg-slate-50 px-3 text-xs font-medium text-slate-700 transition-colors hover:bg-slate-100 sm:text-sm"
        >
          <span>Đăng nhập</span>
        </RouterLink>
      </div>
    </header>

    <!-- Main Form -->
    <main class="flex flex-1 items-center justify-center px-4 py-8 sm:py-12">
      <div class="w-full max-w-md space-y-5">
        <div class="space-y-1.5 text-center">
          <h1 class="text-2xl font-extrabold tracking-tight text-slate-900 sm:text-3xl">
            Khôi phục mật khẩu
          </h1>
          <p class="text-sm text-slate-600">
            {{
              step === 1
                ? 'Bước 1/2: Nhập email hoặc số điện thoại để nhận mã xác thực OTP.'
                : 'Bước 2/2: Nhập mã OTP 6 chữ số và đặt mật khẩu mới.'
            }}
          </p>
        </div>

        <UiCard>
          <div v-if="resetSuccess" class="space-y-4">
            <UiAlert variant="success" title="Đặt lại mật khẩu thành công">
              <template #icon>
                <CheckCircle2 class="mt-0.5 h-5 w-5 shrink-0" aria-hidden="true" />
              </template>
              {{ infoMessage }}
            </UiAlert>
            <UiButton as-child size="mobile" class="w-full">
              <RouterLink to="/login">
                <span>Quay lại đăng nhập</span>
              </RouterLink>
            </UiButton>
          </div>

          <form v-else-if="step === 1" class="space-y-4" novalidate @submit.prevent="handleRequestOtp">
            <UiAlert v-if="errorMessage" variant="destructive" title="Không thể gửi yêu cầu">
              {{ errorMessage }}
            </UiAlert>

            <div class="space-y-1.5">
              <label for="forgot-identifier" class="block text-sm font-medium text-slate-800">
                Email hoặc số điện thoại
              </label>
              <UiInput
                id="forgot-identifier"
                v-model="identifier"
                name="identifier"
                type="text"
                autocomplete="username"
                placeholder="VD: nguyenvana@gmail.com hoặc 0901234567"
                :disabled="submitting"
              />
            </div>

            <UiButton type="submit" size="mobile" class="w-full" :disabled="submitting">
              <Loader2 v-if="submitting" class="h-5 w-5 animate-spin" aria-hidden="true" />
              <Send v-else class="h-5 w-5" aria-hidden="true" />
              <span>{{ submitting ? 'Đang gửi mã OTP...' : 'Gửi mã OTP' }}</span>
            </UiButton>
          </form>

          <form v-else class="space-y-4" novalidate @submit.prevent="handleResetPassword">
            <UiAlert v-if="infoMessage" variant="info" title="Đã tiếp nhận yêu cầu">
              <template #icon>
                <MailCheck class="mt-0.5 h-5 w-5 shrink-0" aria-hidden="true" />
              </template>
              {{ infoMessage }}
            </UiAlert>

            <UiAlert v-if="errorMessage" variant="destructive" title="Đặt lại mật khẩu thất bại">
              {{ errorMessage }}
            </UiAlert>

            <div class="rounded-xl border border-slate-200 bg-slate-50 px-3.5 py-2.5 text-xs text-slate-600">
              Tài khoản đang khôi phục: <strong class="text-slate-900">{{ identifier }}</strong>
            </div>

            <div class="space-y-1.5">
              <label for="reset-otp" class="block text-sm font-medium text-slate-800">
                Mã OTP (6 chữ số)
              </label>
              <UiInput
                id="reset-otp"
                v-model="otp"
                name="otp"
                type="text"
                inputmode="numeric"
                autocomplete="one-time-code"
                placeholder="VD: 123456"
                :disabled="submitting"
                class="text-center font-mono text-lg tracking-[0.3em]"
              />
            </div>

            <div class="space-y-1.5">
              <label for="reset-new-password" class="block text-sm font-medium text-slate-800">
                Mật khẩu mới
              </label>
              <UiInput
                id="reset-new-password"
                v-model="newPassword"
                name="newPassword"
                type="password"
                autocomplete="new-password"
                placeholder="Tối thiểu 8 ký tự"
                :disabled="submitting"
              />
            </div>

            <div class="space-y-1.5">
              <label for="reset-confirm-password" class="block text-sm font-medium text-slate-800">
                Xác nhận mật khẩu mới
              </label>
              <UiInput
                id="reset-confirm-password"
                v-model="confirmPassword"
                name="confirmPassword"
                type="password"
                autocomplete="new-password"
                placeholder="Nhập lại mật khẩu mới"
                :disabled="submitting"
              />
            </div>

            <UiButton type="submit" size="mobile" class="w-full" :disabled="submitting">
              <Loader2 v-if="submitting" class="h-5 w-5 animate-spin" aria-hidden="true" />
              <KeyRound v-else class="h-5 w-5" aria-hidden="true" />
              <span>{{ submitting ? 'Đang cập nhật...' : 'Xác nhận đặt lại mật khẩu' }}</span>
            </UiButton>

            <button
              type="button"
              class="w-full py-1 text-center text-xs font-medium text-emerald-700 hover:text-emerald-800 hover:underline"
              :disabled="submitting"
              @click="goBackToStepOne"
            >
              Đổi tài khoản hoặc gửi lại mã OTP
            </button>
          </form>

          <template #footer>
            <div class="flex justify-center">
              <RouterLink
                to="/login"
                class="inline-flex items-center gap-1.5 text-sm font-medium text-slate-600 hover:text-slate-900"
              >
                <ArrowLeft class="h-4 w-4" aria-hidden="true" />
                <span>Quay lại đăng nhập</span>
              </RouterLink>
            </div>
          </template>
        </UiCard>
      </div>
    </main>
  </div>
</template>
