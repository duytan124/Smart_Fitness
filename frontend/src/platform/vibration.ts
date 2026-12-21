export function isVibrationSupported(): boolean {
  return typeof navigator !== 'undefined' && typeof navigator.vibrate === 'function'
}

/**
 * Rung thiết bị nếu trình duyệt hỗ trợ (iOS Safari thường không hỗ trợ navigator.vibrate).
 */
export function vibrate(pattern: number | number[] = 120): boolean {
  if (!isVibrationSupported()) {
    return false
  }
  try {
    return navigator.vibrate(pattern)
  } catch {
    return false
  }
}
