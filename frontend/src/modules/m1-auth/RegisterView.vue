<script setup lang="ts">
import {
  ArrowLeft,
  Download,
  Dumbbell,
  Eye,
  EyeOff,
  Loader2,
  UserPlus,
} from 'lucide-vue-next'
import { onMounted, ref } from 'vue'
import { RouterLink, useRouter } from 'vue-router'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import UiInput from '@/components/ui/UiInput.vue'
import { ApiError } from '@/services/api'
import { homeRouteForRole, useAuthStore } from '@/stores/auth'

const router = useRouter()
const authStore = useAuthStore()

const fullName = ref('')
const email = ref('')
const phone = ref('')
const password = ref('')
const confirmPassword = ref('')
const showPassword = ref(false)
const submitting = ref(false)
const errorMessage = ref('')

onMounted(() => {
  if (authStore.isAuthenticated && authStore.user) {
    void router.replace(homeRouteForRole(authStore.user.role))
  }
})

async function handleSubmit(): Promise<void> {
  errorMessage.value = ''

  const trimmedName = fullName.value.trim()
  const trimmedEmail = email.value.trim()
  const trimmedPhone = phone.value.trim()

  if (!trimmedName) {
    errorMessage.value = 'Vui lòng nhập họ và tên.'
    return
  }

  if (!trimmedEmail && !trimmedPhone) {
    errorMessage.value = 'Vui lòng nhập ít nhất email hoặc số điện thoại.'
    return
  }

  if (password.value.length < 8) {
    errorMessage.value = 'Mật khẩu phải có ít nhất 8 ký tự.'
    return
  }

  if (password.value !== confirmPassword.value) {
    errorMessage.value = 'Mật khẩu xác nhận không khớp.'
    return
  }

  submitting.value = true
  try {
    const user = await authStore.register({
      fullName: trimmedName,
      email: trimmedEmail || null,
      phone: trimmedPhone || null,
      password: password.value,
    })
    await router.replace(homeRouteForRole(user.role))
  } catch (err) {
    if (err instanceof ApiError) {
      errorMessage.value = err.message
    } else {
      errorMessage.value = 'Không thể đăng ký lúc này. Vui lòng thử lại sau.'
    }
  } finally {
    submitting.value = false
  }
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
          to="/install"
          class="inline-flex min-h-10 items-center gap-1.5 rounded-lg border border-slate-200 bg-slate-50 px-3 text-xs font-medium text-slate-700 transition-colors hover:bg-slate-100 sm:text-sm"
        >
          <Download class="h-4 w-4 text-emerald-600" aria-hidden="true" />
          <span>Cài đặt PWA</span>
        </RouterLink>
      </div>
    </header>

    <!-- Main Form -->
    <main class="flex flex-1 items-center justify-center px-4 py-8 sm:py-12">
      <div class="w-full max-w-md space-y-5">
        <div class="space-y-1.5 text-center">
          <h1 class="text-2xl font-extrabold tracking-tight text-slate-900 sm:text-3xl">
            Đăng ký hội viên
          </h1>
          <p class="text-sm text-slate-600">
            Cung cấp ít nhất email hoặc số điện thoại để tạo tài khoản Smart Fitness.
          </p>
        </div>

        <UiCard>
          <form class="space-y-4" novalidate @submit.prevent="handleSubmit">
            <UiAlert v-if="errorMessage" variant="destructive" title="Chưa thể đăng ký">
              {{ errorMessage }}
            </UiAlert>

            <div class="space-y-1.5">
              <label for="reg-fullname" class="block text-sm font-medium text-slate-800">
                Họ và tên <span class="text-red-600">*</span>
              </label>
              <UiInput
                id="reg-fullname"
                v-model="fullName"
                name="fullName"
                type="text"
                autocomplete="name"
                placeholder="VD: Nguyễn Văn An"
                :disabled="submitting"
              />
            </div>

            <div class="space-y-1.5">
              <label for="reg-email" class="block text-sm font-medium text-slate-800">
                Email <span class="text-xs font-normal text-slate-500">(ít nhất email hoặc SĐT)</span>
              </label>
              <UiInput
                id="reg-email"
                v-model="email"
                name="email"
                type="email"
                autocomplete="email"
                placeholder="VD: nguyenvana@gmail.com"
                :disabled="submitting"
              />
            </div>

            <div class="space-y-1.5">
              <label for="reg-phone" class="block text-sm font-medium text-slate-800">
                Số điện thoại
                <span class="text-xs font-normal text-slate-500">(ít nhất email hoặc SĐT)</span>
              </label>
              <UiInput
                id="reg-phone"
                v-model="phone"
                name="phone"
                type="tel"
                autocomplete="tel"
                placeholder="VD: 0901234567"
                :disabled="submitting"
              />
            </div>

            <div class="space-y-1.5">
              <label for="reg-password" class="block text-sm font-medium text-slate-800">
                Mật khẩu <span class="text-red-600">*</span>
              </label>
              <div class="relative">
                <UiInput
                  id="reg-password"
                  v-model="password"
                  name="password"
                  :type="showPassword ? 'text' : 'password'"
                  autocomplete="new-password"
                  placeholder="Tối thiểu 8 ký tự"
                  :disabled="submitting"
                  class="pr-11"
                />
                <button
                  type="button"
                  class="absolute inset-y-0 right-0 flex w-11 items-center justify-center rounded-r-lg text-slate-500 transition-colors hover:text-slate-800"
                  :aria-label="showPassword ? 'Ẩn mật khẩu' : 'Hiện mật khẩu'"
                  @click="showPassword = !showPassword"
                >
                  <EyeOff v-if="showPassword" class="h-4 w-4" aria-hidden="true" />
                  <Eye v-else class="h-4 w-4" aria-hidden="true" />
                </button>
              </div>
            </div>

            <div class="space-y-1.5">
              <label for="reg-confirm-password" class="block text-sm font-medium text-slate-800">
                Xác nhận mật khẩu <span class="text-red-600">*</span>
              </label>
              <UiInput
                id="reg-confirm-password"
                v-model="confirmPassword"
                name="confirmPassword"
                :type="showPassword ? 'text' : 'password'"
                autocomplete="new-password"
                placeholder="Nhập lại mật khẩu"
                :disabled="submitting"
              />
            </div>

            <UiButton type="submit" size="mobile" class="w-full" :disabled="submitting">
              <Loader2 v-if="submitting" class="h-5 w-5 animate-spin" aria-hidden="true" />
              <UserPlus v-else class="h-5 w-5" aria-hidden="true" />
              <span>{{ submitting ? 'Đang tạo tài khoản...' : 'Đăng ký hội viên' }}</span>
            </UiButton>
          </form>

          <template #footer>
            <div class="flex flex-col items-center gap-2 text-center text-sm text-slate-600">
              <p>
                Đã có tài khoản?
                <RouterLink
                  to="/login"
                  class="font-semibold text-emerald-700 hover:text-emerald-800 hover:underline"
                >
                  Đăng nhập
                </RouterLink>
              </p>
              <RouterLink
                to="/"
                class="inline-flex items-center gap-1.5 text-xs font-medium text-slate-500 hover:text-slate-800"
              >
                <ArrowLeft class="h-3.5 w-3.5" aria-hidden="true" />
                <span>Quay về trang chủ</span>
              </RouterLink>
            </div>
          </template>
        </UiCard>
      </div>
    </main>
  </div>
</template>
