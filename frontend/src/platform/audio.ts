export interface BeepOptions {
  frequencyHz?: number
  durationMs?: number
  volume?: number
  count?: number
  intervalMs?: number
}

let sharedAudioContext: AudioContext | null = null

function getAudioContext(): AudioContext | null {
  if (typeof window === 'undefined') {
    return null
  }
  const AudioCtx =
    window.AudioContext ||
    (window as Window & { webkitAudioContext?: typeof AudioContext }).webkitAudioContext
  if (!AudioCtx) {
    return null
  }
  if (!sharedAudioContext) {
    sharedAudioContext = new AudioCtx()
  }
  return sharedAudioContext
}

export function isWebAudioSupported(): boolean {
  if (typeof window === 'undefined') {
    return false
  }
  return Boolean(
    window.AudioContext ||
      (window as Window & { webkitAudioContext?: typeof AudioContext }).webkitAudioContext,
  )
}

/**
 * Mở khóa AudioContext sau thao tác chạm đầu tiên của người dùng trên mobile.
 */
export async function unlockAudioContext(): Promise<boolean> {
  const ctx = getAudioContext()
  if (!ctx) {
    return false
  }
  if (ctx.state === 'suspended') {
    try {
      await ctx.resume()
    } catch {
      return false
    }
  }
  return ctx.state === 'running'
}

/**
 * Phát âm thanh bíp ngắn qua Web Audio API cho đồng hồ nghỉ giữa hiệp.
 */
export async function playRestTimerBeep(options: BeepOptions = {}): Promise<boolean> {
  const ctx = getAudioContext()
  if (!ctx) {
    return false
  }

  try {
    if (ctx.state === 'suspended') {
      await ctx.resume()
    }

    const frequency = options.frequencyHz ?? 880
    const durationSec = (options.durationMs ?? 180) / 1000
    const volume = Math.min(Math.max(options.volume ?? 0.2, 0), 1)
    const count = Math.max(options.count ?? 2, 1)
    const intervalSec = (options.intervalMs ?? 140) / 1000

    let startAt = ctx.currentTime
    for (let i = 0; i < count; i += 1) {
      const oscillator = ctx.createOscillator()
      const gainNode = ctx.createGain()

      oscillator.type = 'sine'
      oscillator.frequency.setValueAtTime(frequency, startAt)

      gainNode.gain.setValueAtTime(0.0001, startAt)
      gainNode.gain.exponentialRampToValueAtTime(Math.max(volume, 0.001), startAt + 0.02)
      gainNode.gain.exponentialRampToValueAtTime(0.0001, startAt + durationSec)

      oscillator.connect(gainNode)
      gainNode.connect(ctx.destination)

      oscillator.start(startAt)
      oscillator.stop(startAt + durationSec + 0.02)
      startAt += durationSec + intervalSec
    }

    return true
  } catch {
    return false
  }
}
