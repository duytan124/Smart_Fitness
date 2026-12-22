using SmartFitness.Core.Common;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Rules;

/// <summary>
/// Tiện ích thuần dùng chung cho kích hoạt gói qua VNPay IPN (#8) và thu tiền mặt tại quầy (#9).
/// </summary>
public static class SubscriptionActivationHelper
{
    public static Subscription BuildHvSubscription(
        Invoice invoice,
        MembershipPlan plan,
        DateTimeOffset? existingActiveEndAt,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        ArgumentNullException.ThrowIfNull(plan);

        var utcNow = nowUtc.ToUniversalTime();
        var window = PricingAndSubscriptionRules.CalculateHvRenewalWindow(
            existingActiveEndAt,
            plan.DurationDays,
            utcNow);

        return new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = invoice.MemberId,
            Kind = SubscriptionKind.Hv,
            MembershipPlanId = plan.Id,
            PtPackageId = null,
            InvoiceId = invoice.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = window.StartAt,
            EndAt = window.EndAt,
            TotalSessions = null,
            UsedSessions = 0,
            HeldSessions = 0,
            AssignedPtId = null,
            SellerPtId = null,
            CommissionRateSnapshot = 0m,
            FreezeUsed = false,
            FrozenAt = null,
            DurationMonthsSnapshot = plan.DurationMonths,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        };
    }

    public static Subscription BuildPtSubscription(
        Invoice invoice,
        PtPackage ptPackage,
        PtProfile ptProfile,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        ArgumentNullException.ThrowIfNull(ptPackage);
        ArgumentNullException.ThrowIfNull(ptProfile);

        var utcNow = nowUtc.ToUniversalTime();
        var commissionRate = PricingAndSubscriptionRules.ResolveCommissionRate(ptProfile, ptPackage);
        var assignedPtId = invoice.AssignedPtId ?? ptProfile.UserId;
        var sellerPtId = invoice.SellerPtId ?? assignedPtId;

        return new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = invoice.MemberId,
            Kind = SubscriptionKind.Pt,
            MembershipPlanId = null,
            PtPackageId = ptPackage.Id,
            InvoiceId = invoice.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = utcNow,
            EndAt = utcNow.AddDays(ptPackage.ValidityDays),
            TotalSessions = ptPackage.TotalSessions,
            UsedSessions = 0,
            HeldSessions = 0,
            AssignedPtId = assignedPtId,
            SellerPtId = sellerPtId,
            CommissionRateSnapshot = commissionRate,
            FreezeUsed = false,
            FrozenAt = null,
            DurationMonthsSnapshot = 0,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        };
    }

    /// <summary>
    /// Tính tiền hoa hồng PT trên số tiền thực thu sau giảm giá (BR-31).
    /// </summary>
    public static decimal CalculateCommissionAmountVnd(
        decimal finalAmountVnd,
        decimal commissionRatePercent)
    {
        if (finalAmountVnd < 0)
        {
            throw new DomainException(
                "INVALID_AMOUNT",
                "Số tiền thực thu không được nhỏ hơn 0 VNĐ.",
                400);
        }

        if (commissionRatePercent < PtCommissionDefaults.MinCommissionPercent ||
            commissionRatePercent > PtCommissionDefaults.MaxCommissionPercent)
        {
            throw new DomainException(
                "INVALID_COMMISSION_PERCENT",
                "Tỷ lệ hoa hồng phải nằm trong khoảng từ 0% đến 30%.",
                400);
        }

        return Math.Round(
            finalAmountVnd * commissionRatePercent / 100m,
            0,
            MidpointRounding.AwayFromZero);
    }
}
