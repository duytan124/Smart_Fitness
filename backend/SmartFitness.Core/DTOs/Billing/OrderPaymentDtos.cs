namespace SmartFitness.Core.DTOs.Billing;

public sealed record CreateOrderRequest(
    string PlanKind,
    Guid? MembershipPlanId = null,
    Guid? PtPackageId = null,
    Guid? AssignedPtId = null,
    string? PromotionCode = null);

public sealed record InvoiceDto(
    Guid Id,
    Guid MemberId,
    string PlanKind,
    Guid? MembershipPlanId,
    Guid? PtPackageId,
    string? PlanName,
    Guid? AssignedPtId,
    string? AssignedPtName,
    Guid? SellerPtId,
    Guid? PromotionId,
    string? PromotionCode,
    decimal OriginalAmountVnd,
    decimal DiscountAmountVnd,
    decimal FinalAmountVnd,
    string PaymentMethod,
    string Status,
    string VnpTxnRef,
    string? VnpTransactionNo,
    string? VnpResponseCode,
    Guid? StaffId,
    int QueryDrAttempts,
    DateTimeOffset? LastQueryDrAt,
    DateTimeOffset? PaidAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreateOrderResponse(
    InvoiceDto Invoice,
    string PaymentUrl);

public sealed record VnPayReturnResultDto(
    bool SignatureValid,
    Guid? OrderId,
    string? VnpTxnRef,
    string? InvoiceStatus,
    string? VnpResponseCode,
    decimal? AmountVnd,
    string Message,
    bool SandboxFallbackAvailable = false,
    string? SyncNote = null);

public sealed record VnPayIpnResponse(
    string RspCode,
    string Message);

public sealed record VnPayQueryDrResult(
    bool RequestSucceeded,
    bool IsPaid,
    string? ResponseCode,
    string? TransactionStatus,
    string? TransactionNo,
    decimal? AmountVnd,
    string? Message);
