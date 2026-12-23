export interface CompressedImageResult {
  file: File
  previewDataUrl: string
  originalBytes: number
  compressedBytes: number
  width: number
  height: number
}

export interface CompressImageOptions {
  maxDimension?: number
  quality?: number
  mimeType?: 'image/jpeg' | 'image/webp'
}

function loadImageFromFile(file: File): Promise<HTMLImageElement> {
  return new Promise((resolve, reject) => {
    const objectUrl = URL.createObjectURL(file)
    const img = new Image()
    img.onload = () => {
      URL.revokeObjectURL(objectUrl)
      resolve(img)
    }
    img.onerror = () => {
      URL.revokeObjectURL(objectUrl)
      reject(new Error('Không thể đọc tệp ảnh đã chụp.'))
    }
    img.src = objectUrl
  })
}

/**
 * Nén ảnh bữa ăn phía trình duyệt bằng Canvas trước khi tải lên máy chủ (giảm 75–90% dung lượng khi sóng yếu).
 */
export async function compressMealPhoto(
  sourceFile: File,
  options: CompressImageOptions = {},
): Promise<CompressedImageResult> {
  const maxDimension = options.maxDimension ?? 1280
  const quality = options.quality ?? 0.78
  const mimeType = options.mimeType ?? 'image/jpeg'

  const img = await loadImageFromFile(sourceFile)
  let targetWidth = img.naturalWidth || img.width || 800
  let targetHeight = img.naturalHeight || img.height || 800

  if (targetWidth > maxDimension || targetHeight > maxDimension) {
    if (targetWidth >= targetHeight) {
      targetHeight = Math.max(1, Math.round((targetHeight * maxDimension) / targetWidth))
      targetWidth = maxDimension
    } else {
      targetWidth = Math.max(1, Math.round((targetWidth * maxDimension) / targetHeight))
      targetHeight = maxDimension
    }
  }

  const canvas = document.createElement('canvas')
  canvas.width = targetWidth
  canvas.height = targetHeight

  const ctx = canvas.getContext('2d')
  if (!ctx) {
    throw new Error('Trình duyệt không hỗ trợ xử lý nén ảnh Canvas.')
  }

  ctx.fillStyle = '#0b0e11'
  ctx.fillRect(0, 0, targetWidth, targetHeight)
  ctx.drawImage(img, 0, 0, targetWidth, targetHeight)

  const previewDataUrl = canvas.toDataURL(mimeType, quality)
  const blob = await new Promise<Blob>((resolve, reject) => {
    canvas.toBlob(
      (result) => {
        if (result) {
          resolve(result)
        } else {
          reject(new Error('Không thể nén ảnh bữa ăn.'))
        }
      },
      mimeType,
      quality,
    )
  })

  const ext = mimeType === 'image/webp' ? '.webp' : '.jpg'
  const baseName = sourceFile.name.replace(/\.[^.]+$/, '') || 'meal-photo'
  const compressedFile = new File([blob], `${baseName}-compressed${ext}`, {
    type: mimeType,
    lastModified: Date.now(),
  })

  return {
    file: compressedFile,
    previewDataUrl,
    originalBytes: sourceFile.size,
    compressedBytes: compressedFile.size,
    width: targetWidth,
    height: targetHeight,
  }
}
