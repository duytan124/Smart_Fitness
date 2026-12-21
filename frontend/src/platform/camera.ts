export interface CameraErrorInfo {
  code: string
  message: string
}

export function isCameraSupported(): boolean {
  return (
    typeof navigator !== 'undefined' &&
    Boolean(navigator.mediaDevices && typeof navigator.mediaDevices.getUserMedia === 'function')
  )
}

/**
 * Chuyển đổi lỗi quyền truy cập / phần cứng camera sang thông báo tiếng Việt thân thiện.
 */
export function mapCameraErrorVi(error: unknown): CameraErrorInfo {
  if (error instanceof DOMException) {
    switch (error.name) {
      case 'NotAllowedError':
      case 'PermissionDeniedError':
        return {
          code: 'CAMERA_PERMISSION_DENIED',
          message:
            'Bạn chưa cấp quyền sử dụng camera. Vui lòng bật quyền camera trong cài đặt trình duyệt rồi thử lại.',
        }
      case 'NotFoundError':
      case 'DevicesNotFoundError':
        return {
          code: 'CAMERA_NOT_FOUND',
          message: 'Không tìm thấy camera trên thiết bị này.',
        }
      case 'NotReadableError':
      case 'TrackStartError':
        return {
          code: 'CAMERA_IN_USE',
          message: 'Camera đang được sử dụng bởi ứng dụng khác. Vui lòng đóng ứng dụng đó và thử lại.',
        }
      case 'OverconstrainedError':
        return {
          code: 'CAMERA_OVERCONSTRAINED',
          message: 'Camera không đáp ứng độ phân giải hoặc cấu hình yêu cầu.',
        }
      case 'SecurityError':
        return {
          code: 'CAMERA_INSECURE_CONTEXT',
          message: 'Camera chỉ hoạt động trên kết nối bảo mật HTTPS hoặc localhost.',
        }
      default:
        return {
          code: error.name || 'CAMERA_ERROR',
          message: 'Không thể khởi động camera. Vui lòng kiểm tra thiết bị và thử lại.',
        }
    }
  }

  return {
    code: 'CAMERA_UNKNOWN_ERROR',
    message: 'Đã xảy ra lỗi khi truy cập camera. Vui lòng thử lại.',
  }
}

export async function requestCameraStream(
  constraints: MediaStreamConstraints = {
    video: { facingMode: 'environment' },
    audio: false,
  },
): Promise<MediaStream> {
  if (!isCameraSupported()) {
    throw new Error('Thiết bị hoặc trình duyệt hiện tại không hỗ trợ truy cập camera.')
  }
  return navigator.mediaDevices.getUserMedia(constraints)
}

export function stopCameraStream(stream: MediaStream | null | undefined): void {
  if (!stream) {
    return
  }
  for (const track of stream.getTracks()) {
    track.stop()
  }
}
