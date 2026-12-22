import { apiGet, apiPatch, apiPost } from './api'

export const EQUIPMENT_STATUSES = [
  'Available',
  'Maintenance',
  'Broken',
  'Decommissioned',
] as const

export type EquipmentStatus = (typeof EQUIPMENT_STATUSES)[number]

export const EQUIPMENT_STATUS_LABELS = {
  Available: 'Sẵn sàng',
  Maintenance: 'Đang bảo trì',
  Broken: 'Hỏng',
  Decommissioned: 'Ngừng sử dụng',
} as const satisfies Record<EquipmentStatus, string>

export const EQUIPMENT_STATUS_OPTIONS = [
  { value: 'Available', label: 'Sẵn sàng' },
  { value: 'Maintenance', label: 'Đang bảo trì' },
  { value: 'Broken', label: 'Hỏng' },
  { value: 'Decommissioned', label: 'Ngừng sử dụng' },
] as const

export interface EquipmentDto {
  id: string
  code: string
  name: string
  zone: string
  description: string | null
  status: EquipmentStatus | string
  statusLabel: string
  createdAt: string
  updatedAt: string
}

export interface EquipmentLookupDto {
  id: string
  code: string
  name: string
  zone: string
  description: string | null
  status: EquipmentStatus | string
  statusLabel: string
  isDecommissioned: boolean
  message: string | null
}

export interface EquipmentMaintenanceLogDto {
  id: string
  equipmentId: string
  statusBefore: EquipmentStatus | string
  statusBeforeLabel: string
  statusAfter: EquipmentStatus | string
  statusAfterLabel: string
  note: string
  actorId: string
  actorName: string | null
  createdAt: string
}

export interface CreateEquipmentPayload {
  code: string
  name: string
  zone: string
  description?: string | null
}

export interface UpdateEquipmentPayload {
  name?: string
  zone?: string
  description?: string | null
  status?: EquipmentStatus
  note?: string
}

export interface RecordMaintenancePayload {
  statusAfter: EquipmentStatus
  note: string
}

export interface EquipmentListParams {
  status?: EquipmentStatus | ''
  zone?: string
  search?: string
}

export function getEquipmentStatusLabel(status: string): string {
  if (status in EQUIPMENT_STATUS_LABELS) {
    return EQUIPMENT_STATUS_LABELS[status as EquipmentStatus]
  }
  return status
}

export function getEquipmentStatusVariant(
  status: string,
): 'success' | 'warning' | 'destructive' | 'secondary' {
  if (status === 'Available') return 'success'
  if (status === 'Maintenance') return 'warning'
  if (status === 'Broken') return 'destructive'
  return 'secondary'
}

export function listEquipmentApi(params?: EquipmentListParams): Promise<EquipmentDto[]> {
  const query = new URLSearchParams()
  if (params?.status) query.set('status', params.status)
  if (params?.zone?.trim()) query.set('zone', params.zone.trim())
  if (params?.search?.trim()) query.set('search', params.search.trim())
  const suffix = query.toString()
  return apiGet<EquipmentDto[]>(`/api/v1/equipment${suffix ? `?${suffix}` : ''}`)
}

export function lookupEquipmentByCodeApi(code: string): Promise<EquipmentLookupDto> {
  return apiGet<EquipmentLookupDto>(`/api/v1/equipment/by-code/${encodeURIComponent(code.trim())}`)
}

export function createEquipmentApi(payload: CreateEquipmentPayload): Promise<EquipmentDto> {
  return apiPost<EquipmentDto>('/api/v1/admin/equipment', {
    code: payload.code.trim().toUpperCase(),
    name: payload.name.trim(),
    zone: payload.zone.trim(),
    description: payload.description?.trim() ? payload.description.trim() : null,
  })
}

export function updateEquipmentApi(
  id: string,
  payload: UpdateEquipmentPayload,
): Promise<EquipmentDto> {
  return apiPatch<EquipmentDto>(`/api/v1/admin/equipment/${encodeURIComponent(id)}`, {
    ...(payload.name !== undefined ? { name: payload.name.trim() } : {}),
    ...(payload.zone !== undefined ? { zone: payload.zone.trim() } : {}),
    ...(payload.description !== undefined
      ? { description: payload.description?.trim() ? payload.description.trim() : '' }
      : {}),
    ...(payload.status !== undefined ? { status: payload.status } : {}),
    ...(payload.note !== undefined ? { note: payload.note.trim() } : {}),
  })
}

export function recordEquipmentMaintenanceApi(
  id: string,
  payload: RecordMaintenancePayload,
): Promise<EquipmentMaintenanceLogDto> {
  return apiPost<EquipmentMaintenanceLogDto>(
    `/api/v1/admin/equipment/${encodeURIComponent(id)}/maintenance`,
    {
      statusAfter: payload.statusAfter,
      note: payload.note.trim(),
    },
  )
}

export function listEquipmentMaintenanceLogsApi(
  id: string,
): Promise<EquipmentMaintenanceLogDto[]> {
  return apiGet<EquipmentMaintenanceLogDto[]>(
    `/api/v1/admin/equipment/${encodeURIComponent(id)}/maintenance`,
  )
}
