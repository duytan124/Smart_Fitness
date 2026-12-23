<script setup lang="ts">
import { CheckCircle2, Download, PlusSquare, Share, Smartphone } from 'lucide-vue-next'
import { computed, ref } from 'vue'
import {
  canInstallAndroid,
  closeContextualInstallPrompt,
  installSheetOpen,
  installSheetReason,
  isIosDevice,
  promptInstallAndroid,
} from '@/platform/pwa'
import { TOAST_KINDS, useAppStore } from '@/stores/app'
import MemberBottomSheet from './MemberBottomSheet.vue'

const appStore = useAppStore()
const installing = ref(false)
const iosDevice = isIosDevice()

const sheetTitle = computed(() => {
  if (installSheetReason.value === 'first-workout') {
    return 'Tuyệt vời! Cài app lên Màn hình chính'
  }
  if (installSheetReason.value === 'reminder-enabled') {
    return 'Cài app để nhận Nhắc uống ổn định'
  }
  return 'Cài đặt Smart Fitness lên Màn hình chính'
})

const sheetSubtitle = computed(() => {
  if (installSheetReason.value === 'first-workout') {
    return 'Bạn vừa hoàn thành buổi tập đầu tiên — thêm vào Màn hình chính để mở toàn màn hình và lưu bài tập khi phòng gym yếu sóng.'
  }
  if (installSheetReason.value === 'reminder-enabled') {
    return 'Trên điện thoại (đặc biệt là iPhone), ứng dụng cần nằm trên Màn hình chính để nhận thông báo đẩy từ máy chủ.'
  }
  return 'Mở nhanh không thanh trình duyệt, hỗ trợ ngoại tuyến và nhận thông báo đẩy.'
})

async function handleAndroidInstall(): Promise<void> {
  installing.value = true
  try {
    const outcome = await promptInstallAndroid()
    if (outcome === 'accepted') {
      appStore.pushToast({
        kind: TOAST_KINDS.Success,
        title: 'Đã thêm vào Màn hình chính',
        message: 'Smart Fitness đã sẵn sàng ở chế độ ứng dụng độc lập.',
      })
    }
  } finally {
    installing.value = false
  }
}
</script>

<template>
  <MemberBottomSheet
    :open="installSheetOpen"
    :title="sheetTitle"
    :subtitle="sheetSubtitle"
    @close="closeContextualInstallPrompt(false)"
  >
    <div class="space-y-4 pb-2">
      <!-- Android / Chromium beforeinstallprompt -->
      <div
        v-if="canInstallAndroid"
        class="rounded-2xl border border-[#c8f135]/35 bg-[#c8f135]/10 p-4"
      >
        <div class="flex items-center gap-3">
          <div class="flex h-11 w-11 shrink-0 items-center justify-center rounded-xl bg-[#c8f135] text-[#0b0e11]">
            <Smartphone class="h-5 w-5" />
          </div>
          <div class="min-w-0">
            <p class="text-sm font-bold text-white">Cài đặt 1 chạm trên Android</p>
            <p class="text-xs text-white/65">Chạy toàn màn hình, mở lại ngay cả khi mất sóng</p>
          </div>
        </div>
        <button
          type="button"
          class="mt-3.5 flex min-h-12 w-full cursor-pointer items-center justify-center gap-2 rounded-full bg-[#c8f135] px-5 py-3 text-sm font-bold text-[#0b0e11] transition hover:bg-[#d6f850] disabled:opacity-60"
          :disabled="installing"
          @click="handleAndroidInstall"
        >
          <Download class="h-4 w-4" />
          <span>{{ installing ? 'Đang mở hộp thoại...' : 'Thêm vào Màn hình chính' }}</span>
        </button>
      </div>

      <!-- iPhone / iPad Safari Guide -->
      <div class="rounded-2xl border border-white/10 bg-white/[0.04] p-4">
        <p class="text-xs font-semibold tracking-wider text-[#c8f135] uppercase">
          {{ iosDevice ? 'Hướng dẫn trên iPhone / iPad của bạn' : 'Trên iPhone / iPad (Safari)' }}
        </p>
        <ol class="mt-3 space-y-2.5 text-sm text-white/85">
          <li class="flex items-center gap-3">
            <span class="flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-white/10 text-xs font-bold text-[#c8f135]">
              1
            </span>
            <span class="flex flex-wrap items-center gap-1.5">
              Bấm nút <strong>Chia sẻ</strong>
              <Share class="inline h-4 w-4 text-[#2bc4ff]" />
              ở thanh dưới Safari
            </span>
          </li>
          <li class="flex items-center gap-3">
            <span class="flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-white/10 text-xs font-bold text-[#c8f135]">
              2
            </span>
            <span class="flex flex-wrap items-center gap-1.5">
              Chọn <strong>Thêm vào Màn hình chính</strong>
              <PlusSquare class="inline h-4 w-4 text-white/80" />
            </span>
          </li>
          <li class="flex items-center gap-3">
            <span class="flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-[#c8f135] text-xs font-bold text-[#0b0e11]">
              3
            </span>
            <span class="flex flex-wrap items-center gap-1.5">
              Bấm <strong>Thêm</strong> ở góc phải trên để hoàn tất
              <CheckCircle2 class="inline h-4 w-4 text-[#c8f135]" />
            </span>
          </li>
        </ol>
      </div>

      <div class="flex items-center justify-end gap-2 pt-1">
        <button
          type="button"
          class="min-h-12 cursor-pointer rounded-full px-4 text-xs font-medium text-white/55 transition hover:text-white"
          @click="closeContextualInstallPrompt(true)"
        >
          Để sau, không nhắc lại
        </button>
        <button
          type="button"
          class="min-h-12 cursor-pointer rounded-full border border-white/15 bg-white/8 px-5 text-xs font-semibold text-white transition hover:bg-white/14"
          @click="closeContextualInstallPrompt(false)"
        >
          Đã hiểu
        </button>
      </div>
    </div>
  </MemberBottomSheet>
</template>
