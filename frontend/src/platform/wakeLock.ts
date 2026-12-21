export const WAKE_LOCK_IOS_FALLBACK_MESSAGE =
  'Thiết bị chưa hỗ trợ tự động giữ sáng màn hình (thường gặp trên iOS thấp hơn 18.4). Vui lòng tăng thời gian tự động khóa trong Cài đặt khi tập luyện.' as const

export function isWakeLockSupported(): boolean {
  return (
    typeof navigator !== 'undefined' &&
    'wakeLock' in navigator &&
    typeof navigator.wakeLock?.request === 'function'
  )
}

export interface WakeLockResult {
  active: boolean
  supported: boolean
  sentinel: WakeLockSentinel | null
  message?: string
}

/**
 * Yêu cầu giữ sáng màn hình khi tập luyện. Tự động fallback nếu trình duyệt không hỗ trợ.
 */
export async function acquireWakeLock(): Promise<WakeLockResult> {
  if (!isWakeLockSupported()) {
    return {
      active: false,
      supported: false,
      sentinel: null,
      message: WAKE_LOCK_IOS_FALLBACK_MESSAGE,
    }
  }

  try {
    const sentinel = await navigator.wakeLock.request('screen')
    return {
      active: true,
      supported: true,
      sentinel,
    }
  } catch {
    return {
      active: false,
      supported: true,
      sentinel: null,
      message: 'Không thể bật chế độ giữ sáng màn hình lúc này. Bạn có thể tiếp tục tập bình thường.',
    }
  }
}

export async function releaseWakeLock(sentinel: WakeLockSentinel | null | undefined): Promise<void> {
  if (!sentinel || sentinel.released) {
    return
  }
  try {
    await sentinel.release()
  } catch {
    // Bỏ qua lỗi khi sentinel đã tự giải phóng khi chuyển tab nền.
  }
}
