import { apiDelete, apiGet, apiPost } from './api'

export interface AiApiKeyDto {
  id: string
  provider: string
  label: string
  keyHint: string
  status: 'Active' | 'CoolingDown' | 'Disabled' | string
  statusLabel: string
  cooldownUntil: string | null
  lastUsedAt: string | null
  failureCount: number
  createdAt: string
  updatedAt: string
}

export interface AddAiApiKeyPayload {
  provider: string
  label: string
  apiKey: string
}

export function listAiKeysApi(): Promise<AiApiKeyDto[]> {
  return apiGet<AiApiKeyDto[]>('/api/v1/admin/ai-keys')
}

export function addAiKeyApi(payload: AddAiApiKeyPayload): Promise<AiApiKeyDto> {
  return apiPost<AiApiKeyDto>('/api/v1/admin/ai-keys', {
    provider: payload.provider.trim() || 'gemini',
    label: payload.label.trim(),
    apiKey: payload.apiKey.trim(),
  })
}

export function deleteAiKeyApi(id: string): Promise<void> {
  return apiDelete<void>(`/api/v1/admin/ai-keys/${encodeURIComponent(id)}`)
}
