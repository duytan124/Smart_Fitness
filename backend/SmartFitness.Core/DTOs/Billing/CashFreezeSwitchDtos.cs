namespace SmartFitness.Core.DTOs.Billing;

public sealed record CashPaymentRequest(
    Guid MemberId,
    string PlanKind,
    Guid? MembershipPlanId = null,
    Guid? PtPackageId = null,
    Guid? AssignedPtId = null,
    string? PromotionCode = null);

public sealed record CashPaymentResponse(
    InvoiceDto Invoice,
    SubscriptionDto Subscription,
    decimal CommissionAmountVnd);

public sealed record DailyReconciliationStaffBreakdownDto(
    Guid? StaffId,
    string StaffName,
    int ReceiptCount,
    decimal TotalCashVnd);

public sealed record DailyReconciliationReceiptDto(
    Guid InvoiceId,
    string VnpTxnRef,
    Guid MemberId,
    string MemberName,
    string PlanKind,
    string? PlanName,
    decimal OriginalAmountVnd,
    decimal DiscountAmountVnd,
    decimal FinalAmountVnd,
    Guid? StaffId,
    string StaffName,
    DateTimeOffset PaidAt);

public sealed record DailyReconciliationDto(
    DateOnly Date,
    Guid? FilterStaffId,
    int TotalCount,
    decimal TotalCashVnd,
    IReadOnlyList<DailyReconciliationStaffBreakdownDto> StaffBreakdown,
    IReadOnlyList<DailyReconciliationReceiptDto> Receipts);

public sealed record FreezeSubscriptionRequest(
    DateOnly StartDate,
    DateOnly EndDate,
    string? Reason = null);

public sealed record FreezeRecordDto(
    Guid Id,
    Guid SubscriptionId,
    Guid RequestedByUserId,
    DateOnly StartDate,
    DateOnly EndDate,
    int ActualDays,
    string? Reason,
    string Status,
    DateTimeOffset? UnfrozenAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record FreezeActionResponse(
    SubscriptionDto Subscription,
    FreezeRecordDto FreezeRecord);

public sealed record SwitchPtRequest(
    Guid NewPtId,
    string Reason);

public sealed record PtReassignmentDto(
    Guid Id,
    Guid SubscriptionId,
    Guid OldPtId,
    string? OldPtName,
    Guid NewPtId,
    string? NewPtName,
    DateTimeOffset EffectiveAt,
    string Reason,
    Guid ActorId,
    DateTimeOffset CreatedAt);

public sealed record SwitchPtResponse(
    SubscriptionDto Subscription,
    PtReassignmentDto Reassignment);

public sealed record StaffMemberLookupDto(
    Guid Id,
    string FullName,
    string? Email,
    string? Phone,
    bool IsLocked);
