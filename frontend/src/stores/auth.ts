import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import {
  getMeApi,
  loginApi,
  logoutApi,
  refreshApi,
  registerApi,
  type AuthResponseDto,
  type RegisterPayload,
  type UserInfoDto,
} from '@/services/authApi'

export const USER_ROLES = {
  Admin: 'Admin',
  Staff: 'Staff',
  PT: 'PT',
  Member: 'Member',
} as const

export type UserRole = (typeof USER_ROLES)[keyof typeof USER_ROLES]

export interface AuthUser {
  id: string
  fullName: string
  email?: string | null
  phone?: string | null
  role: UserRole
  isLocked?: boolean
  lockedReason?: string | null
  lockedAt?: string | null
  createdAt?: string
}

interface StoredSession {
  user: AuthUser | null
  accessToken: string | null
  refreshToken: string | null
}

const SESSION_STORAGE_KEY = 'smart_fitness_auth_session_v1'

export function isValidUserRole(value: unknown): value is UserRole {
  return (
    value === USER_ROLES.Admin ||
    value === USER_ROLES.Staff ||
    value === USER_ROLES.PT ||
    value === USER_ROLES.Member
  )
}

export function homeRouteForRole(role: UserRole): string {
  switch (role) {
    case USER_ROLES.Admin:
      return '/admin'
    case USER_ROLES.Staff:
      return '/staff'
    case USER_ROLES.PT:
      return '/pt'
    case USER_ROLES.Member:
      return '/member'
  }
}

export function labelForRole(role: UserRole): string {
  switch (role) {
    case USER_ROLES.Admin:
      return 'Quản trị viên'
    case USER_ROLES.Staff:
      return 'Lễ tân'
    case USER_ROLES.PT:
      return 'Huấn luyện viên'
    case USER_ROLES.Member:
      return 'Hội viên'
  }
}

function mapUserDto(dto: UserInfoDto): AuthUser {
  const role = isValidUserRole(dto.role) ? dto.role : USER_ROLES.Member
  return {
    id: dto.id,
    fullName: dto.fullName,
    email: dto.email ?? null,
    phone: dto.phone ?? null,
    role,
    isLocked: dto.isLocked,
    lockedReason: dto.lockedReason ?? null,
    lockedAt: dto.lockedAt ?? null,
    createdAt: dto.createdAt,
  }
}

function readStoredSession(): StoredSession {
  if (typeof window === 'undefined') {
    return { user: null, accessToken: null, refreshToken: null }
  }
  try {
    const raw = window.sessionStorage.getItem(SESSION_STORAGE_KEY)
    window.localStorage.removeItem(SESSION_STORAGE_KEY)
    if (!raw) {
      return { user: null, accessToken: null, refreshToken: null }
    }
    const parsed = JSON.parse(raw) as Partial<StoredSession>
    const parsedUser = parsed.user
    const validUser: AuthUser | null =
      parsedUser &&
      typeof parsedUser.id === 'string' &&
      typeof parsedUser.fullName === 'string' &&
      isValidUserRole(parsedUser.role)
        ? {
            id: parsedUser.id,
            fullName: parsedUser.fullName,
            email: parsedUser.email ?? null,
            phone: parsedUser.phone ?? null,
            role: parsedUser.role,
            isLocked: parsedUser.isLocked,
            lockedReason: parsedUser.lockedReason ?? null,
            lockedAt: parsedUser.lockedAt ?? null,
            createdAt: parsedUser.createdAt,
          }
        : null

    return {
      user: validUser,
      accessToken: typeof parsed.accessToken === 'string' ? parsed.accessToken : null,
      refreshToken: typeof parsed.refreshToken === 'string' ? parsed.refreshToken : null,
    }
  } catch {
    return { user: null, accessToken: null, refreshToken: null }
  }
}

function writeStoredSession(session: StoredSession): void {
  if (typeof window === 'undefined') {
    return
  }
  try {
    if (!session.user && !session.accessToken && !session.refreshToken) {
      window.sessionStorage.removeItem(SESSION_STORAGE_KEY)
      window.localStorage.removeItem(SESSION_STORAGE_KEY)
      return
    }
    window.sessionStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify(session))
    window.localStorage.removeItem(SESSION_STORAGE_KEY)
  } catch {
    // Bỏ qua lỗi lưu trữ khi trình duyệt chặn sessionStorage (chế độ riêng tư / hết quota).
  }
}

export const useAuthStore = defineStore('auth', () => {
  const initial = readStoredSession()

  const user = ref<AuthUser | null>(initial.user)
  const accessToken = ref<string | null>(initial.accessToken)
  const refreshToken = ref<string | null>(initial.refreshToken)

  const isAuthenticated = computed<boolean>(() => Boolean(accessToken.value && user.value))
  const currentRole = computed<UserRole | null>(() => user.value?.role ?? null)

  function setSession(payload: {
    user: AuthUser
    accessToken: string
    refreshToken?: string | null
  }): void {
    user.value = payload.user
    accessToken.value = payload.accessToken
    refreshToken.value = payload.refreshToken ?? null
    writeStoredSession({
      user: user.value,
      accessToken: accessToken.value,
      refreshToken: refreshToken.value,
    })
  }

  function applyAuthResponse(response: AuthResponseDto): AuthUser {
    const mappedUser = mapUserDto(response.user)
    setSession({
      user: mappedUser,
      accessToken: response.accessToken,
      refreshToken: response.refreshToken,
    })
    return mappedUser
  }

  function clearSession(): void {
    user.value = null
    accessToken.value = null
    refreshToken.value = null
    writeStoredSession({
      user: null,
      accessToken: null,
      refreshToken: null,
    })
  }

  async function login(identifier: string, password: string): Promise<AuthUser> {
    const response = await loginApi({ identifier, password })
    return applyAuthResponse(response)
  }

  async function register(payload: RegisterPayload): Promise<AuthUser> {
    const response = await registerApi(payload)
    return applyAuthResponse(response)
  }

  async function tryRefreshToken(): Promise<string | null> {
    const currentRefreshToken = refreshToken.value
    if (!currentRefreshToken) {
      clearSession()
      return null
    }
    try {
      const response = await refreshApi(currentRefreshToken)
      applyAuthResponse(response)
      return response.accessToken
    } catch {
      clearSession()
      return null
    }
  }

  async function fetchMe(): Promise<AuthUser | null> {
    if (!accessToken.value) {
      return null
    }
    const dto = await getMeApi()
    const mappedUser = mapUserDto(dto)
    setSession({
      user: mappedUser,
      accessToken: accessToken.value,
      refreshToken: refreshToken.value,
    })
    return mappedUser
  }

  async function logout(): Promise<void> {
    const tokenToRevoke = refreshToken.value
    try {
      if (tokenToRevoke) {
        await logoutApi(tokenToRevoke)
      }
    } catch {
      // Luôn xóa phiên cục bộ ngay cả khi máy chủ không phản hồi.
    } finally {
      clearSession()
    }
  }

  return {
    user,
    accessToken,
    refreshToken,
    isAuthenticated,
    currentRole,
    homeRouteForRole,
    setSession,
    clearSession,
    login,
    register,
    tryRefreshToken,
    fetchMe,
    logout,
  }
})
