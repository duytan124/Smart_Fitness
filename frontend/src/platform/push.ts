import { isIosSafari, isServiceWorkerSupported, isStandalone } from './pwa'

export type PushPermissionState = NotificationPermission | 'unsupported'

export interface PushCapability {
  supported: boolean
  notificationApi: boolean
  pushManagerApi: boolean
  serviceWorkerReady: boolean
  iosRequiresStandalone: boolean
  permission: PushPermissionState
  guidanceVi: string
}

/**
 * Kiểm tra khả năng nhận Web Push (bao gồm điều kiện bắt buộc Standalone trên iOS Safari).
 */
export function getPushCapability(): PushCapability {
  const notificationApi = typeof window !== 'undefined' && 'Notification' in window
  const pushManagerApi = typeof window !== 'undefined' && 'PushManager' in window
  const serviceWorkerReady = isServiceWorkerSupported()
  const iosRequiresStandalone = isIosSafari() && !isStandalone()
  const permission: PushPermissionState = notificationApi
    ? Notification.permission
    : 'unsupported'

  if (iosRequiresStandalone) {
    return {
      supported: false,
      notificationApi,
      pushManagerApi,
      serviceWorkerReady,
      iosRequiresStandalone: true,
      permission,
      guidanceVi:
        'Trên iPhone/iPad, vui lòng thêm ứng dụng vào màn hình chính trước khi bật thông báo đẩy.',
    }
  }

  const supported = notificationApi && pushManagerApi && serviceWorkerReady
  let guidanceVi = 'Thiết bị hỗ trợ thông báo đẩy.'
  if (!supported) {
    guidanceVi = 'Trình duyệt hiện tại chưa hỗ trợ đầy đủ thông báo đẩy (Web Push).'
  } else if (permission === 'denied') {
    guidanceVi = 'Quyền thông báo đang bị chặn. Vui lòng bật lại trong cài đặt trình duyệt.'
  } else if (permission === 'default') {
    guidanceVi = 'Chưa cấp quyền thông báo. Bạn có thể bật khi cần nhận nhắc lịch tập.'
  }

  return {
    supported,
    notificationApi,
    pushManagerApi,
    serviceWorkerReady,
    iosRequiresStandalone: false,
    permission,
    guidanceVi,
  }
}

export async function requestNotificationPermission(): Promise<PushPermissionState> {
  const capability = getPushCapability()
  if (!capability.notificationApi || capability.iosRequiresStandalone) {
    return capability.permission
  }
  return Notification.requestPermission()
}
