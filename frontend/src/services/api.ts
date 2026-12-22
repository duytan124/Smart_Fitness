export interface ApiErrorPayload {
  code?: string
  message?: string
  traceId?: string
}

export const OFFLINE_ERROR_MESSAGE =
  'Mất kết nối mạng. Vui lòng kiểm tra đường truyền và thử lại.' as const

export class ApiError extends Error {
  readonly status: number
  readonly code: string
  readonly traceId?: string
  readonly isNetworkError: boolean

  constructor(options: {
    status: number
    code: string
    message: string
    traceId?: string
    isNetworkError?: boolean
  }) {
    super(options.message)
    this.name = 'ApiError'
    this.status = options.status
    this.code = options.code
    this.traceId = options.traceId
    this.isNetworkError = Boolean(options.isNetworkError)
  }
}

export type AccessTokenGetter = () => string | null
export type RefreshTokenHandler = () => Promise<string | null>

let accessTokenGetter: AccessTokenGetter = () => null
let refreshTokenHandler: RefreshTokenHandler | null = null
let activeRefreshPromise: Promise<string | null> | null = null

export function setAccessTokenGetter(getter: AccessTokenGetter): void {
  accessTokenGetter = getter
}

export function setRefreshHandler(handler: RefreshTokenHandler | null): void {
  refreshTokenHandler = handler
}

export function getApiBaseUrl(): string {
  const configured = import.meta.env.VITE_API_BASE_URL?.trim()
  const base = configured && configured.length > 0 ? configured : 'http://localhost:5006'
  return base.replace(/\/+$/, '')
}

function buildUrl(path: string): string {
  if (/^https?:\/\//i.test(path)) {
    return path
  }
  const normalizedPath = path.startsWith('/') ? path : `/${path}`
  return `${getApiBaseUrl()}${normalizedPath}`
}

function isPlainJsonBody(body: unknown): body is Record<string, unknown> | unknown[] {
  if (body === null || typeof body !== 'object') {
    return false
  }
  if (
    body instanceof FormData ||
    body instanceof URLSearchParams ||
    body instanceof Blob ||
    body instanceof ArrayBuffer
  ) {
    return false
  }
  return true
}

function defaultMessageForStatus(status: number): string {
  if (status === 400) return 'Yêu cầu chưa hợp lệ. Vui lòng kiểm tra lại dữ liệu.'
  if (status === 401) return 'Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.'
  if (status === 403) return 'Bạn không có quyền thực hiện thao tác này.'
  if (status === 404) return 'Không tìm thấy dữ liệu yêu cầu.'
  if (status === 409) return 'Dữ liệu bị trùng lặp hoặc xung đột trạng thái.'
  if (status >= 500) return 'Máy chủ đang gặp sự cố. Vui lòng thử lại sau.'
  return 'Đã xảy ra lỗi khi kết nối máy chủ.'
}

async function parseErrorResponse(response: Response): Promise<ApiError> {
  const contentType = response.headers.get('content-type') ?? ''
  if (contentType.includes('application/json')) {
    try {
      const payload = (await response.json()) as ApiErrorPayload
      return new ApiError({
        status: response.status,
        code: payload.code ?? `HTTP_${response.status}`,
        message: payload.message ?? defaultMessageForStatus(response.status),
        traceId: payload.traceId,
      })
    } catch {
      // Fall through to generic status message when JSON body is malformed.
    }
  }

  return new ApiError({
    status: response.status,
    code: `HTTP_${response.status}`,
    message: defaultMessageForStatus(response.status),
  })
}

async function runSingleFlightRefresh(): Promise<string | null> {
  if (!refreshTokenHandler) {
    return null
  }
  if (!activeRefreshPromise) {
    activeRefreshPromise = refreshTokenHandler().finally(() => {
      activeRefreshPromise = null
    })
  }
  return activeRefreshPromise
}

export interface ApiRequestOptions extends Omit<RequestInit, 'body'> {
  body?: BodyInit | Record<string, unknown> | unknown[] | null
  skipAuth?: boolean
  skipRefresh?: boolean
}

export async function apiRequest<T>(path: string, options: ApiRequestOptions = {}): Promise<T> {
  const { body, headers: inputHeaders, skipAuth = false, skipRefresh = false, ...rest } = options
  const headers = new Headers(inputHeaders)

  if (!headers.has('Accept')) {
    headers.set('Accept', 'application/json')
  }

  let preparedBody: BodyInit | undefined
  if (isPlainJsonBody(body)) {
    if (!headers.has('Content-Type')) {
      headers.set('Content-Type', 'application/json')
    }
    preparedBody = JSON.stringify(body)
  } else if (body !== null && body !== undefined) {
    preparedBody = body
  }

  if (!skipAuth) {
    const token = accessTokenGetter()
    if (token) {
      headers.set('Authorization', `Bearer ${token}`)
    }
  }

  if (typeof navigator !== 'undefined' && navigator.onLine === false) {
    throw new ApiError({
      status: 0,
      code: 'NETWORK_OFFLINE',
      message: OFFLINE_ERROR_MESSAGE,
      isNetworkError: true,
    })
  }

  let response: Response
  try {
    response = await fetch(buildUrl(path), {
      ...rest,
      headers,
      body: preparedBody,
    })
  } catch {
    throw new ApiError({
      status: 0,
      code: 'NETWORK_OFFLINE',
      message: OFFLINE_ERROR_MESSAGE,
      isNetworkError: true,
    })
  }

  if (response.status === 401 && !skipAuth && !skipRefresh && refreshTokenHandler) {
    const newToken = await runSingleFlightRefresh()
    if (newToken) {
      const retryHeaders = new Headers(headers)
      retryHeaders.set('Authorization', `Bearer ${newToken}`)
      return apiRequest<T>(path, {
        ...options,
        headers: retryHeaders,
        skipRefresh: true,
      })
    }
  }

  if (!response.ok) {
    throw await parseErrorResponse(response)
  }

  if (response.status === 204) {
    return undefined as T
  }

  const contentType = response.headers.get('content-type') ?? ''
  if (contentType.includes('application/json')) {
    return (await response.json()) as T
  }

  return (await response.text()) as T
}

export function apiGet<T>(path: string, options?: ApiRequestOptions): Promise<T> {
  return apiRequest<T>(path, { ...options, method: 'GET' })
}

export function apiPost<T>(
  path: string,
  body?: ApiRequestOptions['body'],
  options?: ApiRequestOptions,
): Promise<T> {
  return apiRequest<T>(path, { ...options, method: 'POST', body })
}

export function apiPut<T>(
  path: string,
  body?: ApiRequestOptions['body'],
  options?: ApiRequestOptions,
): Promise<T> {
  return apiRequest<T>(path, { ...options, method: 'PUT', body })
}

export function apiPatch<T>(
  path: string,
  body?: ApiRequestOptions['body'],
  options?: ApiRequestOptions,
): Promise<T> {
  return apiRequest<T>(path, { ...options, method: 'PATCH', body })
}

export function apiDelete<T>(path: string, options?: ApiRequestOptions): Promise<T> {
  return apiRequest<T>(path, { ...options, method: 'DELETE' })
}

export interface BlobDownloadResult {
  blob: Blob
  fileName: string
  contentType: string
}

function parseContentDispositionFileName(headerValue: string | null): string | null {
  if (!headerValue) {
    return null
  }
  const utf8Match = /filename\*=UTF-8''([^;]+)/i.exec(headerValue)
  if (utf8Match?.[1]) {
    try {
      return decodeURIComponent(utf8Match[1].trim().replace(/^"|"$/g, ''))
    } catch {
      return utf8Match[1].trim().replace(/^"|"$/g, '')
    }
  }
  const plainMatch = /filename=([^;]+)/i.exec(headerValue)
  if (plainMatch?.[1]) {
    return plainMatch[1].trim().replace(/^"|"$/g, '')
  }
  return null
}

export async function apiDownloadBlob(
  path: string,
  fallbackFileName: string,
  options: ApiRequestOptions = {},
): Promise<BlobDownloadResult> {
  const { body, headers: inputHeaders, skipAuth = false, skipRefresh = false, ...rest } = options
  const headers = new Headers(inputHeaders)

  let preparedBody: BodyInit | undefined
  if (isPlainJsonBody(body)) {
    if (!headers.has('Content-Type')) {
      headers.set('Content-Type', 'application/json')
    }
    preparedBody = JSON.stringify(body)
  } else if (body !== null && body !== undefined) {
    preparedBody = body
  }

  if (!skipAuth) {
    const token = accessTokenGetter()
    if (token) {
      headers.set('Authorization', `Bearer ${token}`)
    }
  }

  if (typeof navigator !== 'undefined' && navigator.onLine === false) {
    throw new ApiError({
      status: 0,
      code: 'NETWORK_OFFLINE',
      message: OFFLINE_ERROR_MESSAGE,
      isNetworkError: true,
    })
  }

  let response: Response
  try {
    response = await fetch(buildUrl(path), {
      ...rest,
      method: rest.method ?? 'GET',
      headers,
      body: preparedBody,
    })
  } catch {
    throw new ApiError({
      status: 0,
      code: 'NETWORK_OFFLINE',
      message: OFFLINE_ERROR_MESSAGE,
      isNetworkError: true,
    })
  }

  if (response.status === 401 && !skipAuth && !skipRefresh && refreshTokenHandler) {
    const newToken = await runSingleFlightRefresh()
    if (newToken) {
      const retryHeaders = new Headers(headers)
      retryHeaders.set('Authorization', `Bearer ${newToken}`)
      return apiDownloadBlob(path, fallbackFileName, {
        ...options,
        headers: retryHeaders,
        skipRefresh: true,
      })
    }
  }

  if (!response.ok) {
    throw await parseErrorResponse(response)
  }

  const blob = await response.blob()
  const fileName =
    parseContentDispositionFileName(response.headers.get('content-disposition')) ??
    fallbackFileName
  const contentType = response.headers.get('content-type') ?? blob.type ?? 'application/octet-stream'

  return { blob, fileName, contentType }
}

export interface HealthProbeResult {
  ok: boolean
  status: number
  latencyMs: number
  payload: unknown
  checkedAtIso: string
}

export async function probeHealth(): Promise<HealthProbeResult> {
  const startedAt = typeof performance !== 'undefined' ? performance.now() : Date.now()
  const payload = await apiRequest<unknown>('/health', {
    method: 'GET',
    skipAuth: true,
    skipRefresh: true,
  })
  const endedAt = typeof performance !== 'undefined' ? performance.now() : Date.now()
  return {
    ok: true,
    status: 200,
    latencyMs: Math.max(1, Math.round(endedAt - startedAt)),
    payload,
    checkedAtIso: new Date().toISOString(),
  }
}
