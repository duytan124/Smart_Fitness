import {
  HubConnectionBuilder,
  LogLevel,
  type HubConnection,
} from '@microsoft/signalr'
import { getApiBaseUrl } from './api'

export function getSignalRBaseUrl(): string {
  const configured = import.meta.env.VITE_SIGNALR_BASE_URL?.trim()
  const base = configured && configured.length > 0 ? configured : getApiBaseUrl()
  return base.replace(/\/+$/, '')
}

export interface SystemHubOptions {
  accessTokenFactory?: () => string | Promise<string>
  logLevel?: LogLevel
}

/**
 * Tạo kết nối SignalR tới /hubs/system (sẵn sàng cho thông báo thời gian thực và chat).
 */
export function createSystemHubConnection(options: SystemHubOptions = {}): HubConnection {
  const hubUrl = `${getSignalRBaseUrl()}/hubs/system`
  const builder = new HubConnectionBuilder()
    .withUrl(hubUrl, {
      accessTokenFactory: options.accessTokenFactory,
    })
    .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
    .configureLogging(options.logLevel ?? (import.meta.env.DEV ? LogLevel.Information : LogLevel.Warning))

  return builder.build()
}
