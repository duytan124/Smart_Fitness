import jsQR from 'jsqr'

interface DetectedBarcode {
  rawValue?: string
}

interface BarcodeDetectorLike {
  detect(source: ImageBitmapSource): Promise<DetectedBarcode[]>
}

interface BarcodeDetectorConstructor {
  new (options?: { formats?: string[] }): BarcodeDetectorLike
}

export interface VideoQrScanner {
  detectFromVideo(video: HTMLVideoElement): Promise<string | null>
  dispose(): void
}

function getBarcodeDetectorCtor(): BarcodeDetectorConstructor | null {
  if (typeof window === 'undefined') {
    return null
  }
  const maybeCtor = (window as unknown as { BarcodeDetector?: unknown }).BarcodeDetector
  return typeof maybeCtor === 'function' ? (maybeCtor as BarcodeDetectorConstructor) : null
}

/**
 * Tạo bộ quét mã QR hoạt động trên mọi trình duyệt (Desktop Chrome/Edge/Firefox & Mobile):
 * ưu tiên BarcodeDetector nếu có sẵn, và luôn có jsQR trên canvas làm động cơ chính/dự phòng.
 */
export function createVideoQrScanner(maxScanSide = 720): VideoQrScanner {
  const BarcodeDetectorCtor = getBarcodeDetectorCtor()
  const nativeDetector = BarcodeDetectorCtor
    ? new BarcodeDetectorCtor({ formats: ['qr_code'] })
    : null

  let canvas: HTMLCanvasElement | null = null
  let ctx: CanvasRenderingContext2D | null = null

  function ensureCanvas(width: number, height: number): CanvasRenderingContext2D | null {
    if (typeof document === 'undefined' || width <= 0 || height <= 0) {
      return null
    }
    if (!canvas) {
      canvas = document.createElement('canvas')
      ctx = canvas.getContext('2d', { willReadFrequently: true })
    }
    if (!ctx) {
      return null
    }
    if (canvas.width !== width || canvas.height !== height) {
      canvas.width = width
      canvas.height = height
    }
    return ctx
  }

  return {
    async detectFromVideo(video: HTMLVideoElement): Promise<string | null> {
      if (video.readyState < 2 || video.videoWidth <= 0 || video.videoHeight <= 0) {
        return null
      }

      if (nativeDetector) {
        try {
          const detected = await nativeDetector.detect(video)
          const raw = detected[0]?.rawValue?.trim()
          if (raw) {
            return raw
          }
        } catch {
          // Bỏ qua lỗi frame từ BarcodeDetector để rơi xuống jsQR
        }
      }

      const scale = Math.min(1, maxScanSide / Math.max(video.videoWidth, video.videoHeight))
      const scanWidth = Math.max(1, Math.round(video.videoWidth * scale))
      const scanHeight = Math.max(1, Math.round(video.videoHeight * scale))
      const context = ensureCanvas(scanWidth, scanHeight)
      if (!context) {
        return null
      }

      context.drawImage(video, 0, 0, scanWidth, scanHeight)
      const imageData = context.getImageData(0, 0, scanWidth, scanHeight)
      const decoded = jsQR(imageData.data, scanWidth, scanHeight, {
        inversionAttempts: 'attemptBoth',
      })
      const raw = decoded?.data?.trim()
      return raw && raw.length > 0 ? raw : null
    },

    dispose(): void {
      ctx = null
      if (canvas) {
        canvas.width = 0
        canvas.height = 0
        canvas = null
      }
    },
  }
}

/**
 * Giải mã QR trực tiếp từ file ảnh (dự phòng khi máy tính quầy lễ tân không gắn webcam).
 */
export async function decodeQrFromImageFile(file: File): Promise<string | null> {
  if (typeof window === 'undefined' || typeof document === 'undefined') {
    return null
  }

  const objectUrl = URL.createObjectURL(file)
  try {
    const img = await new Promise<HTMLImageElement>((resolve, reject) => {
      const element = new Image()
      element.onload = () => resolve(element)
      element.onerror = () => reject(new Error('Không thể đọc file ảnh.'))
      element.src = objectUrl
    })

    const maxSide = 1024
    const scale = Math.min(1, maxSide / Math.max(img.naturalWidth || 1, img.naturalHeight || 1))
    const width = Math.max(1, Math.round(img.naturalWidth * scale))
    const height = Math.max(1, Math.round(img.naturalHeight * scale))

    const canvas = document.createElement('canvas')
    canvas.width = width
    canvas.height = height
    const ctx = canvas.getContext('2d', { willReadFrequently: true })
    if (!ctx) {
      return null
    }
    ctx.drawImage(img, 0, 0, width, height)
    const imageData = ctx.getImageData(0, 0, width, height)
    const decoded = jsQR(imageData.data, width, height, {
      inversionAttempts: 'attemptBoth',
    })
    const raw = decoded?.data?.trim()
    return raw && raw.length > 0 ? raw : null
  } finally {
    URL.revokeObjectURL(objectUrl)
  }
}
