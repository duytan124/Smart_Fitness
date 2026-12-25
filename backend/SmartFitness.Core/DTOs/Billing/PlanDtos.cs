namespace SmartFitness.Core.DTOs.Billing;

public sealed record MembershipPlanDto(
    Guid Id,
    string Name,
    string? Description,
    int DurationDays,
    int DurationMonths,
    decimal PriceVnd,
    bool IsDiscontinued,
    DateTimeOffset? DiscontinuedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreateMembershipPlanRequest(
    string Name,
    string? Description,
    int DurationDays,
    int DurationMonths,
    decimal PriceVnd);

public sealed record UpdateMembershipPlanRequest(
    string? Name,
    string? Description,
    int? DurationDays,
    int? DurationMonths,
    decimal? PriceVnd);

public sealed record PtPackageDto(
    Guid Id,
    string Name,
    string? Description,
    int TotalSessions,
    int ValidityDays,
    decimal PriceVnd,
    decimal? CommissionPercentOverride,
    bool IsDiscontinued,
    DateTimeOffset? DiscontinuedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreatePtPackageRequest(
    string Name,
    string? Description,
    int TotalSessions,
    int ValidityDays,
    decimal PriceVnd,
    decimal? CommissionPercentOverride);

public sealed record UpdatePtPackageRequest(
    string? Name,
    string? Description,
    int? TotalSessions,
    int? ValidityDays,
    decimal? PriceVnd,
    decimal? CommissionPercentOverride,
    bool ClearCommissionOverride = false);

public sealed record PromotionDto(
    Guid Id,
    string Code,
    string Name,
    string DiscountType,
    decimal DiscountValue,
    int? MaxUses,
    int UsedCount,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidTo,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int IssuedVoucherCount = 0);

public sealed record MemberVoucherDto(
    Guid VoucherId,
    Guid PromotionId,
    string Code,
    string Name,
    string DiscountType,
    decimal DiscountValue,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidTo,
    bool IsPromotionActive,
    bool IsUsed,
    DateTimeOffset ReceivedAt,
    DateTimeOffset? UsedAt,
    Guid? InvoiceId,
    string EffectiveStatus);

public sealed record CreatePromotionRequest(
    string Code,
    string Name,
    string DiscountType,
    decimal DiscountValue,
    int? MaxUses,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidTo,
    bool IsActive = true);

public sealed record UpdatePromotionRequest(
    string? Code,
    string? Name,
    string? DiscountType,
    decimal? DiscountValue,
    int? MaxUses,
    bool ClearMaxUses = false,
    DateTimeOffset? ValidFrom = null,
    DateTimeOffset? ValidTo = null,
    bool? IsActive = null);

public sealed record PreviewPromotionRequest(
    string Code,
    decimal? AmountVnd = null,
    Guid? MembershipPlanId = null,
    Guid? PtPackageId = null,
    Guid? MemberId = null);

public sealed record PromotionPreviewDto(
    string Code,
    string Name,
    string DiscountType,
    decimal DiscountValue,
    decimal OriginalAmountVnd,
    decimal DiscountAmountVnd,
    decimal FinalAmountVnd);

public sealed record SubscriptionDto(
    Guid Id,
    Guid MemberId,
    string Kind,
    Guid? MembershipPlanId,
    Guid? PtPackageId,
    string? PlanName,
    Guid? InvoiceId,
    string Status,
    string EffectiveStatus,
    DateTimeOffset StartAt,
    DateTimeOffset EndAt,
    int? TotalSessions,
    int UsedSessions,
    int HeldSessions,
    int? RemainingSessions,
    Guid? AssignedPtId,
    string? AssignedPtName,
    Guid? SellerPtId,
    decimal CommissionRateSnapshot,
    bool FreezeUsed,
    DateTimeOffset? FrozenAt,
    int DurationMonthsSnapshot,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record MemberSubscriptionsOverviewDto(
    Guid MemberId,
    string CurrentGateStatus,
    IReadOnlyList<SubscriptionDto> HvSubscriptions,
    IReadOnlyList<SubscriptionDto> PtSubscriptions);
