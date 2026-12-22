<script setup lang="ts">
import {
  ArrowLeft,
  Download,
  Dumbbell,
  Eye,
  EyeOff,
  Loader2,
  LogIn,
} from 'lucide-vue-next'
import { onMounted, ref } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import UiInput from '@/components/ui/UiInput.vue'
import { ApiError } from '@/services/api'
import { homeRouteForRole, useAuthStore, type UserRole } from '@/stores/auth'

const route = useRoute()
const router = useRouter()
const authStore = useAuthStore()

const identifier = ref('')
const password = ref('')
const showPassword = ref(false)
const submitting = ref(false)
const errorMessage = ref('')

function resolveRedirectTarget(role: UserRole): string {
  const defaultHome = homeRouteForRole(role)
  const rawRedirect = route.query.redirect
  if (typeof rawRedirect === 'string' && rawRedirect.startsWith('/') && !rawRedirect.startsWith('//')) {
    if (rawRedirect === defaultHome || rawRedirect.startsWith(`${defaultHome}/`)) {
      return rawRedirect
    }
  }
  return defaultHome
}

onMounted(() => {
  if (authStore.isAuthenticated && authStore.user) {
    void router.replace(resolveRedirectTarget(authStore.user.role))
  }
})

async function handleSubmit(): Promise<void> {
  errorMessage.value = ''

  const trimmedIdentifier = identifier.value.trim()
  if (!trimmedIdentifier) {
    errorMessage.value = 'Vui lòng nhập email hoặc số điện thoại.'
    return
  }

  if (!password.value) {
    errorMessage.value = 'Vui lòng nhập mật khẩu.'
    return
  }

  submitting.value = true
  try {
    const loggedInUser = await authStore.login(trimmedIdentifier, password.value)
    await router.replace(resolveRedirectTarget(loggedInUser.role))
  } catch (err) {
    if (err instanceof ApiError) {
      errorMessage.value = err.message
    } else {
      errorMessage.value = 'Không thể đăng nhập lúc này. Vui lòng thử lại sau.'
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
            Đăng nhập tài khoản
          </h1>
          <p class="text-sm text-slate-600">
            Sử dụng email hoặc số điện thoại đã đăng ký để truy cập Smart Fitness.
          </p>
        </div>

        <UiCard>
          <form class="space-y-4" novalidate @submit.prevent="handleSubmit">
            <UiAlert v-if="errorMessage" variant="destructive" title="Đăng nhập thất bại">
              {{ errorMessage }}
            </UiAlert>

            <div class="space-y-1.5">
              <label for="login-identifier" class="block text-sm font-medium text-slate-800">
                Email hoặc số điện thoại
              </label>
              <UiInput
                id="login-identifier"
                v-model="identifier"
                name="identifier"
                type="text"
                autocomplete="username"
                placeholder="VD: nguyenvana@gmail.com hoặc 0901234567"
                :disabled="submitting"
              />
            </div>

            <div class="space-y-1.5">
              <div class="flex items-center justify-between gap-2">
                <label for="login-password" class="block text-sm font-medium text-slate-800">
                  Mật khẩu
                </label>
                <RouterLink
                  to="/forgot-password"
                  class="text-xs font-medium text-emerald-700 hover:text-emerald-800 hover:underline"
                >
                  Quên mật khẩu?
                </RouterLink>
              </div>
              <div class="relative">
                <UiInput
                  id="login-password"
                  v-model="password"
                  name="password"
                  :type="showPassword ? 'text' : 'password'"
                  autocomplete="current-password"
                  placeholder="Nhập mật khẩu của bạn"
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

            <UiButton type="submit" size="mobile" class="w-full" :disabled="submitting">
              <Loader2 v-if="submitting" class="h-5 w-5 animate-spin" aria-hidden="true" />
              <LogIn v-else class="h-5 w-5" aria-hidden="true" />
              <span>{{ submitting ? 'Đang đăng nhập...' : 'Đăng nhập' }}</span>
            </UiButton>
          </form>

          <template #footer>
            <div class="flex flex-col items-center gap-2 text-center text-sm text-slate-600">
              <p>
                Chưa có tài khoản hội viên?
                <RouterLink
                  to="/register"
                  class="font-semibold text-emerald-700 hover:text-emerald-800 hover:underline"
                >
                  Đăng ký ngay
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
