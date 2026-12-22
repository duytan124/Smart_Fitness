export const APP_TIMEZONE = 'Asia/Ho_Chi_Minh' as const

export type DateInput = Date | string | number

function toValidDate(input: DateInput): Date | null {
  const date = input instanceof Date ? input : new Date(input)
  if (Number.isNaN(date.getTime())) {
    return null
  }
  return date
}

const dateFormatter = new Intl.DateTimeFormat('en-GB', {
  timeZone: APP_TIMEZONE,
  day: '2-digit',
  month: '2-digit',
  year: 'numeric',
})

const timeFormatter = new Intl.DateTimeFormat('en-GB', {
  timeZone: APP_TIMEZONE,
  hour: '2-digit',
  minute: '2-digit',
  hourCycle: 'h23',
})

const vndFormatter = new Intl.NumberFormat('vi-VN', {
  maximumFractionDigits: 0,
})

const kgFormatter = new Intl.NumberFormat('vi-VN', {
  minimumFractionDigits: 0,
  maximumFractionDigits: 1,
})

const cmFormatter = new Intl.NumberFormat('vi-VN', {
  minimumFractionDigits: 0,
  maximumFractionDigits: 1,
})

/**
 * Định dạng ngày theo chuẩn Việt Nam DD/MM/YYYY (múi giờ Asia/Ho_Chi_Minh).
 */
export function formatDateVi(input: DateInput): string {
  const date = toValidDate(input)
  if (!date) {
    return '--/--/----'
  }
  return dateFormatter.format(date)
}

/**
 * Định dạng giờ 24h theo chuẩn HH:mm (múi giờ Asia/Ho_Chi_Minh).
 */
export function formatTimeVi(input: DateInput): string {
  const date = toValidDate(input)
  if (!date) {
    return '--:--'
  }
  return timeFormatter.format(date)
}

/**
 * Định dạng ngày giờ theo chuẩn DD/MM/YYYY HH:mm (múi giờ Asia/Ho_Chi_Minh).
 */
export function formatDateTimeVi(input: DateInput): string {
  const date = toValidDate(input)
  if (!date) {
    return '--/--/---- --:--'
  }
  return `${dateFormatter.format(date)} ${timeFormatter.format(date)}`
}

/**
 * Định dạng tiền tệ Việt Nam: 1.500.000 VNĐ.
 */
export function formatVnd(amount: number): string {
  if (!Number.isFinite(amount)) {
    return '0 VNĐ'
  }
  return `${vndFormatter.format(Math.round(amount))} VNĐ`
}

/**
 * Định dạng khối lượng (kg).
 */
export function formatKg(weightKg: number): string {
  if (!Number.isFinite(weightKg)) {
    return '0 kg'
  }
  return `${kgFormatter.format(weightKg)} kg`
}

/**
 * Định dạng chiều cao / kích thước (cm).
 */
export function formatCm(valueCm: number): string {
  if (!Number.isFinite(valueCm)) {
    return '0 cm'
  }
  return `${cmFormatter.format(valueCm)} cm`
}
