import { apiGet, apiPatch, apiPost } from './api'

export const SUBSCRIPTION_KINDS = ['Hv', 'Pt'] as const
export type SubscriptionKind = (typeof SUBSCRIPTION_KINDS)[number]

export const DISCOUNT_TYPES = ['Percent', 'FixedAmount'] as const
export type DiscountType = (typeof DISCOUNT_TYPES)[number]

export const DISCOUNT_TYPE_LABELS: Record<DiscountType, string> = {
  Percent: 'Phần trăm (%)',
  FixedAmount: 'Số tiền cố định (VNĐ)',
}

export const SUBSCRIPTION_STATUSES = ['Active', 'Frozen', 'Expired', 'Depleted'] as const
export type SubscriptionRecordStatus = (typeof SUBSCRIPTION_STATUSES)[number]

export const GATE_STATUSES = ['None', 'Active', 'Frozen', 'Expired'] as const
export type SubscriptionGateStatus = (typeof GATE_STATUSES)[number]

export const SUBSCRIPTION_STATUS_LABELS: Record<string, string> = {
  None: 'Chưa có gói',
  Active: 'Đang hoạt động',
  Frozen: 'Đang bảo lưu',
  Expired: 'Đã hết hạn',
  Depleted: 'Đã dùng hết buổi',
}

export const PAYMENT_METHODS = ['VnPay', 'Cash'] as const
export type PaymentMethod = (typeof PAYMENT_METHODS)[number]

export const PAYMENT_METHOD_LABELS: Record<string, string> = {
  VnPay: 'VNPay',
  Cash: 'Tiền mặt',
}

export const INVOICE_STATUSES = ['Pending', 'Paid', 'Failed', 'Expired'] as const
export type InvoiceStatus = (typeof INVOICE_STATUSES)[number]

export const INVOICE_STATUS_LABELS: Record<string, string> = {
  Pending: 'Chờ thanh toán',
  Paid: 'Đã thanh toán',
  Failed: 'Thất bại',
  Expired: 'Hết hạn',
}

export const MAX_PT_COMMISSION_PERCENT = 30 as const

export interface MembershipPlanDto {
  id: string
  name: string
  description: string | null
  durationDays: number
  durationMonths: number
  priceVnd: number
  isDiscontinued: boolean
  discontinuedAt: string | null
  createdAt: string
  updatedAt: string
}

export interface CreateMembershipPlanPayload {
  name: string
  description?: string | null
  durationDays: number
  durationMonths: number
  priceVnd: number
}

export interface UpdateMembershipPlanPayload {
  name?: string | null
  description?: string | null
  durationDays?: number | null
  durationMonths?: number | null
  priceVnd?: number | null
}

export interface PtPackageDto {
  id: string
  name: string
  description: string | null
  totalSessions: number
  validityDays: number
  priceVnd: number
  commissionPercentOverride: number | null
  isDiscontinued: boolean
  discontinuedAt: string | null
  createdAt: string
  updatedAt: string
}

export interface CreatePtPackagePayload {
  name: string
  description?: string | null
  totalSessions: number
  validityDays: number
  priceVnd: number
  commissionPercentOverride?: number | null
}

export interface UpdatePtPackagePayload {
  name?: string | null
  description?: string | null
  totalSessions?: number | null
  validityDays?: number | null
  priceVnd?: number | null
  commissionPercentOverride?: number | null
  clearCommissionOverride?: boolean
}

export interface PromotionDto {
  id: string
  code: string
  name: string
  discountType: DiscountType | string
  discountValue: number
  maxUses: number | null
  usedCount: number
  validFrom: string
  validTo: string
  isActive: boolean
  createdAt: string
  updatedAt: string
}

export interface CreatePromotionPayload {
  code: string
  name: string
  discountType: DiscountType
  discountValue: number
  maxUses?: number | null
  validFrom: string
  validTo: string
  isActive?: boolean
}

export interface UpdatePromotionPayload {
  code?: string | null
  name?: string | null
  discountType?: DiscountType | null
  discountValue?: number | null
  maxUses?: number | null
  clearMaxUses?: boolean
  validFrom?: string | null
  validTo?: string | null
  isActive?: boolean | null
}

export interface PreviewPromotionPayload {
  code: string
  amountVnd?: number | null
  membershipPlanId?: string | null
  ptPackageId?: string | null
}

export interface PromotionPreviewDto {
  code: string
  name: string
  discountType: DiscountType | string
  discountValue: number
  originalAmountVnd: number
  discountAmountVnd: number
  finalAmountVnd: number
}

export interface SubscriptionDto {
  id: string
  memberId: string
  kind: SubscriptionKind | string
  membershipPlanId: string | null
  ptPackageId: string | null
  planName: string | null
  invoiceId: string | null
  status: SubscriptionRecordStatus | string
  effectiveStatus: SubscriptionRecordStatus | string
  startAt: string
  endAt: string
  totalSessions: number | null
  usedSessions: number
  heldSessions: number
  remainingSessions: number | null
  assignedPtId: string | null
  assignedPtName: string | null
  sellerPtId: string | null
  commissionRateSnapshot: number
  freezeUsed: boolean
  frozenAt: string | null
  durationMonthsSnapshot: number
  createdAt: string
  updatedAt: string
}

export interface MemberSubscriptionsOverviewDto {
  memberId: string
  currentGateStatus: SubscriptionGateStatus | string
  hvSubscriptions: SubscriptionDto[]
  ptSubscriptions: SubscriptionDto[]
}

export interface InvoiceDto {
  id: string
  memberId: string
  planKind: SubscriptionKind | string
  membershipPlanId: string | null
  ptPackageId: string | null
  planName: string | null
  assignedPtId: string | null
  assignedPtName: string | null
  sellerPtId: string | null
  promotionId: string | null
  promotionCode: string | null
  originalAmountVnd: number
  discountAmountVnd: number
  finalAmountVnd: number
  paymentMethod: PaymentMethod | string
  status: InvoiceStatus | string
  vnpTxnRef: string
  vnpTransactionNo: string | null
  vnpResponseCode: string | null
  staffId: string | null
  queryDrAttempts: number
  lastQueryDrAt: string | null
  paidAt: string | null
  expiresAt: string
  createdAt: string
  updatedAt: string
}

export interface CreateOrderPayload {
  planKind: SubscriptionKind
  membershipPlanId?: string | null
  ptPackageId?: string | null
  assignedPtId?: string | null
  promotionCode?: string | null
}

export interface CreateOrderResponse {
  invoice: InvoiceDto
  paymentUrl: string
}

export interface VnPayReturnResultDto {
  signatureValid: boolean
  orderId: string | null
  vnpTxnRef: string | null
  invoiceStatus: InvoiceStatus | string | null
  vnpResponseCode: string | null
  amountVnd: number | null
  message: string
}

export function listMembershipPlansApi(
  includeDiscontinued = false,
): Promise<MembershipPlanDto[]> {
  const query = includeDiscontinued ? '?includeDiscontinued=true' : ''
  return apiGet<MembershipPlanDto[]>(`/api/v1/plans${query}`)
}

export function createMembershipPlanApi(
  payload: CreateMembershipPlanPayload,
): Promise<MembershipPlanDto> {
  return apiPost<MembershipPlanDto>('/api/v1/admin/plans', {
    name: payload.name,
    description: payload.description ?? null,
    durationDays: payload.durationDays,
    durationMonths: payload.durationMonths,
    priceVnd: payload.priceVnd,
  })
}

export function updateMembershipPlanApi(
  id: string,
  payload: UpdateMembershipPlanPayload,
): Promise<MembershipPlanDto> {
  return apiPatch<MembershipPlanDto>(`/api/v1/admin/plans/${encodeURIComponent(id)}`, {
    name: payload.name ?? null,
    description: payload.description !== undefined ? payload.description : null,
    durationDays: typeof payload.durationDays === 'number' ? payload.durationDays : null,
    durationMonths: typeof payload.durationMonths === 'number' ? payload.durationMonths : null,
    priceVnd: typeof payload.priceVnd === 'number' ? payload.priceVnd : null,
  })
}

export function discontinueMembershipPlanApi(id: string): Promise<MembershipPlanDto> {
  return apiPost<MembershipPlanDto>(`/api/v1/admin/plans/${encodeURIComponent(id)}/discontinue`)
}

export function listPtPackagesApi(includeDiscontinued = false): Promise<PtPackageDto[]> {
  const query = includeDiscontinued ? '?includeDiscontinued=true' : ''
  return apiGet<PtPackageDto[]>(`/api/v1/pt-packages${query}`)
}

export function createPtPackageApi(payload: CreatePtPackagePayload): Promise<PtPackageDto> {
  return apiPost<PtPackageDto>('/api/v1/admin/pt-packages', {
    name: payload.name,
    description: payload.description ?? null,
    totalSessions: payload.totalSessions,
    validityDays: payload.validityDays,
    priceVnd: payload.priceVnd,
    commissionPercentOverride:
      typeof payload.commissionPercentOverride === 'number'
        ? payload.commissionPercentOverride
        : null,
  })
}

export function updatePtPackageApi(
  id: string,
  payload: UpdatePtPackagePayload,
): Promise<PtPackageDto> {
  return apiPatch<PtPackageDto>(`/api/v1/admin/pt-packages/${encodeURIComponent(id)}`, {
    name: payload.name ?? null,
    description: payload.description !== undefined ? payload.description : null,
    totalSessions: typeof payload.totalSessions === 'number' ? payload.totalSessions : null,
    validityDays: typeof payload.validityDays === 'number' ? payload.validityDays : null,
    priceVnd: typeof payload.priceVnd === 'number' ? payload.priceVnd : null,
    commissionPercentOverride:
      typeof payload.commissionPercentOverride === 'number'
        ? payload.commissionPercentOverride
        : null,
    clearCommissionOverride: Boolean(payload.clearCommissionOverride),
  })
}

export function discontinuePtPackageApi(id: string): Promise<PtPackageDto> {
  return apiPost<PtPackageDto>(`/api/v1/admin/pt-packages/${encodeURIComponent(id)}/discontinue`)
}

export function listPromotionsApi(): Promise<PromotionDto[]> {
  return apiGet<PromotionDto[]>('/api/v1/admin/promotions')
}

export function createPromotionApi(payload: CreatePromotionPayload): Promise<PromotionDto> {
  return apiPost<PromotionDto>('/api/v1/admin/promotions', {
    code: payload.code,
    name: payload.name,
    discountType: payload.discountType,
    discountValue: payload.discountValue,
    maxUses: typeof payload.maxUses === 'number' ? payload.maxUses : null,
    validFrom: payload.validFrom,
    validTo: payload.validTo,
    isActive: payload.isActive ?? true,
  })
}

export function updatePromotionApi(
  id: string,
  payload: UpdatePromotionPayload,
): Promise<PromotionDto> {
  return apiPatch<PromotionDto>(`/api/v1/admin/promotions/${encodeURIComponent(id)}`, {
    code: payload.code ?? null,
    name: payload.name ?? null,
    discountType: payload.discountType ?? null,
    discountValue: typeof payload.discountValue === 'number' ? payload.discountValue : null,
    maxUses: typeof payload.maxUses === 'number' ? payload.maxUses : null,
    clearMaxUses: Boolean(payload.clearMaxUses),
    validFrom: payload.validFrom ?? null,
    validTo: payload.validTo ?? null,
    isActive: typeof payload.isActive === 'boolean' ? payload.isActive : null,
  })
}

export function previewPromotionApi(
  payload: PreviewPromotionPayload,
): Promise<PromotionPreviewDto> {
  return apiPost<PromotionPreviewDto>('/api/v1/promotions/preview', {
    code: payload.code,
    amountVnd: typeof payload.amountVnd === 'number' ? payload.amountVnd : null,
    membershipPlanId: payload.membershipPlanId ?? null,
    ptPackageId: payload.ptPackageId ?? null,
  })
}

export function getMySubscriptionsApi(): Promise<MemberSubscriptionsOverviewDto> {
  return apiGet<MemberSubscriptionsOverviewDto>('/api/v1/member/subscriptions')
}

export function getMemberSubscriptionsByIdApi(
  memberId: string,
): Promise<MemberSubscriptionsOverviewDto> {
  return apiGet<MemberSubscriptionsOverviewDto>(
    `/api/v1/members/${encodeURIComponent(memberId)}/subscriptions`,
  )
}

export function createVnPayOrder(payload: CreateOrderPayload): Promise<CreateOrderResponse> {
  return apiPost<CreateOrderResponse>('/api/v1/orders', {
    planKind: payload.planKind,
    membershipPlanId: payload.membershipPlanId ?? null,
    ptPackageId: payload.ptPackageId ?? null,
    assignedPtId: payload.assignedPtId ?? null,
    promotionCode:
      payload.promotionCode && payload.promotionCode.trim().length > 0
        ? payload.promotionCode.trim().toUpperCase()
        : null,
  })
}

export function getOrder(orderId: string): Promise<InvoiceDto> {
  return apiGet<InvoiceDto>(`/api/v1/orders/${encodeURIComponent(orderId)}`)
}

export function listMemberInvoices(): Promise<InvoiceDto[]> {
  return apiGet<InvoiceDto[]>('/api/v1/member/invoices')
}

export function checkVnPayReturn(queryString: string): Promise<VnPayReturnResultDto> {
  const normalized = queryString.startsWith('?')
    ? queryString
    : queryString.length > 0
      ? `?${queryString}`
      : ''
  return apiGet<VnPayReturnResultDto>(`/api/v1/payments/vnpay/return${normalized}`, {
    skipAuth: true,
    skipRefresh: true,
  })
}
