<script setup lang="ts">
import {
  ChevronLeft,
  ChevronRight,
  Loader2,
  Lock,
  Search,
  Unlock,
  Users,
  X,
} from 'lucide-vue-next'
import { computed, onMounted, ref } from 'vue'
import UiAlert from '@/components/ui/UiAlert.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiButton from '@/components/ui/UiButton.vue'
import UiCard from '@/components/ui/UiCard.vue'
import UiInput from '@/components/ui/UiInput.vue'
import { formatDateTimeVi } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  listMembersApi,
  lockMemberApi,
  unlockMemberApi,
  type MemberSummaryDto,
} from '@/services/authApi'

type StatusFilter = 'all' | 'active' | 'locked'

const PAGE_SIZE = 10

const members = ref<MemberSummaryDto[]>([])
const totalCount = ref(0)
const page = ref(1)
const searchInput = ref('')
const appliedSearch = ref('')
const statusFilter = ref<StatusFilter>('all')

const loading = ref(false)
const actionMemberId = ref<string | null>(null)
const errorMessage = ref('')
const successMessage = ref('')

// Lock modal state
const lockModalMember = ref<MemberSummaryDto | null>(null)
const lockReason = ref('')
const lockModalError = ref('')
const lockSubmitting = ref(false)

const totalPages = computed(() => Math.max(1, Math.ceil(totalCount.value / PAGE_SIZE)))

async function loadMembers(): Promise<void> {
  loading.value = true
  errorMessage.value = ''
  try {
    const isLockedParam =
      statusFilter.value === 'all' ? null : statusFilter.value === 'locked'

    const result = await listMembersApi({
      search: appliedSearch.value,
      isLocked: isLockedParam,
      page: page.value,
      pageSize: PAGE_SIZE,
    })

    members.value = result.items
    totalCount.value = result.totalCount
    page.value = result.page
  } catch (err) {
    if (err instanceof ApiError) {
      errorMessage.value = err.message
    } else {
      errorMessage.value = 'Không thể tải danh sách hội viên. Vui lòng thử lại.'
    }
  } finally {
    loading.value = false
  }
}

function handleSearch(): void {
  appliedSearch.value = searchInput.value.trim()
  page.value = 1
  void loadMembers()
}

function handleClearSearch(): void {
  searchInput.value = ''
  appliedSearch.value = ''
  page.value = 1
  void loadMembers()
}

function handleChangeFilter(next: StatusFilter): void {
  if (statusFilter.value === next) {
    return
  }
  statusFilter.value = next
  page.value = 1
  void loadMembers()
}

function goToPage(nextPage: number): void {
  if (nextPage < 1 || nextPage > totalPages.value || nextPage === page.value) {
    return
  }
  page.value = nextPage
  void loadMembers()
}

function openLockModal(member: MemberSummaryDto): void {
  lockModalMember.value = member
  lockReason.value = ''
  lockModalError.value = ''
  successMessage.value = ''
}

function closeLockModal(): void {
  if (lockSubmitting.value) {
    return
  }
  lockModalMember.value = null
  lockReason.value = ''
  lockModalError.value = ''
}

async function confirmLockMember(): Promise<void> {
  const target = lockModalMember.value
  if (!target) {
    return
  }

  const trimmed = lockReason.value.trim()
  if (!trimmed) {
    lockModalError.value = 'Vui lòng nhập lý do khóa tài khoản.'
    return
  }

  lockSubmitting.value = true
  lockModalError.value = ''
  errorMessage.value = ''
  try {
    await lockMemberApi(target.id, trimmed)
    successMessage.value = `Đã khóa tài khoản hội viên ${target.fullName}.`
    lockModalMember.value = null
    lockReason.value = ''
    await loadMembers()
  } catch (err) {
    if (err instanceof ApiError) {
      lockModalError.value = err.message
    } else {
      lockModalError.value = 'Không thể khóa tài khoản lúc này. Vui lòng thử lại.'
    }
  } finally {
    lockSubmitting.value = false
  }
}

async function handleUnlockMember(member: MemberSummaryDto): Promise<void> {
  actionMemberId.value = member.id
  errorMessage.value = ''
  successMessage.value = ''
  try {
    await unlockMemberApi(member.id)
    successMessage.value = `Đã mở khóa tài khoản hội viên ${member.fullName}.`
    await loadMembers()
  } catch (err) {
    if (err instanceof ApiError) {
      errorMessage.value = err.message
    } else {
      errorMessage.value = 'Không thể mở khóa tài khoản lúc này. Vui lòng thử lại.'
    }
  } finally {
    actionMemberId.value = null
  }
}

onMounted(() => {
  void loadMembers()
})
</script>

<template>
  <div class="space-y-5">
    <div class="flex flex-col gap-2 sm:flex-row sm:items-end sm:justify-between">
      <div>
        <h2 class="text-xl font-bold tracking-tight text-slate-900">Quản lý tài khoản hội viên</h2>
        <p class="text-sm text-slate-600">
          Tìm kiếm, lọc trạng thái và khóa/mở khóa quyền đăng nhập của hội viên.
        </p>
      </div>
      <UiBadge variant="secondary">Tổng cộng: {{ totalCount }} hội viên</UiBadge>
    </div>

    <UiAlert v-if="successMessage" variant="success">
      {{ successMessage }}
    </UiAlert>

    <UiAlert v-if="errorMessage" variant="destructive" title="Đã xảy ra lỗi">
      {{ errorMessage }}
    </UiAlert>

    <!-- Search & Filter Bar -->
    <UiCard>
      <div class="flex flex-col gap-4 lg:flex-row lg:items-center lg:justify-between">
        <form class="flex flex-1 items-center gap-2" @submit.prevent="handleSearch">
          <div class="relative flex-1">
            <Search
              class="pointer-events-none absolute top-1/2 left-3 h-4 w-4 -translate-y-1/2 text-slate-400"
              aria-hidden="true"
            />
            <UiInput
              v-model="searchInput"
              type="text"
              placeholder="Tìm theo họ tên, email hoặc số điện thoại..."
              class="pl-9 pr-9"
            />
            <button
              v-if="searchInput"
              type="button"
              class="absolute top-1/2 right-2 flex h-7 w-7 -translate-y-1/2 items-center justify-center rounded-md text-slate-400 hover:bg-slate-100 hover:text-slate-700"
              aria-label="Xóa từ khóa tìm kiếm"
              @click="handleClearSearch"
            >
              <X class="h-4 w-4" aria-hidden="true" />
            </button>
          </div>
          <UiButton type="submit" :disabled="loading">Tìm kiếm</UiButton>
        </form>

        <div class="flex flex-wrap items-center gap-1.5" role="group" aria-label="Lọc trạng thái">
          <UiButton
            size="sm"
            :variant="statusFilter === 'all' ? 'secondary' : 'outline'"
            @click="handleChangeFilter('all')"
          >
            Tất cả
          </UiButton>
          <UiButton
            size="sm"
            :variant="statusFilter === 'active' ? 'default' : 'outline'"
            @click="handleChangeFilter('active')"
          >
            Đang hoạt động
          </UiButton>
          <UiButton
            size="sm"
            :variant="statusFilter === 'locked' ? 'destructive' : 'outline'"
            @click="handleChangeFilter('locked')"
          >
            Đã khóa
          </UiButton>
        </div>
      </div>
    </UiCard>

    <!-- List Content -->
    <UiCard class="overflow-hidden p-0">
      <div v-if="loading" class="flex items-center justify-center gap-2 py-12 text-sm text-slate-500">
        <Loader2 class="h-5 w-5 animate-spin text-emerald-600" aria-hidden="true" />
        <span>Đang tải danh sách hội viên...</span>
      </div>

      <div
        v-else-if="members.length === 0"
        class="flex flex-col items-center justify-center gap-2 px-6 py-12 text-center"
      >
        <div class="flex h-12 w-12 items-center justify-center rounded-2xl bg-slate-100 text-slate-400">
          <Users class="h-6 w-6" aria-hidden="true" />
        </div>
        <p class="text-sm font-semibold text-slate-800">Không tìm thấy hội viên phù hợp</p>
        <p class="text-xs text-slate-500">
          Thử thay đổi từ khóa tìm kiếm hoặc bộ lọc trạng thái.
        </p>
      </div>

      <div v-else>
        <!-- Desktop Table -->
        <div class="hidden overflow-x-auto md:block">
          <table class="w-full text-left text-sm">
            <thead class="border-b border-slate-200 bg-slate-50 text-xs font-semibold uppercase tracking-wide text-slate-500">
              <tr>
                <th class="px-5 py-3.5">Hội viên</th>
                <th class="px-5 py-3.5">Liên hệ</th>
                <th class="px-5 py-3.5">Ngày tham gia</th>
                <th class="px-5 py-3.5">Trạng thái</th>
                <th class="px-5 py-3.5 text-right">Thao tác</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-slate-100">
              <tr v-for="member in members" :key="member.id" class="hover:bg-slate-50/70">
                <td class="px-5 py-4 align-top font-semibold text-slate-900">
                  {{ member.fullName }}
                </td>
                <td class="px-5 py-4 align-top text-slate-600">
                  <p v-if="member.email" class="truncate">{{ member.email }}</p>
                  <p v-if="member.phone" class="text-xs text-slate-500">{{ member.phone }}</p>
                </td>
                <td class="px-5 py-4 align-top whitespace-nowrap text-slate-600">
                  {{ formatDateTimeVi(member.createdAt) }}
                </td>
                <td class="px-5 py-4 align-top">
                  <UiBadge :variant="member.isLocked ? 'destructive' : 'success'">
                    {{ member.isLocked ? 'Đã khóa' : 'Đang hoạt động' }}
                  </UiBadge>
                  <p v-if="member.isLocked && member.lockedReason" class="mt-1 max-w-xs text-xs text-red-700">
                    Lý do: {{ member.lockedReason }}
                  </p>
                  <p v-if="member.isLocked && member.lockedAt" class="text-[11px] text-slate-400">
                    Khóa lúc {{ formatDateTimeVi(member.lockedAt) }}
                  </p>
                </td>
                <td class="px-5 py-4 align-top text-right">
                  <UiButton
                    v-if="!member.isLocked"
                    variant="destructive"
                    size="sm"
                    :disabled="actionMemberId === member.id"
                    @click="openLockModal(member)"
                  >
                    <Lock class="h-3.5 w-3.5" aria-hidden="true" />
                    <span>Khóa</span>
                  </UiButton>
                  <UiButton
                    v-else
                    variant="outline"
                    size="sm"
                    :disabled="actionMemberId === member.id"
                    @click="handleUnlockMember(member)"
                  >
                    <Loader2
                      v-if="actionMemberId === member.id"
                      class="h-3.5 w-3.5 animate-spin"
                      aria-hidden="true"
                    />
                    <Unlock v-else class="h-3.5 w-3.5 text-emerald-600" aria-hidden="true" />
                    <span>Mở khóa</span>
                  </UiButton>
                </td>
              </tr>
            </tbody>
          </table>
        </div>

        <!-- Mobile Cards -->
        <ul class="divide-y divide-slate-100 md:hidden">
          <li v-for="member in members" :key="member.id" class="space-y-3 p-4">
            <div class="flex items-start justify-between gap-2">
              <div class="min-w-0">
                <p class="truncate text-sm font-bold text-slate-900">{{ member.fullName }}</p>
                <p v-if="member.email" class="truncate text-xs text-slate-600">{{ member.email }}</p>
                <p v-if="member.phone" class="text-xs text-slate-500">{{ member.phone }}</p>
              </div>
              <UiBadge :variant="member.isLocked ? 'destructive' : 'success'">
                {{ member.isLocked ? 'Đã khóa' : 'Hoạt động' }}
              </UiBadge>
            </div>

            <div class="text-xs text-slate-500">
              Tham gia: {{ formatDateTimeVi(member.createdAt) }}
            </div>

            <div v-if="member.isLocked && member.lockedReason" class="rounded-lg bg-red-50 p-2.5 text-xs text-red-700">
              <strong>Lý do khóa:</strong> {{ member.lockedReason }}
            </div>

            <div class="flex justify-end">
              <UiButton
                v-if="!member.isLocked"
                variant="destructive"
                size="sm"
                class="w-full sm:w-auto"
                @click="openLockModal(member)"
              >
                <Lock class="h-3.5 w-3.5" aria-hidden="true" />
                <span>Khóa tài khoản</span>
              </UiButton>
              <UiButton
                v-else
                variant="outline"
                size="sm"
                class="w-full sm:w-auto"
                :disabled="actionMemberId === member.id"
                @click="handleUnlockMember(member)"
              >
                <Loader2
                  v-if="actionMemberId === member.id"
                  class="h-3.5 w-3.5 animate-spin"
                  aria-hidden="true"
                />
                <Unlock v-else class="h-3.5 w-3.5 text-emerald-600" aria-hidden="true" />
                <span>Mở khóa tài khoản</span>
              </UiButton>
            </div>
          </li>
        </ul>

        <!-- Pagination -->
        <div
          class="flex flex-col items-center justify-between gap-3 border-t border-slate-200 bg-slate-50 px-5 py-3.5 text-xs text-slate-600 sm:flex-row"
        >
          <span>Trang {{ page }} / {{ totalPages }} ({{ totalCount }} hội viên)</span>
          <div class="flex items-center gap-2">
            <UiButton
              variant="outline"
              size="sm"
              :disabled="page <= 1 || loading"
              @click="goToPage(page - 1)"
            >
              <ChevronLeft class="h-4 w-4" aria-hidden="true" />
              <span>Trước</span>
            </UiButton>
            <UiButton
              variant="outline"
              size="sm"
              :disabled="page >= totalPages || loading"
              @click="goToPage(page + 1)"
            >
              <span>Sau</span>
              <ChevronRight class="h-4 w-4" aria-hidden="true" />
            </UiButton>
          </div>
        </div>
      </div>
    </UiCard>

    <!-- Lock Reason Modal -->
    <div
      v-if="lockModalMember"
      class="fixed inset-0 z-50 flex items-center justify-center p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="lock-modal-title"
    >
      <button
        type="button"
        class="fixed inset-0 bg-slate-950/60"
        aria-label="Đóng hộp thoại"
        @click="closeLockModal"
      />
      <div class="relative w-full max-w-md rounded-2xl border border-slate-200 bg-white p-6 shadow-xl">
        <div class="flex items-start justify-between gap-3">
          <div>
            <h3 id="lock-modal-title" class="text-lg font-bold text-slate-900">
              Khóa tài khoản hội viên
            </h3>
            <p class="mt-1 text-sm text-slate-600">
              {{ lockModalMember.fullName }}
              <span v-if="lockModalMember.email">({{ lockModalMember.email }})</span>
            </p>
          </div>
          <button
            type="button"
            class="flex h-9 w-9 items-center justify-center rounded-lg text-slate-400 hover:bg-slate-100 hover:text-slate-700"
            aria-label="Đóng"
            @click="closeLockModal"
          >
            <X class="h-5 w-5" aria-hidden="true" />
          </button>
        </div>

        <form class="mt-4 space-y-4" novalidate @submit.prevent="confirmLockMember">
          <UiAlert variant="warning">
            Tài khoản bị khóa sẽ bị thu hồi phiên đăng nhập ngay lập tức. Gói tập hiện tại và
            trạng thái bảo lưu của hội viên không bị thay đổi.
          </UiAlert>

          <UiAlert v-if="lockModalError" variant="destructive">
            {{ lockModalError }}
          </UiAlert>

          <div class="space-y-1.5">
            <label for="lock-reason-input" class="block text-sm font-medium text-slate-800">
              Lý do khóa tài khoản <span class="text-red-600">*</span>
            </label>
            <textarea
              id="lock-reason-input"
              v-model="lockReason"
              rows="3"
              maxlength="500"
              placeholder="VD: Vi phạm nội quy phòng tập hoặc nghi ngờ gian lận check-in..."
              :disabled="lockSubmitting"
              class="flex w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2.5 text-sm text-slate-900 placeholder:text-slate-400 transition-colors focus-visible:border-red-500 focus-visible:outline-2 focus-visible:outline-offset-0 focus-visible:outline-red-500/20 disabled:bg-slate-100"
            />
          </div>

          <div class="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
            <UiButton
              type="button"
              variant="outline"
              :disabled="lockSubmitting"
              @click="closeLockModal"
            >
              Hủy
            </UiButton>
            <UiButton type="submit" variant="destructive" :disabled="lockSubmitting">
              <Loader2 v-if="lockSubmitting" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <Lock v-else class="h-4 w-4" aria-hidden="true" />
              <span>{{ lockSubmitting ? 'Đang khóa...' : 'Xác nhận khóa' }}</span>
            </UiButton>
          </div>
        </form>
      </div>
    </div>
  </div>
</template>
